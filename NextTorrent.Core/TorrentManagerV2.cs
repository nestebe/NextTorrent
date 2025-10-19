using NextTorrent.Core.Models;
using NextTorrent.Core.PeerWire;
using NextTorrent.Core.PieceManager;
using NextTorrent.Core.Tracker;
using NextTorrent.Core.Download;
using NextTorrent.Core.DHT;
using System.Collections.Concurrent;

namespace NextTorrent.Core;

/// <summary>
/// Improved torrent manager with better download coordination
/// </summary>
public class TorrentManagerV2 : IDisposable
{
    private readonly TorrentFile _torrent;
    private readonly string _downloadPath;
    private readonly int _listenPort;
    private readonly TrackerClient _trackerClient;
    private readonly UdpTrackerClient _udpTrackerClient;
    private readonly PieceManager.PieceManager _pieceManager;
    private readonly DownloadCoordinator _downloadCoordinator;
    private readonly PieceSelector _pieceSelector;
    private readonly DhtClient? _dhtClient;
    private readonly bool _useDht;

    private readonly ConcurrentDictionary<string, PeerState> _peerStates = new();
    private readonly List<Task> _peerTasks = new();
    private readonly object _peersLock = new();

    private CancellationTokenSource? _cts;
    private Task? _trackerTask;
    private Task? _coordinatorTask;
    private Task? _dhtTask;

    private bool _disposed;

    public TorrentState State { get; private set; } = TorrentState.Stopped;

    public event EventHandler<TorrentStateChangedEventArgs>? StateChanged;
    public event EventHandler<PieceDownloadedEventArgs>? PieceDownloaded;
    public event EventHandler<ProgressUpdateEventArgs>? ProgressUpdated;
    public event EventHandler<string>? LogMessage;

    public TorrentManagerV2(TorrentFile torrent, string downloadPath, int listenPort = 6881, bool useDht = true)
    {
        _torrent = torrent ?? throw new ArgumentNullException(nameof(torrent));
        _downloadPath = downloadPath ?? throw new ArgumentNullException(nameof(downloadPath));
        _listenPort = listenPort;

        // BEP 27 - Private Torrents: Disable DHT and PEX for private torrents
        if (torrent.Info.Private == true)
        {
            _useDht = false;
        }
        else
        {
            _useDht = useDht;
        }

        _trackerClient = new TrackerClient(listenPort);
        _udpTrackerClient = new UdpTrackerClient(listenPort, _trackerClient.PeerId);
        _pieceManager = new PieceManager.PieceManager(torrent, downloadPath);
        _downloadCoordinator = new DownloadCoordinator();
        _pieceSelector = new PieceSelector(_pieceManager);

        if (_useDht)
        {
            try
            {
                _dhtClient = new DhtClient(listenPort + 1); // Use different port for DHT
            }
            catch
            {
                // DHT initialization failed, continue without it
                _useDht = false;
            }
        }
    }

    public byte[] PeerId => _trackerClient.PeerId;
    public double Progress => _pieceManager.GetProgress();
    public long BytesDownloaded => _pieceManager.GetBytesDownloaded();
    public long TotalSize => _pieceManager.TotalSize;
    public int PeerCount => _peerStates.Count;

    public async Task StartAsync()
    {
        if (State != TorrentState.Stopped)
            throw new InvalidOperationException("Torrent is already running");

        Log("Starting torrent download...");

        // BEP 27 - Log if this is a private torrent
        if (_torrent.Info.Private == true)
        {
            Log("Private torrent detected - DHT and PEX disabled");
        }

        ChangeState(TorrentState.Starting);

        _cts = new CancellationTokenSource();

        try
        {
            // Announce to tracker (HTTP/HTTPS or UDP)
            Log("Announcing to tracker...");
            var response = await AnnounceToTrackersAsync(
                TrackerEvent.Started,
                _cts.Token);

            var allPeers = new List<PeerInfo>();

            if (response != null && response.Peers.Count > 0)
            {
                Log($"Received {response.Peers.Count} peers from tracker");
                allPeers.AddRange(response.Peers);
            }

            // Try DHT if enabled and we have few peers
            if (_useDht && _dhtClient != null && allPeers.Count < 10)
            {
                Log("Bootstrapping DHT...");
                try
                {
                    await _dhtClient.BootstrapAsync(_cts.Token);
                    Log("Getting peers from DHT...");

                    var dhtPeers = await _dhtClient.GetPeersAsync(_torrent.InfoHash, _cts.Token);

                    if (dhtPeers.Count > 0)
                    {
                        Log($"Received {dhtPeers.Count} peers from DHT");

                        // Convert DHT peers to PeerInfo
                        allPeers.AddRange(dhtPeers.Select(p => new PeerInfo
                        {
                            Ip = p.IpAddress,
                            Port = p.Port
                        }));

                        // Start DHT announce task
                        _dhtTask = DhtAnnounceLoopAsync(_cts.Token);
                    }
                }
                catch (Exception ex)
                {
                    Log($"DHT error: {ex.Message}");
                }
            }

            if (allPeers.Count == 0)
            {
                Log("ERROR: No peers available from tracker or DHT");
                ChangeState(TorrentState.Error);
                throw new Exception("No peers available");
            }

            Log($"Total peers available: {allPeers.Count}");

            ChangeState(TorrentState.Downloading);

            // Start coordinator task
            _coordinatorTask = CoordinatorLoopAsync(_cts.Token);

            // Connect to peers
            var connectTasks = allPeers.Take(20).Select(peer =>
                ConnectToPeerAsync(peer, _cts.Token));

            await Task.WhenAll(connectTasks);

            Log($"Connected to {PeerCount} peers");

            // Start tracker announce loop
            var interval = response?.Interval ?? 1800; // Default 30 minutes if no tracker response
            _trackerTask = TrackerAnnounceLoopAsync(interval, _cts.Token);
        }
        catch (Exception ex)
        {
            Log($"ERROR: Failed to start: {ex.Message}");
            ChangeState(TorrentState.Error);
            throw;
        }
    }

    public async Task StopAsync()
    {
        if (State == TorrentState.Stopped)
            return;

        Log("Stopping torrent download...");
        ChangeState(TorrentState.Stopping);

        _cts?.Cancel();

        // Wait for all tasks
        var allTasks = _peerTasks.ToList();
        if (_trackerTask != null) allTasks.Add(_trackerTask);
        if (_coordinatorTask != null) allTasks.Add(_coordinatorTask);

        try
        {
            await Task.WhenAll(allTasks);
        }
        catch (OperationCanceledException)
        {
            // Expected
        }
        catch (Exception ex)
        {
            Log($"Error during shutdown: {ex.Message}");
        }

        // Disconnect all peers
        foreach (var peerState in _peerStates.Values)
        {
            peerState.Connection?.Dispose();
        }
        _peerStates.Clear();

        // Announce stopped
        try
        {
            await AnnounceToTrackersAsync(TrackerEvent.Stopped, CancellationToken.None);
        }
        catch
        {
            // Ignore
        }

        ChangeState(TorrentState.Stopped);
        Log("Stopped");
    }

    private async Task ConnectToPeerAsync(PeerInfo peerInfo, CancellationToken cancellationToken)
    {
        var key = $"{peerInfo.Ip}:{peerInfo.Port}";

        if (_peerStates.ContainsKey(key))
            return;

        try
        {
            Log($"Connecting to {key}...");

            var peer = await PeerConnection.ConnectAsync(
                peerInfo,
                _torrent.InfoHash,
                _trackerClient.PeerId,
                TimeSpan.FromSeconds(10),
                cancellationToken);

            var peerState = new PeerState
            {
                Connection = peer,
                Key = key
            };

            if (_peerStates.TryAdd(key, peerState))
            {
                Log($"Connected to {key}");

                var task = PeerLoopAsync(peerState, cancellationToken);
                lock (_peersLock)
                {
                    _peerTasks.Add(task);
                }
            }
            else
            {
                peer.Dispose();
            }
        }
        catch (Exception ex)
        {
            Log($"Failed to connect to {key}: {ex.Message}");
        }
    }

    private async Task PeerLoopAsync(PeerState peerState, CancellationToken cancellationToken)
    {
        try
        {
            var peer = peerState.Connection;
            if (peer == null)
            {
                Log($"Peer connection is null for {peerState.Key}");
                return;
            }

            Log($"Starting peer loop for {peerState.Key}");

            // Send interested
            await peer.SetInterestedAsync(true, cancellationToken);

            var lastKeepAlive = DateTime.UtcNow;
            var lastRequest = DateTime.UtcNow;

            while (!cancellationToken.IsCancellationRequested)
            {
                // Send keep-alive if needed
                if (DateTime.UtcNow - lastKeepAlive > TimeSpan.FromMinutes(2))
                {
                    await peer.SendMessageAsync(new KeepAliveMessage(), cancellationToken);
                    lastKeepAlive = DateTime.UtcNow;
                }

                // Request pieces if we're unchoked and haven't requested recently
                if (!peer.PeerChoking && DateTime.UtcNow - lastRequest > TimeSpan.FromMilliseconds(100))
                {
                    await RequestPiecesFromPeerAsync(peerState, cancellationToken);
                    lastRequest = DateTime.UtcNow;
                }

                // Receive message with timeout
                using var receiveTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));
                using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(
                    cancellationToken,
                    receiveTimeout.Token);

                try
                {
                    var message = await peer.ReceiveMessageAsync(linkedCts.Token);

                    if (message == null)
                    {
                        Log($"Connection closed by {peerState.Key}");
                        break;
                    }

                    await HandlePeerMessageAsync(peerState, message, cancellationToken);
                }
                catch (OperationCanceledException) when (receiveTimeout.IsCancellationRequested)
                {
                    // Timeout - peer is not responsive
                    Log($"Timeout receiving from {peerState.Key}");
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Expected when stopping
        }
        catch (Exception ex)
        {
            Log($"Peer loop error for {peerState.Key}: {ex.Message}");
        }
        finally
        {
            // Remove peer's bitfield from rarity tracking
            if (peerState.Bitfield != null)
            {
                _pieceSelector.RemovePeerBitfield(peerState.Bitfield);
            }

            _peerStates.TryRemove(peerState.Key, out _);
            peerState.Connection?.Dispose();
            Log($"Peer {peerState.Key} disconnected");
        }
    }

    private async Task HandlePeerMessageAsync(PeerState peerState, PeerMessage message, CancellationToken cancellationToken)
    {
        switch (message)
        {
            case UnchokeMessage:
                Log($"Unchoked by {peerState.Key}");
                await RequestPiecesFromPeerAsync(peerState, cancellationToken);
                break;

            case ChokeMessage:
                Log($"Choked by {peerState.Key}");
                break;

            case BitfieldMessage bitfield:
                peerState.Bitfield = bitfield.Bitfield;
                Log($"Received bitfield from {peerState.Key}");
                // Update rarity tracking for rarest-first selection
                _pieceSelector.AddPeerBitfield(bitfield.Bitfield);
                break;

            case HaveMessage have:
                // Update peer's bitfield
                if (peerState.Bitfield != null)
                {
                    var byteIndex = have.PieceIndex / 8;
                    var bitIndex = 7 - (have.PieceIndex % 8);
                    if (byteIndex < peerState.Bitfield.Length)
                    {
                        peerState.Bitfield[byteIndex] |= (byte)(1 << bitIndex);
                    }
                }
                // Update rarity tracking for rarest-first selection
                _pieceSelector.AddPeerPiece(have.PieceIndex);
                break;

            case PieceMessage piece:
                await HandlePieceMessageAsync(peerState, piece, cancellationToken);
                break;

            case RequestMessage request:
                // Peer is requesting from us - not implemented yet
                break;
        }
    }

    private async Task HandlePieceMessageAsync(PeerState peerState, PieceMessage piece, CancellationToken cancellationToken)
    {
        var blockRequest = new BlockRequest(piece.Index, piece.Begin, piece.Block.Length);

        // Mark block as complete in coordinator
        _downloadCoordinator.CompleteBlock(blockRequest);

        // Add to piece manager
        var added = _pieceManager.AddBlock(piece.Index, piece.Begin, piece.Block);

        if (added)
        {
            // Try to verify and save
            var verified = await _pieceManager.VerifyAndSavePieceAsync(piece.Index, cancellationToken);

            if (verified)
            {
                Log($"Piece {piece.Index} complete and verified");
                OnPieceDownloaded(piece.Index);

                // Broadcast Have to all peers
                var haveMessage = new HaveMessage(piece.Index);
                foreach (var peer in _peerStates.Values)
                {
                    try
                    {
                        await peer.Connection!.SendMessageAsync(haveMessage, cancellationToken);
                    }
                    catch
                    {
                        // Ignore
                    }
                }

                // Check if complete
                if (_pieceManager.IsComplete())
                {
                    Log("Download complete!");
                    ChangeState(TorrentState.Completed);

                    _ = AnnounceToTrackersAsync(TrackerEvent.Completed, cancellationToken);
                }
            }

            OnProgressUpdated();
        }

        // Request more pieces
        await RequestPiecesFromPeerAsync(peerState, cancellationToken);
    }

    private async Task RequestPiecesFromPeerAsync(PeerState peerState, CancellationToken cancellationToken)
    {
        if (peerState.Connection == null || peerState.Connection.PeerChoking)
            return;

        // Request up to 10 blocks
        for (int i = 0; i < 10; i++)
        {
            var piece = _pieceSelector.SelectNextPiece(peerState.Bitfield);

            if (!piece.HasValue)
                break;

            var blockRequest = _pieceManager.GetNextBlockRequest(piece.Value);

            if (blockRequest == null)
                continue;

            // Check if already requested
            if (!_downloadCoordinator.RequestBlock(blockRequest))
                continue;

            try
            {
                var requestMessage = new RequestMessage(
                    blockRequest.PieceIndex,
                    blockRequest.Offset,
                    blockRequest.Length);

                await peerState.Connection.SendMessageAsync(requestMessage, cancellationToken);
            }
            catch
            {
                _downloadCoordinator.CompleteBlock(blockRequest);
                throw;
            }
        }
    }

    private async Task CoordinatorLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(5000, cancellationToken);

                // Clear timed out requests
                var timedOut = _downloadCoordinator.GetTimedOutRequests();
                if (timedOut.Count > 0)
                {
                    Log($"Cleared {timedOut.Count} timed out requests");
                }

                // Update progress
                OnProgressUpdated();
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task TrackerAnnounceLoopAsync(int interval, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(interval), cancellationToken);

                Log("Re-announcing to tracker...");
                var response = await AnnounceToTrackersAsync(
                    TrackerEvent.None,
                    cancellationToken);

                if (response != null)
                {
                    Log($"Tracker response: {response.Peers.Count} peers");

                    // Connect to new peers if we don't have many
                    if (PeerCount < 10)
                    {
                        var newPeers = response.Peers.Take(5);
                        foreach (var peer in newPeers)
                        {
                            _ = ConnectToPeerAsync(peer, cancellationToken);
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                Log($"Tracker announce error: {ex.Message}");
            }
        }
    }

    private async Task DhtAnnounceLoopAsync(CancellationToken cancellationToken)
    {
        if (_dhtClient == null)
            return;

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(30), cancellationToken);

                Log("Announcing to DHT...");
                await _dhtClient.AnnounceAsync(_torrent.InfoHash, _listenPort, cancellationToken);

                // Try to get more peers
                var dhtPeers = await _dhtClient.GetPeersAsync(_torrent.InfoHash, cancellationToken);

                if (dhtPeers.Count > 0 && PeerCount < 20)
                {
                    Log($"DHT provided {dhtPeers.Count} additional peers");

                    foreach (var dhtPeer in dhtPeers.Take(5))
                    {
                        var peerInfo = new PeerInfo
                        {
                            Ip = dhtPeer.IpAddress,
                            Port = dhtPeer.Port
                        };

                        _ = ConnectToPeerAsync(peerInfo, cancellationToken);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                Log($"DHT announce error: {ex.Message}");
            }
        }
    }

    private void ChangeState(TorrentState newState)
    {
        var oldState = State;
        State = newState;
        StateChanged?.Invoke(this, new TorrentStateChangedEventArgs(oldState, newState));
    }

    private void OnPieceDownloaded(int pieceIndex)
    {
        PieceDownloaded?.Invoke(this, new PieceDownloadedEventArgs(pieceIndex));
    }

    private void OnProgressUpdated()
    {
        ProgressUpdated?.Invoke(this, new ProgressUpdateEventArgs(Progress, BytesDownloaded, TotalSize));
    }

    private void Log(string message)
    {
        LogMessage?.Invoke(this, message);
    }

    /// <summary>
    /// BEP 15 - Announces to trackers (HTTP/HTTPS or UDP)
    /// </summary>
    private async Task<TrackerResponse?> AnnounceToTrackersAsync(
        TrackerEvent trackerEvent,
        CancellationToken cancellationToken)
    {
        var trackers = _torrent.GetAllTrackers();

        foreach (var tracker in trackers)
        {
            try
            {
                var uri = new Uri(tracker);

                TrackerResponse? response = null;

                if (uri.Scheme == "udp")
                {
                    // Use UDP tracker client
                    Log($"Announcing to UDP tracker: {tracker}");
                    response = await _udpTrackerClient.AnnounceAsync(
                        tracker,
                        _torrent.InfoHash,
                        0,
                        BytesDownloaded,
                        TotalSize - BytesDownloaded,
                        trackerEvent,
                        50,
                        cancellationToken);
                }
                else if (uri.Scheme == "http" || uri.Scheme == "https")
                {
                    // Use HTTP tracker client
                    Log($"Announcing to HTTP tracker: {tracker}");
                    var tempTorrent = new TorrentFile
                    {
                        Announce = tracker,
                        InfoHash = _torrent.InfoHash,
                        Info = _torrent.Info
                    };

                    response = await _trackerClient.AnnounceAsync(
                        tempTorrent,
                        0,
                        BytesDownloaded,
                        TotalSize - BytesDownloaded,
                        trackerEvent,
                        50,
                        cancellationToken);
                }

                if (response != null)
                    return response;
            }
            catch (Exception ex)
            {
                Log($"Tracker {tracker} failed: {ex.Message}");
                // Try next tracker
                continue;
            }
        }

        return null;
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            StopAsync().GetAwaiter().GetResult();
            _cts?.Dispose();
            _dhtClient?.Dispose();
            _udpTrackerClient?.Dispose();
            _disposed = true;
        }
    }
}

/// <summary>
/// Tracks the state of a peer connection
/// </summary>
internal class PeerState
{
    public PeerConnection? Connection { get; set; }
    public string Key { get; set; } = string.Empty;
    public byte[]? Bitfield { get; set; }
}

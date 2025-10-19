using NextTorrent.Core.Models;
using NextTorrent.Core.PeerWire;
using NextTorrent.Core.PieceManager;
using NextTorrent.Core.Tracker;

namespace NextTorrent.Core;

/// <summary>
/// Manages the download and upload of a torrent
/// </summary>
public class TorrentManager : IDisposable
{
    private readonly TorrentFile _torrent;
    private readonly string _downloadPath;
    private readonly int _listenPort;
    private readonly TrackerClient _trackerClient;
    private readonly PieceManager.PieceManager _pieceManager;

    private readonly List<PeerConnection> _peers = new();
    private readonly object _peersLock = new();

    private CancellationTokenSource? _cts;
    private Task? _downloadTask;
    private Task? _trackerTask;

    private bool _disposed;

    public TorrentState State { get; private set; } = TorrentState.Stopped;

    public event EventHandler<TorrentStateChangedEventArgs>? StateChanged;
    public event EventHandler<PieceDownloadedEventArgs>? PieceDownloaded;
    public event EventHandler<ProgressUpdateEventArgs>? ProgressUpdated;

    public TorrentManager(TorrentFile torrent, string downloadPath, int listenPort = 6881)
    {
        _torrent = torrent ?? throw new ArgumentNullException(nameof(torrent));
        _downloadPath = downloadPath ?? throw new ArgumentNullException(nameof(downloadPath));
        _listenPort = listenPort;

        _trackerClient = new TrackerClient(listenPort);
        _pieceManager = new PieceManager.PieceManager(torrent, downloadPath);
    }

    public byte[] PeerId => _trackerClient.PeerId;
    public double Progress => _pieceManager.GetProgress();
    public long BytesDownloaded => _pieceManager.GetBytesDownloaded();
    public long TotalSize => _pieceManager.TotalSize;
    public int PeerCount
    {
        get
        {
            lock (_peersLock)
            {
                return _peers.Count;
            }
        }
    }

    /// <summary>
    /// Starts the torrent download
    /// </summary>
    public async Task StartAsync()
    {
        if (State != TorrentState.Stopped)
            throw new InvalidOperationException("Torrent is already running");

        ChangeState(TorrentState.Starting);

        _cts = new CancellationTokenSource();

        try
        {
            // Announce to tracker
            var response = await _trackerClient.AnnounceToMultipleAsync(
                _torrent,
                0,
                BytesDownloaded,
                TotalSize - BytesDownloaded,
                TrackerEvent.Started,
                50,
                _cts.Token);

            if (response == null || response.Peers.Count == 0)
            {
                ChangeState(TorrentState.Error);
                throw new Exception("No peers available from tracker");
            }

            ChangeState(TorrentState.Downloading);

            // Start download task
            _downloadTask = DownloadAsync(response.Peers, _cts.Token);

            // Start tracker announce task
            _trackerTask = TrackerAnnounceLoopAsync(response.Interval, _cts.Token);
        }
        catch
        {
            ChangeState(TorrentState.Error);
            throw;
        }
    }

    /// <summary>
    /// Stops the torrent download
    /// </summary>
    public async Task StopAsync()
    {
        if (State == TorrentState.Stopped)
            return;

        ChangeState(TorrentState.Stopping);

        _cts?.Cancel();

        // Wait for tasks to complete
        if (_downloadTask != null)
        {
            try
            {
                await _downloadTask;
            }
            catch (OperationCanceledException)
            {
                // Expected
            }
        }

        if (_trackerTask != null)
        {
            try
            {
                await _trackerTask;
            }
            catch (OperationCanceledException)
            {
                // Expected
            }
        }

        // Disconnect all peers
        lock (_peersLock)
        {
            foreach (var peer in _peers)
            {
                peer.Dispose();
            }
            _peers.Clear();
        }

        // Announce stopped to tracker
        try
        {
            await _trackerClient.AnnounceAsync(
                _torrent,
                0,
                BytesDownloaded,
                TotalSize - BytesDownloaded,
                TrackerEvent.Stopped);
        }
        catch
        {
            // Ignore errors when stopping
        }

        ChangeState(TorrentState.Stopped);
    }

    private async Task DownloadAsync(List<PeerInfo> initialPeers, CancellationToken cancellationToken)
    {
        // Connect to initial peers
        var connectTasks = initialPeers.Take(10).Select(peer => ConnectToPeerAsync(peer, cancellationToken));
        await Task.WhenAll(connectTasks);

        // Start peer message loops
        List<Task> peerTasks;
        lock (_peersLock)
        {
            peerTasks = _peers.Select(peer => PeerMessageLoopAsync(peer, cancellationToken)).ToList();
        }

        // Wait for all peer tasks
        try
        {
            await Task.WhenAll(peerTasks);
        }
        catch (OperationCanceledException)
        {
            // Expected when stopping
        }
    }

    private async Task ConnectToPeerAsync(PeerInfo peerInfo, CancellationToken cancellationToken)
    {
        try
        {
            var peer = await PeerConnection.ConnectAsync(
                peerInfo,
                _torrent.InfoHash,
                _trackerClient.PeerId,
                TimeSpan.FromSeconds(10),
                cancellationToken);

            lock (_peersLock)
            {
                _peers.Add(peer);
            }
        }
        catch
        {
            // Failed to connect to this peer, ignore
        }
    }

    private async Task PeerMessageLoopAsync(PeerConnection peer, CancellationToken cancellationToken)
    {
        try
        {
            // Send interested message
            await peer.SetInterestedAsync(true, cancellationToken);

            var lastKeepAlive = DateTime.UtcNow;
            var keepAliveInterval = TimeSpan.FromMinutes(2);

            while (!cancellationToken.IsCancellationRequested)
            {
                // Send keep-alive if needed
                if (DateTime.UtcNow - lastKeepAlive > keepAliveInterval)
                {
                    await peer.SendMessageAsync(new KeepAliveMessage(), cancellationToken);
                    lastKeepAlive = DateTime.UtcNow;
                }

                // Receive message with timeout
                using var receiveTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(
                    cancellationToken,
                    receiveTimeout.Token);

                var message = await peer.ReceiveMessageAsync(linkedCts.Token);

                if (message == null)
                    break; // Connection closed

                await HandleMessageAsync(peer, message, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Expected when stopping
        }
        catch
        {
            // Peer connection error, will be removed
        }
        finally
        {
            lock (_peersLock)
            {
                _peers.Remove(peer);
            }
            peer.Dispose();
        }
    }

    private async Task HandleMessageAsync(PeerConnection peer, PeerMessage message, CancellationToken cancellationToken)
    {
        switch (message)
        {
            case UnchokeMessage:
                // We can now request pieces from this peer
                await RequestPiecesAsync(peer, cancellationToken);
                break;

            case BitfieldMessage bitfield:
                // Peer sent their bitfield
                await OnBitfieldReceivedAsync(peer, bitfield, cancellationToken);
                break;

            case HaveMessage have:
                // Peer has a new piece
                await OnHaveReceivedAsync(peer, have, cancellationToken);
                break;

            case PieceMessage piece:
                // Received a piece block
                await OnPieceReceivedAsync(peer, piece, cancellationToken);
                break;

            case RequestMessage request:
                // Peer is requesting a piece from us
                await OnRequestReceivedAsync(peer, request, cancellationToken);
                break;
        }
    }

    private async Task OnBitfieldReceivedAsync(PeerConnection peer, BitfieldMessage bitfield, CancellationToken cancellationToken)
    {
        // Store peer's bitfield (in a real implementation)
        // For now, if we're unchoked, request pieces
        if (!peer.PeerChoking)
        {
            await RequestPiecesAsync(peer, cancellationToken);
        }
    }

    private async Task OnHaveReceivedAsync(PeerConnection peer, HaveMessage have, CancellationToken cancellationToken)
    {
        // Peer has a new piece
        // Update peer's bitfield (in a real implementation)
        // Request pieces if needed
        if (!peer.PeerChoking)
        {
            await RequestPiecesAsync(peer, cancellationToken);
        }
    }

    private async Task OnPieceReceivedAsync(PeerConnection peer, PieceMessage piece, CancellationToken cancellationToken)
    {
        // Add block to piece manager
        var added = _pieceManager.AddBlock(piece.Index, piece.Begin, piece.Block);

        if (added)
        {
            // Try to verify and save the piece
            var verified = await _pieceManager.VerifyAndSavePieceAsync(piece.Index, cancellationToken);

            if (verified)
            {
                // Piece downloaded successfully
                OnPieceDownloaded(piece.Index);

                // Broadcast Have message to all peers
                var haveMessage = new HaveMessage(piece.Index);
                lock (_peersLock)
                {
                    foreach (var p in _peers)
                    {
                        _ = p.SendMessageAsync(haveMessage, cancellationToken);
                    }
                }

                // Check if download is complete
                if (_pieceManager.IsComplete())
                {
                    ChangeState(TorrentState.Completed);

                    // Announce completed to tracker
                    _ = _trackerClient.AnnounceAsync(
                        _torrent,
                        0,
                        BytesDownloaded,
                        0,
                        TrackerEvent.Completed,
                        cancellationToken: cancellationToken);
                }
            }
        }

        // Request more pieces
        await RequestPiecesAsync(peer, cancellationToken);

        // Update progress
        OnProgressUpdated();
    }

    private Task OnRequestReceivedAsync(PeerConnection peer, RequestMessage request, CancellationToken cancellationToken)
    {
        // Check if we have the piece
        if (!_pieceManager.HasPiece(request.Index))
            return Task.CompletedTask;

        // Check if peer is choked
        if (peer.AmChoking)
            return Task.CompletedTask;

        // Read piece data from disk and send
        // (Simplified - in reality, would need to read from disk)
        // For now, we don't implement upload
        return Task.CompletedTask;
    }

    private async Task RequestPiecesAsync(PeerConnection peer, CancellationToken cancellationToken)
    {
        if (peer.PeerChoking)
            return;

        // Request up to 5 blocks
        for (int i = 0; i < 5; i++)
        {
            var missingPieces = _pieceManager.GetMissingPieces();

            if (missingPieces.Count == 0)
                break;

            // Simple strategy: request pieces in order
            // (Real implementation would use rarest-first)
            var pieceIndex = missingPieces[0];
            var blockRequest = _pieceManager.GetNextBlockRequest(pieceIndex);

            if (blockRequest == null)
                continue;

            var requestMessage = new RequestMessage(
                blockRequest.PieceIndex,
                blockRequest.Offset,
                blockRequest.Length);

            await peer.SendMessageAsync(requestMessage, cancellationToken);
        }
    }

    private async Task TrackerAnnounceLoopAsync(int interval, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromSeconds(interval), cancellationToken);

            try
            {
                var response = await _trackerClient.AnnounceAsync(
                    _torrent,
                    0,
                    BytesDownloaded,
                    TotalSize - BytesDownloaded,
                    TrackerEvent.None,
                    cancellationToken: cancellationToken);

                // Connect to new peers
                if (response.Peers.Count > 0)
                {
                    var newPeers = response.Peers.Take(5);
                    foreach (var peerInfo in newPeers)
                    {
                        _ = ConnectToPeerAsync(peerInfo, cancellationToken);
                    }
                }
            }
            catch
            {
                // Ignore tracker errors in the loop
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

    public void Dispose()
    {
        if (!_disposed)
        {
            StopAsync().GetAwaiter().GetResult();
            _cts?.Dispose();
            _disposed = true;
        }
    }
}

public enum TorrentState
{
    Stopped,
    Starting,
    Downloading,
    Completed,
    Stopping,
    Error
}

public class TorrentStateChangedEventArgs : EventArgs
{
    public TorrentState OldState { get; }
    public TorrentState NewState { get; }

    public TorrentStateChangedEventArgs(TorrentState oldState, TorrentState newState)
    {
        OldState = oldState;
        NewState = newState;
    }
}

public class PieceDownloadedEventArgs : EventArgs
{
    public int PieceIndex { get; }

    public PieceDownloadedEventArgs(int pieceIndex)
    {
        PieceIndex = pieceIndex;
    }
}

public class ProgressUpdateEventArgs : EventArgs
{
    public double Progress { get; }
    public long BytesDownloaded { get; }
    public long TotalSize { get; }

    public ProgressUpdateEventArgs(double progress, long bytesDownloaded, long totalSize)
    {
        Progress = progress;
        BytesDownloaded = bytesDownloaded;
        TotalSize = totalSize;
    }
}

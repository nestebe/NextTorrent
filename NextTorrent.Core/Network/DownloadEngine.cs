using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextTorrent.Core.Models;
using NextTorrent.Core.Network.Messages;
using NextTorrent.Core.PieceManager;

namespace NextTorrent.Core.Network
{
    /// <summary>
    /// Main download engine that orchestrates the BitTorrent download
    /// </summary>
    public class DownloadEngine
    {
        private const int BlockSize = 16384; // 16 KB
        private const int MaxPeers = 80;
        private const int MinPeers = 20;

        private readonly TorrentFile _torrent;
        private readonly PieceManager.PieceManager _pieceManager;
        private readonly PieceSelector _pieceSelector;
        private readonly byte[] _peerId;
        private readonly List<PeerConnection> _peers = new();
        private readonly ConcurrentDictionary<int, PieceDownload> _activePieceDownloads = new();
        private readonly object _peersLock = new();
        private CancellationTokenSource? _cts;
        private Action<string, string>? _logCallback; // For logging

        public event EventHandler<PeerConnection>? PeerConnected;
        public event EventHandler<PeerConnection>? PeerDisconnected;
        public event EventHandler<int>? PieceCompleted;
        public event EventHandler<DownloadStats>? StatsUpdated;

        public bool IsRunning { get; private set; }
        public int ConnectedPeers => _peers.Count;

        public DownloadEngine(TorrentFile torrent, PieceManager.PieceManager pieceManager, Action<string, string>? logCallback = null)
        {
            _torrent = torrent;
            _pieceManager = pieceManager;
            _pieceSelector = new PieceSelector(pieceManager);
            _peerId = TrackerClient.GeneratePeerId();
            _logCallback = logCallback;
        }

        private void Log(string message, string level = "DEBUG")
        {
            _logCallback?.Invoke(message, level);
            System.Diagnostics.Debug.WriteLine($"[DownloadEngine] {message}");
        }

        /// <summary>
        /// Start the download engine
        /// </summary>
        public async Task StartAsync()
        {
            if (IsRunning)
                return;

            IsRunning = true;
            _cts = new CancellationTokenSource();

            Log($"Starting download engine for {_torrent.Info.Name}", "INFO");

            // 1. Get peers from tracker
            var peers = await GetPeersFromTrackerAsync();
            Log($"Got {peers.Count} peers from tracker", "INFO");

            if (peers.Count == 0)
            {
                Log("WARNING: No peers available! Download cannot start.", "WARNING");
                return;
            }

            // 2. Connect to peers
            await ConnectToPeersAsync(peers);
            Log($"Connected to {_peers.Count} peers", "INFO");

            if (_peers.Count == 0)
            {
                Log("WARNING: Failed to connect to any peers!", "WARNING");
                return;
            }

            // 3. Start download loop
            _ = Task.Run(() => DownloadLoopAsync(_cts.Token), _cts.Token);

            // 4. Start stats update loop
            _ = Task.Run(() => StatsUpdateLoopAsync(_cts.Token), _cts.Token);

            Log("Download loops started", "INFO");
        }

        /// <summary>
        /// Stop the download engine
        /// </summary>
        public void Stop()
        {
            if (!IsRunning)
                return;

            IsRunning = false;
            _cts?.Cancel();

            lock (_peersLock)
            {
                foreach (var peer in _peers)
                {
                    peer.Dispose();
                }
                _peers.Clear();
            }
        }

        private async Task<List<Peer>> GetPeersFromTrackerAsync()
        {
            // Build list of all trackers to try (primary + announce-list)
            var trackersToTry = new List<string>();

            if (!string.IsNullOrEmpty(_torrent.Announce))
                trackersToTry.Add(_torrent.Announce);

            // Add announce-list trackers
            if (_torrent.AnnounceList != null)
            {
                foreach (var tier in _torrent.AnnounceList)
                {
                    trackersToTry.AddRange(tier);
                }
            }

            // Add public backup trackers as last resort
            var publicTrackers = new[]
            {
                "http://tracker.opentrackr.org:1337/announce",
                "udp://tracker.opentrackr.org:1337/announce",
                "http://tracker.openbittorrent.com:80/announce",
                "udp://open.demonii.com:1337/announce",
                "udp://tracker.openbittorrent.com:6969/announce"
            };

            foreach (var publicTracker in publicTrackers)
            {
                if (!trackersToTry.Contains(publicTracker))
                    trackersToTry.Add(publicTracker);
            }

            Log($"Found {trackersToTry.Count} trackers to try (including {publicTrackers.Length} public backups)", "INFO");

            // Try each tracker until we get peers
            foreach (var trackerUrl in trackersToTry)
            {
                // Skip UDP trackers for now (not implemented yet)
                if (trackerUrl.StartsWith("udp://"))
                {
                    Log($"Skipping UDP tracker (not implemented): {trackerUrl}", "DEBUG");
                    continue;
                }

                try
                {
                    Log($"Contacting tracker: {trackerUrl}", "INFO");

                    // Create temporary torrent with this tracker URL
                    var tempTorrent = _torrent;
                    tempTorrent.Announce = trackerUrl;

                    var tracker = new TrackerClient();
                    var response = await tracker.AnnounceAsync(
                        tempTorrent,
                        _peerId,
                        downloaded: _pieceManager.DownloadedBytes,
                        uploaded: 0,
                        left: _torrent.TotalSize - _pieceManager.DownloadedBytes
                    );

                    Log($"Tracker response: {response.Peers.Count} peers, {response.Complete} seeders, {response.Incomplete} leechers", "INFO");

                    if (!string.IsNullOrEmpty(response.FailureReason))
                    {
                        Log($"Tracker failure: {response.FailureReason}", "WARNING");
                        continue; // Try next tracker
                    }

                    if (response.Peers.Count > 0)
                    {
                        Log($"Successfully got {response.Peers.Count} peers from {trackerUrl}", "INFO");
                        return response.Peers;
                    }

                    Log($"Tracker returned 0 peers, trying next tracker...", "WARNING");
                }
                catch (Exception ex)
                {
                    Log($"Tracker error ({trackerUrl}): {ex.Message}", "WARNING");
                }
            }

            Log($"Failed to get peers from any of the {trackersToTry.Count} trackers", "ERROR");
            return new List<Peer>();
        }

        private async Task ConnectToPeersAsync(List<Peer> peers)
        {
            var connectionTasks = peers
                .Take(MaxPeers)
                .Select(peer => ConnectToPeerAsync(peer));

            await Task.WhenAll(connectionTasks);
        }

        private async Task ConnectToPeerAsync(Peer peer)
        {
            try
            {
                Log($"Attempting to connect to peer: {peer}", "DEBUG");

                var connection = new PeerConnection(peer);
                var success = await connection.ConnectAsync(_torrent.InfoHash, _peerId);

                if (!success)
                {
                    Log($"Failed to connect to peer: {peer}", "DEBUG");
                    return;
                }

                Log($"Successfully connected to peer: {peer}", "INFO");

                lock (_peersLock)
                {
                    _peers.Add(connection);
                }

                PeerConnected?.Invoke(this, connection);

                // Send interested message
                await connection.SendInterestedAsync();

                // Update piece selector with peer's bitfield
                if (connection.Bitfield != null)
                {
                    _pieceSelector.AddPeerBitfield(connection.Bitfield);
                }

                // Start message receiver
                _ = Task.Run(async () =>
                {
                    await connection.StartReceivingAsync(msg => HandlePeerMessage(connection, msg), _cts!.Token);

                    // Peer disconnected
                    lock (_peersLock)
                    {
                        _peers.Remove(connection);
                    }
                    PeerDisconnected?.Invoke(this, connection);
                    connection.Dispose();
                }, _cts!.Token);
            }
            catch
            {
                // Failed to connect, ignore
            }
        }

        private void HandlePeerMessage(PeerConnection peer, PeerMessage message)
        {
            switch (message)
            {
                case PieceMessage piece:
                    HandlePieceMessage(peer, piece);
                    break;
                case HaveMessage have:
                    // Bitfield is already updated in PeerConnection.HandleInternalMessage
                    _pieceSelector.AddPeerBitfield(peer.Bitfield!);
                    break;
            }
        }

        private void HandlePieceMessage(PeerConnection peer, PieceMessage piece)
        {
            // Add block to piece manager
            _pieceManager.AddBlock(piece.PieceIndex, piece.Offset, piece.Data);

            // Check if piece is complete
            if (_activePieceDownloads.TryGetValue(piece.PieceIndex, out var pieceDownload))
            {
                pieceDownload.ReceivedBlocks++;

                if (pieceDownload.ReceivedBlocks == pieceDownload.TotalBlocks)
                {
                    // Verify and save piece
                    _ = Task.Run(async () =>
                    {
                        var verified = await _pieceManager.VerifyAndSavePieceAsync(piece.PieceIndex);
                        if (verified)
                        {
                            _activePieceDownloads.TryRemove(piece.PieceIndex, out _);
                            PieceCompleted?.Invoke(this, piece.PieceIndex);

                            // Broadcast have message to all peers
                            var haveMessage = new HaveMessage { PieceIndex = piece.PieceIndex };
                            foreach (var p in _peers)
                            {
                                _ = p.SendMessageAsync(haveMessage);
                            }
                        }
                    });
                }
            }
        }

        private async Task DownloadLoopAsync(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested && !_pieceManager.IsComplete())
            {
                await Task.Delay(100, cancellationToken);

                // Try to start downloading new pieces
                var availablePeers = _peers.Where(p => !p.IsChoked && p.IsConnected).ToList();

                foreach (var peer in availablePeers)
                {
                    // Check if peer is already downloading
                    var peerActivePieces = _activePieceDownloads.Values.Count(pd => pd.Peer == peer);
                    if (peerActivePieces >= 3) // Max 3 pieces per peer
                        continue;

                    // Select next piece using rarest-first strategy
                    var pieceIndex = _pieceSelector.SelectNextPiece(peer.Bitfield!);
                    if (!pieceIndex.HasValue)
                        continue;

                    // Check if already downloading this piece
                    if (_activePieceDownloads.ContainsKey(pieceIndex.Value))
                        continue;

                    // Start downloading this piece
                    _ = DownloadPieceFromPeerAsync(peer, pieceIndex.Value, cancellationToken);
                }
            }
        }

        private async Task DownloadPieceFromPeerAsync(PeerConnection peer, int pieceIndex, CancellationToken cancellationToken)
        {
            try
            {
                var pieceSize = _torrent.Info.GetPieceSize(pieceIndex);
                var blockCount = (int)((pieceSize + BlockSize - 1) / BlockSize);

                var pieceDownload = new PieceDownload
                {
                    PieceIndex = pieceIndex,
                    Peer = peer,
                    TotalBlocks = blockCount,
                    ReceivedBlocks = 0
                };

                _activePieceDownloads[pieceIndex] = pieceDownload;

                // Request all blocks for this piece
                for (int i = 0; i < blockCount; i++)
                {
                    if (cancellationToken.IsCancellationRequested)
                        break;

                    var offset = i * BlockSize;
                    var length = (int)Math.Min(BlockSize, pieceSize - offset);

                    await peer.RequestBlockAsync(pieceIndex, offset, length);

                    // Small delay between requests to avoid overwhelming the peer
                    await Task.Delay(10, cancellationToken);
                }
            }
            catch
            {
                // Failed to download piece, will be retried
                _activePieceDownloads.TryRemove(pieceIndex, out _);
            }
        }

        private async Task StatsUpdateLoopAsync(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(1000, cancellationToken);

                var stats = new DownloadStats
                {
                    ConnectedPeers = _peers.Count,
                    DownloadSpeed = _peers.Sum(p => p.DownloadedBytes) / 1024.0 / 1024.0, // MB/s (approximate)
                    UploadSpeed = _peers.Sum(p => p.UploadedBytes) / 1024.0 / 1024.0, // MB/s (approximate)
                    Downloaded = _pieceManager.DownloadedBytes,
                    TotalSize = _torrent.TotalSize,
                    Progress = (_pieceManager.DownloadedBytes / (double)_torrent.TotalSize) * 100
                };

                StatsUpdated?.Invoke(this, stats);
            }
        }

        private class PieceDownload
        {
            public int PieceIndex { get; set; }
            public PeerConnection Peer { get; set; } = null!;
            public int TotalBlocks { get; set; }
            public int ReceivedBlocks { get; set; }
        }
    }

    public class DownloadStats
    {
        public int ConnectedPeers { get; set; }
        public double DownloadSpeed { get; set; }
        public double UploadSpeed { get; set; }
        public long Downloaded { get; set; }
        public long TotalSize { get; set; }
        public double Progress { get; set; }
    }
}

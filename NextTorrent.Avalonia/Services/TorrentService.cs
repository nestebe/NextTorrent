using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NextTorrent.Avalonia.Models;
using NextTorrent.Core.Models;
using NextTorrent.Core.Network;

namespace NextTorrent.Avalonia.Services
{
    /// <summary>
    /// Service managing all active torrent downloads
    /// </summary>
    public class TorrentService
    {
        private static TorrentService? _instance;
        public static TorrentService Instance => _instance ??= new TorrentService();

        public ObservableCollection<TorrentDownload> ActiveTorrents { get; } = new();

        private string _defaultDownloadPath;
        private readonly LogService _log;
        private readonly SettingsService _settingsService;

        private TorrentService()
        {
            _log = LogService.Instance;
            _settingsService = SettingsService.Instance;

            // Get download path from settings
            _defaultDownloadPath = _settingsService.Settings.DownloadPath;

            Directory.CreateDirectory(_defaultDownloadPath);
            _log.Info($"TorrentService initialized. Download path: {_defaultDownloadPath}", "TorrentService");

            // Subscribe to settings changes
            _settingsService.SettingsChanged += OnSettingsChanged;
        }

        private void OnSettingsChanged(object? sender, Models.AppSettings settings)
        {
            var newDownloadPath = settings.DownloadPath;
            if (_defaultDownloadPath != newDownloadPath)
            {
                _defaultDownloadPath = newDownloadPath;
                Directory.CreateDirectory(_defaultDownloadPath);
                _log.Info($"Download path updated to: {_defaultDownloadPath}", "TorrentService");
            }
        }

        /// <summary>
        /// Add a torrent from file path
        /// </summary>
        public TorrentDownload AddTorrent(string torrentFilePath, string? downloadPath = null)
        {
            _log.Info($"Loading torrent file: {Path.GetFileName(torrentFilePath)}", "TorrentService");

            try
            {
                var torrentFile = TorrentFile.Load(torrentFilePath);
                var download = new TorrentDownload(
                    torrentFile,
                    downloadPath ?? _defaultDownloadPath
                );

                ActiveTorrents.Add(download);
                _log.Info($"Torrent added: {download.Name} ({download.PieceManager.PieceCount} pieces, {FormatBytes(download.TotalSize)})", "TorrentService");

                return download;
            }
            catch (Exception ex)
            {
                _log.Error($"Failed to load torrent: {ex.Message}", "TorrentService");
                throw;
            }
        }

        /// <summary>
        /// Remove a torrent
        /// </summary>
        public async void RemoveTorrent(Guid torrentId)
        {
            var torrent = ActiveTorrents.FirstOrDefault(t => t.Id == torrentId);
            if (torrent != null)
            {
                // Stop and dispose the manager
                if (torrent.Manager != null)
                {
                    await torrent.Manager.StopAsync();
                    torrent.Manager.Dispose();
                }

                ActiveTorrents.Remove(torrent);
                _log.Info($"Torrent removed: {torrent.Name}", "TorrentService");
            }
        }

        /// <summary>
        /// Get total stats
        /// </summary>
        public (long downloaded, long uploaded, long diskUsed) GetTotalStats()
        {
            var downloaded = ActiveTorrents.Sum(t => t.Downloaded);
            var uploaded = ActiveTorrents.Sum(t => t.Uploaded);
            var diskUsed = ActiveTorrents.Sum(t => t.Downloaded); // Approximation

            return (downloaded, uploaded, diskUsed);
        }

        /// <summary>
        /// Start downloading a torrent
        /// </summary>
        public void StartTorrent(Guid torrentId)
        {
            var torrent = ActiveTorrents.FirstOrDefault(t => t.Id == torrentId);
            if (torrent != null)
            {
                torrent.State = TorrentState.Downloading;
                _log.Info($"Starting torrent: {torrent.Name}", "TorrentService");

                // Start REAL download process using DownloadEngine
                Task.Run(() => StartRealDownload(torrent));
            }
        }

        /// <summary>
        /// Pause a torrent
        /// </summary>
        public async void PauseTorrent(Guid torrentId)
        {
            var torrent = ActiveTorrents.FirstOrDefault(t => t.Id == torrentId);
            if (torrent != null)
            {
                if (torrent.Manager != null)
                {
                    await torrent.Manager.StopAsync();
                }
                else
                {
                    torrent.State = TorrentState.Paused;
                }
                _log.Info($"Paused torrent: {torrent.Name}", "TorrentService");
            }
        }

        /// <summary>
        /// Get recent torrents (last 5)
        /// </summary>
        public ObservableCollection<TorrentDownload> GetRecentTorrents(int count = 5)
        {
            var recent = ActiveTorrents
                .OrderByDescending(t => t.AddedDate)
                .Take(count)
                .ToList();

            return new ObservableCollection<TorrentDownload>(recent);
        }

        /// <summary>
        /// Start real BitTorrent download using TorrentManagerV2 (with DHT support)
        /// </summary>
        private async Task StartRealDownload(TorrentDownload torrent)
        {
            _log.Info($"Starting real BitTorrent download for: {torrent.Name}", "TorrentService");

            try
            {
                _log.Debug($"Creating TorrentManagerV2 for {torrent.Name}", "TorrentService");
                _log.Debug($"Info hash: {BitConverter.ToString(torrent.TorrentFile.InfoHash)}", "TorrentService");
                _log.Debug($"Tracker URL: {torrent.TorrentFile.Announce}", "TorrentService");

                // Create manager with DHT support
                var manager = new NextTorrent.Core.TorrentManagerV2(
                    torrent.TorrentFile,
                    _defaultDownloadPath,
                    listenPort: 6881,
                    useDht: true
                );

                torrent.Manager = manager;

                // Subscribe to events
                manager.LogMessage += (sender, message) =>
                {
                    _log.Debug(message, torrent.Name);
                };

                manager.StateChanged += (sender, e) =>
                {
                    torrent.State = (Models.TorrentState)e.NewState; // Cast from Core to Models enum
                    _log.Info($"State changed: {e.OldState} -> {e.NewState}", torrent.Name);
                };

                manager.PieceDownloaded += (sender, e) =>
                {
                    torrent.Downloaded = torrent.PieceManager.DownloadedBytes;
                    _log.Debug($"Piece {e.PieceIndex} downloaded and verified", torrent.Name);
                };

                manager.ProgressUpdated += (sender, e) =>
                {
                    torrent.Downloaded = e.BytesDownloaded;
                    // Other stats (speed, peers) will come from periodic updates
                };

                // Start the download
                _log.Info($"Starting TorrentManagerV2 for {torrent.Name} (with DHT support)...", "TorrentService");
                await manager.StartAsync();
                _log.Info($"TorrentManagerV2 started successfully", "TorrentService");

                // The manager will run in the background and update via events
            }
            catch (Exception ex)
            {
                torrent.State = TorrentState.Error;
                _log.Error($"Download failed: {ex.Message}", torrent.Name);
                _log.Error($"Stack trace: {ex.StackTrace}", torrent.Name);

                if (ex.InnerException != null)
                {
                    _log.Error($"Inner exception: {ex.InnerException.Message}", torrent.Name);
                }
            }
        }

        /// <summary>
        /// OLD SIMULATION - Kept for reference but no longer used
        /// </summary>
        private async Task SimulateDownload_OLD(TorrentDownload torrent)
        {
            _log.Debug($"Simulating download for: {torrent.Name}", "TorrentService");

            var totalPieces = torrent.PieceManager.PieceCount;
            var missingPieces = torrent.PieceManager.GetMissingPieces();

            _log.Info($"Torrent has {totalPieces} pieces, {missingPieces.Count} missing", "TorrentService");

            // Simulate parallel downloads (like real BitTorrent clients do)
            const int MaxParallelDownloads = 20; // Simulate 20 concurrent piece downloads
            var tasks = new List<Task>();
            var semaphore = new System.Threading.SemaphoreSlim(MaxParallelDownloads);

            long totalDownloadSpeed = 0;
            var speedLock = new object();
            var random = new Random();

            // Task to periodically update peer counts during download
            var peerUpdateTask = Task.Run(async () =>
            {
                while (torrent.State == TorrentState.Downloading)
                {
                    await Task.Delay(2000); // Update every 2 seconds

                    // Simulate peer fluctuation
                    torrent.ConnectedPeers = Math.Max(1, torrent.ConnectedPeers + random.Next(-2, 3));
                    torrent.ConnectedPeers = Math.Min(torrent.ConnectedPeers, torrent.TotalPeers);

                    // Simulate upload speed (seeding to other peers)
                    torrent.UploadSpeed = random.Next(100000, 500000); // 100-500 KB/s
                }
            });

            for (int i = 0; i < missingPieces.Count; i++)
            {
                if (torrent.State != TorrentState.Downloading)
                    break;

                var pieceIndex = i;
                var piece = missingPieces[pieceIndex];

                var downloadTask = Task.Run(async () =>
                {
                    await semaphore.WaitAsync();
                    try
                    {
                        if (torrent.State != TorrentState.Downloading)
                            return;

                        var pieceLength = torrent.TorrentFile.Info.GetPieceSize(piece);

                        // Simulate download time based on piece size (much faster)
                        // Assume 10 MB/s download speed
                        var downloadTime = (int)(pieceLength / (10.0 * 1024 * 1024) * 1000); // milliseconds
                        downloadTime = Math.Max(10, Math.Min(downloadTime, 200)); // Between 10ms and 200ms

                        await Task.Delay(downloadTime);

                        // Update stats
                        torrent.Downloaded += pieceLength;

                        lock (speedLock)
                        {
                            totalDownloadSpeed += pieceLength;
                            torrent.DownloadSpeed = totalDownloadSpeed / ((pieceIndex + 1) * downloadTime / 1000.0);
                        }

                        if ((pieceIndex + 1) % 50 == 0 || pieceIndex == 0)
                        {
                            _log.Debug($"Downloaded piece {piece}/{totalPieces} ({FormatBytes(pieceLength)}) - {pieceIndex + 1}/{missingPieces.Count} complete", torrent.Name);
                        }
                    }
                    finally
                    {
                        semaphore.Release();
                    }
                });

                tasks.Add(downloadTask);
            }

            // Wait for all downloads to complete
            await Task.WhenAll(tasks);

            if (torrent.State == TorrentState.Downloading)
            {
                torrent.State = TorrentState.Seeding;
                torrent.UploadSpeed = random.Next(50000, 300000); // Continue uploading as seed
                _log.Info($"Download complete: {torrent.Name} - Average speed: {FormatBytes((long)torrent.DownloadSpeed)}/s", "TorrentService");
            }
        }

        private string FormatBytes(long bytes)
        {
            string[] sizes = { "bytes", "Kb", "Mb", "Gb", "Tb" };
            double len = bytes;
            int order = 0;

            while (len >= 1024 && order < sizes.Length - 1)
            {
                order++;
                len = len / 1024;
            }

            return $"{len:0.##} {sizes[order]}";
        }
    }
}

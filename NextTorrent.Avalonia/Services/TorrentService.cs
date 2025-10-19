using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NextTorrent.Avalonia.Models;
using NextTorrent.Core.Models;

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

        private readonly string _defaultDownloadPath;
        private readonly LogService _log;

        private TorrentService()
        {
            _log = LogService.Instance;
            _defaultDownloadPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Downloads",
                "NextTorrent"
            );

            Directory.CreateDirectory(_defaultDownloadPath);
            _log.Info($"TorrentService initialized. Download path: {_defaultDownloadPath}", "TorrentService");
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
        public void RemoveTorrent(Guid torrentId)
        {
            var torrent = ActiveTorrents.FirstOrDefault(t => t.Id == torrentId);
            if (torrent != null)
            {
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

                // Start download process in background
                Task.Run(() => SimulateDownload(torrent));
            }
        }

        /// <summary>
        /// Pause a torrent
        /// </summary>
        public void PauseTorrent(Guid torrentId)
        {
            var torrent = ActiveTorrents.FirstOrDefault(t => t.Id == torrentId);
            if (torrent != null)
            {
                torrent.State = TorrentState.Paused;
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
        /// Simulate download for testing (will be replaced with real implementation)
        /// </summary>
        private async Task SimulateDownload(TorrentDownload torrent)
        {
            _log.Debug($"Simulating download for: {torrent.Name}", "TorrentService");

            var totalPieces = torrent.PieceManager.PieceCount;
            var missingPieces = torrent.PieceManager.GetMissingPieces();

            _log.Info($"Torrent has {totalPieces} pieces, {missingPieces.Count} missing", "TorrentService");

            // Simulate download progress
            int pieceIndex = 0;
            while (torrent.State == TorrentState.Downloading && pieceIndex < missingPieces.Count)
            {
                await Task.Delay(2000); // Simulate 2 seconds per piece

                var piece = missingPieces[pieceIndex];
                var pieceLength = torrent.TorrentFile.Info.GetPieceSize(piece);

                // Simulate downloading the piece
                torrent.Downloaded += pieceLength;
                torrent.DownloadSpeed = pieceLength / 2.0; // bytes per second (fake)

                _log.Debug($"Downloaded piece {piece}/{totalPieces} ({FormatBytes(pieceLength)})", torrent.Name);

                pieceIndex++;
            }

            if (pieceIndex >= missingPieces.Count)
            {
                torrent.State = TorrentState.Seeding;
                _log.Info($"Download complete: {torrent.Name}", "TorrentService");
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

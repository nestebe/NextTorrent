using System;
using NextTorrent.Core;
using NextTorrent.Core.Models;
using NextTorrent.Core.PieceManager;

namespace NextTorrent.Avalonia.Models
{
    /// <summary>
    /// Represents an active torrent download with its state
    /// </summary>
    public class TorrentDownload
    {
        public Guid Id { get; } = Guid.NewGuid();
        public TorrentFile TorrentFile { get; }
        public PieceManager PieceManager { get; }
        public TorrentManagerV2? Manager { get; set; } // The real torrent manager with DHT support

        public string Name => TorrentFile.Info.Name;
        public long TotalSize => TorrentFile.TotalSize;

        public long Downloaded { get; set; }
        public long Uploaded { get; set; }
        public double DownloadSpeed { get; set; } // bytes/sec
        public double UploadSpeed { get; set; } // bytes/sec

        public int ConnectedPeers { get; set; }
        public int TotalPeers { get; set; }
        public int Seeders { get; set; }
        public int Leechers { get; set; }

        public DateTime AddedDate { get; } = DateTime.Now;
        public TorrentState State { get; set; } = TorrentState.Stopped;

        public double Progress => TotalSize > 0 ? (Downloaded / (double)TotalSize) * 100 : 0;
        public string TimeRemaining => CalculateTimeRemaining();

        public TorrentDownload(TorrentFile torrentFile, string downloadPath)
        {
            TorrentFile = torrentFile;
            PieceManager = new PieceManager(torrentFile, downloadPath);
        }

        private string CalculateTimeRemaining()
        {
            if (State != TorrentState.Downloading || DownloadSpeed <= 0)
                return "--";

            var remaining = TotalSize - Downloaded;
            var secondsRemaining = remaining / DownloadSpeed;

            if (secondsRemaining < 60)
                return $"{(int)secondsRemaining}s";
            else if (secondsRemaining < 3600)
                return $"{(int)(secondsRemaining / 60)}m";
            else if (secondsRemaining < 86400)
                return $"{(int)(secondsRemaining / 3600)}h";
            else
                return $"{(int)(secondsRemaining / 86400)}d";
        }
    }

    public enum TorrentState
    {
        Stopped,
        Downloading,
        Seeding,
        Paused,
        Error
    }
}

using System;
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

        public string Name => TorrentFile.Info.Name;
        public long TotalSize => TorrentFile.TotalSize;

        public long Downloaded { get; set; }
        public long Uploaded { get; set; }
        public double DownloadSpeed { get; set; } // bytes/sec
        public double UploadSpeed { get; set; } // bytes/sec

        public DateTime AddedDate { get; } = DateTime.Now;
        public TorrentState State { get; set; } = TorrentState.Stopped;

        public double Progress => TotalSize > 0 ? (Downloaded / (double)TotalSize) * 100 : 0;

        public TorrentDownload(TorrentFile torrentFile, string downloadPath)
        {
            TorrentFile = torrentFile;
            PieceManager = new PieceManager(torrentFile, downloadPath);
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

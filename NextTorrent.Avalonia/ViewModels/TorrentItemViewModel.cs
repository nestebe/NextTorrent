using System;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using NextTorrent.Avalonia.Models;
using NextTorrent.Avalonia.Services;

namespace NextTorrent.Avalonia.ViewModels
{
    public class TorrentItemViewModel : ViewModelBase
    {
        private readonly TorrentDownload _torrent;
        private readonly TorrentService _torrentService;

        public Guid Id => _torrent.Id;
        public string Name => _torrent.Name;

        public string Size => FormatBytes(_torrent.TotalSize);

        public string DownloadSpeed => _torrent.DownloadSpeed > 0
            ? $"{FormatBytes((long)_torrent.DownloadSpeed)}/s"
            : "0 Mb/s";

        public string TimeRemaining
        {
            get
            {
                if (_torrent.State == TorrentState.Seeding)
                    return "Seeding";

                if (_torrent.DownloadSpeed <= 0)
                    return "--";

                var remaining = _torrent.TotalSize - _torrent.Downloaded;
                var seconds = (long)(remaining / _torrent.DownloadSpeed);

                if (seconds < 60)
                    return $"{seconds}s";
                if (seconds < 3600)
                    return $"{seconds / 60}mn {seconds % 60}s";

                return $"{seconds / 3600}h {(seconds % 3600) / 60}mn";
            }
        }

        public double Progress => _torrent.Progress;

        public string FileType => "file"; // TODO: Detect file type from extension

        public string StateText => _torrent.State switch
        {
            TorrentState.Downloading => "Downloading",
            TorrentState.Seeding => "Seeding",
            TorrentState.Paused => "Paused",
            TorrentState.Stopped => "Stopped",
            TorrentState.Error => "Error",
            _ => "Unknown"
        };

        public ICommand StartPauseCommand { get; }
        public ICommand DeleteCommand { get; }
        public ICommand ShareCommand { get; }

        public TorrentItemViewModel(TorrentDownload torrent)
        {
            _torrent = torrent;
            _torrentService = TorrentService.Instance;

            StartPauseCommand = new RelayCommand(OnStartPause);
            DeleteCommand = new RelayCommand(OnDelete);
            ShareCommand = new RelayCommand(OnShare);
        }

        private void OnStartPause()
        {
            if (_torrent.State == TorrentState.Downloading || _torrent.State == TorrentState.Seeding)
            {
                _torrentService.PauseTorrent(_torrent.Id);
            }
            else
            {
                _torrentService.StartTorrent(_torrent.Id);
            }
        }

        private void OnDelete()
        {
            _torrentService.RemoveTorrent(_torrent.Id);
        }

        private void OnShare()
        {
            // TODO: Implement share functionality
            Console.WriteLine($"Share torrent: {Name}");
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

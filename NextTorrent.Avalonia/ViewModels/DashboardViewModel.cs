using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using NextTorrent.Avalonia.Services;

namespace NextTorrent.Avalonia.ViewModels
{
    public class DashboardViewModel : ViewModelBase
    {
        private readonly TorrentService _torrentService;

        public string BytesUploaded
        {
            get
            {
                var stats = _torrentService.GetTotalStats();
                return FormatBytes(stats.uploaded);
            }
        }

        public string BytesDownloaded
        {
            get
            {
                var stats = _torrentService.GetTotalStats();
                return FormatBytes(stats.downloaded);
            }
        }

        public string BytesUsed
        {
            get
            {
                var stats = _torrentService.GetTotalStats();
                return FormatBytes(stats.diskUsed);
            }
        }

        public int UploadPercentage
        {
            get
            {
                var stats = _torrentService.GetTotalStats();
                const long maxStorage = 20L * 1024 * 1024 * 1024; // 20 GB
                return (int)((stats.diskUsed / (double)maxStorage) * 100);
            }
        }

        public ObservableCollection<TorrentItemViewModel> RecentTorrents { get; }

        public ICommand BrowseCommand { get; }

        public DashboardViewModel()
        {
            _torrentService = TorrentService.Instance;
            BrowseCommand = new RelayCommand(OnBrowse);

            RecentTorrents = new ObservableCollection<TorrentItemViewModel>(
                _torrentService.GetRecentTorrents(3)
                    .Select(t => new TorrentItemViewModel(t))
            );

            // Subscribe to changes in active torrents
            _torrentService.ActiveTorrents.CollectionChanged += (s, e) =>
            {
                RefreshRecentTorrents();
            };
        }

        public void AddTorrentFile(string filePath)
        {
            try
            {
                _torrentService.AddTorrent(filePath);
                RefreshRecentTorrents();
            }
            catch (Exception ex)
            {
                LogService.Instance.Error($"Error adding torrent: {ex.Message}", "Dashboard");
            }
        }

        private void RefreshRecentTorrents()
        {
            RecentTorrents.Clear();
            foreach (var torrent in _torrentService.GetRecentTorrents(3))
            {
                RecentTorrents.Add(new TorrentItemViewModel(torrent));
            }
        }

        private void OnBrowse()
        {
            // File picker will be handled in code-behind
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

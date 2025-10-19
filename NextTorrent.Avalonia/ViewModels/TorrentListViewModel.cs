using System.Collections.ObjectModel;
using System.Linq;
using NextTorrent.Avalonia.Services;

namespace NextTorrent.Avalonia.ViewModels
{
    public class TorrentListViewModel : ViewModelBase
    {
        private readonly TorrentService _torrentService;

        public ObservableCollection<TorrentItemViewModel> RecentTorrents { get; }

        public TorrentListViewModel()
        {
            _torrentService = TorrentService.Instance;

            RecentTorrents = new ObservableCollection<TorrentItemViewModel>(
                _torrentService.GetRecentTorrents()
                    .Select(t => new TorrentItemViewModel(t))
            );

            // Subscribe to changes in active torrents
            _torrentService.ActiveTorrents.CollectionChanged += (s, e) =>
            {
                RefreshRecentTorrents();
            };
        }

        private void RefreshRecentTorrents()
        {
            RecentTorrents.Clear();
            foreach (var torrent in _torrentService.GetRecentTorrents())
            {
                RecentTorrents.Add(new TorrentItemViewModel(torrent));
            }
        }
    }
}

using System.Collections.ObjectModel;
using NextTorrent.Avalonia.Models;
using NextTorrent.Avalonia.Services;

namespace NextTorrent.Avalonia.ViewModels
{
    public class TorrentListViewModel : ViewModelBase
    {
        private readonly TorrentService _torrentService;

        public ObservableCollection<TorrentDownload> AllTorrents { get; }

        public TorrentListViewModel()
        {
            _torrentService = TorrentService.Instance;

            // Bind directly to ActiveTorrents from TorrentService
            AllTorrents = _torrentService.ActiveTorrents;
        }
    }
}

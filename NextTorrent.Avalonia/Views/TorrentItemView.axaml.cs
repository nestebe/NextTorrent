using Avalonia.Controls;
using Avalonia.Interactivity;
using NextTorrent.Avalonia.Models;
using NextTorrent.Avalonia.Services;

namespace NextTorrent.Avalonia.Views
{
    public partial class TorrentItemView : UserControl
    {
        public TorrentItemView()
        {
            InitializeComponent();
        }

        private void OnStartClick(object? sender, RoutedEventArgs e)
        {
            if (DataContext is TorrentDownload torrent)
            {
                TorrentService.Instance.StartTorrent(torrent.Id);
            }
        }

        private void OnPauseClick(object? sender, RoutedEventArgs e)
        {
            if (DataContext is TorrentDownload torrent)
            {
                TorrentService.Instance.PauseTorrent(torrent.Id);
            }
        }

        private void OnRemoveClick(object? sender, RoutedEventArgs e)
        {
            if (DataContext is TorrentDownload torrent)
            {
                TorrentService.Instance.RemoveTorrent(torrent.Id);
            }
        }
    }
}

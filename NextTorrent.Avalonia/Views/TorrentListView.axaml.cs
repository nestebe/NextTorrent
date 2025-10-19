using Avalonia.Controls;
using Avalonia.Input;
using NextTorrent.Avalonia.Services;

namespace NextTorrent.Avalonia.Views
{
    public partial class TorrentListView : UserControl
    {
        public TorrentListView()
        {
            InitializeComponent();
            AddHandler(DragDrop.DropEvent, OnDrop);
            AddHandler(DragDrop.DragOverEvent, OnDragOver);
        }

        private void OnDragOver(object? sender, DragEventArgs e)
        {
            e.DragEffects = e.DragEffects & (DragDropEffects.Copy | DragDropEffects.Link);

            if (!e.Data.Contains(DataFormats.Files))
            {
                e.DragEffects = DragDropEffects.None;
            }
        }

        private void OnDrop(object? sender, DragEventArgs e)
        {
            if (e.Data.Contains(DataFormats.Files))
            {
                var files = e.Data.GetFiles();
                if (files != null)
                {
                    foreach (var file in files)
                    {
                        var path = file.Path.LocalPath;
                        if (path.EndsWith(".torrent", System.StringComparison.OrdinalIgnoreCase))
                        {
                            TorrentService.Instance.AddTorrent(path);
                        }
                    }
                }
            }
        }
    }
}

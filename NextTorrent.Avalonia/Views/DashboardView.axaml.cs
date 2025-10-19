using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using NextTorrent.Avalonia.ViewModels;

namespace NextTorrent.Avalonia.Views
{
    public partial class DashboardView : UserControl
    {
        public DashboardView()
        {
            InitializeComponent();
            AddHandler(DragDrop.DropEvent, OnDrop);
            AddHandler(DragDrop.DragOverEvent, OnDragOver);
        }

        private void OnDragOver(object? sender, DragEventArgs e)
        {
            // Only allow Copy or Link as Drop Operations
            e.DragEffects = e.DragEffects & (DragDropEffects.Copy | DragDropEffects.Link);

            // Only allow if the dragged data contains files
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
                            if (DataContext is DashboardViewModel viewModel)
                            {
                                viewModel.AddTorrentFile(path);
                            }
                        }
                    }
                }
            }
        }

        private async void OnBrowseClick(object? sender, RoutedEventArgs e)
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel == null) return;

            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Select Torrent File",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("Torrent Files")
                    {
                        Patterns = new[] { "*.torrent" }
                    }
                }
            });

            if (files.Count > 0)
            {
                var path = files[0].Path.LocalPath;
                if (DataContext is DashboardViewModel viewModel)
                {
                    viewModel.AddTorrentFile(path);
                }
            }
        }
    }
}

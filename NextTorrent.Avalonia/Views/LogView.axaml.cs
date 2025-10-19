using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using NextTorrent.Avalonia.ViewModels;

namespace NextTorrent.Avalonia.Views
{
    public partial class LogView : UserControl
    {
        public LogView()
        {
            InitializeComponent();
        }

        private async void OnCopyLogsClick(object? sender, RoutedEventArgs e)
        {
            if (DataContext is not LogViewModel viewModel)
                return;

            var sb = new StringBuilder();
            sb.AppendLine("=== NextTorrent Logs ===");
            sb.AppendLine($"Generated: {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine();

            foreach (var log in viewModel.Logs)
            {
                sb.AppendLine(log.FormattedMessage);
            }

            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard != null)
            {
                await clipboard.SetTextAsync(sb.ToString());

                // Show feedback
                if (sender is Button button)
                {
                    var originalContent = button.Content;
                    button.Content = "✓ Copied!";
                    await System.Threading.Tasks.Task.Delay(2000);
                    button.Content = originalContent;
                }
            }
        }
    }
}

using Avalonia.Controls;
using Avalonia.Interactivity;
using NextTorrent.Avalonia.ViewModels;

namespace NextTorrent.Avalonia.Views
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
        }

        private void OnDashboardClick(object? sender, RoutedEventArgs e)
        {
            if (DataContext is MainWindowViewModel viewModel)
            {
                viewModel.NavigateToDashboard();
            }
        }

        private void OnTorrentsClick(object? sender, RoutedEventArgs e)
        {
            if (DataContext is MainWindowViewModel viewModel)
            {
                viewModel.NavigateToTorrents();
            }
        }

        private void OnLogsClick(object? sender, RoutedEventArgs e)
        {
            if (DataContext is MainWindowViewModel viewModel)
            {
                viewModel.NavigateToLogs();
            }
        }

        private void OnSettingsClick(object? sender, RoutedEventArgs e)
        {
            if (DataContext is MainWindowViewModel viewModel)
            {
                viewModel.NavigateToSettings();
            }
        }
    }
}
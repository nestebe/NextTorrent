namespace NextTorrent.Avalonia.ViewModels
{
    public partial class MainWindowViewModel : ViewModelBase
    {
        private ViewModelBase _currentView;

        public ViewModelBase CurrentView
        {
            get => _currentView;
            set => SetProperty(ref _currentView, value);
        }

        public DashboardViewModel DashboardViewModel { get; }
        public TorrentListViewModel TorrentListViewModel { get; }
        public LogViewModel LogViewModel { get; }
        public SettingsViewModel SettingsViewModel { get; }

        public MainWindowViewModel()
        {
            DashboardViewModel = new DashboardViewModel();
            TorrentListViewModel = new TorrentListViewModel();
            LogViewModel = new LogViewModel();
            SettingsViewModel = new SettingsViewModel();
            _currentView = DashboardViewModel; // Default view
        }

        public void NavigateToDashboard()
        {
            CurrentView = DashboardViewModel;
        }

        public void NavigateToTorrents()
        {
            CurrentView = TorrentListViewModel;
        }

        public void NavigateToLogs()
        {
            CurrentView = LogViewModel;
        }

        public void NavigateToSettings()
        {
            CurrentView = SettingsViewModel;
        }
    }
}

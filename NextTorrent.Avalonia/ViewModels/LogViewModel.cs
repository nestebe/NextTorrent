using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using NextTorrent.Avalonia.Services;

namespace NextTorrent.Avalonia.ViewModels
{
    public class LogViewModel : ViewModelBase
    {
        private readonly LogService _logService;

        public ObservableCollection<LogEntry> Logs => _logService.Logs;

        public ICommand ClearLogsCommand { get; }

        public LogViewModel()
        {
            _logService = LogService.Instance;
            ClearLogsCommand = new RelayCommand(OnClearLogs);
        }

        private void OnClearLogs()
        {
            _logService.Clear();
            _logService.Info("Logs cleared by user", "System");
        }
    }
}

using System;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using NextTorrent.Avalonia.Services;

namespace NextTorrent.Avalonia.ViewModels
{
    public class SettingsViewModel : ViewModelBase
    {
        private readonly SettingsService _settingsService;
        private string _downloadPath;
        private int _maxConnectedPeers;
        private bool _enableDHT;
        private bool _enablePEX;
        private bool _enableUTP;

        public string DownloadPath
        {
            get => _downloadPath;
            set => SetProperty(ref _downloadPath, value);
        }

        public int MaxConnectedPeers
        {
            get => _maxConnectedPeers;
            set => SetProperty(ref _maxConnectedPeers, value);
        }

        public bool EnableDHT
        {
            get => _enableDHT;
            set => SetProperty(ref _enableDHT, value);
        }

        public bool EnablePEX
        {
            get => _enablePEX;
            set => SetProperty(ref _enablePEX, value);
        }

        public bool EnableUTP
        {
            get => _enableUTP;
            set => SetProperty(ref _enableUTP, value);
        }

        public ICommand BrowseDownloadPathCommand { get; }
        public ICommand SaveSettingsCommand { get; }
        public ICommand ResetToDefaultCommand { get; }
        public ICommand OpenDownloadFolderCommand { get; }

        public SettingsViewModel()
        {
            _settingsService = SettingsService.Instance;

            // Load current settings
            var settings = _settingsService.Settings;
            _downloadPath = settings.DownloadPath;
            _maxConnectedPeers = settings.MaxConnectedPeers;
            _enableDHT = settings.EnableDHT;
            _enablePEX = settings.EnablePEX;
            _enableUTP = settings.EnableUTP;

            BrowseDownloadPathCommand = new RelayCommand(OnBrowseDownloadPath);
            SaveSettingsCommand = new RelayCommand(OnSaveSettings);
            ResetToDefaultCommand = new RelayCommand(OnResetToDefault);
            OpenDownloadFolderCommand = new RelayCommand(OnOpenDownloadFolder);
        }

        private void OnBrowseDownloadPath()
        {
            // Will be handled in code-behind with folder picker
        }

        public void SetDownloadPath(string path)
        {
            DownloadPath = path;
        }

        private void OnSaveSettings()
        {
            var settings = _settingsService.Settings;
            settings.DownloadPath = DownloadPath;
            settings.MaxConnectedPeers = MaxConnectedPeers;
            settings.EnableDHT = EnableDHT;
            settings.EnablePEX = EnablePEX;
            settings.EnableUTP = EnableUTP;

            _settingsService.SaveSettings(settings);

            LogService.Instance.Info("Settings saved", "Settings");
        }

        private void OnResetToDefault()
        {
            var defaultSettings = Models.AppSettings.Default();
            DownloadPath = defaultSettings.DownloadPath;
            MaxConnectedPeers = defaultSettings.MaxConnectedPeers;
            EnableDHT = defaultSettings.EnableDHT;
            EnablePEX = defaultSettings.EnablePEX;
            EnableUTP = defaultSettings.EnableUTP;

            LogService.Instance.Info("Settings reset to default", "Settings");
        }

        private void OnOpenDownloadFolder()
        {
            try
            {
                if (System.IO.Directory.Exists(DownloadPath))
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = DownloadPath,
                        UseShellExecute = true
                    });
                }
                else
                {
                    LogService.Instance.Warning($"Download folder does not exist: {DownloadPath}", "Settings");
                }
            }
            catch (Exception ex)
            {
                LogService.Instance.Error($"Failed to open download folder: {ex.Message}", "Settings");
            }
        }
    }
}

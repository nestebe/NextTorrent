using System;
using System.IO;
using System.Text.Json;
using NextTorrent.Avalonia.Models;

namespace NextTorrent.Avalonia.Services
{
    public class SettingsService
    {
        private static SettingsService? _instance;
        public static SettingsService Instance => _instance ??= new SettingsService();

        private readonly string _settingsPath;
        private AppSettings _settings;
        private readonly LogService _log;

        public AppSettings Settings
        {
            get => _settings;
            private set => _settings = value;
        }

        public event EventHandler<AppSettings>? SettingsChanged;

        private SettingsService()
        {
            _log = LogService.Instance;

            var appDataPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "NextTorrent"
            );
            Directory.CreateDirectory(appDataPath);

            _settingsPath = Path.Combine(appDataPath, "settings.json");
            _settings = LoadSettings();

            _log.Info($"Settings loaded from: {_settingsPath}", "Settings");
        }

        private AppSettings LoadSettings()
        {
            try
            {
                if (File.Exists(_settingsPath))
                {
                    var json = File.ReadAllText(_settingsPath);
                    var settings = JsonSerializer.Deserialize<AppSettings>(json);

                    if (settings != null)
                    {
                        _log.Info("Settings loaded successfully", "Settings");
                        return settings;
                    }
                }
            }
            catch (Exception ex)
            {
                _log.Error($"Failed to load settings: {ex.Message}", "Settings");
            }

            _log.Info("Using default settings", "Settings");
            return AppSettings.Default();
        }

        public void SaveSettings(AppSettings settings)
        {
            try
            {
                _settings = settings;

                var options = new JsonSerializerOptions
                {
                    WriteIndented = true
                };

                var json = JsonSerializer.Serialize(settings, options);
                File.WriteAllText(_settingsPath, json);

                _log.Info("Settings saved successfully", "Settings");

                SettingsChanged?.Invoke(this, settings);
            }
            catch (Exception ex)
            {
                _log.Error($"Failed to save settings: {ex.Message}", "Settings");
                throw;
            }
        }

        public void UpdateDownloadPath(string path)
        {
            _settings.DownloadPath = path;
            SaveSettings(_settings);
            _log.Info($"Download path updated to: {path}", "Settings");
        }
    }
}

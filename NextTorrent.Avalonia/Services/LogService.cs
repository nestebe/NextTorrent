using System;
using System.Collections.ObjectModel;

namespace NextTorrent.Avalonia.Services
{
    public enum LogLevel
    {
        Debug,
        Info,
        Warning,
        Error
    }

    public class LogEntry
    {
        public DateTime Timestamp { get; set; }
        public LogLevel Level { get; set; }
        public string Message { get; set; }
        public string Category { get; set; }

        public LogEntry(LogLevel level, string message, string category = "General")
        {
            Timestamp = DateTime.Now;
            Level = level;
            Message = message;
            Category = category;
        }

        public string LevelText => Level switch
        {
            LogLevel.Debug => "DEBUG",
            LogLevel.Info => "INFO",
            LogLevel.Warning => "WARN",
            LogLevel.Error => "ERROR",
            _ => "UNKNOWN"
        };

        public string FormattedMessage => $"[{Timestamp:HH:mm:ss}] [{LevelText}] [{Category}] {Message}";
    }

    public class LogService
    {
        private static LogService? _instance;
        public static LogService Instance => _instance ??= new LogService();

        public ObservableCollection<LogEntry> Logs { get; } = new();
        private const int MaxLogEntries = 1000;

        private LogService()
        {
            Log(LogLevel.Info, "LogService initialized", "System");
        }

        public void Log(LogLevel level, string message, string category = "General")
        {
            var entry = new LogEntry(level, message, category);

            // Add to collection on UI thread
            global::Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                Logs.Add(entry);

                // Keep only last MaxLogEntries
                while (Logs.Count > MaxLogEntries)
                {
                    Logs.RemoveAt(0);
                }
            });

            // Also write to console for debugging
            Console.WriteLine(entry.FormattedMessage);
        }

        public void Debug(string message, string category = "General")
            => Log(LogLevel.Debug, message, category);

        public void Info(string message, string category = "General")
            => Log(LogLevel.Info, message, category);

        public void Warning(string message, string category = "General")
            => Log(LogLevel.Warning, message, category);

        public void Error(string message, string category = "General")
            => Log(LogLevel.Error, message, category);

        public void Clear()
        {
            global::Avalonia.Threading.Dispatcher.UIThread.Post(() => Logs.Clear());
        }
    }
}

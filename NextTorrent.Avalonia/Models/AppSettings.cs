using System;

namespace NextTorrent.Avalonia.Models
{
    public class AppSettings
    {
        public string DownloadPath { get; set; } = string.Empty;
        public int MaxActiveTorrents { get; set; } = 5;
        public int MaxUploadSpeed { get; set; } = 0; // 0 = unlimited
        public int MaxDownloadSpeed { get; set; } = 0; // 0 = unlimited
        public int MaxConnectedPeers { get; set; } = 80;
        public bool EnableDHT { get; set; } = true;
        public bool EnablePEX { get; set; } = true;
        public bool EnableUTP { get; set; } = true;

        public static AppSettings Default()
        {
            return new AppSettings
            {
                DownloadPath = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    "Downloads",
                    "NextTorrent"
                ),
                MaxActiveTorrents = 5,
                MaxUploadSpeed = 0,
                MaxDownloadSpeed = 0,
                MaxConnectedPeers = 80,
                EnableDHT = true,
                EnablePEX = true,
                EnableUTP = true
            };
        }
    }
}

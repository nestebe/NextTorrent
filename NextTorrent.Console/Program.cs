using NextTorrent.Core;
using NextTorrent.Core.Models;

namespace NextTorrent.Console;

class Program
{
    static async Task Main(string[] args)
    {
        System.Console.WriteLine("NextTorrent Client");
        System.Console.WriteLine("=========================");
        System.Console.WriteLine("By Nicolas ESTEBE");
        System.Console.WriteLine();

        if (args.Length < 1)
        {
            System.Console.WriteLine("Usage: NextTorrent.Console <torrent-file> [download-path]");
            System.Console.WriteLine();
            System.Console.WriteLine("Examples:");
            System.Console.WriteLine("  NextTorrent.Console file.torrent");
            System.Console.WriteLine("  NextTorrent.Console file.torrent C:\\Downloads");
            return;
        }

        var torrentPath = args[0];
        var downloadPath = args.Length > 1 ? args[1] : Environment.CurrentDirectory;

        if (!File.Exists(torrentPath))
        {
            System.Console.WriteLine($"Error: Torrent file not found: {torrentPath}");
            return;
        }

        try
        {
            System.Console.WriteLine($"Loading torrent: {torrentPath}");

            // Load torrent file
            var torrent = TorrentFile.Load(torrentPath);

            System.Console.WriteLine();
            System.Console.WriteLine("Torrent Information:");
            System.Console.WriteLine($"  Name: {torrent.Info.Name}");
            System.Console.WriteLine($"  Size: {FormatBytes(torrent.TotalSize)}");
            System.Console.WriteLine($"  Pieces: {torrent.PieceCount}");
            System.Console.WriteLine($"  Piece Length: {FormatBytes(torrent.Info.PieceLength)}");
            System.Console.WriteLine($"  Info Hash: {BitConverter.ToString(torrent.InfoHash).Replace("-", "").ToLower()}");
            System.Console.WriteLine($"  Tracker: {torrent.Announce}");

            if (torrent.Info.IsSingleFile)
            {
                System.Console.WriteLine($"  Type: Single file");
            }
            else
            {
                System.Console.WriteLine($"  Type: Multi-file ({torrent.Info.Files!.Count} files)");
            }

            System.Console.WriteLine();
            System.Console.WriteLine($"Download path: {downloadPath}");
            System.Console.WriteLine();

            // Create and start torrent manager
            using var manager = new TorrentManagerV2(torrent, downloadPath);

            // Subscribe to events
            manager.StateChanged += (sender, e) =>
            {
                System.Console.WriteLine($"[STATE] {e.OldState} -> {e.NewState}");
            };

            manager.PieceDownloaded += (sender, e) =>
            {
                System.Console.WriteLine($"[PIECE] #{e.PieceIndex} downloaded and verified");
            };

            manager.LogMessage += (sender, message) =>
            {
                System.Console.WriteLine($"[LOG] {message}");
            };

            var lastProgressUpdate = DateTime.UtcNow;
            manager.ProgressUpdated += (sender, e) =>
            {
                // Limit progress updates to once per second
                if (DateTime.UtcNow - lastProgressUpdate > TimeSpan.FromSeconds(1))
                {
                    var percent = e.Progress * 100;
                    var downloaded = FormatBytes(e.BytesDownloaded);
                    var total = FormatBytes(e.TotalSize);
                    var speed = CalculateSpeed(e.BytesDownloaded);

                    System.Console.WriteLine(
                        $"Progress: {percent:F2}% ({downloaded} / {total}) - " +
                        $"Peers: {manager.PeerCount} - Speed: {speed}");

                    lastProgressUpdate = DateTime.UtcNow;
                }
            };

            // Handle Ctrl+C
            var cts = new CancellationTokenSource();
            System.Console.CancelKeyPress += (sender, e) =>
            {
                e.Cancel = true;
                System.Console.WriteLine();
                System.Console.WriteLine("Stopping download...");
                cts.Cancel();
            };

            System.Console.WriteLine("Starting download... (Press Ctrl+C to stop)");
            System.Console.WriteLine();

            await manager.StartAsync();

            // Wait until stopped or completed
            try
            {
                while (manager.State == TorrentState.Downloading && !cts.Token.IsCancellationRequested)
                {
                    await Task.Delay(1000, cts.Token);
                }
            }
            catch (OperationCanceledException)
            {
                // User pressed Ctrl+C
            }

            if (manager.State == TorrentState.Completed)
            {
                System.Console.WriteLine();
                System.Console.WriteLine("Download completed!");
            }
            else
            {
                await manager.StopAsync();
            }

            System.Console.WriteLine();
            System.Console.WriteLine("Final statistics:");
            System.Console.WriteLine($"  Downloaded: {FormatBytes(manager.BytesDownloaded)}");
            System.Console.WriteLine($"  Progress: {manager.Progress * 100:F2}%");
        }
        catch (Exception ex)
        {
            System.Console.WriteLine($"Error: {ex.Message}");
            System.Console.WriteLine();
            System.Console.WriteLine("Stack trace:");
            System.Console.WriteLine(ex.StackTrace);
            Environment.Exit(1);
        }
    }

    private static string FormatBytes(long bytes)
    {
        string[] sizes = { "B", "KB", "MB", "GB", "TB" };
        double len = bytes;
        int order = 0;

        while (len >= 1024 && order < sizes.Length - 1)
        {
            order++;
            len /= 1024;
        }

        return $"{len:0.##} {sizes[order]}";
    }

    private static DateTime _lastSpeedCheck = DateTime.UtcNow;
    private static long _lastBytes = 0;

    private static string CalculateSpeed(long currentBytes)
    {
        var now = DateTime.UtcNow;
        var elapsed = (now - _lastSpeedCheck).TotalSeconds;

        if (elapsed < 1)
            return "0 B/s";

        var bytesDiff = currentBytes - _lastBytes;
        var speed = bytesDiff / elapsed;

        _lastSpeedCheck = now;
        _lastBytes = currentBytes;

        return $"{FormatBytes((long)speed)}/s";
    }
}

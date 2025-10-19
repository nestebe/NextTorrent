namespace NextTorrent.Tests;

/// <summary>
/// Base class for tests with helper methods and test paths
/// </summary>
public abstract class TestBase
{
    protected static readonly string TestProjectDir = AppDomain.CurrentDomain.BaseDirectory;
    protected static readonly string TorrentsDir = Path.Combine(TestProjectDir, "torrents");
    protected static readonly string TmpDir = Path.Combine(TestProjectDir, "tmp");

    protected TestBase()
    {
        // Ensure tmp directory exists
        if (!Directory.Exists(TmpDir))
        {
            Directory.CreateDirectory(TmpDir);
        }
    }

    /// <summary>
    /// Gets a unique temporary directory for this test
    /// </summary>
    protected string GetTempDirectory()
    {
        var dir = Path.Combine(TmpDir, Guid.NewGuid().ToString());
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>
    /// Gets a unique temporary file path
    /// </summary>
    protected string GetTempFilePath(string extension = ".tmp")
    {
        return Path.Combine(TmpDir, Guid.NewGuid().ToString() + extension);
    }

    /// <summary>
    /// Gets the path to a test torrent file
    /// </summary>
    protected string GetTorrentPath(string filename)
    {
        return Path.Combine(TorrentsDir, filename);
    }

    /// <summary>
    /// Converts byte array to hex string
    /// </summary>
    protected static string BytesToHex(byte[] bytes)
    {
        return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
    }

    /// <summary>
    /// Cleans up a directory if it exists
    /// </summary>
    protected void CleanupDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            try
            {
                Directory.Delete(path, true);
            }
            catch
            {
                // Ignore cleanup errors
            }
        }
    }

    /// <summary>
    /// Cleans up a file if it exists
    /// </summary>
    protected void CleanupFile(string path)
    {
        if (File.Exists(path))
        {
            try
            {
                File.Delete(path);
            }
            catch
            {
                // Ignore cleanup errors
            }
        }
    }
}

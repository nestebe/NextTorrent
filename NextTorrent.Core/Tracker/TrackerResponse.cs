namespace NextTorrent.Core.Tracker;

/// <summary>
/// Represents a response from a tracker
/// </summary>
public class TrackerResponse
{
    /// <summary>
    /// Warning message from the tracker
    /// </summary>
    public string? WarningMessage { get; set; }

    /// <summary>
    /// Interval in seconds that the client should wait between announces
    /// </summary>
    public int Interval { get; set; }

    /// <summary>
    /// Minimum interval in seconds that the client should wait between announces
    /// </summary>
    public int? MinInterval { get; set; }

    /// <summary>
    /// Tracker ID to use in subsequent announces
    /// </summary>
    public string? TrackerId { get; set; }

    /// <summary>
    /// Number of peers with the complete file (seeders)
    /// </summary>
    public int? Complete { get; set; }

    /// <summary>
    /// Number of peers downloading (leechers)
    /// </summary>
    public int? Incomplete { get; set; }

    /// <summary>
    /// List of peers
    /// </summary>
    public List<PeerInfo> Peers { get; set; } = new();
}

/// <summary>
/// Represents information about a peer
/// </summary>
public class PeerInfo
{
    /// <summary>
    /// Peer ID (20 bytes, optional)
    /// </summary>
    public byte[]? PeerId { get; set; }

    /// <summary>
    /// IP address of the peer
    /// </summary>
    public string Ip { get; set; } = string.Empty;

    /// <summary>
    /// Port number of the peer
    /// </summary>
    public int Port { get; set; }

    public override string ToString() => $"{Ip}:{Port}";
}

/// <summary>
/// Events to report to the tracker
/// </summary>
public enum TrackerEvent
{
    /// <summary>
    /// No event (regular announce)
    /// </summary>
    None,

    /// <summary>
    /// First announce (torrent started)
    /// </summary>
    Started,

    /// <summary>
    /// Download completed
    /// </summary>
    Completed,

    /// <summary>
    /// Torrent stopped
    /// </summary>
    Stopped
}

/// <summary>
/// BEP 48 - Tracker Protocol Extension: Scrape
/// Statistics for a single torrent from a scrape request
/// </summary>
public class ScrapeInfo
{
    /// <summary>
    /// Number of seeders (peers with complete file)
    /// </summary>
    public int Complete { get; set; }

    /// <summary>
    /// Number of leechers (peers downloading)
    /// </summary>
    public int Incomplete { get; set; }

    /// <summary>
    /// Number of times the torrent has been downloaded completely
    /// </summary>
    public int Downloaded { get; set; }

    /// <summary>
    /// Optional torrent name
    /// </summary>
    public string? Name { get; set; }
}

/// <summary>
/// BEP 48 - Response from tracker scrape request
/// </summary>
public class ScrapeResponse
{
    /// <summary>
    /// Dictionary mapping info_hash to scrape statistics
    /// Key: info_hash (20 bytes)
    /// Value: ScrapeInfo with statistics
    /// </summary>
    public Dictionary<byte[], ScrapeInfo> Files { get; set; } = new(new ByteArrayComparer());

    /// <summary>
    /// Optional failure reason
    /// </summary>
    public string? FailureReason { get; set; }

    /// <summary>
    /// Optional flags (for future extensions)
    /// </summary>
    public Dictionary<string, object>? Flags { get; set; }
}

/// <summary>
/// Comparer for byte arrays to use as dictionary keys
/// </summary>
internal class ByteArrayComparer : IEqualityComparer<byte[]>
{
    public bool Equals(byte[]? x, byte[]? y)
    {
        if (x == null && y == null) return true;
        if (x == null || y == null) return false;
        return x.SequenceEqual(y);
    }

    public int GetHashCode(byte[] obj)
    {
        if (obj == null) return 0;
        int hash = 17;
        foreach (byte b in obj)
        {
            hash = hash * 31 + b;
        }
        return hash;
    }
}

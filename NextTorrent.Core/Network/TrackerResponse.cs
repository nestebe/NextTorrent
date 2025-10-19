using System.Collections.Generic;

namespace NextTorrent.Core.Network
{
    /// <summary>
    /// Response from tracker announce
    /// </summary>
    public class TrackerResponse
    {
        public int Interval { get; set; } = 1800; // Default 30 minutes
        public int Complete { get; set; } // Number of seeders
        public int Incomplete { get; set; } // Number of leechers
        public List<Peer> Peers { get; set; } = new();
        public string? FailureReason { get; set; }
    }
}

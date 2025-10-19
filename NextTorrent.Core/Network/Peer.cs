using System.Net;

namespace NextTorrent.Core.Network
{
    /// <summary>
    /// Represents a peer in the BitTorrent network
    /// </summary>
    public class Peer
    {
        public string Ip { get; set; } = string.Empty;
        public int Port { get; set; }
        public byte[]? PeerId { get; set; }

        public IPEndPoint EndPoint => new IPEndPoint(IPAddress.Parse(Ip), Port);

        public override string ToString() => $"{Ip}:{Port}";
    }
}

using NextTorrent.Core.Bencode;
using NextTorrent.Core.Tracker;

namespace NextTorrent.Core.Extensions;

/// <summary>
/// BEP 11 - Peer Exchange (PEX)
/// Allows peers to exchange peer lists
/// </summary>
public class PeerExchange
{
    public const string ExtensionName = "ut_pex";

    /// <summary>
    /// Creates a PEX message
    /// </summary>
    public static byte[] CreatePexMessage(List<PeerInfo> addedPeers, List<PeerInfo> droppedPeers)
    {
        var dict = new BencodeDictionary();

        // Added peers (compact format)
        if (addedPeers.Count > 0)
        {
            var added = CompactPeerList(addedPeers);
            dict.Add("added", new BencodeString(added));

            // Added flags (optional - all zeros for now)
            var addedFlags = new byte[addedPeers.Count];
            dict.Add("added.f", new BencodeString(addedFlags));
        }

        // Dropped peers (compact format)
        if (droppedPeers.Count > 0)
        {
            var dropped = CompactPeerList(droppedPeers);
            dict.Add("dropped", new BencodeString(dropped));
        }

        return dict.Encode();
    }

    /// <summary>
    /// Parses a PEX message
    /// </summary>
    public static PexData ParsePexMessage(byte[] data)
    {
        var dict = BencodeDecoder.Decode(data) as BencodeDictionary
            ?? throw new InvalidOperationException("PEX message must be a dictionary");

        var pexData = new PexData();

        // Parse added peers
        if (dict["added"]?.AsString() is { } added)
        {
            pexData.AddedPeers = ParseCompactPeers(added.Value);
        }

        // Parse dropped peers
        if (dict["dropped"]?.AsString() is { } dropped)
        {
            pexData.DroppedPeers = ParseCompactPeers(dropped.Value);
        }

        return pexData;
    }

    private static byte[] CompactPeerList(List<PeerInfo> peers)
    {
        var data = new byte[peers.Count * 6];

        for (int i = 0; i < peers.Count; i++)
        {
            var peer = peers[i];
            var ipParts = peer.Ip.Split('.');

            if (ipParts.Length != 4)
                continue;

            var offset = i * 6;

            // IP address (4 bytes)
            data[offset + 0] = byte.Parse(ipParts[0]);
            data[offset + 1] = byte.Parse(ipParts[1]);
            data[offset + 2] = byte.Parse(ipParts[2]);
            data[offset + 3] = byte.Parse(ipParts[3]);

            // Port (2 bytes, big-endian)
            data[offset + 4] = (byte)(peer.Port >> 8);
            data[offset + 5] = (byte)peer.Port;
        }

        return data;
    }

    private static List<PeerInfo> ParseCompactPeers(byte[] data)
    {
        var peers = new List<PeerInfo>();

        if (data.Length % 6 != 0)
            return peers;

        for (int i = 0; i < data.Length; i += 6)
        {
            var ip = $"{data[i]}.{data[i + 1]}.{data[i + 2]}.{data[i + 3]}";
            var port = (data[i + 4] << 8) | data[i + 5];

            peers.Add(new PeerInfo
            {
                Ip = ip,
                Port = port
            });
        }

        return peers;
    }
}

/// <summary>
/// PEX data
/// </summary>
public class PexData
{
    public List<PeerInfo> AddedPeers { get; set; } = new();
    public List<PeerInfo> DroppedPeers { get; set; } = new();
}

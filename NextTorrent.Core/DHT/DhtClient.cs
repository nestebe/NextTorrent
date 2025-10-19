using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using NextTorrent.Core.Bencode;

namespace NextTorrent.Core.DHT;

/// <summary>
/// BEP 5 - DHT Protocol (Basic Implementation)
/// Mainline DHT for distributed peer discovery
/// </summary>
public class DhtClient : IDisposable
{
    private readonly UdpClient _udpClient;
    private readonly byte[] _nodeId;
    private readonly int _port;
    private bool _disposed;

    // Bootstrap nodes (well-known DHT nodes)
    private static readonly List<(string Host, int Port)> BootstrapNodes = new()
    {
        ("router.bittorrent.com", 6881),
        ("dht.transmissionbt.com", 6881),
        ("router.utorrent.com", 6881)
    };

    public DhtClient(int port = 6881)
    {
        _port = port;
        _nodeId = GenerateNodeId();
        _udpClient = new UdpClient(port);
    }

    public byte[] NodeId => _nodeId;

    /// <summary>
    /// Bootstraps the DHT by pinging known nodes
    /// </summary>
    public async Task BootstrapAsync(CancellationToken cancellationToken = default)
    {
        foreach (var (host, port) in BootstrapNodes)
        {
            try
            {
                await PingNodeAsync(host, port, cancellationToken);
            }
            catch
            {
                // Continue with next bootstrap node
            }
        }
    }

    /// <summary>
    /// Ping a DHT node
    /// </summary>
    public async Task<bool> PingNodeAsync(string host, int port, CancellationToken cancellationToken = default)
    {
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
            if (addresses.Length == 0)
                return false;

            var endpoint = new IPEndPoint(addresses[0], port);

            // Build ping query
            var query = new BencodeDictionary();
            query.Add("t", new BencodeString("aa")); // transaction ID
            query.Add("y", new BencodeString("q"));   // query
            query.Add("q", new BencodeString("ping")); // ping method

            var arguments = new BencodeDictionary();
            arguments.Add("id", new BencodeString(_nodeId));
            query.Add("a", arguments);

            var queryData = query.Encode();

            // Send ping
            await _udpClient.SendAsync(queryData, queryData.Length, endpoint);

            // Wait for response with timeout
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(5));

            var response = await _udpClient.ReceiveAsync(cts.Token);

            // Decode response
            var responseDict = BencodeDecoder.Decode(response.Buffer) as BencodeDictionary;

            return responseDict?["y"]?.AsString()?.ToUtf8String() == "r";
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Find peers for an info hash
    /// </summary>
    public async Task<List<PeerEndpoint>> GetPeersAsync(byte[] infoHash, CancellationToken cancellationToken = default)
    {
        var peers = new List<PeerEndpoint>();

        // Try bootstrap nodes
        foreach (var (host, port) in BootstrapNodes)
        {
            try
            {
                var addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
                if (addresses.Length == 0)
                    continue;

                var endpoint = new IPEndPoint(addresses[0], port);

                // Build get_peers query
                var query = new BencodeDictionary();
                query.Add("t", new BencodeString(GenerateTransactionId()));
                query.Add("y", new BencodeString("q"));
                query.Add("q", new BencodeString("get_peers"));

                var arguments = new BencodeDictionary();
                arguments.Add("id", new BencodeString(_nodeId));
                arguments.Add("info_hash", new BencodeString(infoHash));
                query.Add("a", arguments);

                var queryData = query.Encode();

                // Send query
                await _udpClient.SendAsync(queryData, queryData.Length, endpoint);

                // Wait for response
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(TimeSpan.FromSeconds(5));

                try
                {
                    var response = await _udpClient.ReceiveAsync(cts.Token);
                    var responseDict = BencodeDecoder.Decode(response.Buffer) as BencodeDictionary;

                    if (responseDict?["r"]?.AsDictionary() is { } r)
                    {
                        // Check for peers (compact format)
                        if (r["values"]?.AsList() is { } values)
                        {
                            foreach (var value in values.Values)
                            {
                                if (value.AsString() is { } peerData)
                                {
                                    var compactPeer = peerData.Value;
                                    if (compactPeer.Length == 6)
                                    {
                                        var ip = $"{compactPeer[0]}.{compactPeer[1]}.{compactPeer[2]}.{compactPeer[3]}";
                                        var peerPort = (compactPeer[4] << 8) | compactPeer[5];

                                        peers.Add(new PeerEndpoint
                                        {
                                            IpAddress = ip,
                                            Port = peerPort
                                        });
                                    }
                                }
                            }
                        }

                        // Also check for nodes to continue search
                        // (Not implemented in this basic version)
                    }
                }
                catch (OperationCanceledException)
                {
                    // Timeout, try next node
                }
            }
            catch
            {
                // Continue with next node
            }
        }

        return peers;
    }

    /// <summary>
    /// Announce presence for an info hash
    /// </summary>
    public async Task AnnounceAsync(byte[] infoHash, int port, CancellationToken cancellationToken = default)
    {
        // Try bootstrap nodes
        foreach (var (host, bootstrapPort) in BootstrapNodes)
        {
            try
            {
                var addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
                if (addresses.Length == 0)
                    continue;

                var endpoint = new IPEndPoint(addresses[0], bootstrapPort);

                // Build announce_peer query
                var query = new BencodeDictionary();
                query.Add("t", new BencodeString(GenerateTransactionId()));
                query.Add("y", new BencodeString("q"));
                query.Add("q", new BencodeString("announce_peer"));

                var arguments = new BencodeDictionary();
                arguments.Add("id", new BencodeString(_nodeId));
                arguments.Add("info_hash", new BencodeString(infoHash));
                arguments.Add("port", new BencodeInteger(port));
                arguments.Add("token", new BencodeString("aoeusnth")); // Would need real token from get_peers
                query.Add("a", arguments);

                var queryData = query.Encode();

                // Send query
                await _udpClient.SendAsync(queryData, queryData.Length, endpoint);
            }
            catch
            {
                // Continue with next node
            }
        }
    }

    private static byte[] GenerateNodeId()
    {
        var nodeId = new byte[20];
        RandomNumberGenerator.Fill(nodeId);
        return nodeId;
    }

    private static string GenerateTransactionId()
    {
        var random = new Random();
        var chars = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        return new string(Enumerable.Range(0, 2).Select(_ => chars[random.Next(chars.Length)]).ToArray());
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _udpClient?.Dispose();
            _disposed = true;
        }
    }
}

/// <summary>
/// Represents a peer endpoint from DHT
/// </summary>
public class PeerEndpoint
{
    public string IpAddress { get; set; } = string.Empty;
    public int Port { get; set; }

    public override string ToString() => $"{IpAddress}:{Port}";
}

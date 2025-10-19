using System.Net;
using System.Net.Sockets;
using System.Text;
using NextTorrent.Core.Tracker;

namespace NextTorrent.Core.DHT;

/// <summary>
/// BEP 14 - Local Service Discovery (LSD)
/// Discovers BitTorrent peers on the local network using UDP multicast
/// </summary>
public class LocalServiceDiscovery : IDisposable
{
    private const string MulticastAddress = "239.192.152.143";
    private const int MulticastPort = 6771;
    private const int AnnounceInterval = 300; // 5 minutes

    private readonly UdpClient _udpClient;
    private readonly IPEndPoint _multicastEndpoint;
    private readonly int _listenPort;
    private readonly string _cookie;
    private bool _disposed;

    public event EventHandler<PeerDiscoveredEventArgs>? PeerDiscovered;

    public LocalServiceDiscovery(int listenPort)
    {
        _listenPort = listenPort;
        _cookie = GenerateCookie();
        _multicastEndpoint = new IPEndPoint(IPAddress.Parse(MulticastAddress), MulticastPort);

        _udpClient = new UdpClient();
        _udpClient.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        _udpClient.Client.Bind(new IPEndPoint(IPAddress.Any, MulticastPort));

        // Join multicast group
        _udpClient.JoinMulticastGroup(IPAddress.Parse(MulticastAddress));
    }

    /// <summary>
    /// Announces our presence for a specific torrent
    /// </summary>
    public async Task AnnounceAsync(byte[] infoHash, CancellationToken cancellationToken = default)
    {
        var message = CreateAnnounceMessage(infoHash);
        var data = Encoding.ASCII.GetBytes(message);

        await _udpClient.SendAsync(data, data.Length, _multicastEndpoint);
    }

    /// <summary>
    /// Starts listening for peer announcements
    /// </summary>
    public async Task StartListeningAsync(CancellationToken cancellationToken = default)
    {
        while (!cancellationToken.IsCancellationRequested && !_disposed)
        {
            try
            {
                var result = await _udpClient.ReceiveAsync(cancellationToken);
                ProcessMessage(result.Buffer, result.RemoteEndPoint);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                // Ignore errors
            }
        }
    }

    /// <summary>
    /// Announce loop - periodically announces for a torrent
    /// </summary>
    public async Task AnnounceLoopAsync(byte[] infoHash, CancellationToken cancellationToken = default)
    {
        while (!cancellationToken.IsCancellationRequested && !_disposed)
        {
            try
            {
                await AnnounceAsync(infoHash, cancellationToken);
                await Task.Delay(TimeSpan.FromSeconds(AnnounceInterval), cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                // Ignore errors and retry
            }
        }
    }

    private string CreateAnnounceMessage(byte[] infoHash)
    {
        var infoHashHex = BitConverter.ToString(infoHash).Replace("-", "").ToLower();

        var message = new StringBuilder();
        message.Append("BT-SEARCH * HTTP/1.1\r\n");
        message.Append($"Host: {MulticastAddress}:{MulticastPort}\r\n");
        message.Append($"Port: {_listenPort}\r\n");
        message.Append($"Infohash: {infoHashHex}\r\n");
        message.Append($"cookie: {_cookie}\r\n");
        message.Append("\r\n");

        return message.ToString();
    }

    private void ProcessMessage(byte[] data, IPEndPoint remoteEndpoint)
    {
        try
        {
            var message = Encoding.ASCII.GetString(data);

            // Check if this is a valid BT-SEARCH message
            if (!message.StartsWith("BT-SEARCH * HTTP/1.1"))
                return;

            // Parse the message
            var lines = message.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            string? portStr = null;
            string? infoHashHex = null;
            string? cookie = null;

            foreach (var line in lines)
            {
                if (line.StartsWith("Port:", StringComparison.OrdinalIgnoreCase))
                {
                    portStr = line.Substring(5).Trim();
                }
                else if (line.StartsWith("Infohash:", StringComparison.OrdinalIgnoreCase))
                {
                    infoHashHex = line.Substring(9).Trim();
                }
                else if (line.StartsWith("cookie:", StringComparison.OrdinalIgnoreCase))
                {
                    cookie = line.Substring(7).Trim();
                }
            }

            // Ignore our own announcements
            if (cookie == _cookie)
                return;

            if (portStr != null && infoHashHex != null && int.TryParse(portStr, out int port))
            {
                // Convert hex infohash back to bytes
                var infoHash = Convert.FromHexString(infoHashHex);

                var peerInfo = new PeerInfo
                {
                    Ip = remoteEndpoint.Address.ToString(),
                    Port = port
                };

                // Notify listeners
                PeerDiscovered?.Invoke(this, new PeerDiscoveredEventArgs(infoHash, peerInfo));
            }
        }
        catch
        {
            // Ignore malformed messages
        }
    }

    private static string GenerateCookie()
    {
        return Guid.NewGuid().ToString("N").Substring(0, 8);
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            try
            {
                _udpClient?.DropMulticastGroup(IPAddress.Parse(MulticastAddress));
            }
            catch { }
            _udpClient?.Dispose();
        }
    }
}

/// <summary>
/// Event args for peer discovery
/// </summary>
public class PeerDiscoveredEventArgs : EventArgs
{
    public byte[] InfoHash { get; }
    public PeerInfo Peer { get; }

    public PeerDiscoveredEventArgs(byte[] infoHash, PeerInfo peer)
    {
        InfoHash = infoHash;
        Peer = peer;
    }
}

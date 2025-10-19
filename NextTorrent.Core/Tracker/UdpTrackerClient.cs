using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using NextTorrent.Core.Models;

namespace NextTorrent.Core.Tracker;

/// <summary>
/// BEP 15 - UDP Tracker Protocol
/// Implements UDP-based tracker communication
/// </summary>
public class UdpTrackerClient : IDisposable
{
    private readonly UdpClient _udpClient;
    private readonly byte[] _peerId;
    private readonly int _port;
    private const long ProtocolId = 0x41727101980; // Magic constant
    private const int MaxRetries = 3;
    private const int InitialTimeout = 15000; // 15 seconds

    public UdpTrackerClient(int port = 6881, byte[]? peerId = null)
    {
        _udpClient = new UdpClient();
        _udpClient.Client.ReceiveTimeout = InitialTimeout;
        _port = port;
        _peerId = peerId ?? GeneratePeerId();
    }

    /// <summary>
    /// Announces to a UDP tracker
    /// </summary>
    public async Task<TrackerResponse> AnnounceAsync(
        string trackerUrl,
        byte[] infoHash,
        long uploaded,
        long downloaded,
        long left,
        TrackerEvent trackerEvent = TrackerEvent.Started,
        int numWant = 50,
        CancellationToken cancellationToken = default)
    {
        // Parse tracker URL
        var uri = new Uri(trackerUrl);
        if (uri.Scheme != "udp")
            throw new TrackerException("URL must use udp:// scheme");

        var endpoint = new IPEndPoint(
            (await Dns.GetHostAddressesAsync(uri.Host, cancellationToken))[0],
            uri.Port > 0 ? uri.Port : 80);

        // Step 1: Connect
        var connectionId = await ConnectAsync(endpoint, cancellationToken);

        // Step 2: Announce
        return await AnnounceAsync(
            endpoint,
            connectionId,
            infoHash,
            uploaded,
            downloaded,
            left,
            trackerEvent,
            numWant,
            cancellationToken);
    }

    /// <summary>
    /// Performs the connect handshake with the UDP tracker
    /// </summary>
    private async Task<long> ConnectAsync(IPEndPoint endpoint, CancellationToken cancellationToken)
    {
        var transactionId = GenerateTransactionId();

        // Build connect request
        var request = new byte[16];
        BinaryPrimitives.WriteInt64BigEndian(request.AsSpan(0, 8), ProtocolId);
        BinaryPrimitives.WriteInt32BigEndian(request.AsSpan(8, 4), 0); // Action: connect
        BinaryPrimitives.WriteInt32BigEndian(request.AsSpan(12, 4), transactionId);

        // Send with retries
        for (int retry = 0; retry < MaxRetries; retry++)
        {
            try
            {
                await _udpClient.SendAsync(request, request.Length, endpoint);

                // Wait for response
                var timeout = InitialTimeout * (1 << retry); // Exponential backoff
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(timeout);

                var response = await _udpClient.ReceiveAsync(cts.Token);

                // Validate response
                if (response.Buffer.Length < 16)
                    throw new TrackerException("Invalid connect response length");

                var action = BinaryPrimitives.ReadInt32BigEndian(response.Buffer.AsSpan(0, 4));
                var responseTransactionId = BinaryPrimitives.ReadInt32BigEndian(response.Buffer.AsSpan(4, 4));

                if (responseTransactionId != transactionId)
                    continue; // Wrong transaction ID, wait for another packet

                if (action == 3) // Error
                {
                    var errorMessage = System.Text.Encoding.UTF8.GetString(response.Buffer, 8, response.Buffer.Length - 8);
                    throw new TrackerException($"Tracker error: {errorMessage}");
                }

                if (action != 0) // Not a connect response
                    throw new TrackerException($"Unexpected action in response: {action}");

                // Extract connection ID
                var connectionId = BinaryPrimitives.ReadInt64BigEndian(response.Buffer.AsSpan(8, 8));
                return connectionId;
            }
            catch (OperationCanceledException) when (retry < MaxRetries - 1)
            {
                // Timeout, retry
                continue;
            }
        }

        throw new TrackerException("Failed to connect to UDP tracker after all retries");
    }

    /// <summary>
    /// Sends an announce request to the UDP tracker
    /// </summary>
    private async Task<TrackerResponse> AnnounceAsync(
        IPEndPoint endpoint,
        long connectionId,
        byte[] infoHash,
        long uploaded,
        long downloaded,
        long left,
        TrackerEvent trackerEvent,
        int numWant,
        CancellationToken cancellationToken)
    {
        var transactionId = GenerateTransactionId();

        // Build announce request (98 bytes)
        var request = new byte[98];
        var span = request.AsSpan();

        BinaryPrimitives.WriteInt64BigEndian(span.Slice(0, 8), connectionId);
        BinaryPrimitives.WriteInt32BigEndian(span.Slice(8, 4), 1); // Action: announce
        BinaryPrimitives.WriteInt32BigEndian(span.Slice(12, 4), transactionId);
        infoHash.CopyTo(span.Slice(16, 20));
        _peerId.CopyTo(span.Slice(36, 20));
        BinaryPrimitives.WriteInt64BigEndian(span.Slice(56, 8), downloaded);
        BinaryPrimitives.WriteInt64BigEndian(span.Slice(64, 8), left);
        BinaryPrimitives.WriteInt64BigEndian(span.Slice(72, 8), uploaded);
        BinaryPrimitives.WriteInt32BigEndian(span.Slice(80, 4), (int)trackerEvent);
        BinaryPrimitives.WriteInt32BigEndian(span.Slice(84, 4), 0); // IP address (0 = default)
        BinaryPrimitives.WriteInt32BigEndian(span.Slice(88, 4), GenerateKey());
        BinaryPrimitives.WriteInt32BigEndian(span.Slice(92, 4), numWant);
        BinaryPrimitives.WriteInt16BigEndian(span.Slice(96, 2), (short)_port);

        // Send with retries
        for (int retry = 0; retry < MaxRetries; retry++)
        {
            try
            {
                await _udpClient.SendAsync(request, request.Length, endpoint);

                // Wait for response
                var timeout = InitialTimeout * (1 << retry);
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(timeout);

                var response = await _udpClient.ReceiveAsync(cts.Token);

                // Validate response
                if (response.Buffer.Length < 20)
                    throw new TrackerException("Invalid announce response length");

                var action = BinaryPrimitives.ReadInt32BigEndian(response.Buffer.AsSpan(0, 4));
                var responseTransactionId = BinaryPrimitives.ReadInt32BigEndian(response.Buffer.AsSpan(4, 4));

                if (responseTransactionId != transactionId)
                    continue;

                if (action == 3) // Error
                {
                    var errorMessage = System.Text.Encoding.UTF8.GetString(response.Buffer, 8, response.Buffer.Length - 8);
                    throw new TrackerException($"Tracker error: {errorMessage}");
                }

                if (action != 1) // Not an announce response
                    throw new TrackerException($"Unexpected action in response: {action}");

                // Parse announce response
                return ParseAnnounceResponse(response.Buffer);
            }
            catch (OperationCanceledException) when (retry < MaxRetries - 1)
            {
                continue;
            }
        }

        throw new TrackerException("Failed to announce to UDP tracker after all retries");
    }

    /// <summary>
    /// Parses the announce response
    /// </summary>
    private TrackerResponse ParseAnnounceResponse(byte[] data)
    {
        var span = data.AsSpan();

        var response = new TrackerResponse
        {
            Interval = BinaryPrimitives.ReadInt32BigEndian(span.Slice(8, 4)),
            Incomplete = BinaryPrimitives.ReadInt32BigEndian(span.Slice(12, 4)),
            Complete = BinaryPrimitives.ReadInt32BigEndian(span.Slice(16, 4)),
            Peers = new List<PeerInfo>()
        };

        // Parse peers (compact format: 6 bytes per peer)
        var peersData = span.Slice(20);
        if (peersData.Length % 6 != 0)
            throw new TrackerException("Invalid peers data length");

        for (int i = 0; i < peersData.Length; i += 6)
        {
            var peerSpan = peersData.Slice(i, 6);
            var ip = $"{peerSpan[0]}.{peerSpan[1]}.{peerSpan[2]}.{peerSpan[3]}";
            var port = BinaryPrimitives.ReadUInt16BigEndian(peerSpan.Slice(4, 2));

            response.Peers.Add(new PeerInfo
            {
                Ip = ip,
                Port = port
            });
        }

        return response;
    }

    private static int GenerateTransactionId()
    {
        return RandomNumberGenerator.GetInt32(int.MinValue, int.MaxValue);
    }

    private static int GenerateKey()
    {
        return RandomNumberGenerator.GetInt32(int.MinValue, int.MaxValue);
    }

    private static byte[] GeneratePeerId()
    {
        var peerId = new byte[20];
        var prefix = System.Text.Encoding.ASCII.GetBytes("-BC0001-");
        Buffer.BlockCopy(prefix, 0, peerId, 0, prefix.Length);
        RandomNumberGenerator.Fill(peerId.AsSpan(prefix.Length));
        return peerId;
    }

    /// <summary>
    /// BEP 48 - Scrapes statistics from a UDP tracker for one or more torrents
    /// </summary>
    public async Task<ScrapeResponse> ScrapeAsync(
        string trackerUrl,
        byte[][] infoHashes,
        CancellationToken cancellationToken = default)
    {
        // Parse tracker URL
        var uri = new Uri(trackerUrl);
        if (uri.Scheme != "udp")
            throw new TrackerException("URL must use udp:// scheme");

        var endpoint = new IPEndPoint(
            (await Dns.GetHostAddressesAsync(uri.Host, cancellationToken))[0],
            uri.Port > 0 ? uri.Port : 80);

        // Step 1: Connect
        var connectionId = await ConnectAsync(endpoint, cancellationToken);

        // Step 2: Scrape
        return await ScrapeAsync(endpoint, connectionId, infoHashes, cancellationToken);
    }

    /// <summary>
    /// BEP 48 - Scrapes statistics for a single torrent
    /// </summary>
    public async Task<ScrapeInfo?> ScrapeAsync(
        string trackerUrl,
        byte[] infoHash,
        CancellationToken cancellationToken = default)
    {
        var scrapeResponse = await ScrapeAsync(trackerUrl, new[] { infoHash }, cancellationToken);
        return scrapeResponse.Files.TryGetValue(infoHash, out var info) ? info : null;
    }

    /// <summary>
    /// Sends a scrape request to the UDP tracker
    /// </summary>
    private async Task<ScrapeResponse> ScrapeAsync(
        IPEndPoint endpoint,
        long connectionId,
        byte[][] infoHashes,
        CancellationToken cancellationToken)
    {
        var transactionId = GenerateTransactionId();

        // Build scrape request: 16 + (20 * n) bytes
        // 8 bytes: connection_id
        // 4 bytes: action (2 = scrape)
        // 4 bytes: transaction_id
        // 20 bytes per info_hash
        var requestSize = 16 + (20 * infoHashes.Length);
        var request = new byte[requestSize];
        var span = request.AsSpan();

        BinaryPrimitives.WriteInt64BigEndian(span.Slice(0, 8), connectionId);
        BinaryPrimitives.WriteInt32BigEndian(span.Slice(8, 4), 2); // Action: scrape
        BinaryPrimitives.WriteInt32BigEndian(span.Slice(12, 4), transactionId);

        // Copy info_hashes
        for (int i = 0; i < infoHashes.Length; i++)
        {
            infoHashes[i].CopyTo(span.Slice(16 + (i * 20), 20));
        }

        // Send with retries
        for (int retry = 0; retry < MaxRetries; retry++)
        {
            try
            {
                await _udpClient.SendAsync(request, request.Length, endpoint);

                // Wait for response
                var timeout = InitialTimeout * (1 << retry);
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(timeout);

                var response = await _udpClient.ReceiveAsync(cts.Token);

                // Validate response
                if (response.Buffer.Length < 8)
                    throw new TrackerException("Invalid scrape response length");

                var action = BinaryPrimitives.ReadInt32BigEndian(response.Buffer.AsSpan(0, 4));
                var responseTransactionId = BinaryPrimitives.ReadInt32BigEndian(response.Buffer.AsSpan(4, 4));

                if (responseTransactionId != transactionId)
                    continue;

                if (action == 3) // Error
                {
                    var errorMessage = System.Text.Encoding.UTF8.GetString(response.Buffer, 8, response.Buffer.Length - 8);
                    throw new TrackerException($"Tracker error: {errorMessage}");
                }

                if (action != 2) // Not a scrape response
                    throw new TrackerException($"Unexpected action in response: {action}");

                // Parse scrape response
                return ParseUdpScrapeResponse(response.Buffer, infoHashes);
            }
            catch (OperationCanceledException) when (retry < MaxRetries - 1)
            {
                continue;
            }
        }

        throw new TrackerException("Failed to scrape from UDP tracker after all retries");
    }

    /// <summary>
    /// Parses the UDP scrape response
    /// </summary>
    private ScrapeResponse ParseUdpScrapeResponse(byte[] data, byte[][] infoHashes)
    {
        var response = new ScrapeResponse();
        var span = data.AsSpan();

        // Skip action (4 bytes) and transaction_id (4 bytes)
        var offset = 8;

        // Each scrape info is 12 bytes: 4 (seeders) + 4 (completed) + 4 (leechers)
        for (int i = 0; i < infoHashes.Length && offset + 12 <= data.Length; i++)
        {
            var scrapeInfo = new ScrapeInfo
            {
                Complete = BinaryPrimitives.ReadInt32BigEndian(span.Slice(offset, 4)),
                Downloaded = BinaryPrimitives.ReadInt32BigEndian(span.Slice(offset + 4, 4)),
                Incomplete = BinaryPrimitives.ReadInt32BigEndian(span.Slice(offset + 8, 4))
            };

            response.Files[infoHashes[i]] = scrapeInfo;
            offset += 12;
        }

        return response;
    }

    public void Dispose()
    {
        _udpClient?.Dispose();
    }
}

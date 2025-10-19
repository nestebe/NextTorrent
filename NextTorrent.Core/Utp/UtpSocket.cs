using System.Net;
using System.Net.Sockets;
using System.Collections.Concurrent;

namespace NextTorrent.Core.Utp;

/// <summary>
/// BEP 29 - µTP Socket implementation (simplified)
/// Provides reliable, order-preserving transport over UDP with congestion control
/// </summary>
public class UtpSocket : IDisposable
{
    private readonly UdpClient _udpClient;
    private readonly LedbatCongestionControl _congestionControl;
    private readonly ConcurrentDictionary<ushort, PendingPacket> _pendingPackets;

    private ushort _connectionId;
    private ushort _sequenceNumber;
    private ushort _ackNumber;
    private IPEndPoint? _remoteEndPoint;

    private readonly object _lock = new();
    private bool _connected;
    private bool _disposed;

    private const int PACKET_TIMEOUT_MS = 1000;
    private const int MAX_RETRIES = 3;

    public event EventHandler? ConnectionClosed;

    public UtpSocket()
    {
        _udpClient = new UdpClient();
        _congestionControl = new LedbatCongestionControl();
        _pendingPackets = new ConcurrentDictionary<ushort, PendingPacket>();
        _sequenceNumber = (ushort)Random.Shared.Next(ushort.MaxValue);
        _connectionId = (ushort)Random.Shared.Next(ushort.MaxValue);
    }

    /// <summary>
    /// Connects to a remote endpoint using µTP
    /// </summary>
    public async Task ConnectAsync(IPEndPoint remoteEndPoint, CancellationToken cancellationToken = default)
    {
        if (_connected)
            throw new InvalidOperationException("Already connected");

        _remoteEndPoint = remoteEndPoint;

        // Send SYN packet
        var synPacket = UtpPacket.CreateSyn(_connectionId, _sequenceNumber);
        await SendPacketAsync(synPacket, cancellationToken);

        // Wait for STATE response
        var response = await ReceivePacketAsync(TimeSpan.FromSeconds(5), cancellationToken);

        if (response.Header.Type != UtpPacketType.ST_STATE)
        {
            throw new InvalidOperationException($"Expected STATE, got {response.Header.Type}");
        }

        _ackNumber = response.Header.SequenceNumber;
        _connected = true;
        _sequenceNumber++;
    }

    /// <summary>
    /// Sends data over the µTP connection
    /// </summary>
    public async Task SendAsync(byte[] data, CancellationToken cancellationToken = default)
    {
        if (!_connected)
            throw new InvalidOperationException("Not connected");

        // Split data into chunks based on congestion window
        const int MAX_PAYLOAD_SIZE = 1400; // Leave room for headers
        int offset = 0;

        while (offset < data.Length)
        {
            var chunkSize = Math.Min(MAX_PAYLOAD_SIZE, data.Length - offset);
            var chunk = new byte[chunkSize];
            Buffer.BlockCopy(data, offset, chunk, 0, chunkSize);

            var dataPacket = UtpPacket.CreateData(_connectionId, _sequenceNumber, _ackNumber, chunk);
            await SendPacketWithRetryAsync(dataPacket, cancellationToken);

            _sequenceNumber++;
            offset += chunkSize;
        }
    }

    /// <summary>
    /// Receives data from the µTP connection
    /// </summary>
    public async Task<byte[]> ReceiveAsync(CancellationToken cancellationToken = default)
    {
        if (!_connected)
            throw new InvalidOperationException("Not connected");

        while (!cancellationToken.IsCancellationRequested)
        {
            var packet = await ReceivePacketAsync(Timeout.InfiniteTimeSpan, cancellationToken);

            switch (packet.Header.Type)
            {
                case UtpPacketType.ST_DATA:
                    // Send ACK
                    _ackNumber = packet.Header.SequenceNumber;
                    var ackPacket = UtpPacket.CreateState(_connectionId, _sequenceNumber, _ackNumber, 0);
                    await SendPacketAsync(ackPacket, cancellationToken);

                    // Update congestion control
                    var delay = CalculateOneWayDelay(packet.Header);
                    _congestionControl.OnDelaySample(delay);

                    return packet.Payload;

                case UtpPacketType.ST_FIN:
                    _connected = false;
                    ConnectionClosed?.Invoke(this, EventArgs.Empty);
                    return Array.Empty<byte>();

                case UtpPacketType.ST_STATE:
                    // ACK received, remove from pending
                    if (_pendingPackets.TryRemove(packet.Header.AckNumber, out var pending))
                    {
                        _congestionControl.OnPacketAcknowledged();
                    }
                    break;
            }
        }

        return Array.Empty<byte>();
    }

    /// <summary>
    /// Closes the µTP connection
    /// </summary>
    public async Task CloseAsync(CancellationToken cancellationToken = default)
    {
        if (!_connected)
            return;

        var finPacket = UtpPacket.CreateFin(_connectionId, _sequenceNumber, _ackNumber);
        await SendPacketAsync(finPacket, cancellationToken);

        _connected = false;
    }

    private async Task SendPacketAsync(UtpPacket packet, CancellationToken cancellationToken)
    {
        if (_remoteEndPoint == null)
            throw new InvalidOperationException("No remote endpoint set");

        // Update window size in packet
        packet.Header.WindowSize = _congestionControl.CurrentWindowBytes;

        var data = packet.ToBytes();
        await _udpClient.SendAsync(data, data.Length, _remoteEndPoint);
    }

    private async Task SendPacketWithRetryAsync(UtpPacket packet, CancellationToken cancellationToken)
    {
        var pending = new PendingPacket
        {
            Packet = packet,
            SendTime = DateTime.UtcNow,
            Retries = 0
        };

        _pendingPackets[packet.Header.SequenceNumber] = pending;

        for (int retry = 0; retry < MAX_RETRIES; retry++)
        {
            await SendPacketAsync(packet, cancellationToken);

            // Wait for ACK
            await Task.Delay(PACKET_TIMEOUT_MS, cancellationToken);

            // Check if ACKed
            if (!_pendingPackets.ContainsKey(packet.Header.SequenceNumber))
            {
                return; // ACKed successfully
            }

            _congestionControl.OnPacketLoss();
        }

        throw new TimeoutException($"Packet {packet.Header.SequenceNumber} not acknowledged after {MAX_RETRIES} retries");
    }

    private async Task<UtpPacket> ReceivePacketAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var cts = timeout == Timeout.InfiniteTimeSpan
            ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
            : CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        if (timeout != Timeout.InfiniteTimeSpan)
        {
            cts.CancelAfter(timeout);
        }

        var result = await _udpClient.ReceiveAsync(cts.Token);
        return UtpPacket.FromBytes(result.Buffer);
    }

    private double CalculateOneWayDelay(UtpPacketHeader header)
    {
        // Calculate one-way delay using timestamps
        var now = (uint)(DateTimeOffset.UtcNow.Ticks / 10);
        var delay = (now - header.TimestampMicroseconds) / 1000.0; // Convert to milliseconds
        return Math.Max(0, delay);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _udpClient?.Dispose();
        _pendingPackets.Clear();
    }

    private class PendingPacket
    {
        public UtpPacket Packet { get; set; } = null!;
        public DateTime SendTime { get; set; }
        public int Retries { get; set; }
    }
}

/// <summary>
/// BEP 29 - µTP Socket Listener (simplified)
/// </summary>
public class UtpListener : IDisposable
{
    private readonly UdpClient _udpClient;
    private readonly ConcurrentDictionary<ushort, UtpSocket> _connections;
    private bool _listening;
    private bool _disposed;

    public UtpListener(int port)
    {
        _udpClient = new UdpClient(port);
        _connections = new ConcurrentDictionary<ushort, UtpSocket>();
    }

    /// <summary>
    /// Starts listening for incoming µTP connections
    /// </summary>
    public void Start()
    {
        _listening = true;
        Task.Run(AcceptConnectionsAsync);
    }

    /// <summary>
    /// Accepts incoming µTP connections
    /// </summary>
    public async Task<UtpSocket> AcceptAsync(CancellationToken cancellationToken = default)
    {
        while (_listening && !cancellationToken.IsCancellationRequested)
        {
            await Task.Delay(100, cancellationToken);

            // Check for new connections (simplified - would need more logic)
            if (_connections.Count > 0)
            {
                foreach (var conn in _connections.Values)
                {
                    return conn;
                }
            }
        }

        throw new OperationCanceledException();
    }

    private async Task AcceptConnectionsAsync()
    {
        while (_listening)
        {
            try
            {
                var result = await _udpClient.ReceiveAsync();
                var packet = UtpPacket.FromBytes(result.Buffer);

                if (packet.Header.Type == UtpPacketType.ST_SYN)
                {
                    // New connection request (simplified handling)
                    var socket = new UtpSocket();
                    _connections[packet.Header.ConnectionId] = socket;
                }
            }
            catch
            {
                // Continue listening
            }
        }
    }

    public void Stop()
    {
        _listening = false;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Stop();
        _udpClient?.Dispose();

        foreach (var conn in _connections.Values)
        {
            conn.Dispose();
        }
        _connections.Clear();
    }
}

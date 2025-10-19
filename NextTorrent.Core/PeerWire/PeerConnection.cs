using System.Net.Sockets;
using System.Text;
using NextTorrent.Core.Tracker;
using NextTorrent.Core.Extensions;

namespace NextTorrent.Core.PeerWire;

/// <summary>
/// Represents a connection to a peer
/// </summary>
public class PeerConnection : IDisposable
{
    private const int HandshakeLength = 68;
    private const string ProtocolName = "BitTorrent protocol";

    private readonly TcpClient _client;
    private readonly NetworkStream _stream;
    private readonly byte[] _infoHash;
    private readonly byte[] _peerId;

    private bool _disposed;

    // Connection state
    public bool AmChoking { get; private set; } = true;
    public bool AmInterested { get; private set; }
    public bool PeerChoking { get; private set; } = true;
    public bool PeerInterested { get; private set; }

    public byte[]? PeerPeerId { get; private set; }
    public byte[]? PeerExtensions { get; private set; }

    public PeerInfo PeerInfo { get; }
    public ExtensionProtocol Extensions { get; private set; } = new();

    private PeerConnection(TcpClient client, byte[] infoHash, byte[] peerId, PeerInfo peerInfo)
    {
        _client = client;
        _stream = client.GetStream();
        _infoHash = infoHash;
        _peerId = peerId;
        PeerInfo = peerInfo;
    }

    /// <summary>
    /// Connects to a peer
    /// </summary>
    public static async Task<PeerConnection> ConnectAsync(
        PeerInfo peerInfo,
        byte[] infoHash,
        byte[] peerId,
        TimeSpan timeout = default,
        CancellationToken cancellationToken = default)
    {
        if (timeout == default)
            timeout = TimeSpan.FromSeconds(10);

        var client = new TcpClient();

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(timeout);

            await client.ConnectAsync(peerInfo.Ip, peerInfo.Port, cts.Token);

            var connection = new PeerConnection(client, infoHash, peerId, peerInfo);

            // Perform handshake
            await connection.HandshakeAsync(cancellationToken);

            return connection;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Performs the BitTorrent handshake
    /// </summary>
    private async Task HandshakeAsync(CancellationToken cancellationToken)
    {
        // Send handshake
        var handshake = BuildHandshake();
        await _stream.WriteAsync(handshake, cancellationToken);

        // Receive handshake
        var response = new byte[HandshakeLength];
        var bytesRead = 0;

        while (bytesRead < HandshakeLength)
        {
            var read = await _stream.ReadAsync(
                response.AsMemory(bytesRead, HandshakeLength - bytesRead),
                cancellationToken);

            if (read == 0)
                throw new PeerException("Connection closed during handshake");

            bytesRead += read;
        }

        // Validate handshake
        ValidateHandshake(response);
    }

    private byte[] BuildHandshake()
    {
        var handshake = new byte[HandshakeLength];
        var offset = 0;

        // Protocol name length (1 byte)
        handshake[offset++] = (byte)ProtocolName.Length;

        // Protocol name (19 bytes)
        var protocolBytes = Encoding.ASCII.GetBytes(ProtocolName);
        Buffer.BlockCopy(protocolBytes, 0, handshake, offset, protocolBytes.Length);
        offset += protocolBytes.Length;

        // Reserved bytes (8 bytes) - for extensions
        // Bit 20 from the right: Extension Protocol (BEP 10)
        handshake[offset + 5] = 0x10; // Enable extension protocol
        offset += 8;

        // Info hash (20 bytes)
        Buffer.BlockCopy(_infoHash, 0, handshake, offset, 20);
        offset += 20;

        // Peer ID (20 bytes)
        Buffer.BlockCopy(_peerId, 0, handshake, offset, 20);

        return handshake;
    }

    private void ValidateHandshake(byte[] handshake)
    {
        var offset = 0;

        // Validate protocol name length
        if (handshake[offset++] != ProtocolName.Length)
            throw new PeerException("Invalid protocol name length");

        // Validate protocol name
        var protocolName = Encoding.ASCII.GetString(handshake, offset, ProtocolName.Length);
        if (protocolName != ProtocolName)
            throw new PeerException($"Invalid protocol name: {protocolName}");
        offset += ProtocolName.Length;

        // Extract extensions
        PeerExtensions = new byte[8];
        Buffer.BlockCopy(handshake, offset, PeerExtensions, 0, 8);
        offset += 8;

        // Validate info hash
        var receivedInfoHash = new byte[20];
        Buffer.BlockCopy(handshake, offset, receivedInfoHash, 0, 20);

        if (!_infoHash.SequenceEqual(receivedInfoHash))
            throw new PeerException("Info hash mismatch");
        offset += 20;

        // Extract peer ID
        PeerPeerId = new byte[20];
        Buffer.BlockCopy(handshake, offset, PeerPeerId, 0, 20);
    }

    /// <summary>
    /// Sends a message to the peer
    /// </summary>
    public async Task SendMessageAsync(PeerMessage message, CancellationToken cancellationToken = default)
    {
        var encoded = message.Encode();
        await _stream.WriteAsync(encoded, cancellationToken);
    }

    /// <summary>
    /// Receives a message from the peer
    /// </summary>
    public async Task<PeerMessage?> ReceiveMessageAsync(CancellationToken cancellationToken = default)
    {
        // Read message length (4 bytes)
        var lengthBuffer = new byte[4];
        var bytesRead = 0;

        while (bytesRead < 4)
        {
            var read = await _stream.ReadAsync(
                lengthBuffer.AsMemory(bytesRead, 4 - bytesRead),
                cancellationToken);

            if (read == 0)
                return null; // Connection closed

            bytesRead += read;
        }

        var messageLength = (lengthBuffer[0] << 24) | (lengthBuffer[1] << 16) |
                           (lengthBuffer[2] << 8) | lengthBuffer[3];

        // Keep-alive message
        if (messageLength == 0)
            return new KeepAliveMessage();

        // Read message payload
        var payload = new byte[messageLength];
        bytesRead = 0;

        while (bytesRead < messageLength)
        {
            var read = await _stream.ReadAsync(
                payload.AsMemory(bytesRead, messageLength - bytesRead),
                cancellationToken);

            if (read == 0)
                throw new PeerException("Connection closed while reading message");

            bytesRead += read;
        }

        // Decode message
        var message = PeerMessage.Decode(payload);

        // Update state based on message
        UpdateState(message);

        return message;
    }

    private void UpdateState(PeerMessage message)
    {
        switch (message.Type)
        {
            case PeerMessageType.Choke:
                PeerChoking = true;
                break;
            case PeerMessageType.Unchoke:
                PeerChoking = false;
                break;
            case PeerMessageType.Interested:
                PeerInterested = true;
                break;
            case PeerMessageType.NotInterested:
                PeerInterested = false;
                break;
        }
    }

    /// <summary>
    /// Sets the choking state
    /// </summary>
    public async Task SetChokingAsync(bool choking, CancellationToken cancellationToken = default)
    {
        if (AmChoking != choking)
        {
            AmChoking = choking;
            PeerMessage message = choking ? new ChokeMessage() : new UnchokeMessage();
            await SendMessageAsync(message, cancellationToken);
        }
    }

    /// <summary>
    /// Sets the interested state
    /// </summary>
    public async Task SetInterestedAsync(bool interested, CancellationToken cancellationToken = default)
    {
        if (AmInterested != interested)
        {
            AmInterested = interested;
            PeerMessage message = interested ? new InterestedMessage() : new NotInterestedMessage();
            await SendMessageAsync(message, cancellationToken);
        }
    }

    /// <summary>
    /// Checks if the peer supports extensions (BEP 10)
    /// </summary>
    public bool SupportsExtensions()
    {
        if (PeerExtensions == null || PeerExtensions.Length < 6)
            return false;

        return (PeerExtensions[5] & 0x10) != 0;
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _stream?.Dispose();
            _client?.Dispose();
            _disposed = true;
        }
    }
}

public class PeerException : Exception
{
    public PeerException(string message) : base(message) { }
    public PeerException(string message, Exception innerException) : base(message, innerException) { }
}

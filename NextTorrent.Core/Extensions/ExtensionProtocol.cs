using NextTorrent.Core.Bencode;
using NextTorrent.Core.PeerWire;

namespace NextTorrent.Core.Extensions;

/// <summary>
/// BEP 10 - Extension Protocol
/// Allows peers to exchange information about supported extensions
/// </summary>
public class ExtensionProtocol
{
    private readonly Dictionary<string, byte> _localExtensions = new();
    private readonly Dictionary<byte, string> _remoteExtensions = new();
    private readonly Dictionary<string, byte> _remoteExtensionIds = new();

    public const byte ExtensionMessageId = 20;
    public const byte HandshakeId = 0;

    public ExtensionProtocol()
    {
        // Register supported extensions
        RegisterExtension("ut_metadata", 1);  // BEP 9 - Metadata exchange
        RegisterExtension("ut_pex", 2);        // BEP 11 - Peer Exchange
    }

    /// <summary>
    /// Registers a local extension
    /// </summary>
    private void RegisterExtension(string name, byte id)
    {
        _localExtensions[name] = id;
    }

    /// <summary>
    /// Gets the local extension ID for a given name
    /// </summary>
    public byte? GetLocalExtensionId(string name)
    {
        return _localExtensions.TryGetValue(name, out var id) ? id : null;
    }

    /// <summary>
    /// Gets the remote extension ID for a given name
    /// </summary>
    public byte? GetRemoteExtensionId(string name)
    {
        return _remoteExtensionIds.TryGetValue(name, out var id) ? id : null;
    }

    /// <summary>
    /// Checks if remote peer supports an extension
    /// </summary>
    public bool RemoteSupportsExtension(string name)
    {
        return _remoteExtensionIds.ContainsKey(name);
    }

    /// <summary>
    /// Creates an extension handshake message
    /// </summary>
    public byte[] CreateHandshake(int? metadataSize = null, int? listenPort = null)
    {
        var dict = new BencodeDictionary();

        // Add supported extensions
        var m = new BencodeDictionary();
        foreach (var kvp in _localExtensions)
        {
            m.Add(kvp.Key, new BencodeInteger(kvp.Value));
        }
        dict.Add("m", m);

        // Add metadata size if available
        if (metadataSize.HasValue)
        {
            dict.Add("metadata_size", new BencodeInteger(metadataSize.Value));
        }

        // Add listen port
        if (listenPort.HasValue)
        {
            dict.Add("p", new BencodeInteger(listenPort.Value));
        }

        // Add version
        dict.Add("v", new BencodeString("BitTorrent Client .NET 9"));

        // Add request queue size
        dict.Add("reqq", new BencodeInteger(250));

        var payload = dict.Encode();

        // Build extension message
        using var ms = new MemoryStream();

        // Length
        var length = 2 + payload.Length; // 1 byte for message ID + 1 byte for extension ID + payload
        ms.WriteByte((byte)(length >> 24));
        ms.WriteByte((byte)(length >> 16));
        ms.WriteByte((byte)(length >> 8));
        ms.WriteByte((byte)length);

        // Message ID (20 for extension)
        ms.WriteByte(ExtensionMessageId);

        // Extension ID (0 for handshake)
        ms.WriteByte(HandshakeId);

        // Payload
        ms.Write(payload, 0, payload.Length);

        return ms.ToArray();
    }

    /// <summary>
    /// Parses an extension handshake message
    /// </summary>
    public ExtensionHandshake ParseHandshake(byte[] data)
    {
        if (data.Length < 1)
            throw new InvalidOperationException("Invalid extension handshake");

        // First byte should be 0 (handshake ID)
        if (data[0] != HandshakeId)
            throw new InvalidOperationException("Not an extension handshake");

        // Decode the bencode payload
        var payload = new byte[data.Length - 1];
        Buffer.BlockCopy(data, 1, payload, 0, payload.Length);

        var dict = BencodeDecoder.Decode(payload) as BencodeDictionary
            ?? throw new InvalidOperationException("Extension handshake must be a dictionary");

        var handshake = new ExtensionHandshake();

        // Parse extensions
        if (dict["m"]?.AsDictionary() is { } extensions)
        {
            foreach (var kvp in extensions.Values)
            {
                if (kvp.Value.AsInteger() is { } id)
                {
                    var extensionId = (byte)id.Value;
                    _remoteExtensions[extensionId] = kvp.Key;
                    _remoteExtensionIds[kvp.Key] = extensionId;
                    handshake.Extensions[kvp.Key] = extensionId;
                }
            }
        }

        // Parse metadata size
        if (dict["metadata_size"]?.AsInteger() is { } metadataSize)
        {
            handshake.MetadataSize = (int)metadataSize.Value;
        }

        // Parse listen port
        if (dict["p"]?.AsInteger() is { } port)
        {
            handshake.Port = (int)port.Value;
        }

        // Parse version
        if (dict["v"]?.AsString() is { } version)
        {
            handshake.Version = version.ToUtf8String();
        }

        // Parse request queue size
        if (dict["reqq"]?.AsInteger() is { } reqq)
        {
            handshake.RequestQueueSize = (int)reqq.Value;
        }

        return handshake;
    }
}

/// <summary>
/// Extension handshake information
/// </summary>
public class ExtensionHandshake
{
    public Dictionary<string, byte> Extensions { get; set; } = new();
    public int? MetadataSize { get; set; }
    public int? Port { get; set; }
    public string? Version { get; set; }
    public int? RequestQueueSize { get; set; }
}

/// <summary>
/// Extension message (BEP 10)
/// </summary>
public class ExtensionMessage : PeerMessage
{
    public override PeerMessageType Type => PeerMessageType.Extended;

    public byte ExtensionId { get; set; }
    public byte[] Payload { get; set; } = Array.Empty<byte>();

    public ExtensionMessage() { }

    public ExtensionMessage(byte extensionId, byte[] payload)
    {
        ExtensionId = extensionId;
        Payload = payload;
    }

    public override byte[] Encode()
    {
        var message = new byte[6 + Payload.Length];

        // Length: 2 + payload length
        var length = 2 + Payload.Length;
        message[0] = (byte)(length >> 24);
        message[1] = (byte)(length >> 16);
        message[2] = (byte)(length >> 8);
        message[3] = (byte)length;

        // Message ID: 20
        message[4] = ExtensionProtocol.ExtensionMessageId;

        // Extension ID
        message[5] = ExtensionId;

        // Payload
        if (Payload.Length > 0)
        {
            Buffer.BlockCopy(Payload, 0, message, 6, Payload.Length);
        }

        return message;
    }

    public new static ExtensionMessage Decode(byte[] data)
    {
        if (data.Length < 2)
            throw new InvalidOperationException("Invalid extension message length");

        var extensionId = data[1];
        var payload = new byte[data.Length - 2];

        if (payload.Length > 0)
        {
            Buffer.BlockCopy(data, 2, payload, 0, payload.Length);
        }

        return new ExtensionMessage(extensionId, payload);
    }
}

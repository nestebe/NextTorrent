using NextTorrent.Core.Extensions;

namespace NextTorrent.Core.PeerWire;

/// <summary>
/// Base class for all peer wire protocol messages
/// </summary>
public abstract class PeerMessage
{
    public abstract PeerMessageType Type { get; }

    /// <summary>
    /// Encodes the message to bytes
    /// </summary>
    public abstract byte[] Encode();

    /// <summary>
    /// Decodes a message from bytes
    /// </summary>
    public static PeerMessage Decode(byte[] data)
    {
        if (data.Length == 0)
            return new KeepAliveMessage();

        var messageId = (PeerMessageType)data[0];

        return messageId switch
        {
            PeerMessageType.Choke => new ChokeMessage(),
            PeerMessageType.Unchoke => new UnchokeMessage(),
            PeerMessageType.Interested => new InterestedMessage(),
            PeerMessageType.NotInterested => new NotInterestedMessage(),
            PeerMessageType.Have => HaveMessage.Decode(data),
            PeerMessageType.Bitfield => BitfieldMessage.Decode(data),
            PeerMessageType.Request => RequestMessage.Decode(data),
            PeerMessageType.Piece => PieceMessage.Decode(data),
            PeerMessageType.Cancel => CancelMessage.Decode(data),
            PeerMessageType.Port => PortMessage.Decode(data),
            PeerMessageType.Extended => ExtensionMessage.Decode(data),
            _ => throw new InvalidOperationException($"Unknown message type: {messageId}")
        };
    }
}

/// <summary>
/// Keep-alive message (no payload)
/// </summary>
public class KeepAliveMessage : PeerMessage
{
    public override PeerMessageType Type => PeerMessageType.KeepAlive;

    public override byte[] Encode()
    {
        return new byte[4]; // length = 0
    }
}

/// <summary>
/// Choke message
/// </summary>
public class ChokeMessage : PeerMessage
{
    public override PeerMessageType Type => PeerMessageType.Choke;

    public override byte[] Encode()
    {
        return new byte[] { 0, 0, 0, 1, 0 };
    }
}

/// <summary>
/// Unchoke message
/// </summary>
public class UnchokeMessage : PeerMessage
{
    public override PeerMessageType Type => PeerMessageType.Unchoke;

    public override byte[] Encode()
    {
        return new byte[] { 0, 0, 0, 1, 1 };
    }
}

/// <summary>
/// Interested message
/// </summary>
public class InterestedMessage : PeerMessage
{
    public override PeerMessageType Type => PeerMessageType.Interested;

    public override byte[] Encode()
    {
        return new byte[] { 0, 0, 0, 1, 2 };
    }
}

/// <summary>
/// Not interested message
/// </summary>
public class NotInterestedMessage : PeerMessage
{
    public override PeerMessageType Type => PeerMessageType.NotInterested;

    public override byte[] Encode()
    {
        return new byte[] { 0, 0, 0, 1, 3 };
    }
}

/// <summary>
/// Have message (announces that a peer has a piece)
/// </summary>
public class HaveMessage : PeerMessage
{
    public override PeerMessageType Type => PeerMessageType.Have;

    public int PieceIndex { get; set; }

    public HaveMessage() { }

    public HaveMessage(int pieceIndex)
    {
        PieceIndex = pieceIndex;
    }

    public override byte[] Encode()
    {
        var message = new byte[9];

        // Length: 5 (1 byte ID + 4 bytes payload)
        message[0] = 0;
        message[1] = 0;
        message[2] = 0;
        message[3] = 5;

        // Message ID: 4
        message[4] = 4;

        // Piece index
        message[5] = (byte)(PieceIndex >> 24);
        message[6] = (byte)(PieceIndex >> 16);
        message[7] = (byte)(PieceIndex >> 8);
        message[8] = (byte)PieceIndex;

        return message;
    }

    public new static HaveMessage Decode(byte[] data)
    {
        if (data.Length < 5)
            throw new InvalidOperationException("Invalid Have message length");

        var pieceIndex = (data[1] << 24) | (data[2] << 16) | (data[3] << 8) | data[4];
        return new HaveMessage(pieceIndex);
    }
}

/// <summary>
/// Bitfield message (sent after handshake to indicate which pieces the peer has)
/// </summary>
public class BitfieldMessage : PeerMessage
{
    public override PeerMessageType Type => PeerMessageType.Bitfield;

    public byte[] Bitfield { get; set; } = Array.Empty<byte>();

    public BitfieldMessage() { }

    public BitfieldMessage(byte[] bitfield)
    {
        Bitfield = bitfield;
    }

    public override byte[] Encode()
    {
        var message = new byte[5 + Bitfield.Length];

        // Length: 1 + bitfield length
        var length = 1 + Bitfield.Length;
        message[0] = (byte)(length >> 24);
        message[1] = (byte)(length >> 16);
        message[2] = (byte)(length >> 8);
        message[3] = (byte)length;

        // Message ID: 5
        message[4] = 5;

        // Bitfield
        Buffer.BlockCopy(Bitfield, 0, message, 5, Bitfield.Length);

        return message;
    }

    public new static BitfieldMessage Decode(byte[] data)
    {
        if (data.Length < 2)
            throw new InvalidOperationException("Invalid Bitfield message length");

        var bitfield = new byte[data.Length - 1];
        Buffer.BlockCopy(data, 1, bitfield, 0, bitfield.Length);

        return new BitfieldMessage(bitfield);
    }

    /// <summary>
    /// Checks if a specific piece is available
    /// </summary>
    public bool HasPiece(int pieceIndex)
    {
        var byteIndex = pieceIndex / 8;
        var bitIndex = 7 - (pieceIndex % 8);

        if (byteIndex >= Bitfield.Length)
            return false;

        return (Bitfield[byteIndex] & (1 << bitIndex)) != 0;
    }
}

/// <summary>
/// Request message (requests a block of data)
/// </summary>
public class RequestMessage : PeerMessage
{
    public override PeerMessageType Type => PeerMessageType.Request;

    public int Index { get; set; }
    public int Begin { get; set; }
    public int Length { get; set; }

    public RequestMessage() { }

    public RequestMessage(int index, int begin, int length)
    {
        Index = index;
        Begin = begin;
        Length = length;
    }

    public override byte[] Encode()
    {
        var message = new byte[17];

        // Length: 13
        message[0] = 0;
        message[1] = 0;
        message[2] = 0;
        message[3] = 13;

        // Message ID: 6
        message[4] = 6;

        // Index
        message[5] = (byte)(Index >> 24);
        message[6] = (byte)(Index >> 16);
        message[7] = (byte)(Index >> 8);
        message[8] = (byte)Index;

        // Begin
        message[9] = (byte)(Begin >> 24);
        message[10] = (byte)(Begin >> 16);
        message[11] = (byte)(Begin >> 8);
        message[12] = (byte)Begin;

        // Length
        message[13] = (byte)(Length >> 24);
        message[14] = (byte)(Length >> 16);
        message[15] = (byte)(Length >> 8);
        message[16] = (byte)Length;

        return message;
    }

    public new static RequestMessage Decode(byte[] data)
    {
        if (data.Length < 13)
            throw new InvalidOperationException("Invalid Request message length");

        var index = (data[1] << 24) | (data[2] << 16) | (data[3] << 8) | data[4];
        var begin = (data[5] << 24) | (data[6] << 16) | (data[7] << 8) | data[8];
        var length = (data[9] << 24) | (data[10] << 16) | (data[11] << 8) | data[12];

        return new RequestMessage(index, begin, length);
    }
}

/// <summary>
/// Piece message (delivers a block of data)
/// </summary>
public class PieceMessage : PeerMessage
{
    public override PeerMessageType Type => PeerMessageType.Piece;

    public int Index { get; set; }
    public int Begin { get; set; }
    public byte[] Block { get; set; } = Array.Empty<byte>();

    public PieceMessage() { }

    public PieceMessage(int index, int begin, byte[] block)
    {
        Index = index;
        Begin = begin;
        Block = block;
    }

    public override byte[] Encode()
    {
        var message = new byte[13 + Block.Length];

        // Length: 9 + block length
        var length = 9 + Block.Length;
        message[0] = (byte)(length >> 24);
        message[1] = (byte)(length >> 16);
        message[2] = (byte)(length >> 8);
        message[3] = (byte)length;

        // Message ID: 7
        message[4] = 7;

        // Index
        message[5] = (byte)(Index >> 24);
        message[6] = (byte)(Index >> 16);
        message[7] = (byte)(Index >> 8);
        message[8] = (byte)Index;

        // Begin
        message[9] = (byte)(Begin >> 24);
        message[10] = (byte)(Begin >> 16);
        message[11] = (byte)(Begin >> 8);
        message[12] = (byte)Begin;

        // Block
        Buffer.BlockCopy(Block, 0, message, 13, Block.Length);

        return message;
    }

    public new static PieceMessage Decode(byte[] data)
    {
        if (data.Length < 9)
            throw new InvalidOperationException("Invalid Piece message length");

        var index = (data[1] << 24) | (data[2] << 16) | (data[3] << 8) | data[4];
        var begin = (data[5] << 24) | (data[6] << 16) | (data[7] << 8) | data[8];

        var block = new byte[data.Length - 9];
        Buffer.BlockCopy(data, 9, block, 0, block.Length);

        return new PieceMessage(index, begin, block);
    }
}

/// <summary>
/// Cancel message (cancels a block request)
/// </summary>
public class CancelMessage : PeerMessage
{
    public override PeerMessageType Type => PeerMessageType.Cancel;

    public int Index { get; set; }
    public int Begin { get; set; }
    public int Length { get; set; }

    public CancelMessage() { }

    public CancelMessage(int index, int begin, int length)
    {
        Index = index;
        Begin = begin;
        Length = length;
    }

    public override byte[] Encode()
    {
        var message = new byte[17];

        // Length: 13
        message[0] = 0;
        message[1] = 0;
        message[2] = 0;
        message[3] = 13;

        // Message ID: 8
        message[4] = 8;

        // Index
        message[5] = (byte)(Index >> 24);
        message[6] = (byte)(Index >> 16);
        message[7] = (byte)(Index >> 8);
        message[8] = (byte)Index;

        // Begin
        message[9] = (byte)(Begin >> 24);
        message[10] = (byte)(Begin >> 16);
        message[11] = (byte)(Begin >> 8);
        message[12] = (byte)Begin;

        // Length
        message[13] = (byte)(Length >> 24);
        message[14] = (byte)(Length >> 16);
        message[15] = (byte)(Length >> 8);
        message[16] = (byte)Length;

        return message;
    }

    public new static CancelMessage Decode(byte[] data)
    {
        if (data.Length < 13)
            throw new InvalidOperationException("Invalid Cancel message length");

        var index = (data[1] << 24) | (data[2] << 16) | (data[3] << 8) | data[4];
        var begin = (data[5] << 24) | (data[6] << 16) | (data[7] << 8) | data[8];
        var length = (data[9] << 24) | (data[10] << 16) | (data[11] << 8) | data[12];

        return new CancelMessage(index, begin, length);
    }
}

/// <summary>
/// Port message (for DHT support)
/// </summary>
public class PortMessage : PeerMessage
{
    public override PeerMessageType Type => PeerMessageType.Port;

    public ushort Port { get; set; }

    public PortMessage() { }

    public PortMessage(ushort port)
    {
        Port = port;
    }

    public override byte[] Encode()
    {
        var message = new byte[7];

        // Length: 3
        message[0] = 0;
        message[1] = 0;
        message[2] = 0;
        message[3] = 3;

        // Message ID: 9
        message[4] = 9;

        // Port
        message[5] = (byte)(Port >> 8);
        message[6] = (byte)Port;

        return message;
    }

    public new static PortMessage Decode(byte[] data)
    {
        if (data.Length < 3)
            throw new InvalidOperationException("Invalid Port message length");

        var port = (ushort)((data[1] << 8) | data[2]);
        return new PortMessage(port);
    }
}

public enum PeerMessageType : byte
{
    KeepAlive = 255, // Special case
    Choke = 0,
    Unchoke = 1,
    Interested = 2,
    NotInterested = 3,
    Have = 4,
    Bitfield = 5,
    Request = 6,
    Piece = 7,
    Cancel = 8,
    Port = 9,
    Extended = 20 // BEP 10
}

using System.Buffers.Binary;

namespace NextTorrent.Core.Utp;

/// <summary>
/// BEP 29 - µTP (Micro Transport Protocol) packet types
/// </summary>
public enum UtpPacketType : byte
{
    ST_DATA = 0,    // Data packet
    ST_FIN = 1,     // Finish connection
    ST_STATE = 2,   // State packet (ACK without data)
    ST_RESET = 3,   // Reset connection
    ST_SYN = 4      // Synchronize (connection establishment)
}

/// <summary>
/// BEP 29 - µTP packet header (20 bytes)
/// </summary>
public class UtpPacketHeader
{
    public const int HeaderSize = 20;
    public const byte Version = 1;

    // Header fields
    public UtpPacketType Type { get; set; }
    public byte Extension { get; set; }
    public ushort ConnectionId { get; set; }
    public uint TimestampMicroseconds { get; set; }
    public uint TimestampDifferenceMicroseconds { get; set; }
    public uint WindowSize { get; set; }
    public ushort SequenceNumber { get; set; }
    public ushort AckNumber { get; set; }

    /// <summary>
    /// Encodes the header to bytes
    /// </summary>
    public byte[] ToBytes()
    {
        var buffer = new byte[HeaderSize];
        var span = buffer.AsSpan();

        // Byte 0: version (4 bits) | type (4 bits)
        buffer[0] = (byte)((Version << 4) | (byte)Type);

        // Byte 1: extension
        buffer[1] = Extension;

        // Bytes 2-3: connection_id
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(2, 2), ConnectionId);

        // Bytes 4-7: timestamp_microseconds
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(4, 4), TimestampMicroseconds);

        // Bytes 8-11: timestamp_difference_microseconds
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(8, 4), TimestampDifferenceMicroseconds);

        // Bytes 12-15: wnd_size
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(12, 4), WindowSize);

        // Bytes 16-17: seq_nr
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(16, 2), SequenceNumber);

        // Bytes 18-19: ack_nr
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(18, 2), AckNumber);

        return buffer;
    }

    /// <summary>
    /// Parses a header from bytes
    /// </summary>
    public static UtpPacketHeader FromBytes(byte[] data)
    {
        if (data.Length < HeaderSize)
            throw new ArgumentException($"Data too short for µTP header: {data.Length} bytes");

        var span = data.AsSpan();

        var header = new UtpPacketHeader
        {
            Type = (UtpPacketType)(data[0] & 0x0F),
            Extension = data[1],
            ConnectionId = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(2, 2)),
            TimestampMicroseconds = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(4, 4)),
            TimestampDifferenceMicroseconds = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(8, 4)),
            WindowSize = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(12, 4)),
            SequenceNumber = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(16, 2)),
            AckNumber = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(18, 2))
        };

        var version = (byte)((data[0] >> 4) & 0x0F);
        if (version != Version)
            throw new InvalidOperationException($"Unsupported µTP version: {version}");

        return header;
    }
}

/// <summary>
/// BEP 29 - Complete µTP packet (header + payload)
/// </summary>
public class UtpPacket
{
    public UtpPacketHeader Header { get; set; } = new();
    public byte[] Payload { get; set; } = Array.Empty<byte>();

    /// <summary>
    /// Encodes the complete packet to bytes
    /// </summary>
    public byte[] ToBytes()
    {
        var headerBytes = Header.ToBytes();
        var packet = new byte[headerBytes.Length + Payload.Length];

        Buffer.BlockCopy(headerBytes, 0, packet, 0, headerBytes.Length);
        if (Payload.Length > 0)
        {
            Buffer.BlockCopy(Payload, 0, packet, headerBytes.Length, Payload.Length);
        }

        return packet;
    }

    /// <summary>
    /// Parses a complete packet from bytes
    /// </summary>
    public static UtpPacket FromBytes(byte[] data)
    {
        var header = UtpPacketHeader.FromBytes(data);
        var packet = new UtpPacket
        {
            Header = header
        };

        if (data.Length > UtpPacketHeader.HeaderSize)
        {
            var payloadSize = data.Length - UtpPacketHeader.HeaderSize;
            packet.Payload = new byte[payloadSize];
            Buffer.BlockCopy(data, UtpPacketHeader.HeaderSize, packet.Payload, 0, payloadSize);
        }

        return packet;
    }

    /// <summary>
    /// Creates a SYN packet for connection establishment
    /// </summary>
    public static UtpPacket CreateSyn(ushort connectionId, ushort sequenceNumber)
    {
        return new UtpPacket
        {
            Header = new UtpPacketHeader
            {
                Type = UtpPacketType.ST_SYN,
                ConnectionId = connectionId,
                SequenceNumber = sequenceNumber,
                TimestampMicroseconds = GetMicrosecondTimestamp(),
                WindowSize = 1048576 // 1 MB default window
            }
        };
    }

    /// <summary>
    /// Creates a STATE packet (ACK)
    /// </summary>
    public static UtpPacket CreateState(ushort connectionId, ushort sequenceNumber, ushort ackNumber, uint timestampDiff)
    {
        return new UtpPacket
        {
            Header = new UtpPacketHeader
            {
                Type = UtpPacketType.ST_STATE,
                ConnectionId = connectionId,
                SequenceNumber = sequenceNumber,
                AckNumber = ackNumber,
                TimestampMicroseconds = GetMicrosecondTimestamp(),
                TimestampDifferenceMicroseconds = timestampDiff,
                WindowSize = 1048576
            }
        };
    }

    /// <summary>
    /// Creates a DATA packet
    /// </summary>
    public static UtpPacket CreateData(ushort connectionId, ushort sequenceNumber, ushort ackNumber, byte[] data)
    {
        return new UtpPacket
        {
            Header = new UtpPacketHeader
            {
                Type = UtpPacketType.ST_DATA,
                ConnectionId = connectionId,
                SequenceNumber = sequenceNumber,
                AckNumber = ackNumber,
                TimestampMicroseconds = GetMicrosecondTimestamp(),
                WindowSize = 1048576
            },
            Payload = data
        };
    }

    /// <summary>
    /// Creates a FIN packet to close connection
    /// </summary>
    public static UtpPacket CreateFin(ushort connectionId, ushort sequenceNumber, ushort ackNumber)
    {
        return new UtpPacket
        {
            Header = new UtpPacketHeader
            {
                Type = UtpPacketType.ST_FIN,
                ConnectionId = connectionId,
                SequenceNumber = sequenceNumber,
                AckNumber = ackNumber,
                TimestampMicroseconds = GetMicrosecondTimestamp()
            }
        };
    }

    /// <summary>
    /// Gets current timestamp in microseconds
    /// </summary>
    private static uint GetMicrosecondTimestamp()
    {
        return (uint)(DateTimeOffset.UtcNow.Ticks / 10); // Ticks to microseconds
    }
}

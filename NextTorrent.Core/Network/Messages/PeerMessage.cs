using System;
using System.IO;

namespace NextTorrent.Core.Network.Messages
{
    /// <summary>
    /// Base class for all peer wire protocol messages
    /// </summary>
    public abstract class PeerMessage
    {
        public abstract byte MessageId { get; }

        public abstract byte[] Encode();

        public static PeerMessage? Decode(byte[] buffer)
        {
            if (buffer.Length == 0)
                return new KeepAliveMessage();

            var messageId = buffer[0];
            var payload = buffer.AsSpan(1);

            return messageId switch
            {
                0 => new ChokeMessage(),
                1 => new UnchokeMessage(),
                2 => new InterestedMessage(),
                3 => new NotInterestedMessage(),
                4 => HaveMessage.Decode(payload),
                5 => BitfieldMessage.Decode(payload),
                6 => RequestMessage.Decode(payload),
                7 => PieceMessage.Decode(payload),
                8 => CancelMessage.Decode(payload),
                _ => null
            };
        }
    }

    public class KeepAliveMessage : PeerMessage
    {
        public override byte MessageId => throw new InvalidOperationException("Keep-alive has no ID");

        public override byte[] Encode()
        {
            return new byte[4]; // Length = 0
        }
    }

    public class ChokeMessage : PeerMessage
    {
        public override byte MessageId => 0;

        public override byte[] Encode()
        {
            return new byte[] { 0, 0, 0, 1, MessageId };
        }
    }

    public class UnchokeMessage : PeerMessage
    {
        public override byte MessageId => 1;

        public override byte[] Encode()
        {
            return new byte[] { 0, 0, 0, 1, MessageId };
        }
    }

    public class InterestedMessage : PeerMessage
    {
        public override byte MessageId => 2;

        public override byte[] Encode()
        {
            return new byte[] { 0, 0, 0, 1, MessageId };
        }
    }

    public class NotInterestedMessage : PeerMessage
    {
        public override byte MessageId => 3;

        public override byte[] Encode()
        {
            return new byte[] { 0, 0, 0, 1, MessageId };
        }
    }

    public class HaveMessage : PeerMessage
    {
        public override byte MessageId => 4;
        public int PieceIndex { get; set; }

        public override byte[] Encode()
        {
            var buffer = new byte[9];
            buffer[0] = 0;
            buffer[1] = 0;
            buffer[2] = 0;
            buffer[3] = 5; // Length
            buffer[4] = MessageId;

            // Big-endian piece index
            buffer[5] = (byte)(PieceIndex >> 24);
            buffer[6] = (byte)(PieceIndex >> 16);
            buffer[7] = (byte)(PieceIndex >> 8);
            buffer[8] = (byte)PieceIndex;

            return buffer;
        }

        public static HaveMessage Decode(ReadOnlySpan<byte> payload)
        {
            var pieceIndex = (payload[0] << 24) | (payload[1] << 16) | (payload[2] << 8) | payload[3];
            return new HaveMessage { PieceIndex = pieceIndex };
        }
    }

    public class BitfieldMessage : PeerMessage
    {
        public override byte MessageId => 5;
        public byte[] Bitfield { get; set; } = Array.Empty<byte>();

        public override byte[] Encode()
        {
            var length = 1 + Bitfield.Length;
            var buffer = new byte[4 + length];

            buffer[0] = (byte)(length >> 24);
            buffer[1] = (byte)(length >> 16);
            buffer[2] = (byte)(length >> 8);
            buffer[3] = (byte)length;
            buffer[4] = MessageId;

            Array.Copy(Bitfield, 0, buffer, 5, Bitfield.Length);
            return buffer;
        }

        public static BitfieldMessage Decode(ReadOnlySpan<byte> payload)
        {
            return new BitfieldMessage { Bitfield = payload.ToArray() };
        }
    }

    public class RequestMessage : PeerMessage
    {
        public override byte MessageId => 6;
        public int PieceIndex { get; set; }
        public int Offset { get; set; }
        public int Length { get; set; }

        public override byte[] Encode()
        {
            var buffer = new byte[17];
            buffer[0] = 0;
            buffer[1] = 0;
            buffer[2] = 0;
            buffer[3] = 13; // Length
            buffer[4] = MessageId;

            WriteInt32(buffer, 5, PieceIndex);
            WriteInt32(buffer, 9, Offset);
            WriteInt32(buffer, 13, Length);

            return buffer;
        }

        public static RequestMessage Decode(ReadOnlySpan<byte> payload)
        {
            return new RequestMessage
            {
                PieceIndex = ReadInt32(payload, 0),
                Offset = ReadInt32(payload, 4),
                Length = ReadInt32(payload, 8)
            };
        }

        private static void WriteInt32(byte[] buffer, int offset, int value)
        {
            buffer[offset] = (byte)(value >> 24);
            buffer[offset + 1] = (byte)(value >> 16);
            buffer[offset + 2] = (byte)(value >> 8);
            buffer[offset + 3] = (byte)value;
        }

        private static int ReadInt32(ReadOnlySpan<byte> buffer, int offset)
        {
            return (buffer[offset] << 24) | (buffer[offset + 1] << 16) |
                   (buffer[offset + 2] << 8) | buffer[offset + 3];
        }
    }

    public class PieceMessage : PeerMessage
    {
        public override byte MessageId => 7;
        public int PieceIndex { get; set; }
        public int Offset { get; set; }
        public byte[] Data { get; set; } = Array.Empty<byte>();

        public override byte[] Encode()
        {
            var length = 9 + Data.Length;
            var buffer = new byte[4 + length];

            WriteInt32(buffer, 0, length);
            buffer[4] = MessageId;
            WriteInt32(buffer, 5, PieceIndex);
            WriteInt32(buffer, 9, Offset);
            Array.Copy(Data, 0, buffer, 13, Data.Length);

            return buffer;
        }

        public static PieceMessage Decode(ReadOnlySpan<byte> payload)
        {
            return new PieceMessage
            {
                PieceIndex = ReadInt32(payload, 0),
                Offset = ReadInt32(payload, 4),
                Data = payload.Slice(8).ToArray()
            };
        }

        private static void WriteInt32(byte[] buffer, int offset, int value)
        {
            buffer[offset] = (byte)(value >> 24);
            buffer[offset + 1] = (byte)(value >> 16);
            buffer[offset + 2] = (byte)(value >> 8);
            buffer[offset + 3] = (byte)value;
        }

        private static int ReadInt32(ReadOnlySpan<byte> buffer, int offset)
        {
            return (buffer[offset] << 24) | (buffer[offset + 1] << 16) |
                   (buffer[offset + 2] << 8) | buffer[offset + 3];
        }
    }

    public class CancelMessage : PeerMessage
    {
        public override byte MessageId => 8;
        public int PieceIndex { get; set; }
        public int Offset { get; set; }
        public int Length { get; set; }

        public override byte[] Encode()
        {
            var buffer = new byte[17];
            buffer[0] = 0;
            buffer[1] = 0;
            buffer[2] = 0;
            buffer[3] = 13;
            buffer[4] = MessageId;

            WriteInt32(buffer, 5, PieceIndex);
            WriteInt32(buffer, 9, Offset);
            WriteInt32(buffer, 13, Length);

            return buffer;
        }

        public static CancelMessage Decode(ReadOnlySpan<byte> payload)
        {
            return new CancelMessage
            {
                PieceIndex = ReadInt32(payload, 0),
                Offset = ReadInt32(payload, 4),
                Length = ReadInt32(payload, 8)
            };
        }

        private static void WriteInt32(byte[] buffer, int offset, int value)
        {
            buffer[offset] = (byte)(value >> 24);
            buffer[offset + 1] = (byte)(value >> 16);
            buffer[offset + 2] = (byte)(value >> 8);
            buffer[offset + 3] = (byte)value;
        }

        private static int ReadInt32(ReadOnlySpan<byte> buffer, int offset)
        {
            return (buffer[offset] << 24) | (buffer[offset + 1] << 16) |
                   (buffer[offset + 2] << 8) | buffer[offset + 3];
        }
    }
}

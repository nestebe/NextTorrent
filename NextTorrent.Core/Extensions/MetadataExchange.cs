using NextTorrent.Core.Bencode;

namespace NextTorrent.Core.Extensions;

/// <summary>
/// BEP 9 - Extension for Peers to Send Metadata Files (ut_metadata)
/// Allows downloading torrent metadata from peers when you only have the info_hash
/// </summary>
public class MetadataExchange
{
    public const string ExtensionName = "ut_metadata";
    private const int MetadataPieceSize = 16384; // 16 KB

    /// <summary>
    /// Message types for metadata exchange
    /// </summary>
    public enum MessageType
    {
        Request = 0,
        Data = 1,
        Reject = 2
    }

    /// <summary>
    /// Creates a metadata request message
    /// </summary>
    public static byte[] CreateRequestMessage(int piece)
    {
        var dict = new BencodeDictionary();
        dict.Add("msg_type", new BencodeInteger((int)MessageType.Request));
        dict.Add("piece", new BencodeInteger(piece));
        return dict.Encode();
    }

    /// <summary>
    /// Creates a metadata data message
    /// </summary>
    public static byte[] CreateDataMessage(int piece, int totalSize, byte[] data)
    {
        var dict = new BencodeDictionary();
        dict.Add("msg_type", new BencodeInteger((int)MessageType.Data));
        dict.Add("piece", new BencodeInteger(piece));
        dict.Add("total_size", new BencodeInteger(totalSize));

        var encodedDict = dict.Encode();

        // Append the actual metadata piece data
        var result = new byte[encodedDict.Length + data.Length];
        Buffer.BlockCopy(encodedDict, 0, result, 0, encodedDict.Length);
        Buffer.BlockCopy(data, 0, result, encodedDict.Length, data.Length);

        return result;
    }

    /// <summary>
    /// Creates a metadata reject message
    /// </summary>
    public static byte[] CreateRejectMessage(int piece)
    {
        var dict = new BencodeDictionary();
        dict.Add("msg_type", new BencodeInteger((int)MessageType.Reject));
        dict.Add("piece", new BencodeInteger(piece));
        return dict.Encode();
    }

    /// <summary>
    /// Parses a metadata message
    /// </summary>
    public static MetadataMessage ParseMessage(byte[] data)
    {
        // Find the end of the bencoded dictionary
        int dictEnd = FindBencodeDictionaryEnd(data);

        var dict = BencodeDecoder.Decode(data.AsSpan(0, dictEnd).ToArray()) as BencodeDictionary
            ?? throw new InvalidOperationException("Metadata message must start with a dictionary");

        var message = new MetadataMessage();

        // Parse message type
        if (dict["msg_type"]?.AsInteger() is { } msgType)
        {
            message.MessageType = (MessageType)msgType.Value;
        }
        else
        {
            throw new InvalidOperationException("Metadata message must contain 'msg_type'");
        }

        // Parse piece
        if (dict["piece"]?.AsInteger() is { } piece)
        {
            message.Piece = (int)piece.Value;
        }
        else
        {
            throw new InvalidOperationException("Metadata message must contain 'piece'");
        }

        // Parse total_size (for data messages)
        if (dict["total_size"]?.AsInteger() is { } totalSize)
        {
            message.TotalSize = (int)totalSize.Value;
        }

        // Extract data (for data messages)
        if (message.MessageType == MessageType.Data && dictEnd < data.Length)
        {
            var dataLength = data.Length - dictEnd;
            message.Data = new byte[dataLength];
            Buffer.BlockCopy(data, dictEnd, message.Data, 0, dataLength);
        }

        return message;
    }

    /// <summary>
    /// Calculates the number of metadata pieces needed for a given metadata size
    /// </summary>
    public static int CalculatePieceCount(int metadataSize)
    {
        return (metadataSize + MetadataPieceSize - 1) / MetadataPieceSize;
    }

    /// <summary>
    /// Gets a metadata piece from the complete metadata
    /// </summary>
    public static byte[] GetMetadataPiece(byte[] metadata, int piece)
    {
        var offset = piece * MetadataPieceSize;
        var length = Math.Min(MetadataPieceSize, metadata.Length - offset);

        if (offset >= metadata.Length || length <= 0)
            throw new ArgumentOutOfRangeException(nameof(piece));

        var pieceData = new byte[length];
        Buffer.BlockCopy(metadata, offset, pieceData, 0, length);
        return pieceData;
    }

    /// <summary>
    /// Assembles metadata pieces into complete metadata
    /// </summary>
    public static byte[]? AssembleMetadata(Dictionary<int, byte[]> pieces, int totalSize)
    {
        var pieceCount = CalculatePieceCount(totalSize);

        // Check if we have all pieces
        if (pieces.Count != pieceCount)
            return null;

        for (int i = 0; i < pieceCount; i++)
        {
            if (!pieces.ContainsKey(i))
                return null;
        }

        // Assemble the metadata
        var metadata = new byte[totalSize];
        var offset = 0;

        for (int i = 0; i < pieceCount; i++)
        {
            var piece = pieces[i];
            Buffer.BlockCopy(piece, 0, metadata, offset, piece.Length);
            offset += piece.Length;
        }

        return metadata;
    }

    /// <summary>
    /// Finds the end of a bencoded dictionary in a byte array
    /// </summary>
    private static int FindBencodeDictionaryEnd(byte[] data)
    {
        if (data.Length == 0 || data[0] != (byte)'d')
            throw new InvalidOperationException("Data must start with 'd' (dictionary)");

        int depth = 0;
        int i = 0;

        while (i < data.Length)
        {
            byte c = data[i];

            if (c == (byte)'d' || c == (byte)'l')
            {
                depth++;
            }
            else if (c == (byte)'e')
            {
                depth--;
                if (depth == 0)
                    return i + 1;
            }
            else if (c >= (byte)'0' && c <= (byte)'9')
            {
                // String - find length
                int colonIndex = i;
                while (colonIndex < data.Length && data[colonIndex] != (byte)':')
                    colonIndex++;

                if (colonIndex >= data.Length)
                    throw new InvalidOperationException("Invalid bencode string");

                var lengthStr = System.Text.Encoding.ASCII.GetString(data, i, colonIndex - i);
                var length = int.Parse(lengthStr);

                i = colonIndex + 1 + length;
                continue;
            }
            else if (c == (byte)'i')
            {
                // Integer - skip to 'e'
                while (i < data.Length && data[i] != (byte)'e')
                    i++;
            }

            i++;
        }

        throw new InvalidOperationException("Could not find end of bencoded dictionary");
    }
}

/// <summary>
/// Represents a parsed metadata message
/// </summary>
public class MetadataMessage
{
    public MetadataExchange.MessageType MessageType { get; set; }
    public int Piece { get; set; }
    public int? TotalSize { get; set; }
    public byte[]? Data { get; set; }
}

/// <summary>
/// Manages metadata download state
/// </summary>
public class MetadataDownloader
{
    private readonly Dictionary<int, byte[]> _pieces = new();
    private int? _totalSize;
    private readonly object _lock = new();

    public bool IsComplete => _totalSize.HasValue && _pieces.Count == MetadataExchange.CalculatePieceCount(_totalSize.Value);
    public int? TotalSize => _totalSize;
    public int PiecesReceived => _pieces.Count;

    /// <summary>
    /// Adds a metadata piece
    /// </summary>
    public bool AddPiece(int piece, byte[] data, int totalSize)
    {
        lock (_lock)
        {
            if (!_totalSize.HasValue)
            {
                _totalSize = totalSize;
            }
            else if (_totalSize.Value != totalSize)
            {
                // Size mismatch - reject
                return false;
            }

            if (!_pieces.ContainsKey(piece))
            {
                _pieces[piece] = data;
                return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Gets the next piece to request
    /// </summary>
    public int? GetNextPieceToRequest()
    {
        lock (_lock)
        {
            if (!_totalSize.HasValue)
                return 0; // Request first piece to get total size

            var pieceCount = MetadataExchange.CalculatePieceCount(_totalSize.Value);

            for (int i = 0; i < pieceCount; i++)
            {
                if (!_pieces.ContainsKey(i))
                    return i;
            }

            return null;
        }
    }

    /// <summary>
    /// Assembles the complete metadata if all pieces are received
    /// </summary>
    public byte[]? GetCompleteMetadata()
    {
        lock (_lock)
        {
            if (!_totalSize.HasValue || !IsComplete)
                return null;

            return MetadataExchange.AssembleMetadata(_pieces, _totalSize.Value);
        }
    }
}

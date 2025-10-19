using NextTorrent.Core.Bencode;

namespace NextTorrent.Core.Models;

/// <summary>
/// Represents the info dictionary in a torrent file
/// </summary>
public class TorrentInfo
{
    /// <summary>
    /// Suggested name to save the file/directory as
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Number of bytes in each piece
    /// </summary>
    public long PieceLength { get; set; }

    /// <summary>
    /// SHA1 hash values for each piece (20 bytes per piece)
    /// </summary>
    public byte[] Pieces { get; set; } = Array.Empty<byte>();

    /// <summary>
    /// If true, this is a single file torrent
    /// </summary>
    public bool IsSingleFile { get; set; }

    /// <summary>
    /// Length of the file (single file mode only)
    /// </summary>
    public long? Length { get; set; }

    /// <summary>
    /// MD5 hash of the file (single file mode only, optional)
    /// </summary>
    public string? Md5Sum { get; set; }

    /// <summary>
    /// List of files (multi-file mode only)
    /// </summary>
    public List<TorrentFileInfo>? Files { get; set; }

    /// <summary>
    /// If true, the client should not announce its presence to get other peers
    /// </summary>
    public bool? Private { get; set; }

    /// <summary>
    /// Gets the total size of all files
    /// </summary>
    public long TotalSize
    {
        get
        {
            if (IsSingleFile)
                return Length ?? 0;

            return Files?.Sum(f => f.Length) ?? 0;
        }
    }

    /// <summary>
    /// Parses a TorrentInfo from a Bencode dictionary
    /// </summary>
    public static TorrentInfo Parse(BencodeDictionary dict)
    {
        var info = new TorrentInfo();

        // Parse name
        if (dict["name"]?.AsString() is { } name)
        {
            info.Name = name.ToUtf8String();
        }
        else
        {
            throw new InvalidOperationException("Info dictionary must contain 'name'");
        }

        // Parse piece length
        if (dict["piece length"]?.AsInteger() is { } pieceLength)
        {
            info.PieceLength = pieceLength.Value;
        }
        else
        {
            throw new InvalidOperationException("Info dictionary must contain 'piece length'");
        }

        // Parse pieces
        if (dict["pieces"]?.AsString() is { } pieces)
        {
            info.Pieces = pieces.Value;

            if (info.Pieces.Length % 20 != 0)
            {
                throw new InvalidOperationException("Pieces length must be a multiple of 20");
            }
        }
        else
        {
            throw new InvalidOperationException("Info dictionary must contain 'pieces'");
        }

        // Parse private flag
        if (dict["private"]?.AsInteger() is { } privateFlag)
        {
            info.Private = privateFlag.Value != 0;
        }

        // Determine if single or multi-file mode
        if (dict["length"]?.AsInteger() is { } length)
        {
            // Single file mode
            info.IsSingleFile = true;
            info.Length = length.Value;

            // Parse optional MD5
            if (dict["md5sum"]?.AsString() is { } md5sum)
            {
                info.Md5Sum = md5sum.ToUtf8String();
            }
        }
        else if (dict["files"]?.AsList() is { } files)
        {
            // Multi-file mode
            info.IsSingleFile = false;
            info.Files = new List<TorrentFileInfo>();

            foreach (var file in files.Values)
            {
                if (file.AsDictionary() is { } fileDict)
                {
                    info.Files.Add(TorrentFileInfo.Parse(fileDict));
                }
            }

            if (info.Files.Count == 0)
            {
                throw new InvalidOperationException("Multi-file torrent must contain at least one file");
            }
        }
        else
        {
            throw new InvalidOperationException("Info dictionary must contain either 'length' or 'files'");
        }

        return info;
    }

    /// <summary>
    /// Gets the SHA1 hash for a specific piece
    /// </summary>
    public byte[] GetPieceHash(int pieceIndex)
    {
        if (pieceIndex < 0 || pieceIndex * 20 >= Pieces.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(pieceIndex));
        }

        var hash = new byte[20];
        Buffer.BlockCopy(Pieces, pieceIndex * 20, hash, 0, 20);
        return hash;
    }

    /// <summary>
    /// Gets the number of pieces
    /// </summary>
    public int GetPieceCount() => Pieces.Length / 20;

    /// <summary>
    /// Gets the size of a specific piece
    /// </summary>
    public long GetPieceSize(int pieceIndex)
    {
        var pieceCount = GetPieceCount();

        if (pieceIndex < 0 || pieceIndex >= pieceCount)
        {
            throw new ArgumentOutOfRangeException(nameof(pieceIndex));
        }

        // Last piece may be smaller
        if (pieceIndex == pieceCount - 1)
        {
            var remainder = TotalSize % PieceLength;
            return remainder == 0 ? PieceLength : remainder;
        }

        return PieceLength;
    }
}

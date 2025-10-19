using NextTorrent.Core.Bencode;

namespace NextTorrent.Core.Models;

/// <summary>
/// Represents a file in a multi-file torrent
/// </summary>
public class TorrentFileInfo
{
    /// <summary>
    /// Length of the file in bytes
    /// </summary>
    public long Length { get; set; }

    /// <summary>
    /// Path of the file (list of directory names and filename)
    /// </summary>
    public List<string> Path { get; set; } = new();

    /// <summary>
    /// MD5 hash of the file (optional)
    /// </summary>
    public string? Md5Sum { get; set; }

    /// <summary>
    /// Gets the full path as a string
    /// </summary>
    public string FullPath => System.IO.Path.Combine(Path.ToArray());

    /// <summary>
    /// Parses a TorrentFileInfo from a Bencode dictionary
    /// </summary>
    public static TorrentFileInfo Parse(BencodeDictionary dict)
    {
        var fileInfo = new TorrentFileInfo();

        // Parse length
        if (dict["length"]?.AsInteger() is { } length)
        {
            fileInfo.Length = length.Value;
        }
        else
        {
            throw new InvalidOperationException("File dictionary must contain 'length'");
        }

        // Parse path
        if (dict["path"]?.AsList() is { } path)
        {
            foreach (var component in path.Values)
            {
                if (component.AsString() is { } str)
                {
                    fileInfo.Path.Add(str.ToUtf8String());
                }
            }

            if (fileInfo.Path.Count == 0)
            {
                throw new InvalidOperationException("File path must contain at least one component");
            }
        }
        else
        {
            throw new InvalidOperationException("File dictionary must contain 'path'");
        }

        // Parse optional MD5
        if (dict["md5sum"]?.AsString() is { } md5sum)
        {
            fileInfo.Md5Sum = md5sum.ToUtf8String();
        }

        return fileInfo;
    }
}

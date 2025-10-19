using System.Security.Cryptography;
using NextTorrent.Core.Bencode;

namespace NextTorrent.Core.Models;

/// <summary>
/// Represents a .torrent metainfo file
/// </summary>
public class TorrentFile
{
    /// <summary>
    /// URL of the tracker
    /// </summary>
    public string Announce { get; set; } = string.Empty;

    /// <summary>
    /// List of tracker tiers (BEP 12 - Multitracker)
    /// </summary>
    public List<List<string>>? AnnounceList { get; set; }

    /// <summary>
    /// List of HTTP/FTP URLs for WebSeeding (BEP 19)
    /// </summary>
    public List<string>? UrlList { get; set; }

    /// <summary>
    /// Creation date (Unix timestamp)
    /// </summary>
    public long? CreationDate { get; set; }

    /// <summary>
    /// Comment about the torrent
    /// </summary>
    public string? Comment { get; set; }

    /// <summary>
    /// Name and version of the program used to create the torrent
    /// </summary>
    public string? CreatedBy { get; set; }

    /// <summary>
    /// Encoding used for strings
    /// </summary>
    public string? Encoding { get; set; }

    /// <summary>
    /// Info dictionary
    /// </summary>
    public TorrentInfo Info { get; set; } = null!;

    /// <summary>
    /// SHA1 hash of the bencoded info dictionary (info_hash)
    /// This is the unique identifier for the torrent
    /// </summary>
    public byte[] InfoHash { get; set; } = null!;

    /// <summary>
    /// Raw bencoded info dictionary
    /// </summary>
    public byte[] RawInfo { get; set; } = null!;

    /// <summary>
    /// Loads a torrent file from disk
    /// </summary>
    public static TorrentFile Load(string filePath)
    {
        var data = File.ReadAllBytes(filePath);
        return Parse(data);
    }

    /// <summary>
    /// Parses torrent data
    /// </summary>
    public static TorrentFile Parse(byte[] data)
    {
        var root = BencodeDecoder.Decode(data) as BencodeDictionary
            ?? throw new InvalidOperationException("Torrent file must be a dictionary");

        var torrent = new TorrentFile();

        // Parse announce
        if (root["announce"]?.AsString() is { } announce)
        {
            torrent.Announce = announce.ToUtf8String();
        }

        // Parse announce-list (BEP 12)
        if (root["announce-list"]?.AsList() is { } announceList)
        {
            torrent.AnnounceList = new List<List<string>>();
            foreach (var tier in announceList.Values)
            {
                if (tier.AsList() is { } tierList)
                {
                    var urls = tierList.Values
                        .Select(v => v.AsString()?.ToUtf8String())
                        .Where(s => s != null)
                        .Cast<string>()
                        .ToList();
                    torrent.AnnounceList.Add(urls);
                }
            }
        }

        // Parse url-list (BEP 19 - WebSeed)
        if (root["url-list"]?.AsList() is { } urlList)
        {
            torrent.UrlList = urlList.Values
                .Select(v => v.AsString()?.ToUtf8String())
                .Where(s => s != null)
                .Cast<string>()
                .ToList();
        }
        else if (root["url-list"]?.AsString() is { } singleUrl)
        {
            // Some torrents have a single URL as a string instead of a list
            torrent.UrlList = new List<string> { singleUrl.ToUtf8String() };
        }

        // Parse creation date
        if (root["creation date"]?.AsInteger() is { } creationDate)
        {
            torrent.CreationDate = creationDate.Value;
        }

        // Parse comment
        if (root["comment"]?.AsString() is { } comment)
        {
            torrent.Comment = comment.ToUtf8String();
        }

        // Parse created by
        if (root["created by"]?.AsString() is { } createdBy)
        {
            torrent.CreatedBy = createdBy.ToUtf8String();
        }

        // Parse encoding
        if (root["encoding"]?.AsString() is { } encoding)
        {
            torrent.Encoding = encoding.ToUtf8String();
        }

        // Parse info dictionary
        if (root["info"]?.AsDictionary() is { } infoDict)
        {
            torrent.Info = TorrentInfo.Parse(infoDict);

            // Calculate info hash
            torrent.RawInfo = infoDict.Encode();
            torrent.InfoHash = SHA1.HashData(torrent.RawInfo);
        }
        else
        {
            throw new InvalidOperationException("Torrent file must contain an 'info' dictionary");
        }

        return torrent;
    }

    /// <summary>
    /// Gets the total size of all files in bytes
    /// </summary>
    public long TotalSize => Info.TotalSize;

    /// <summary>
    /// Gets the number of pieces
    /// </summary>
    public int PieceCount => Info.Pieces.Length / 20;

    /// <summary>
    /// Gets all tracker URLs (including announce-list)
    /// </summary>
    public List<string> GetAllTrackers()
    {
        var trackers = new List<string>();

        if (!string.IsNullOrEmpty(Announce))
        {
            trackers.Add(Announce);
        }

        if (AnnounceList != null)
        {
            foreach (var tier in AnnounceList)
            {
                trackers.AddRange(tier);
            }
        }

        return trackers.Distinct().ToList();
    }
}

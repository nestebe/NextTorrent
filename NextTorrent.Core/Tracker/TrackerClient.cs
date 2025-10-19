using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Web;
using NextTorrent.Core.Bencode;
using NextTorrent.Core.Models;

namespace NextTorrent.Core.Tracker;

/// <summary>
/// Client for communicating with BitTorrent trackers
/// </summary>
public class TrackerClient
{
    private readonly HttpClient _httpClient;
    private readonly byte[] _peerId;
    private readonly int _port;

    public TrackerClient(int port = 6881)
    {
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(30)
        };
        _port = port;
        _peerId = GeneratePeerId();
    }

    public byte[] PeerId => _peerId;

    /// <summary>
    /// BEP 48 - Scrapes statistics from the tracker for one or more torrents
    /// </summary>
    public async Task<ScrapeResponse> ScrapeAsync(
        string announceUrl,
        byte[][] infoHashes,
        CancellationToken cancellationToken = default)
    {
        // Build scrape URL by replacing /announce with /scrape
        var scrapeUrl = BuildScrapeUrl(announceUrl, infoHashes);

        try
        {
            var response = await _httpClient.GetAsync(scrapeUrl, cancellationToken);
            response.EnsureSuccessStatusCode();

            var responseBytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            return ParseScrapeResponse(responseBytes);
        }
        catch (HttpRequestException ex)
        {
            throw new TrackerException($"Failed to scrape from tracker: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// BEP 48 - Scrapes statistics for a single torrent
    /// </summary>
    public async Task<ScrapeInfo?> ScrapeAsync(
        string announceUrl,
        byte[] infoHash,
        CancellationToken cancellationToken = default)
    {
        var scrapeResponse = await ScrapeAsync(announceUrl, new[] { infoHash }, cancellationToken);
        return scrapeResponse.Files.TryGetValue(infoHash, out var info) ? info : null;
    }

    /// <summary>
    /// Announces to the tracker
    /// </summary>
    public async Task<TrackerResponse> AnnounceAsync(
        TorrentFile torrent,
        long uploaded,
        long downloaded,
        long left,
        TrackerEvent trackerEvent = TrackerEvent.Started,
        int numWant = 50,
        CancellationToken cancellationToken = default)
    {
        var url = BuildAnnounceUrl(
            torrent.Announce,
            torrent.InfoHash,
            uploaded,
            downloaded,
            left,
            trackerEvent,
            numWant);

        try
        {
            var response = await _httpClient.GetAsync(url, cancellationToken);
            response.EnsureSuccessStatusCode();

            var responseBytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            return ParseTrackerResponse(responseBytes);
        }
        catch (HttpRequestException ex)
        {
            throw new TrackerException($"Failed to communicate with tracker: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Announces to multiple trackers (from announce-list)
    /// </summary>
    public async Task<TrackerResponse?> AnnounceToMultipleAsync(
        TorrentFile torrent,
        long uploaded,
        long downloaded,
        long left,
        TrackerEvent trackerEvent = TrackerEvent.Started,
        int numWant = 50,
        CancellationToken cancellationToken = default)
    {
        var trackers = torrent.GetAllTrackers();

        foreach (var tracker in trackers)
        {
            try
            {
                var tempTorrent = new TorrentFile
                {
                    Announce = tracker,
                    InfoHash = torrent.InfoHash,
                    Info = torrent.Info
                };

                return await AnnounceAsync(
                    tempTorrent,
                    uploaded,
                    downloaded,
                    left,
                    trackerEvent,
                    numWant,
                    cancellationToken);
            }
            catch (TrackerException)
            {
                // Try next tracker
                continue;
            }
        }

        return null;
    }

    private string BuildAnnounceUrl(
        string announceUrl,
        byte[] infoHash,
        long uploaded,
        long downloaded,
        long left,
        TrackerEvent trackerEvent,
        int numWant)
    {
        var queryParams = new Dictionary<string, string>
        {
            ["info_hash"] = UrlEncode(infoHash),
            ["peer_id"] = UrlEncode(_peerId),
            ["port"] = _port.ToString(),
            ["uploaded"] = uploaded.ToString(),
            ["downloaded"] = downloaded.ToString(),
            ["left"] = left.ToString(),
            ["compact"] = "1",
            ["no_peer_id"] = "1",
            ["numwant"] = numWant.ToString()
        };

        // BEP 7 - IPv6 Tracker Extension
        // Request IPv6 peers if available
        try
        {
            var ipv6Address = System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName())
                .FirstOrDefault(ip => ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6);

            if (ipv6Address != null)
            {
                queryParams["ipv6"] = ipv6Address.ToString();
            }
        }
        catch
        {
            // IPv6 not available, continue without it
        }

        if (trackerEvent != TrackerEvent.None)
        {
            queryParams["event"] = trackerEvent.ToString().ToLowerInvariant();
        }

        var queryString = string.Join("&", queryParams.Select(kvp => $"{kvp.Key}={kvp.Value}"));

        // Check if URL already has query parameters
        var separator = announceUrl.Contains('?') ? "&" : "?";

        return $"{announceUrl}{separator}{queryString}";
    }

    private TrackerResponse ParseTrackerResponse(byte[] responseBytes)
    {
        var bencodedResponse = BencodeDecoder.Decode(responseBytes) as BencodeDictionary
            ?? throw new TrackerException("Tracker response must be a dictionary");

        // Check for failure
        if (bencodedResponse["failure reason"]?.AsString() is { } failureReason)
        {
            throw new TrackerException($"Tracker returned failure: {failureReason.ToUtf8String()}");
        }

        var response = new TrackerResponse();

        // Parse warning message
        if (bencodedResponse["warning message"]?.AsString() is { } warningMessage)
        {
            response.WarningMessage = warningMessage.ToUtf8String();
        }

        // Parse interval
        if (bencodedResponse["interval"]?.AsInteger() is { } interval)
        {
            response.Interval = (int)interval.Value;
        }

        // Parse min interval
        if (bencodedResponse["min interval"]?.AsInteger() is { } minInterval)
        {
            response.MinInterval = (int)minInterval.Value;
        }

        // Parse tracker id
        if (bencodedResponse["tracker id"]?.AsString() is { } trackerId)
        {
            response.TrackerId = trackerId.ToUtf8String();
        }

        // Parse complete (seeders)
        if (bencodedResponse["complete"]?.AsInteger() is { } complete)
        {
            response.Complete = (int)complete.Value;
        }

        // Parse incomplete (leechers)
        if (bencodedResponse["incomplete"]?.AsInteger() is { } incomplete)
        {
            response.Incomplete = (int)incomplete.Value;
        }

        // Parse peers
        if (bencodedResponse["peers"] is { } peersValue)
        {
            response.Peers = ParsePeers(peersValue);
        }

        return response;
    }

    private List<PeerInfo> ParsePeers(BencodeValue peersValue)
    {
        var peers = new List<PeerInfo>();

        if (peersValue is BencodeString compactPeers)
        {
            // Compact format (BEP 23): 6 bytes per peer (4 bytes IP + 2 bytes port)
            var data = compactPeers.Value;

            if (data.Length % 6 != 0)
            {
                throw new TrackerException("Invalid compact peer list length");
            }

            for (int i = 0; i < data.Length; i += 6)
            {
                var ip = $"{data[i]}.{data[i + 1]}.{data[i + 2]}.{data[i + 3]}";
                var port = (data[i + 4] << 8) | data[i + 5];

                peers.Add(new PeerInfo
                {
                    Ip = ip,
                    Port = port
                });
            }
        }
        else if (peersValue is BencodeList peerList)
        {
            // Dictionary format
            foreach (var peer in peerList.Values)
            {
                if (peer.AsDictionary() is { } peerDict)
                {
                    var peerInfo = new PeerInfo();

                    if (peerDict["peer id"]?.AsString() is { } peerId)
                    {
                        peerInfo.PeerId = peerId.Value;
                    }

                    if (peerDict["ip"]?.AsString() is { } ip)
                    {
                        peerInfo.Ip = ip.ToUtf8String();
                    }

                    if (peerDict["port"]?.AsInteger() is { } port)
                    {
                        peerInfo.Port = (int)port.Value;
                    }

                    if (!string.IsNullOrEmpty(peerInfo.Ip) && peerInfo.Port > 0)
                    {
                        peers.Add(peerInfo);
                    }
                }
            }
        }

        return peers;
    }

    private static byte[] GeneratePeerId()
    {
        // Generate peer ID in Azureus-style: -XX####-############
        // Where XX is client ID, #### is version, and ############ is random
        var peerId = new byte[20];

        // Client ID: -BC0001- (BitTorrent Client version 00.01)
        var prefix = Encoding.ASCII.GetBytes("-BC0001-");
        Buffer.BlockCopy(prefix, 0, peerId, 0, prefix.Length);

        // Random bytes for the rest
        RandomNumberGenerator.Fill(peerId.AsSpan(prefix.Length));

        return peerId;
    }

    private static string UrlEncode(byte[] data)
    {
        var sb = new StringBuilder();
        foreach (var b in data)
        {
            if ((b >= 'a' && b <= 'z') ||
                (b >= 'A' && b <= 'Z') ||
                (b >= '0' && b <= '9') ||
                b == '.' || b == '-' || b == '_' || b == '~')
            {
                sb.Append((char)b);
            }
            else
            {
                sb.Append('%');
                sb.Append(b.ToString("X2"));
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// BEP 48 - Builds a scrape URL from an announce URL
    /// </summary>
    private string BuildScrapeUrl(string announceUrl, byte[][] infoHashes)
    {
        // Replace /announce with /scrape
        string scrapeUrl;
        if (announceUrl.Contains("/announce"))
        {
            scrapeUrl = announceUrl.Replace("/announce", "/scrape");
        }
        else
        {
            // If URL doesn't contain /announce, just append /scrape
            var baseUrl = announceUrl.TrimEnd('/');
            scrapeUrl = baseUrl + "/scrape";
        }

        // Add info_hash parameters
        var queryParams = new List<string>();
        foreach (var infoHash in infoHashes)
        {
            queryParams.Add($"info_hash={UrlEncode(infoHash)}");
        }

        var queryString = string.Join("&", queryParams);

        // Check if URL already has query parameters
        var separator = scrapeUrl.Contains('?') ? "&" : "?";

        return $"{scrapeUrl}{separator}{queryString}";
    }

    /// <summary>
    /// BEP 48 - Parses a scrape response
    /// </summary>
    private ScrapeResponse ParseScrapeResponse(byte[] responseBytes)
    {
        var bencodedResponse = BencodeDecoder.Decode(responseBytes) as BencodeDictionary
            ?? throw new TrackerException("Scrape response must be a dictionary");

        var response = new ScrapeResponse();

        // Check for failure
        if (bencodedResponse["failure reason"]?.AsString() is { } failureReason)
        {
            response.FailureReason = failureReason.ToUtf8String();
            return response;
        }

        // Parse files dictionary
        if (bencodedResponse["files"]?.AsDictionary() is { } files)
        {
            foreach (var kvp in files.Values)
            {
                // The key is the info_hash as a raw byte string
                var infoHash = System.Text.Encoding.Latin1.GetBytes(kvp.Key);

                if (kvp.Value.AsDictionary() is { } fileDict)
                {
                    var scrapeInfo = new ScrapeInfo();

                    if (fileDict["complete"]?.AsInteger() is { } complete)
                    {
                        scrapeInfo.Complete = (int)complete.Value;
                    }

                    if (fileDict["incomplete"]?.AsInteger() is { } incomplete)
                    {
                        scrapeInfo.Incomplete = (int)incomplete.Value;
                    }

                    if (fileDict["downloaded"]?.AsInteger() is { } downloaded)
                    {
                        scrapeInfo.Downloaded = (int)downloaded.Value;
                    }

                    if (fileDict["name"]?.AsString() is { } name)
                    {
                        scrapeInfo.Name = name.ToUtf8String();
                    }

                    response.Files[infoHash] = scrapeInfo;
                }
            }
        }

        // Parse optional flags
        if (bencodedResponse["flags"]?.AsDictionary() is { } flags)
        {
            response.Flags = new Dictionary<string, object>();
            foreach (var kvp in flags.Values)
            {
                response.Flags[kvp.Key] = kvp.Value;
            }
        }

        return response;
    }
}

public class TrackerException : Exception
{
    public TrackerException(string message) : base(message) { }
    public TrackerException(string message, Exception innerException) : base(message, innerException) { }
}

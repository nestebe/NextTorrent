using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Web;
using NextTorrent.Core.Bencode;
using NextTorrent.Core.Models;

namespace NextTorrent.Core.Network
{
    /// <summary>
    /// Communicates with BitTorrent trackers to discover peers
    /// </summary>
    public class TrackerClient
    {
        private readonly HttpClient _httpClient;
        private const string ClientId = "qB"; // qBittorrent (for compatibility with strict trackers)
        private const string ClientVersion = "4500"; // qBittorrent 4.5.0

        public TrackerClient()
        {
            _httpClient = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(30)
            };

            // Impersonate qBittorrent for maximum tracker compatibility
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("qBittorrent/4.5.0");
        }

        /// <summary>
        /// Generate a unique peer ID for this client
        /// </summary>
        public static byte[] GeneratePeerId()
        {
            var peerId = new byte[20];
            var prefix = Encoding.ASCII.GetBytes($"-{ClientId}{ClientVersion}-");
            Array.Copy(prefix, peerId, prefix.Length);

            // Fill rest with random bytes
            var random = new Random();
            random.NextBytes(peerId.AsSpan(prefix.Length));

            return peerId;
        }

        /// <summary>
        /// Announce to tracker and get list of peers
        /// </summary>
        public async Task<TrackerResponse> AnnounceAsync(
            TorrentFile torrent,
            byte[] peerId,
            long downloaded,
            long uploaded,
            long left,
            int port = 6881,
            string eventType = "started")
        {
            if (torrent.Announce == null)
                throw new InvalidOperationException("Torrent has no tracker announce URL");

            var url = BuildAnnounceUrl(
                torrent.Announce,
                torrent.InfoHash,
                peerId,
                downloaded,
                uploaded,
                left,
                port,
                eventType
            );

            System.Diagnostics.Debug.WriteLine($"[TrackerClient] Full tracker URL: {url}");

            try
            {
                var responseBytes = await _httpClient.GetByteArrayAsync(url);
                return ParseTrackerResponse(responseBytes);
            }
            catch (HttpRequestException ex)
            {
                throw new Exception($"Failed to contact tracker: {ex.Message}", ex);
            }
        }

        private string BuildAnnounceUrl(
            string announceUrl,
            byte[] infoHash,
            byte[] peerId,
            long downloaded,
            long uploaded,
            long left,
            int port,
            string eventType)
        {
            var builder = new UriBuilder(announceUrl);
            var query = HttpUtility.ParseQueryString(string.Empty);

            query["info_hash"] = UrlEncodeBytes(infoHash);
            query["peer_id"] = UrlEncodeBytes(peerId);
            query["port"] = port.ToString();
            query["uploaded"] = uploaded.ToString();
            query["downloaded"] = downloaded.ToString();
            query["left"] = left.ToString();
            query["compact"] = "1"; // Request compact peer list
            query["event"] = eventType;
            query["numwant"] = "80"; // Request up to 80 peers

            builder.Query = query.ToString();
            return builder.ToString();
        }

        private string UrlEncodeBytes(byte[] bytes)
        {
            var sb = new StringBuilder();
            foreach (var b in bytes)
            {
                if ((b >= 'a' && b <= 'z') || (b >= 'A' && b <= 'Z') ||
                    (b >= '0' && b <= '9') || b == '.' || b == '-' || b == '_' || b == '~')
                {
                    sb.Append((char)b);
                }
                else
                {
                    sb.Append($"%{b:X2}");
                }
            }
            return sb.ToString();
        }

        private TrackerResponse ParseTrackerResponse(byte[] responseBytes)
        {
            var decoded = BencodeDecoder.Decode(responseBytes);
            if (decoded is not BencodeDictionary dict)
                throw new Exception("Invalid tracker response format");

            var response = new TrackerResponse();

            // Check for failure
            if (dict.TryGetValue("failure reason", out var failureObj) && failureObj is BencodeString failure)
            {
                response.FailureReason = failure.ToUtf8String();
                return response;
            }

            // Parse interval
            if (dict.TryGetValue("interval", out var intervalObj) && intervalObj is BencodeInteger interval)
            {
                response.Interval = (int)interval.Value;
            }

            // Parse complete/incomplete
            if (dict.TryGetValue("complete", out var completeObj) && completeObj is BencodeInteger complete)
            {
                response.Complete = (int)complete.Value;
            }

            if (dict.TryGetValue("incomplete", out var incompleteObj) && incompleteObj is BencodeInteger incomplete)
            {
                response.Incomplete = (int)incomplete.Value;
            }

            // Parse peers
            if (dict.TryGetValue("peers", out var peersObj))
            {
                response.Peers = ParsePeers(peersObj);
            }

            return response;
        }

        private List<Peer> ParsePeers(BencodeValue peersObj)
        {
            var peers = new List<Peer>();

            if (peersObj is BencodeString compactPeers)
            {
                // Compact format: 6 bytes per peer (4 for IP, 2 for port)
                var bytes = compactPeers.Value;
                for (int i = 0; i < bytes.Length; i += 6)
                {
                    if (i + 6 > bytes.Length) break;

                    var ip = $"{bytes[i]}.{bytes[i + 1]}.{bytes[i + 2]}.{bytes[i + 3]}";
                    var port = (bytes[i + 4] << 8) | bytes[i + 5];

                    peers.Add(new Peer { Ip = ip, Port = port });
                }
            }
            else if (peersObj is BencodeList peerList)
            {
                // Dictionary format
                foreach (var peerObj in peerList.Values)
                {
                    if (peerObj is BencodeDictionary peerDict)
                    {
                        var peer = new Peer();

                        if (peerDict.TryGetValue("ip", out var ipObj) && ipObj is BencodeString ipStr)
                        {
                            peer.Ip = ipStr.ToUtf8String();
                        }

                        if (peerDict.TryGetValue("port", out var portObj) && portObj is BencodeInteger portInt)
                        {
                            peer.Port = (int)portInt.Value;
                        }

                        if (peerDict.TryGetValue("peer id", out var idObj) && idObj is BencodeString idStr)
                        {
                            peer.PeerId = idStr.Value;
                        }

                        if (!string.IsNullOrEmpty(peer.Ip) && peer.Port > 0)
                        {
                            peers.Add(peer);
                        }
                    }
                }
            }

            return peers;
        }
    }
}

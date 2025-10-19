using System.Net.Http;
using NextTorrent.Core.Models;

namespace NextTorrent.Core.Download;

/// <summary>
/// BEP 19 - WebSeed - HTTP/FTP Seeding
/// Downloads pieces from HTTP/FTP servers
/// </summary>
public class WebSeedClient : IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly TorrentFile _torrent;
    private readonly List<string> _webSeeds;

    public WebSeedClient(TorrentFile torrent)
    {
        _torrent = torrent ?? throw new ArgumentNullException(nameof(torrent));
        _webSeeds = torrent.UrlList ?? new List<string>();

        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(30)
        };
    }

    /// <summary>
    /// Checks if WebSeeding is available for this torrent
    /// </summary>
    public bool IsAvailable => _webSeeds.Count > 0;

    /// <summary>
    /// Downloads a piece from a WebSeed server
    /// </summary>
    public async Task<byte[]?> DownloadPieceAsync(
        int pieceIndex,
        CancellationToken cancellationToken = default)
    {
        if (!IsAvailable)
            return null;

        var pieceLength = _torrent.Info.PieceLength;
        var pieceSize = _torrent.Info.GetPieceSize(pieceIndex);
        var offset = pieceIndex * pieceLength;

        foreach (var webSeed in _webSeeds)
        {
            try
            {
                byte[] data;

                if (_torrent.Info.IsSingleFile)
                {
                    // Single file torrent
                    data = await DownloadRangeAsync(webSeed, _torrent.Info.Name, offset, pieceSize, cancellationToken);
                }
                else
                {
                    // Multi-file torrent - need to download from potentially multiple files
                    data = await DownloadMultiFileRangeAsync(webSeed, offset, pieceSize, cancellationToken);
                }

                if (data != null && data.Length == pieceSize)
                    return data;
            }
            catch
            {
                // Try next webseed
                continue;
            }
        }

        return null;
    }

    /// <summary>
    /// Downloads a byte range from a single file
    /// </summary>
    private async Task<byte[]> DownloadRangeAsync(
        string baseUrl,
        string fileName,
        long offset,
        long length,
        CancellationToken cancellationToken)
    {
        // Construct URL
        var url = baseUrl.TrimEnd('/') + "/" + Uri.EscapeDataString(fileName);

        // Create range request
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(offset, offset + length - 1);

        var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }

    /// <summary>
    /// Downloads a byte range that may span multiple files
    /// </summary>
    private async Task<byte[]> DownloadMultiFileRangeAsync(
        string baseUrl,
        long offset,
        long length,
        CancellationToken cancellationToken)
    {
        if (_torrent.Info.Files == null)
            throw new InvalidOperationException("Multi-file torrent has no files");

        var result = new byte[length];
        var resultOffset = 0;
        var currentOffset = 0L;

        foreach (var file in _torrent.Info.Files)
        {
            var fileEnd = currentOffset + file.Length;

            // Check if this file contains part of our range
            if (fileEnd > offset && currentOffset < offset + length)
            {
                // Calculate the range within this file
                var fileRangeStart = Math.Max(0, offset - currentOffset);
                var fileRangeEnd = Math.Min(file.Length, offset + length - currentOffset);
                var fileRangeLength = fileRangeEnd - fileRangeStart;

                // Construct file path
                var filePath = string.Join("/", file.Path.Select(Uri.EscapeDataString));
                var url = baseUrl.TrimEnd('/') + "/" + Uri.EscapeDataString(_torrent.Info.Name) + "/" + filePath;

                // Download the range
                var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(
                    fileRangeStart,
                    fileRangeStart + fileRangeLength - 1);

                var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                response.EnsureSuccessStatusCode();

                var data = await response.Content.ReadAsByteArrayAsync(cancellationToken);

                // Copy to result
                Buffer.BlockCopy(data, 0, result, resultOffset, data.Length);
                resultOffset += data.Length;
            }

            currentOffset = fileEnd;

            if (currentOffset >= offset + length)
                break;
        }

        return result;
    }

    /// <summary>
    /// Downloads a specific block from a piece
    /// </summary>
    public async Task<byte[]?> DownloadBlockAsync(
        int pieceIndex,
        int blockOffset,
        int blockLength,
        CancellationToken cancellationToken = default)
    {
        if (!IsAvailable)
            return null;

        var pieceLength = _torrent.Info.PieceLength;
        var absoluteOffset = (pieceIndex * pieceLength) + blockOffset;

        foreach (var webSeed in _webSeeds)
        {
            try
            {
                byte[] data;

                if (_torrent.Info.IsSingleFile)
                {
                    data = await DownloadRangeAsync(webSeed, _torrent.Info.Name, absoluteOffset, blockLength, cancellationToken);
                }
                else
                {
                    data = await DownloadMultiFileRangeAsync(webSeed, absoluteOffset, blockLength, cancellationToken);
                }

                if (data != null && data.Length == blockLength)
                    return data;
            }
            catch
            {
                // Try next webseed
                continue;
            }
        }

        return null;
    }

    public void Dispose()
    {
        _httpClient?.Dispose();
    }
}

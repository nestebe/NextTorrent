using System.Security.Cryptography;
using NextTorrent.Core.Bencode;
using NextTorrent.Core.Models;

namespace NextTorrent.Core;

/// <summary>
/// Creates .torrent files
/// </summary>
public class TorrentCreator
{
    private const int DefaultPieceLength = 262144; // 256 KB

    /// <summary>
    /// Creates a torrent file from a single file
    /// </summary>
    public static void CreateFromFile(
        string filePath,
        string announceUrl,
        string outputPath,
        int pieceLength = DefaultPieceLength,
        string? comment = null,
        bool isPrivate = false)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException("File not found", filePath);

        var fileInfo = new FileInfo(filePath);
        var fileName = Path.GetFileName(filePath);

        // Calculate pieces
        var pieces = CalculatePieces(filePath, pieceLength);

        // Build info dictionary
        var infoDict = new BencodeDictionary();
        infoDict.Add("name", new BencodeString(fileName));
        infoDict.Add("piece length", new BencodeInteger(pieceLength));
        infoDict.Add("pieces", new BencodeString(pieces));
        infoDict.Add("length", new BencodeInteger(fileInfo.Length));

        // BEP 27 - Private Torrents
        if (isPrivate)
        {
            infoDict.Add("private", new BencodeInteger(1));
        }

        // Build torrent dictionary
        var torrentDict = new BencodeDictionary();
        torrentDict.Add("announce", new BencodeString(announceUrl));
        torrentDict.Add("info", infoDict);

        if (comment != null)
        {
            torrentDict.Add("comment", new BencodeString(comment));
        }

        torrentDict.Add("created by", new BencodeString("BitTorrent Client .NET 9"));
        torrentDict.Add("creation date", new BencodeInteger(DateTimeOffset.UtcNow.ToUnixTimeSeconds()));

        // Save to file
        BencodeEncoder.EncodeToFile(torrentDict, outputPath);
    }

    /// <summary>
    /// Creates a torrent file from a directory (multi-file)
    /// </summary>
    public static void CreateFromDirectory(
        string directoryPath,
        string announceUrl,
        string outputPath,
        int pieceLength = DefaultPieceLength,
        string? comment = null,
        bool isPrivate = false)
    {
        if (!Directory.Exists(directoryPath))
            throw new DirectoryNotFoundException("Directory not found");

        var dirInfo = new DirectoryInfo(directoryPath);
        var dirName = dirInfo.Name;

        // Get all files
        var allFiles = Directory.GetFiles(directoryPath, "*", SearchOption.AllDirectories)
            .OrderBy(f => f)
            .ToList();

        if (allFiles.Count == 0)
            throw new InvalidOperationException("Directory contains no files");

        // Calculate total pieces across all files
        var pieces = CalculateMultiFilePieces(allFiles, pieceLength);

        // Build files list
        var filesList = new BencodeList();
        foreach (var file in allFiles)
        {
            var fileInfo = new FileInfo(file);
            var relativePath = Path.GetRelativePath(directoryPath, file);
            var pathComponents = relativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            var fileDict = new BencodeDictionary();
            fileDict.Add("length", new BencodeInteger(fileInfo.Length));

            var pathList = new BencodeList();
            foreach (var component in pathComponents)
            {
                pathList.Add(new BencodeString(component));
            }
            fileDict.Add("path", pathList);

            filesList.Add(fileDict);
        }

        // Build info dictionary
        var infoDict = new BencodeDictionary();
        infoDict.Add("name", new BencodeString(dirName));
        infoDict.Add("piece length", new BencodeInteger(pieceLength));
        infoDict.Add("pieces", new BencodeString(pieces));
        infoDict.Add("files", filesList);

        // BEP 27 - Private Torrents
        if (isPrivate)
        {
            infoDict.Add("private", new BencodeInteger(1));
        }

        // Build torrent dictionary
        var torrentDict = new BencodeDictionary();
        torrentDict.Add("announce", new BencodeString(announceUrl));
        torrentDict.Add("info", infoDict);

        if (comment != null)
        {
            torrentDict.Add("comment", new BencodeString(comment));
        }

        torrentDict.Add("created by", new BencodeString("BitTorrent Client .NET 9"));
        torrentDict.Add("creation date", new BencodeInteger(DateTimeOffset.UtcNow.ToUnixTimeSeconds()));

        // Save to file
        BencodeEncoder.EncodeToFile(torrentDict, outputPath);
    }

    private static byte[] CalculatePieces(string filePath, int pieceLength)
    {
        using var ms = new MemoryStream();
        using var file = File.OpenRead(filePath);

        var buffer = new byte[pieceLength];
        int bytesRead;

        while ((bytesRead = file.Read(buffer, 0, buffer.Length)) > 0)
        {
            var pieceData = new byte[bytesRead];
            Buffer.BlockCopy(buffer, 0, pieceData, 0, bytesRead);

            var hash = SHA1.HashData(pieceData);
            ms.Write(hash, 0, hash.Length);
        }

        return ms.ToArray();
    }

    private static byte[] CalculateMultiFilePieces(List<string> files, int pieceLength)
    {
        using var piecesStream = new MemoryStream();
        using var pieceBuffer = new MemoryStream();

        foreach (var file in files)
        {
            using var fileStream = File.OpenRead(file);

            var buffer = new byte[8192];
            int bytesRead;

            while ((bytesRead = fileStream.Read(buffer, 0, buffer.Length)) > 0)
            {
                pieceBuffer.Write(buffer, 0, bytesRead);

                // Hash complete pieces
                while (pieceBuffer.Length >= pieceLength)
                {
                    var pieceData = new byte[pieceLength];
                    pieceBuffer.Position = 0;
                    pieceBuffer.Read(pieceData, 0, pieceLength);

                    var hash = SHA1.HashData(pieceData);
                    piecesStream.Write(hash, 0, hash.Length);

                    // Remove hashed data from buffer
                    var remaining = pieceBuffer.Length - pieceLength;
                    var remainingData = new byte[remaining];
                    pieceBuffer.Read(remainingData, 0, (int)remaining);

                    pieceBuffer.SetLength(0);
                    pieceBuffer.Write(remainingData, 0, remainingData.Length);
                }
            }
        }

        // Hash remaining data
        if (pieceBuffer.Length > 0)
        {
            var lastPiece = pieceBuffer.ToArray();
            var hash = SHA1.HashData(lastPiece);
            piecesStream.Write(hash, 0, hash.Length);
        }

        return piecesStream.ToArray();
    }
}

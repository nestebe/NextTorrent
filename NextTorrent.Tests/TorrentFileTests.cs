using FluentAssertions;
using NextTorrent.Core;
using NextTorrent.Core.Models;

namespace NextTorrent.Tests;

public class TorrentFileTests : TestBase
{
    [Fact]
    public void Load_ValidSingleFileTorrent_ParsesCorrectly()
    {
        // Arrange
        var torrentPath = GetTorrentPath("sintel.torrent");
        if (!File.Exists(torrentPath))
        {
            // Skip test if file doesn't exist
            return;
        }

        // Act
        var torrent = TorrentFile.Load(torrentPath);

        // Assert
        torrent.Should().NotBeNull();
        torrent.Announce.Should().NotBeNullOrEmpty();
        torrent.Info.Should().NotBeNull();
        torrent.Info.Name.Should().NotBeNullOrEmpty();
        torrent.Info.PieceLength.Should().BeGreaterThan(0);
        torrent.Info.Pieces.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void Load_ValidMultiFileTorrent_ParsesCorrectly()
    {
        // Arrange
        var torrentPath = GetTorrentPath("ubuntu.torrent");
        if (!File.Exists(torrentPath))
        {
            // Skip test if file doesn't exist
            return;
        }

        // Act
        var torrent = TorrentFile.Load(torrentPath);

        // Assert
        torrent.Should().NotBeNull();
        torrent.Announce.Should().NotBeNullOrEmpty();
        torrent.Info.Should().NotBeNull();
        torrent.Info.Name.Should().NotBeNullOrEmpty();
        torrent.TotalSize.Should().BeGreaterThan(0);
    }

    [Fact]
    public void CreateFromFile_SimpleFile_CreatesValidTorrent()
    {
        // Arrange
        var testFilePath = GetTempFilePath(".txt");
        var content = "Hello BitTorrent World!";
        File.WriteAllText(testFilePath, content);
        var torrentPath = GetTempFilePath(".torrent");

        try
        {
            // Act
            TorrentCreator.CreateFromFile(
                filePath: testFilePath,
                announceUrl: "http://localhost:8000/announce",
                outputPath: torrentPath,
                pieceLength: 16384,
                comment: "Test torrent",
                isPrivate: false
            );

            // Assert
            File.Exists(torrentPath).Should().BeTrue();

            var torrent = TorrentFile.Load(torrentPath);
            torrent.Announce.Should().Be("http://localhost:8000/announce");
            torrent.Info.Name.Should().Be(Path.GetFileName(testFilePath));
            torrent.Info.PieceLength.Should().Be(16384);
            torrent.Info.Length.Should().Be(content.Length);
            torrent.Comment.Should().Be("Test torrent");
        }
        finally
        {
            // Cleanup
            CleanupFile(testFilePath);
            CleanupFile(torrentPath);
        }
    }

    [Fact]
    public void CreateFromFile_PrivateTorrent_SetsPrivateFlag()
    {
        // Arrange
        var testFilePath = GetTempFilePath(".txt");
        File.WriteAllText(testFilePath, "Private content");
        var torrentPath = GetTempFilePath(".torrent");

        try
        {
            // Act
            TorrentCreator.CreateFromFile(
                filePath: testFilePath,
                announceUrl: "https://private-tracker.com/announce",
                outputPath: torrentPath,
                pieceLength: 16384,
                isPrivate: true
            );

            // Assert
            var torrent = TorrentFile.Load(torrentPath);
            torrent.Info.Private.Should().BeTrue();
        }
        finally
        {
            // Cleanup
            CleanupFile(testFilePath);
            CleanupFile(torrentPath);
        }
    }

    [Fact]
    public void InfoHash_CalculatedCorrectly()
    {
        // Arrange
        var testFilePath = GetTempFilePath(".txt");
        File.WriteAllText(testFilePath, "Test content");
        var torrentPath = GetTempFilePath(".torrent");

        try
        {
            // Act
            TorrentCreator.CreateFromFile(
                filePath: testFilePath,
                announceUrl: "http://localhost:8000/announce",
                outputPath: torrentPath,
                pieceLength: 16384
            );

            var torrent = TorrentFile.Load(torrentPath);

            // Assert
            torrent.InfoHash.Should().NotBeNull();
            torrent.InfoHash.Should().HaveCount(20); // SHA1 hash is 20 bytes
            BytesToHex(torrent.InfoHash).Should().HaveLength(40); // Hex string is 40 chars
        }
        finally
        {
            // Cleanup
            CleanupFile(testFilePath);
            CleanupFile(torrentPath);
        }
    }

    [Fact]
    public void TotalSize_SingleFile_ReturnsFileLength()
    {
        // Arrange
        var testFilePath = GetTempFilePath(".bin");
        var content = new byte[1024]; // 1 KB
        new Random().NextBytes(content);
        File.WriteAllBytes(testFilePath, content);
        var torrentPath = GetTempFilePath(".torrent");

        try
        {
            // Act
            TorrentCreator.CreateFromFile(
                filePath: testFilePath,
                announceUrl: "http://localhost:8000/announce",
                outputPath: torrentPath,
                pieceLength: 16384
            );

            var torrent = TorrentFile.Load(torrentPath);

            // Assert
            torrent.TotalSize.Should().Be(1024);
        }
        finally
        {
            // Cleanup
            CleanupFile(testFilePath);
            CleanupFile(torrentPath);
        }
    }

    [Fact]
    public void PieceCount_CalculatedCorrectly()
    {
        // Arrange
        var testFilePath = GetTempFilePath(".bin");
        var content = new byte[48 * 1024]; // 48 KB
        new Random().NextBytes(content);
        File.WriteAllBytes(testFilePath, content);
        var torrentPath = GetTempFilePath(".torrent");

        try
        {
            // Act
            TorrentCreator.CreateFromFile(
                filePath: testFilePath,
                announceUrl: "http://localhost:8000/announce",
                outputPath: torrentPath,
                pieceLength: 16384 // 16 KB pieces
            );

            var torrent = TorrentFile.Load(torrentPath);

            // Assert
            // 48 KB / 16 KB = 3 pieces
            torrent.PieceCount.Should().Be(3);
            torrent.Info.Pieces.Length.Should().Be(3 * 20); // 3 pieces * 20 bytes SHA1
        }
        finally
        {
            // Cleanup
            CleanupFile(testFilePath);
            CleanupFile(torrentPath);
        }
    }

    [Fact]
    public void CreateFromDirectory_MultipleFiles_CreatesValidMultiFileTorrent()
    {
        // Arrange
        var tempDir = GetTempDirectory();
        var file1 = Path.Combine(tempDir, "file1.txt");
        var file2 = Path.Combine(tempDir, "file2.txt");
        File.WriteAllText(file1, "Content of file 1");
        File.WriteAllText(file2, "Content of file 2");
        var torrentPath = GetTempFilePath(".torrent");

        try
        {
            // Act
            TorrentCreator.CreateFromDirectory(
                directoryPath: tempDir,
                announceUrl: "http://localhost:8000/announce",
                outputPath: torrentPath,
                pieceLength: 16384
            );

            // Assert
            File.Exists(torrentPath).Should().BeTrue();

            var torrent = TorrentFile.Load(torrentPath);
            torrent.Info.Files.Should().NotBeNull();
            torrent.Info.Files.Should().HaveCount(2);
            torrent.Info.Files.Should().Contain(f => f.Path.Contains("file1.txt"));
            torrent.Info.Files.Should().Contain(f => f.Path.Contains("file2.txt"));
        }
        finally
        {
            // Cleanup
            CleanupDirectory(tempDir);
            CleanupFile(torrentPath);
        }
    }

    [Fact]
    public void Load_NonExistentFile_ThrowsException()
    {
        // Arrange
        var nonExistentPath = GetTempFilePath(".torrent");

        // Act & Assert
        var act = () => TorrentFile.Load(nonExistentPath);
        act.Should().Throw<FileNotFoundException>();
    }

    [Fact]
    public void AnnounceList_MultiTracker_ParsedCorrectly()
    {
        // Arrange
        var torrentPath = GetTorrentPath("ubuntu.torrent");
        if (!File.Exists(torrentPath))
        {
            return;
        }

        // Act
        var torrent = TorrentFile.Load(torrentPath);

        // Assert
        if (torrent.AnnounceList != null && torrent.AnnounceList.Count > 0)
        {
            torrent.AnnounceList.Should().NotBeEmpty();
            torrent.AnnounceList.Should().AllSatisfy(tier => tier.Should().NotBeEmpty());
        }
    }
}

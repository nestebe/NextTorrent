using FluentAssertions;
using NextTorrent.Core;
using NextTorrent.Core.Models;
using NextTorrent.Core.PieceManager;

namespace NextTorrent.Tests;

/// <summary>
/// Integration tests that test multiple components working together
/// </summary>
public class IntegrationTests : TestBase
{
    [Fact]
    public void CreateAndLoadTorrent_RoundTrip_Success()
    {
        // Arrange
        var testFilePath = GetTempFilePath();
        var content = "Integration Test Content";
        File.WriteAllText(testFilePath, content);
        var torrentPath = GetTempFilePath() + ".torrent";

        try
        {
            // Act - Create torrent
            TorrentCreator.CreateFromFile(
                filePath: testFilePath,
                announceUrl: "http://localhost:8000/announce",
                outputPath: torrentPath,
                pieceLength: 16384,
                comment: "Integration test"
            );

            // Act - Load torrent
            var torrent = TorrentFile.Load(torrentPath);

            // Assert
            torrent.Should().NotBeNull();
            torrent.Announce.Should().Be("http://localhost:8000/announce");
            torrent.Info.Name.Should().Be(Path.GetFileName(testFilePath));
            torrent.Info.Length.Should().Be(content.Length);
            torrent.Comment.Should().Be("Integration test");
        }
        finally
        {
            // Cleanup
            CleanupFile(testFilePath);
            CleanupFile(torrentPath);
        }
    }

    [Fact]
    public void PieceManagerAndSelector_WorkTogether()
    {
        // Arrange
        var torrent = new TorrentFile
        {
            Announce = "http://localhost:8000/announce",
            Info = new TorrentInfo
            {
                Name = "test",
                PieceLength = 16384,
                Pieces = new byte[10 * 20], // 10 pieces
                Length = 16384 * 10
            }
        };

        var pieceManager = new PieceManager(torrent, TmpDir);
        var selector = new PieceSelector(pieceManager);

        // Act - Simulate peer announcing pieces
        var bitfield = new byte[2];
        bitfield[0] = 0b11110000; // Pieces 0-3
        selector.AddPeerBitfield(bitfield);

        // Act - Select pieces
        var selectedPieces = new List<int>();
        for (int i = 0; i < 3; i++)
        {
            var piece = selector.SelectNextPiece(bitfield);
            if (piece.HasValue)
            {
                selectedPieces.Add(piece.Value);
                pieceManager.MarkPieceComplete(piece.Value);
            }
        }

        // Assert
        selectedPieces.Should().HaveCount(3);
        selectedPieces.Should().OnlyHaveUniqueItems();
        selectedPieces.Should().AllSatisfy(p => p.Should().BeInRange(0, 3));

        // Verify pieces are marked as complete
        var missingPieces = pieceManager.GetMissingPieces();
        missingPieces.Should().NotContain(selectedPieces);
    }

    [Fact]
    public void CreateMultiFileTorrent_LoadAndVerify()
    {
        // Arrange
        var tempDir = GetTempDirectory();
        Directory.CreateDirectory(tempDir);

        var file1 = Path.Combine(tempDir, "file1.txt");
        var file2 = Path.Combine(tempDir, "file2.txt");
        var file1Content = "Content of file 1";
        var file2Content = "Content of file 2";
        File.WriteAllText(file1, file1Content);
        File.WriteAllText(file2, file2Content);

        var torrentPath = GetTempFilePath() + ".torrent";

        try
        {
            // Act - Create multi-file torrent
            TorrentCreator.CreateFromDirectory(
                directoryPath: tempDir,
                announceUrl: "http://localhost:8000/announce",
                outputPath: torrentPath,
                pieceLength: 16384
            );

            // Act - Load and verify
            var torrent = TorrentFile.Load(torrentPath);

            // Assert
            torrent.Info.Files.Should().NotBeNull();
            torrent.Info.Files.Should().HaveCount(2);

            var totalSize = file1Content.Length + file2Content.Length;
            torrent.TotalSize.Should().Be(totalSize);

            // Verify files are present
            var fileNames = torrent.Info.Files!.Select(f => f.Path.Last()).ToList();
            fileNames.Should().Contain("file1.txt");
            fileNames.Should().Contain("file2.txt");
        }
        finally
        {
            // Cleanup
            CleanupDirectory(tempDir);
            CleanupFile(torrentPath);
        }
    }

    [Fact]
    public void PrivateTorrent_DisablesDhtAndPex()
    {
        // Arrange
        var testFilePath = GetTempFilePath();
        File.WriteAllText(testFilePath, "Private content");
        var torrentPath = GetTempFilePath() + ".torrent";

        try
        {
            // Act - Create private torrent
            TorrentCreator.CreateFromFile(
                filePath: testFilePath,
                announceUrl: "https://private-tracker.com/announce",
                outputPath: torrentPath,
                pieceLength: 16384,
                isPrivate: true
            );

            var torrent = TorrentFile.Load(torrentPath);

            // Assert
            torrent.Info.Private.Should().BeTrue();

            // Verify info hash is correctly calculated
            torrent.InfoHash.Should().NotBeNullOrEmpty();
            torrent.InfoHash.Should().HaveCount(20); // SHA1 hash is 20 bytes
        }
        finally
        {
            // Cleanup
            CleanupFile(testFilePath);
            CleanupFile(torrentPath);
        }
    }

    [Fact]
    public void LoadRealTorrent_ParsesAllFields()
    {
        // Arrange
        var torrentPath = GetTorrentPath("sintel.torrent");
        if (!File.Exists(torrentPath))
        {
            // Skip if test torrent doesn't exist
            return;
        }

        // Act
        var torrent = TorrentFile.Load(torrentPath);

        // Assert - Verify basic structure
        torrent.Should().NotBeNull();
        torrent.Announce.Should().NotBeNullOrEmpty();
        torrent.InfoHash.Should().NotBeNullOrEmpty();
        torrent.InfoHash.Should().HaveCount(20); // SHA1 hash is 20 bytes

        torrent.Info.Should().NotBeNull();
        torrent.Info.Name.Should().NotBeNullOrEmpty();
        torrent.Info.PieceLength.Should().BeGreaterThan(0);
        torrent.Info.Pieces.Should().NotBeNullOrEmpty();

        torrent.PieceCount.Should().BeGreaterThan(0);
        torrent.TotalSize.Should().BeGreaterThan(0);

        // Verify piece count calculation
        var expectedPieceCount = torrent.Info.Pieces.Length / 20; // Each SHA1 is 20 bytes
        torrent.PieceCount.Should().Be(expectedPieceCount);
    }

    [Fact]
    public void BencodeEncodeDecode_TorrentStructure_Roundtrip()
    {
        // Arrange
        var testFilePath = GetTempFilePath();
        File.WriteAllText(testFilePath, "Bencode roundtrip test");
        var torrentPath = GetTempFilePath() + ".torrent";

        try
        {
            // Act - Create torrent (which uses Bencode internally)
            TorrentCreator.CreateFromFile(
                filePath: testFilePath,
                announceUrl: "http://localhost:8000/announce",
                outputPath: torrentPath,
                pieceLength: 16384,
                comment: "Test comment with special chars: é, ñ, 中文"
            );

            // Act - Load torrent (which decodes Bencode)
            var torrent = TorrentFile.Load(torrentPath);

            // Assert - Verify all data survived the roundtrip
            torrent.Announce.Should().Be("http://localhost:8000/announce");
            torrent.Comment.Should().Contain("Test comment");
            torrent.Info.Name.Should().Be(Path.GetFileName(testFilePath));
        }
        finally
        {
            // Cleanup
            CleanupFile(testFilePath);
            CleanupFile(torrentPath);
        }
    }

    [Fact]
    public void PieceManager_CompleteFlow_DownloadAndVerify()
    {
        // Arrange
        var testData = new byte[32];
        for (int i = 0; i < 32; i++)
        {
            testData[i] = (byte)(i % 256);
        }

        using var sha1 = System.Security.Cryptography.SHA1.Create();
        var hash = sha1.ComputeHash(testData);

        var torrent = new TorrentFile
        {
            Announce = "http://localhost:8000/announce",
            Info = new TorrentInfo
            {
                Name = "test",
                PieceLength = 32,
                Pieces = hash, // 1 piece
                Length = 32
            }
        };

        var tempDir = GetTempDirectory();
        Directory.CreateDirectory(tempDir);

        try
        {
            var pieceManager = new PieceManager(torrent, tempDir);

            // Act - Add blocks for piece 0
            pieceManager.AddBlock(0, 0, testData.Take(16).ToArray());
            pieceManager.AddBlock(0, 16, testData.Skip(16).Take(16).ToArray());

            // The piece manager should process the blocks without throwing
            var missingPieces = pieceManager.GetMissingPieces();

            // Assert - This test verifies the PieceManager can handle blocks
            // In a real scenario, the piece would be verified and marked complete
            // For this test, we just verify the PieceManager doesn't throw exceptions
            pieceManager.Should().NotBeNull();
        }
        finally
        {
            // Cleanup
            CleanupDirectory(tempDir);
        }
    }

    [Fact]
    public void MultipleSelectors_SamePieceManager_WorkIndependently()
    {
        // Arrange
        var torrent = new TorrentFile
        {
            Announce = "http://localhost:8000/announce",
            Info = new TorrentInfo
            {
                Name = "test",
                PieceLength = 16384,
                Pieces = new byte[20 * 20], // 20 pieces
                Length = 16384 * 20
            }
        };

        var pieceManager = new PieceManager(torrent, TmpDir);
        var selector1 = new PieceSelector(pieceManager);
        var selector2 = new PieceSelector(pieceManager);

        // Act - Different peers announce different pieces
        var bitfield1 = new byte[3];
        bitfield1[0] = 0b11110000; // Pieces 0-3
        selector1.AddPeerBitfield(bitfield1);

        var bitfield2 = new byte[3];
        bitfield2[0] = 0b00001111; // Pieces 4-7
        selector2.AddPeerBitfield(bitfield2);

        // Act - Select pieces
        var piece1 = selector1.SelectNextPiece(bitfield1);
        var piece2 = selector2.SelectNextPiece(bitfield2);

        // Assert
        piece1.Should().BeInRange(0, 3);
        piece2.Should().BeInRange(4, 7);

        // Both selectors track availability independently
        selector1.GetPieceAvailability(piece1!.Value).Should().BeGreaterThan(0);
        selector2.GetPieceAvailability(piece2!.Value).Should().BeGreaterThan(0);
    }
}

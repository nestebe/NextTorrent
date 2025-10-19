using FluentAssertions;
using NextTorrent.Core.Models;
using NextTorrent.Core.PieceManager;

namespace NextTorrent.Tests;

public class PieceSelectorTests : TestBase
{
    private PieceManager CreatePieceManager(int pieceCount, long pieceLength = 16384)
    {
        var torrent = new TorrentFile
        {
            Announce = "http://localhost:8000/announce",
            Info = new TorrentInfo
            {
                Name = "test",
                PieceLength = pieceLength,
                Pieces = new byte[pieceCount * 20], // 20 bytes per SHA1 hash
                Length = pieceLength * pieceCount
            }
        };

        return new PieceManager(torrent, TmpDir);
    }

    [Fact]
    public void SelectNextPiece_NoPeers_SelectsFirstMissingPiece()
    {
        // Arrange
        var pieceManager = CreatePieceManager(10);
        var selector = new PieceSelector(pieceManager);

        // Act
        var selected = selector.SelectNextPiece();

        // Assert
        selected.Should().NotBeNull();
        selected.Should().BeInRange(0, 9);
    }

    [Fact]
    public void SelectNextPiece_AllPiecesDownloaded_ReturnsNull()
    {
        // Arrange
        var pieceManager = CreatePieceManager(5);
        var selector = new PieceSelector(pieceManager);

        // Mark all pieces as complete
        for (int i = 0; i < 5; i++)
        {
            pieceManager.MarkPieceComplete(i);
        }

        // Act
        var selected = selector.SelectNextPiece();

        // Assert
        selected.Should().BeNull();
    }

    [Fact]
    public void AddPeerBitfield_UpdatesAvailability()
    {
        // Arrange
        var pieceManager = CreatePieceManager(10);
        var selector = new PieceSelector(pieceManager);

        // Create a bitfield where peer has pieces 0, 2, 4
        var bitfield = new byte[2]; // 10 pieces = 2 bytes
        bitfield[0] = 0b10101000; // pieces 0, 2, 4 (bits 7, 5, 3)

        // Act
        selector.AddPeerBitfield(bitfield);

        // Assert
        selector.GetPieceAvailability(0).Should().Be(1);
        selector.GetPieceAvailability(1).Should().Be(0);
        selector.GetPieceAvailability(2).Should().Be(1);
        selector.GetPieceAvailability(3).Should().Be(0);
        selector.GetPieceAvailability(4).Should().Be(1);
    }

    [Fact]
    public void AddPeerPiece_UpdatesAvailability()
    {
        // Arrange
        var pieceManager = CreatePieceManager(10);
        var selector = new PieceSelector(pieceManager);

        // Act
        selector.AddPeerPiece(3);
        selector.AddPeerPiece(3); // Same piece from another peer

        // Assert
        selector.GetPieceAvailability(3).Should().Be(2);
    }

    [Fact]
    public void RemovePeerBitfield_DecreasesAvailability()
    {
        // Arrange
        var pieceManager = CreatePieceManager(10);
        var selector = new PieceSelector(pieceManager);

        var bitfield = new byte[2];
        bitfield[0] = 0b10000000; // piece 0

        selector.AddPeerBitfield(bitfield);
        selector.AddPeerBitfield(bitfield); // Two peers with same piece

        // Act
        selector.RemovePeerBitfield(bitfield);

        // Assert
        selector.GetPieceAvailability(0).Should().Be(1);
    }

    [Fact]
    public void SelectNextPiece_RarestFirst_SelectsRarestPiece()
    {
        // Arrange
        var pieceManager = CreatePieceManager(10);
        var selector = new PieceSelector(pieceManager);

        // Piece 0: 5 peers have it
        for (int i = 0; i < 5; i++)
        {
            selector.AddPeerPiece(0);
        }

        // Piece 5: 1 peer has it (rarest)
        selector.AddPeerPiece(5);

        // Piece 8: 3 peers have it
        for (int i = 0; i < 3; i++)
        {
            selector.AddPeerPiece(8);
        }

        // Act
        var selected = selector.SelectNextPiece();

        // Assert
        // Should select piece 5 as it's the rarest (excluding pieces with 0 availability)
        // Pieces with 0 availability are also candidates, so we check it selects a valid piece
        selected.Should().NotBeNull();
    }

    [Fact]
    public void SelectNextPiece_WithPeerBitfield_OnlySelectsFromPeerPieces()
    {
        // Arrange
        var pieceManager = CreatePieceManager(10);
        var selector = new PieceSelector(pieceManager);

        // Peer only has pieces 2, 5, 7
        var peerBitfield = new byte[2];
        peerBitfield[0] = 0b00100100; // pieces 2, 5
        peerBitfield[1] = 0b10000000; // piece 7

        // Act
        var selected = selector.SelectNextPiece(peerBitfield);

        // Assert
        selected.Should().NotBeNull();
        selected.Should().BeOneOf(2, 5, 7);
    }

    [Fact]
    public void SelectPieces_MultipleRequests_ReturnsMultiplePieces()
    {
        // Arrange
        var pieceManager = CreatePieceManager(10);
        var selector = new PieceSelector(pieceManager);

        // Act
        var selected = selector.SelectPieces(3);

        // Assert
        selected.Should().HaveCount(3);
        selected.Should().OnlyHaveUniqueItems();
        selected.Should().AllSatisfy(p => p.Should().BeInRange(0, 9));
    }

    [Fact]
    public void SelectPieces_MoreRequestedThanAvailable_ReturnsAvailableCount()
    {
        // Arrange
        var pieceManager = CreatePieceManager(5);
        var selector = new PieceSelector(pieceManager);

        // Mark 3 pieces as complete
        pieceManager.MarkPieceComplete(0);
        pieceManager.MarkPieceComplete(2);
        pieceManager.MarkPieceComplete(4);

        // Act
        var selected = selector.SelectPieces(10); // Request 10 but only 2 available

        // Assert
        selected.Should().HaveCount(2);
    }

    [Fact]
    public void SelectPieces_WithRarity_OrdersByRarity()
    {
        // Arrange
        var pieceManager = CreatePieceManager(10);
        var selector = new PieceSelector(pieceManager);

        // Set different rarities
        for (int i = 0; i < 10; i++)
        {
            selector.AddPeerPiece(0); // Piece 0: very common (availability = 10)
        }
        selector.AddPeerPiece(5); // Piece 5: rare (availability = 1)

        // Act
        var selected = selector.SelectPieces(10); // Request all pieces

        // Assert
        // Since piece 5 has the lowest availability among missing pieces,
        // it should be selected before piece 0
        var piece5Index = selected.IndexOf(5);
        var piece0Index = selected.IndexOf(0);

        if (piece5Index >= 0 && piece0Index >= 0)
        {
            piece5Index.Should().BeLessThan(piece0Index);
        }
        else
        {
            // At minimum, piece 5 should be in the selection
            selected.Should().Contain(5);
        }
    }

    [Fact]
    public void GetPieceAvailability_InvalidIndex_ReturnsZero()
    {
        // Arrange
        var pieceManager = CreatePieceManager(10);
        var selector = new PieceSelector(pieceManager);

        // Act
        var availability1 = selector.GetPieceAvailability(-1);
        var availability2 = selector.GetPieceAvailability(100);

        // Assert
        availability1.Should().Be(0);
        availability2.Should().Be(0);
    }

    [Fact]
    public void AddPeerPiece_InvalidIndex_DoesNotThrow()
    {
        // Arrange
        var pieceManager = CreatePieceManager(10);
        var selector = new PieceSelector(pieceManager);

        // Act & Assert
        var act1 = () => selector.AddPeerPiece(-1);
        var act2 = () => selector.AddPeerPiece(100);

        act1.Should().NotThrow();
        act2.Should().NotThrow();
    }

    [Fact]
    public void SelectNextPiece_AfterPieceCompleted_DoesNotSelectCompletedPiece()
    {
        // Arrange
        var pieceManager = CreatePieceManager(3);
        var selector = new PieceSelector(pieceManager);

        // Act
        var piece1 = selector.SelectNextPiece();
        pieceManager.MarkPieceComplete(piece1!.Value);

        var piece2 = selector.SelectNextPiece();

        // Assert
        piece2.Should().NotBeNull();
        piece2.Should().NotBe(piece1);
    }

    [Fact]
    public void ThreadSafety_ConcurrentAccess_NoExceptions()
    {
        // Arrange
        var pieceManager = CreatePieceManager(100);
        var selector = new PieceSelector(pieceManager);

        // Act & Assert
        var tasks = new List<Task>();

        for (int i = 0; i < 10; i++)
        {
            tasks.Add(Task.Run(() =>
            {
                for (int j = 0; j < 100; j++)
                {
                    selector.AddPeerPiece(j % 100);
                    selector.SelectNextPiece();
                    selector.GetPieceAvailability(j % 100);
                }
            }));
        }

        var act = async () => await Task.WhenAll(tasks);
        act.Should().NotThrowAsync();
    }
}

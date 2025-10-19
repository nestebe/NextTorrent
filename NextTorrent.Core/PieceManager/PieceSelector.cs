namespace NextTorrent.Core.PieceManager;

/// <summary>
/// Selects pieces to download using various strategies
/// </summary>
public class PieceSelector
{
    private readonly PieceManager _pieceManager;
    private readonly Random _random = new();

    public PieceSelector(PieceManager pieceManager)
    {
        _pieceManager = pieceManager;
    }

    /// <summary>
    /// Selects the next piece to download using a simple sequential strategy
    /// In a real client, this would use rarest-first
    /// </summary>
    public int? SelectNextPiece(byte[]? peerBitfield = null)
    {
        var missingPieces = _pieceManager.GetMissingPieces();

        if (missingPieces.Count == 0)
            return null;

        // Filter by what the peer has (if bitfield provided)
        if (peerBitfield != null)
        {
            missingPieces = missingPieces.Where(p => HasPiece(peerBitfield, p)).ToList();
        }

        if (missingPieces.Count == 0)
            return null;

        // For now, use simple sequential selection
        // In a real client, implement rarest-first strategy
        return missingPieces[0];
    }

    /// <summary>
    /// Selects multiple pieces for a peer
    /// </summary>
    public List<int> SelectPieces(int count, byte[]? peerBitfield = null)
    {
        var pieces = new List<int>();
        var missingPieces = _pieceManager.GetMissingPieces();

        // Filter by what the peer has
        if (peerBitfield != null)
        {
            missingPieces = missingPieces.Where(p => HasPiece(peerBitfield, p)).ToList();
        }

        // Take up to 'count' pieces
        pieces.AddRange(missingPieces.Take(count));

        return pieces;
    }

    private bool HasPiece(byte[] bitfield, int pieceIndex)
    {
        var byteIndex = pieceIndex / 8;
        var bitIndex = 7 - (pieceIndex % 8);

        if (byteIndex >= bitfield.Length)
            return false;

        return (bitfield[byteIndex] & (1 << bitIndex)) != 0;
    }
}

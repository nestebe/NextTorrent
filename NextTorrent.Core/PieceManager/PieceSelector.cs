namespace NextTorrent.Core.PieceManager;

/// <summary>
/// Selects pieces to download using various strategies including rarest-first
/// </summary>
public class PieceSelector
{
    private readonly PieceManager _pieceManager;
    private readonly Random _random = new();
    private readonly int _totalPieces;

    // Track how many peers have each piece (rarity tracking)
    private readonly int[] _pieceAvailability;
    private readonly object _availabilityLock = new();

    public PieceSelector(PieceManager pieceManager)
    {
        _pieceManager = pieceManager;
        _totalPieces = pieceManager.PieceCount;
        _pieceAvailability = new int[_totalPieces];
    }

    /// <summary>
    /// Updates piece availability when a peer sends a bitfield
    /// </summary>
    public void AddPeerBitfield(byte[] bitfield)
    {
        lock (_availabilityLock)
        {
            for (int i = 0; i < _totalPieces; i++)
            {
                if (HasPiece(bitfield, i))
                {
                    _pieceAvailability[i]++;
                }
            }
        }
    }

    /// <summary>
    /// Updates piece availability when a peer sends a Have message
    /// </summary>
    public void AddPeerPiece(int pieceIndex)
    {
        if (pieceIndex < 0 || pieceIndex >= _totalPieces)
            return;

        lock (_availabilityLock)
        {
            _pieceAvailability[pieceIndex]++;
        }
    }

    /// <summary>
    /// Removes a peer's bitfield from availability tracking (when peer disconnects)
    /// </summary>
    public void RemovePeerBitfield(byte[] bitfield)
    {
        lock (_availabilityLock)
        {
            for (int i = 0; i < _totalPieces; i++)
            {
                if (HasPiece(bitfield, i))
                {
                    _pieceAvailability[i] = Math.Max(0, _pieceAvailability[i] - 1);
                }
            }
        }
    }

    /// <summary>
    /// Selects the next piece to download using rarest-first strategy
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

        // Rarest-first strategy: select piece with lowest availability
        lock (_availabilityLock)
        {
            // Sort by rarity (lowest availability first)
            var sortedByRarity = missingPieces
                .OrderBy(p => _pieceAvailability[p])
                .ThenBy(p => _random.Next()) // Randomize among pieces with same rarity
                .ToList();

            return sortedByRarity[0];
        }
    }

    /// <summary>
    /// Selects multiple pieces for a peer using rarest-first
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

        if (missingPieces.Count == 0)
            return pieces;

        // Rarest-first: sort by availability
        lock (_availabilityLock)
        {
            var sortedByRarity = missingPieces
                .OrderBy(p => _pieceAvailability[p])
                .ThenBy(p => _random.Next())
                .Take(count)
                .ToList();

            pieces.AddRange(sortedByRarity);
        }

        return pieces;
    }

    /// <summary>
    /// Gets the availability count for a piece (for debugging/logging)
    /// </summary>
    public int GetPieceAvailability(int pieceIndex)
    {
        if (pieceIndex < 0 || pieceIndex >= _totalPieces)
            return 0;

        lock (_availabilityLock)
        {
            return _pieceAvailability[pieceIndex];
        }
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

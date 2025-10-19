using System.Security.Cryptography;
using NextTorrent.Core.Models;

namespace NextTorrent.Core.PieceManager;

/// <summary>
/// Manages pieces and blocks for a torrent
/// </summary>
public class PieceManager
{
    private const int BlockSize = 16384; // 16 KB - standard block size

    private readonly TorrentFile _torrent;
    private readonly string _downloadPath;
    private readonly byte[] _bitfield;
    private readonly Dictionary<int, Piece> _pieces;
    private readonly object _lock = new();

    public int PieceCount { get; }
    public long TotalSize { get; }
    public long DownloadedBytes => GetBytesDownloaded();

    public PieceManager(TorrentFile torrent, string downloadPath)
    {
        _torrent = torrent ?? throw new ArgumentNullException(nameof(torrent));
        _downloadPath = downloadPath ?? throw new ArgumentNullException(nameof(downloadPath));

        PieceCount = torrent.PieceCount;
        TotalSize = torrent.TotalSize;

        // Initialize bitfield (1 bit per piece)
        var bitfieldSize = (PieceCount + 7) / 8;
        _bitfield = new byte[bitfieldSize];

        _pieces = new Dictionary<int, Piece>();

        // Initialize pieces
        for (int i = 0; i < PieceCount; i++)
        {
            var pieceSize = _torrent.Info.GetPieceSize(i);
            _pieces[i] = new Piece(i, pieceSize, BlockSize);
        }
    }

    /// <summary>
    /// Gets the bitfield representing which pieces we have
    /// </summary>
    public byte[] GetBitfield()
    {
        lock (_lock)
        {
            var result = new byte[_bitfield.Length];
            Buffer.BlockCopy(_bitfield, 0, result, 0, _bitfield.Length);
            return result;
        }
    }

    /// <summary>
    /// Checks if we have a specific piece
    /// </summary>
    public bool HasPiece(int pieceIndex)
    {
        lock (_lock)
        {
            var byteIndex = pieceIndex / 8;
            var bitIndex = 7 - (pieceIndex % 8);

            if (byteIndex >= _bitfield.Length)
                return false;

            return (_bitfield[byteIndex] & (1 << bitIndex)) != 0;
        }
    }

    /// <summary>
    /// Marks a piece as having been downloaded and verified
    /// </summary>
    public void MarkPieceComplete(int pieceIndex)
    {
        lock (_lock)
        {
            var byteIndex = pieceIndex / 8;
            var bitIndex = 7 - (pieceIndex % 8);

            if (byteIndex < _bitfield.Length)
            {
                _bitfield[byteIndex] |= (byte)(1 << bitIndex);
            }
        }
    }

    /// <summary>
    /// Adds a block to a piece
    /// </summary>
    public bool AddBlock(int pieceIndex, int offset, byte[] data)
    {
        lock (_lock)
        {
            if (!_pieces.TryGetValue(pieceIndex, out var piece))
                return false;

            return piece.AddBlock(offset, data);
        }
    }

    /// <summary>
    /// Checks if a piece is complete and verifies its hash
    /// </summary>
    public async Task<bool> VerifyAndSavePieceAsync(int pieceIndex, CancellationToken cancellationToken = default)
    {
        Piece? piece;

        lock (_lock)
        {
            if (!_pieces.TryGetValue(pieceIndex, out piece) || !piece.IsComplete)
                return false;
        }

        // Verify hash
        var pieceData = piece.GetData();
        var hash = SHA1.HashData(pieceData);
        var expectedHash = _torrent.Info.GetPieceHash(pieceIndex);

        if (!hash.SequenceEqual(expectedHash))
        {
            // Hash mismatch - reset piece
            lock (_lock)
            {
                piece.Reset();
            }
            return false;
        }

        // Save to disk
        await SavePieceAsync(pieceIndex, pieceData, cancellationToken);

        // Mark as complete
        lock (_lock)
        {
            MarkPieceComplete(pieceIndex);
        }

        return true;
    }

    /// <summary>
    /// Saves a piece to disk
    /// </summary>
    private async Task SavePieceAsync(int pieceIndex, byte[] data, CancellationToken cancellationToken)
    {
        var pieceOffset = (long)pieceIndex * _torrent.Info.PieceLength;

        if (_torrent.Info.IsSingleFile)
        {
            // Single file mode
            var filePath = Path.Combine(_downloadPath, _torrent.Info.Name);
            var directory = Path.GetDirectoryName(filePath);

            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await using var file = new FileStream(
                filePath,
                FileMode.OpenOrCreate,
                FileAccess.Write,
                FileShare.None,
                4096,
                FileOptions.Asynchronous);

            file.Seek(pieceOffset, SeekOrigin.Begin);
            await file.WriteAsync(data, cancellationToken);
        }
        else
        {
            // Multi-file mode
            await SavePieceMultiFileAsync(pieceOffset, data, cancellationToken);
        }
    }

    /// <summary>
    /// Saves a piece in multi-file mode
    /// </summary>
    private async Task SavePieceMultiFileAsync(long pieceOffset, byte[] data, CancellationToken cancellationToken)
    {
        var files = _torrent.Info.Files!;
        var dataOffset = 0;
        var currentFileOffset = 0L;

        foreach (var file in files)
        {
            var fileStart = currentFileOffset;
            var fileEnd = currentFileOffset + file.Length;

            // Check if this piece overlaps with this file
            if (pieceOffset < fileEnd && pieceOffset + data.Length > fileStart)
            {
                var filePath = Path.Combine(_downloadPath, _torrent.Info.Name, file.FullPath);
                var directory = Path.GetDirectoryName(filePath);

                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                // Calculate the portion of the piece that belongs to this file
                var writeStart = Math.Max(0, pieceOffset - fileStart);
                var writeEnd = Math.Min(file.Length, pieceOffset + data.Length - fileStart);
                var writeLength = (int)(writeEnd - writeStart);

                await using var fileStream = new FileStream(
                    filePath,
                    FileMode.OpenOrCreate,
                    FileAccess.Write,
                    FileShare.None,
                    4096,
                    FileOptions.Asynchronous);

                fileStream.Seek(writeStart, SeekOrigin.Begin);
                await fileStream.WriteAsync(data.AsMemory(dataOffset, writeLength), cancellationToken);

                dataOffset += writeLength;

                if (dataOffset >= data.Length)
                    break;
            }

            currentFileOffset += file.Length;
        }
    }

    /// <summary>
    /// Gets the next block to request for a piece
    /// </summary>
    public BlockRequest? GetNextBlockRequest(int pieceIndex)
    {
        lock (_lock)
        {
            if (HasPiece(pieceIndex))
                return null;

            if (!_pieces.TryGetValue(pieceIndex, out var piece))
                return null;

            return piece.GetNextBlockRequest();
        }
    }

    /// <summary>
    /// Marks a block as pending (requested but not yet received)
    /// </summary>
    public void MarkBlockAsPending(int pieceIndex, int offset)
    {
        lock (_lock)
        {
            if (_pieces.TryGetValue(pieceIndex, out var piece))
            {
                piece.MarkBlockAsPending(offset);
            }
        }
    }

    /// <summary>
    /// Gets a list of pieces we don't have
    /// </summary>
    public List<int> GetMissingPieces()
    {
        lock (_lock)
        {
            var missing = new List<int>();

            for (int i = 0; i < PieceCount; i++)
            {
                if (!HasPiece(i))
                {
                    missing.Add(i);
                }
            }

            return missing;
        }
    }

    /// <summary>
    /// Gets download progress (0.0 to 1.0)
    /// </summary>
    public double GetProgress()
    {
        lock (_lock)
        {
            var completedPieces = 0;

            for (int i = 0; i < PieceCount; i++)
            {
                if (HasPiece(i))
                {
                    completedPieces++;
                }
            }

            return (double)completedPieces / PieceCount;
        }
    }

    /// <summary>
    /// Gets the number of bytes downloaded
    /// </summary>
    public long GetBytesDownloaded()
    {
        lock (_lock)
        {
            long bytes = 0;

            for (int i = 0; i < PieceCount; i++)
            {
                if (HasPiece(i))
                {
                    bytes += _torrent.Info.GetPieceSize(i);
                }
            }

            return bytes;
        }
    }

    /// <summary>
    /// Checks if the download is complete
    /// </summary>
    public bool IsComplete()
    {
        lock (_lock)
        {
            for (int i = 0; i < PieceCount; i++)
            {
                if (!HasPiece(i))
                {
                    return false;
                }
            }

            return true;
        }
    }
}

/// <summary>
/// Represents a piece of the torrent
/// </summary>
internal class Piece
{
    private readonly int _index;
    private readonly long _size;
    private readonly int _blockSize;
    private readonly byte[] _data;
    private readonly bool[] _blocks;
    private readonly bool[] _pendingBlocks; // Tracks blocks that are requested but not yet received

    public bool IsComplete { get; private set; }

    public Piece(int index, long size, int blockSize)
    {
        _index = index;
        _size = size;
        _blockSize = blockSize;
        _data = new byte[size];

        var blockCount = (int)((size + blockSize - 1) / blockSize);
        _blocks = new bool[blockCount];
        _pendingBlocks = new bool[blockCount];
    }

    public bool AddBlock(int offset, byte[] data)
    {
        if (offset < 0 || offset + data.Length > _size)
            return false;

        var blockIndex = offset / _blockSize;

        if (blockIndex >= _blocks.Length)
            return false;

        if (_blocks[blockIndex])
            return false; // Already have this block

        Buffer.BlockCopy(data, 0, _data, offset, data.Length);
        _blocks[blockIndex] = true;
        _pendingBlocks[blockIndex] = false; // Clear pending flag when we receive the block

        // Check if piece is complete
        IsComplete = _blocks.All(b => b);

        return true;
    }

    public void MarkBlockAsPending(int offset)
    {
        var blockIndex = offset / _blockSize;
        if (blockIndex >= 0 && blockIndex < _pendingBlocks.Length)
        {
            _pendingBlocks[blockIndex] = true;
        }
    }

    public BlockRequest? GetNextBlockRequest()
    {
        for (int i = 0; i < _blocks.Length; i++)
        {
            // Skip blocks that are already received OR currently pending
            if (!_blocks[i] && !_pendingBlocks[i])
            {
                var offset = i * _blockSize;
                var length = (int)Math.Min(_blockSize, _size - offset);

                return new BlockRequest(_index, offset, length);
            }
        }

        return null;
    }

    public byte[] GetData()
    {
        var result = new byte[_size];
        Buffer.BlockCopy(_data, 0, result, 0, (int)_size);
        return result;
    }

    public void Reset()
    {
        Array.Clear(_data, 0, _data.Length);
        Array.Clear(_blocks, 0, _blocks.Length);
        IsComplete = false;
    }
}

/// <summary>
/// Represents a block request
/// </summary>
public record BlockRequest(int PieceIndex, int Offset, int Length);

using NextTorrent.Core.PieceManager;

namespace NextTorrent.Core.Download;

/// <summary>
/// Coordinates block downloads across multiple peers
/// </summary>
public class DownloadCoordinator
{
    private readonly HashSet<BlockRequest> _pendingBlocks = new();
    private readonly Dictionary<BlockRequest, DateTime> _requestTimes = new();
    private readonly object _lock = new();
    private readonly TimeSpan _requestTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Requests a block for download
    /// </summary>
    public bool RequestBlock(BlockRequest block)
    {
        lock (_lock)
        {
            if (_pendingBlocks.Contains(block))
                return false;

            _pendingBlocks.Add(block);
            _requestTimes[block] = DateTime.UtcNow;
            return true;
        }
    }

    /// <summary>
    /// Marks a block as completed
    /// </summary>
    public void CompleteBlock(BlockRequest block)
    {
        lock (_lock)
        {
            _pendingBlocks.Remove(block);
            _requestTimes.Remove(block);
        }
    }

    /// <summary>
    /// Checks if a block is already being downloaded
    /// </summary>
    public bool IsBlockPending(BlockRequest block)
    {
        lock (_lock)
        {
            return _pendingBlocks.Contains(block);
        }
    }

    /// <summary>
    /// Clears timed out requests
    /// </summary>
    public List<BlockRequest> GetTimedOutRequests()
    {
        lock (_lock)
        {
            var now = DateTime.UtcNow;
            var timedOut = new List<BlockRequest>();

            foreach (var kvp in _requestTimes.ToList())
            {
                if (now - kvp.Value > _requestTimeout)
                {
                    timedOut.Add(kvp.Key);
                    _pendingBlocks.Remove(kvp.Key);
                    _requestTimes.Remove(kvp.Key);
                }
            }

            return timedOut;
        }
    }

    /// <summary>
    /// Gets the number of pending requests
    /// </summary>
    public int PendingCount
    {
        get
        {
            lock (_lock)
            {
                return _pendingBlocks.Count;
            }
        }
    }
}

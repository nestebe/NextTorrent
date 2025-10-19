namespace NextTorrent.Core.Utp;

/// <summary>
/// BEP 29 - LEDBAT (Low Extra Delay Background Transport) congestion control
/// </summary>
public class LedbatCongestionControl
{
    // LEDBAT constants
    private const int TARGET_DELAY_MS = 100;        // Target one-way delay: 100ms
    private const int MIN_WINDOW_SIZE = 2;          // Minimum congestion window (packets)
    private const int MAX_WINDOW_SIZE = 1000;       // Maximum congestion window (packets)
    private const int INITIAL_WINDOW_SIZE = 10;     // Initial window size
    private const double GAIN = 1.0;                 // Controller gain

    // State
    private double _currentWindowSize;
    private readonly Queue<DelayMeasurement> _delayHistory;
    private const int DELAY_HISTORY_SIZE = 100;

    private readonly object _lock = new();

    public LedbatCongestionControl()
    {
        _currentWindowSize = INITIAL_WINDOW_SIZE;
        _delayHistory = new Queue<DelayMeasurement>();
    }

    /// <summary>
    /// Gets the current congestion window size in packets
    /// </summary>
    public int CurrentWindowSize
    {
        get
        {
            lock (_lock)
            {
                return (int)Math.Ceiling(_currentWindowSize);
            }
        }
    }

    /// <summary>
    /// Gets the current window size in bytes (assuming 1500 byte MTU)
    /// </summary>
    public uint CurrentWindowBytes => (uint)(CurrentWindowSize * 1500);

    /// <summary>
    /// Updates congestion control based on measured delay
    /// </summary>
    /// <param name="oneWayDelayMs">One-way delay in milliseconds</param>
    public void OnDelaySample(double oneWayDelayMs)
    {
        lock (_lock)
        {
            // Add to delay history
            _delayHistory.Enqueue(new DelayMeasurement
            {
                Delay = oneWayDelayMs,
                Timestamp = DateTime.UtcNow
            });

            // Keep history size limited
            while (_delayHistory.Count > DELAY_HISTORY_SIZE)
            {
                _delayHistory.Dequeue();
            }

            // Calculate base delay (minimum delay in recent history)
            var baseDelay = _delayHistory.Min(d => d.Delay);

            // Calculate queuing delay
            var queuingDelay = oneWayDelayMs - baseDelay;

            // LEDBAT algorithm: adjust window based on delay
            var offTarget = TARGET_DELAY_MS - queuingDelay;

            // Controller: increase/decrease window based on delay offset
            var windowAdjustment = GAIN * offTarget / TARGET_DELAY_MS;

            _currentWindowSize += windowAdjustment;

            // Clamp window size
            _currentWindowSize = Math.Max(MIN_WINDOW_SIZE, Math.Min(MAX_WINDOW_SIZE, _currentWindowSize));
        }
    }

    /// <summary>
    /// Called when a packet is lost - reduce window
    /// </summary>
    public void OnPacketLoss()
    {
        lock (_lock)
        {
            // Reduce window on packet loss (similar to TCP)
            _currentWindowSize = Math.Max(MIN_WINDOW_SIZE, _currentWindowSize * 0.5);
        }
    }

    /// <summary>
    /// Called when a packet is successfully acknowledged
    /// </summary>
    public void OnPacketAcknowledged()
    {
        lock (_lock)
        {
            // Slow increase when packets are acked (additive increase)
            if (_currentWindowSize < MAX_WINDOW_SIZE)
            {
                _currentWindowSize += 1.0 / _currentWindowSize;
            }
        }
    }

    /// <summary>
    /// Resets the congestion control state
    /// </summary>
    public void Reset()
    {
        lock (_lock)
        {
            _currentWindowSize = INITIAL_WINDOW_SIZE;
            _delayHistory.Clear();
        }
    }

    /// <summary>
    /// Gets statistics for debugging
    /// </summary>
    public CongestionStats GetStats()
    {
        lock (_lock)
        {
            var baseDelay = _delayHistory.Count > 0 ? _delayHistory.Min(d => d.Delay) : 0;
            var currentDelay = _delayHistory.Count > 0 ? _delayHistory.Last().Delay : 0;

            return new CongestionStats
            {
                WindowSize = (int)_currentWindowSize,
                WindowBytes = CurrentWindowBytes,
                BaseDelay = baseDelay,
                CurrentDelay = currentDelay,
                QueuingDelay = currentDelay - baseDelay
            };
        }
    }

    private class DelayMeasurement
    {
        public double Delay { get; set; }
        public DateTime Timestamp { get; set; }
    }
}

/// <summary>
/// Congestion control statistics
/// </summary>
public class CongestionStats
{
    public int WindowSize { get; set; }
    public uint WindowBytes { get; set; }
    public double BaseDelay { get; set; }
    public double CurrentDelay { get; set; }
    public double QueuingDelay { get; set; }
}

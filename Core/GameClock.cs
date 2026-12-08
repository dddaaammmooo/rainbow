namespace RainbowIslands.Core;

/// <summary>
/// Fixed 60 Hz simulation clock so frame-counted timers and state transitions run deterministically.
/// </summary>
public sealed class GameClock
{
    public const double FixedDelta = 1.0 / 60.0;
    private const double MaxFrameTime = 0.1;

    private double _accumulator;
    public long TotalTicks { get; private set; }

    /// <summary>
    /// Accumulates elapsed frame time and returns how many fixed 60 Hz ticks should be stepped.
    /// </summary>
    public int ConsumeTicks(double elapsedSeconds)
    {
        _accumulator += Math.Min(elapsedSeconds, MaxFrameTime);
        int ticks = 0;
        while (_accumulator >= FixedDelta)
        {
            _accumulator -= FixedDelta;
            TotalTicks++;
            ticks++;
        }
        return ticks;
    }

    /// <summary>
    /// Clears the accumulated fractional time and resets the total tick counter.
    /// </summary>
    public void Reset()
    {
        _accumulator = 0;
        TotalTicks = 0;
    }
}

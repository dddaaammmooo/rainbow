namespace RainbowIslands.World;

/// <summary>
/// Hurry-Up rising water state machine: waits 420 ticks after triggering, then rises
/// 8 px (1 tile row) every 80 ticks up to 24 rows (192 px) above the camera floor.
/// </summary>
public sealed class RisingWaterState
{
    public const int GraceDelayTicks = 420;
    public const int RiseIntervalTicks = 80;
    public const int RiseStepPx = 8;
    public const int MaxRiseRows = 24;
    public const int MaxRisePx = MaxRiseRows * RiseStepPx; // 192 px

    public bool IsArmed { get; private set; }
    public bool IsRising { get; private set; }
    public int GraceTicksRemaining { get; private set; }
    public int StepTickCounter { get; private set; }
    public int RisenRows { get; private set; }
    public int RisenPx => RisenRows * RiseStepPx;
    public float FloorY { get; private set; }
    public float SurfaceY => IsArmed ? FloorY - RisenPx : FloorY + 24f;

    /// <summary>
    /// Resets the rising water to an unarmed state anchored at the given floor Y coordinate.
    /// </summary>
    public void Reset(float floorY)
    {
        IsArmed = false;
        IsRising = false;
        GraceTicksRemaining = GraceDelayTicks;
        StepTickCounter = 0;
        RisenRows = 0;
        FloorY = floorY;
    }

    /// <summary>
    /// Arms the Hurry-Up water sequence, starting the grace-period countdown before water rises.
    /// </summary>
    public void Arm(float? floorY = null)
    {
        if (IsArmed)
            return;

        if (floorY.HasValue)
            FloorY = floorY.Value;

        IsArmed = true;
        IsRising = false;
        GraceTicksRemaining = GraceDelayTicks;
        StepTickCounter = 0;
        RisenRows = 0;
    }

    /// <summary>
    /// Advances the grace timer or raises the water level by one tile row at each interval.
    /// </summary>
    public void Tick()
    {
        if (!IsArmed)
            return;

        if (GraceTicksRemaining > 0)
        {
            GraceTicksRemaining--;
            if (GraceTicksRemaining == 0)
                IsRising = true;
            return;
        }

        IsRising = true;
        if (RisenRows >= MaxRiseRows)
            return;

        StepTickCounter++;
        if (StepTickCounter >= RiseIntervalTicks)
        {
            StepTickCounter = 0;
            RisenRows++;
        }
    }

    /// <summary>
    /// Returns true if a vulnerable player's feet have reached or fallen below the water surface.
    /// </summary>
    public bool IsSubmerged(float playerBottomY, bool isInvulnerable) =>
        IsArmed && !isInvulnerable && playerBottomY >= SurfaceY;
}

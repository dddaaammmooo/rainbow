using Microsoft.Xna.Framework;
using RainbowIslands.Core;
using RainbowIslands.Data;
using RainbowIslands.World;

namespace RainbowIslands.Entities;

/// <summary>
/// Lifecycle stages of a pooled rainbow arc from formation through dissolve or falling shatter.
/// </summary>
public enum RainbowLifecycleState
{
    Inactive = 0x00,
    Forming = 0x04,
    Active = 0x08,
    Dissolving = 0x0C,
    Expiring = 0x10,
    Falling = 0x14,
}

/// <summary>
/// A 64x32 rainbow platform slot supporting formation, active hold, dissolve,
/// pool-pressure eviction, and 6 px/frame falling shatter cascades.
/// </summary>
public sealed partial class RainbowArc : IRainbowSurface
{
    public const float ArcWidth = 64f;
    public const float ArcHeight = 32f;
    public const int SingleFormationSteps = 24;
    public const int MultiFormationSteps = 16;
    public const int ActiveDurationTicks = 300;
    public const int NormalDissolveTicks = 90;
    public const int PressureDissolveTicks = 30;
    public const int NegativeExpireTicks = 15;
    public const int ExpireAnimationTicks = 16;  // 4 frames * 4 ticks
    public const float FallingSpeedPerTick = 6f;

    private static readonly float[] ContourCumulativeY = BuildContourCumulative();

    /// <summary>
    /// Precomputes the cumulative vertical contour offsets used when walking across a rainbow arc.
    /// </summary>
    private static float[] BuildContourCumulative()
    {
        var table = PhysicsAndRewardTables.PlayerRainbowContour;
        var result = new float[table.Length];
        int sum = 0;
        for (int i = 0; i < table.Length; i++)
        {
            result[i] = sum;
            sum += table[i];
        }
        return result;
    }

    public int SlotIndex { get; }
    public Vector2 Position { get; internal set; }
    public bool FacingRight { get; private set; }
    public RainbowLifecycleState State { get; private set; } = RainbowLifecycleState.Inactive;

    public int FormationStep { get; private set; }
    public int TotalFormationSteps { get; private set; } = SingleFormationSteps;
    public bool FastFormation { get; private set; }
    public int ActiveTimer { get; private set; }
    public int DissolveTimer { get; private set; }
    public int ExpireTimer { get; private set; }
    public int FallTicks { get; private set; }
    public bool PendingShatter { get; private set; }
    public int CascadeGroupId { get; private set; }

    public bool IsActiveInPool => State != RainbowLifecycleState.Inactive;
    public bool IsAlive => IsActiveInPool;
    public bool IsForming => State == RainbowLifecycleState.Forming;
    public bool IsFalling => State == RainbowLifecycleState.Falling;
    public bool IsDissolving => State == RainbowLifecycleState.Dissolving || State == RainbowLifecycleState.Expiring;
    public bool IsShattering => State == RainbowLifecycleState.Falling;
    public bool IsSolidForStanding => State is RainbowLifecycleState.Forming or RainbowLifecycleState.Active or RainbowLifecycleState.Dissolving;

    public float Growth => TotalFormationSteps <= 0
        ? 1f
        : Math.Clamp((float)FormationStep / TotalFormationSteps, 0f, 1f);

    public Rectangle Bounds => IsForming ? GrowingRect(4, 4, (int)ArcWidth - 8, (int)ArcHeight - 6, 8)
        : new Rectangle((int)MathF.Round(Position.X) + 4, (int)MathF.Round(Position.Y) + 4, (int)ArcWidth - 8, (int)ArcHeight - 6);

    public Rectangle PlatformRect => IsForming ? GrowingRect(8, 4, (int)ArcWidth - 16, 6, 12)
        : new Rectangle((int)MathF.Round(Position.X) + 8, (int)MathF.Round(Position.Y) + 4, (int)ArcWidth - 16, 6);

    /// <summary>
    /// Computes a horizontally growing bounding rectangle proportional to the arc's current formation progress.
    /// </summary>
    private Rectangle GrowingRect(int xOffset, int yOffset, int fullWidth, int height, int minimumWidth)
    {
        int width = Math.Max(minimumWidth, (int)(fullWidth * Growth));
        int x = (int)MathF.Round(Position.X) + xOffset;
        if (!FacingRight) x += fullWidth - width;
        return new Rectangle(x, (int)MathF.Round(Position.Y) + yOffset, width, height);
    }

    /// <summary>
    /// Creates an inactive rainbow arc slot owned by a RainbowSystem pool.
    /// </summary>
    public RainbowArc(int slotIndex)
    {
        SlotIndex = slotIndex;
    }

    /// <summary>
    /// Creates and immediately spawns a standalone rainbow arc at the given position.
    /// </summary>
    public RainbowArc(Vector2 position, bool facingRight)
    {
        SlotIndex = 0;
        Spawn(position, facingRight, isMultiCast: false, fastRainbow: false, cascadeGroupId: 0);
    }

    /// <summary>
    /// Activates this slot at the specified position and begins its formation sequence.
    /// </summary>
    internal void Spawn(Vector2 position, bool facingRight, bool isMultiCast, bool fastRainbow, int cascadeGroupId)
    {
        Position = position;
        FacingRight = facingRight;
        State = RainbowLifecycleState.Forming;
        FormationStep = 0;
        TotalFormationSteps = isMultiCast ? MultiFormationSteps : SingleFormationSteps;
        FastFormation = fastRainbow;
        ActiveTimer = ActiveDurationTicks;
        DissolveTimer = 0;
        ExpireTimer = 0;
        FallTicks = 0;
        PendingShatter = false;
        CascadeGroupId = cascadeGroupId;
    }

    /// <summary>
    /// Returns this slot to the inactive pool state and resets all timers.
    /// </summary>
    internal void Deactivate()
    {
        State = RainbowLifecycleState.Inactive;
        FormationStep = 0;
        ActiveTimer = 0;
        DissolveTimer = 0;
        ExpireTimer = 0;
        FallTicks = 0;
        PendingShatter = false;
    }

    /// <summary>
    /// Samples the walkable top surface Y coordinate of the rainbow contour at the given world X position.
    /// </summary>
    public float GetSurfaceYAtX(float worldX)
    {
        float localX = worldX - Position.X;
        float t = Math.Clamp((localX - 4f) / (ArcWidth - 8f), 0f, 1f);
        if (!FacingRight)
            t = 1f - t;

        int index = Math.Clamp((int)MathF.Round(t * (ContourCumulativeY.Length - 1)), 0, ContourCumulativeY.Length - 1);
        return Position.Y + 32f + ContourCumulativeY[index];
    }

    /// <summary>Queues a shatter request consumed on the next rainbow tick (+10 BCD).</summary>
    public void RequestPlayerFallShatter()
    {
        if (State is RainbowLifecycleState.Forming or RainbowLifecycleState.Active or RainbowLifecycleState.Dissolving)
            PendingShatter = true;
    }

    /// <summary>Triggers an immediate 6 px/frame falling shatter.</summary>
    public void TriggerFallCascade()
    {
        if (State is RainbowLifecycleState.Inactive or RainbowLifecycleState.Falling or RainbowLifecycleState.Expiring)
            return;

        PendingShatter = false;
        State = RainbowLifecycleState.Falling;
        FallTicks = 0;
    }

    /// <summary>Alias for legacy callers.</summary>
    public void TriggerShatter() => TriggerFallCascade();

    /// <summary>Shortens active hold to 30 ticks under pool pressure (or expires if already dissolving).</summary>
    public void TriggerPoolPressureEviction()
    {
        if (State == RainbowLifecycleState.Active)
        {
            State = RainbowLifecycleState.Dissolving;
            DissolveTimer = PressureDissolveTicks;
        }
        else if (State == RainbowLifecycleState.Dissolving && DissolveTimer >= PressureDissolveTicks)
        {
            State = RainbowLifecycleState.Expiring;
            ExpireTimer = ExpireAnimationTicks;
        }
    }

    /// <summary>Shortens remaining dissolve time to 15 ticks after an underside hit.</summary>
    public void TriggerNegativeHitExpire()
    {
        if (State is RainbowLifecycleState.Active or RainbowLifecycleState.Forming)
        {
            State = RainbowLifecycleState.Dissolving;
            DissolveTimer = NegativeExpireTicks;
        }
        else if (State == RainbowLifecycleState.Dissolving && DissolveTimer > NegativeExpireTicks)
        {
            DissolveTimer = NegativeExpireTicks;
        }
    }

    /// <summary>
    /// Advances the rainbow's lifecycle state and falling physics by one simulation tick.
    /// </summary>
    internal bool Tick(TileMap? map, bool fastRainbow)
    {
        if (PendingShatter && State is RainbowLifecycleState.Forming or RainbowLifecycleState.Active or RainbowLifecycleState.Dissolving)
        {
            // Consume queued shatter request and enter Falling state without advancing Y on this tick.
            PendingShatter = false;
            State = RainbowLifecycleState.Falling;
            FallTicks = 0;
            return false;
        }

        switch (State)
        {
            case RainbowLifecycleState.Inactive:
                return false;

            case RainbowLifecycleState.Forming:
            {
                int iterations = 1 + (fastRainbow ? 1 : 0);
                for (int i = 0; i < iterations; i++)
                {
                    FormationStep++;
                    if (FormationStep >= TotalFormationSteps)
                    {
                        State = RainbowLifecycleState.Active;
                        ActiveTimer = ActiveDurationTicks;
                        break;
                    }
                }
                break;
            }

            case RainbowLifecycleState.Active:
                ActiveTimer--;
                if (ActiveTimer <= 0)
                {
                    State = RainbowLifecycleState.Dissolving;
                    DissolveTimer = NormalDissolveTicks;
                }
                break;

            case RainbowLifecycleState.Dissolving:
                DissolveTimer--;
                if (DissolveTimer <= 0)
                {
                    State = RainbowLifecycleState.Expiring;
                    ExpireTimer = ExpireAnimationTicks;
                }
                break;

            case RainbowLifecycleState.Expiring:
                ExpireTimer--;
                if (ExpireTimer <= 0)
                    Deactivate();
                break;

            case RainbowLifecycleState.Falling:
            {
                Position = new Vector2(Position.X, Position.Y + FallingSpeedPerTick);
                FallTicks++;
                float fallLimit = (map?.PixelHeight ?? 1024f) + ArcHeight;
                if (Position.Y > fallLimit)
                    Deactivate();
                return false;
            }
        }

        return false;
    }

    /// <summary>
    /// Returns the sprite sheet frame index corresponding to the arc's current lifecycle state.
    /// </summary>
    public int GetCurrentArcSpriteFrame()
    {
        return State switch
        {
            RainbowLifecycleState.Forming => Math.Clamp(FormationStep, 0, 15),
            RainbowLifecycleState.Active => 16,
            RainbowLifecycleState.Dissolving => (DissolveTimer % 8 < 4) ? 17 : 16,
            RainbowLifecycleState.Expiring => 18 + Math.Clamp(3 - (ExpireTimer * 4 / ExpireAnimationTicks), 0, 3),
            RainbowLifecycleState.Falling => 24 + ((Math.Max(0, FallTicks) / 3) % 4),
            _ => 16,
        };
    }

    /// <summary>
    /// Gets the leading-edge sparkle frame and world position while the rainbow is forming.
    /// </summary>
    public bool TryGetSparkleState(out int frameIndex, out Vector2 worldPosition)
    {
        if (State != RainbowLifecycleState.Forming || FormationStep >= PhysicsAndRewardTables.SparkleAtlasFrames.Length)
        {
            frameIndex = 0;
            worldPosition = Vector2.Zero;
            return false;
        }

        var offsets = PhysicsAndRewardTables.SparkleOffsets;
        var tip = offsets[Math.Min(FormationStep, offsets.Length - 1)];
        int dx = FacingRight ? tip.Dx : -tip.Dx;
        frameIndex = PhysicsAndRewardTables.SparkleAtlasFrames[FormationStep];
        worldPosition = Position + new Vector2(ArcWidth * 0.5f + dx - 16f, ArcHeight * 0.5f + tip.Dy - 16f);
        return true;
    }
}

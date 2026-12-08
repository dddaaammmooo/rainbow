using Microsoft.Xna.Framework;
using RainbowIslands.Core;
using RainbowIslands.World;

namespace RainbowIslands.Entities.Enemies;

/// <summary>
/// Motion profiles available for enemy projectiles.
/// </summary>
public enum ProjectileMotionMode
{
    Linear = 0,
    GravityBounce = 1,
    SteeringMissile = 2,
    DownwardDrop = 3
}

/// <summary>
/// Enemy projectile supporting linear, gravity-arc/bouncing, downward drop,
/// and 32-heading steering missile modes.
/// </summary>
public sealed class EnemyProjectile
{
    public string SpriteKey { get; set; }
    public int SpriteFrame { get; set; }
    public Vector2 Position { get; set; }
    public Vector2 Velocity { get; set; }
    public int Damage { get; set; }
    public bool IsAlive { get; set; } = true;

    public int Width { get; set; } = 16;
    public int Height { get; set; } = 16;
    public ProjectileMotionMode MotionMode { get; set; } = ProjectileMotionMode.Linear;

    public float Gravity { get; set; }
    public int BouncesRemaining { get; set; }
    public int LifetimeTicks { get; set; }
    public bool DestroyOnTerrain { get; set; } = true;
    public bool DestroyOnRainbow { get; set; } = true;

    // Steering missile state (heading, turn delay, remaining turns)
    public int Heading32 { get; set; }
    public float Speed { get; set; }
    public int SteerDelayTicks { get; set; }
    public int SteerBudgetRemaining { get; set; }
    public int SteerIntervalTicks { get; set; } = 6;

    private int _animTick;
    private int _steerCooldown;

    public Rectangle Bounds => new(
        (int)Position.X + 2,
        (int)Position.Y + 2,
        Math.Max(4, Width - 4),
        Math.Max(4, Height - 4));

    /// <summary>
    /// Creates an enemy projectile with the given position, velocity, sprite, damage, and lifetime.
    /// </summary>
    public EnemyProjectile(
        Vector2 position,
        Vector2 velocity,
        string spriteKey = "combat_bomb",
        int spriteFrame = 0,
        int damage = 1,
        int lifetimeTicks = 180)
    {
        Position = position;
        Velocity = velocity;
        SpriteKey = spriteKey;
        SpriteFrame = spriteFrame;
        Damage = damage;
        LifetimeTicks = lifetimeTicks;
        Speed = velocity.Length();
        Heading32 = ArcadeMath.GetAimHeading32(0f, 0f, velocity.X, velocity.Y);
    }

    /// <summary>
    /// Creates a linear projectile aimed from origin toward target
    /// using a 32-way heading.
    /// </summary>
    public static EnemyProjectile CreateAimed(
        Vector2 origin,
        Vector2 target,
        float speed,
        string spriteKey = "combat_bomb",
        int spriteFrame = 0,
        int damage = 1,
        int lifetimeTicks = 180)
    {
        int heading = ArcadeMath.GetAimHeading32(origin.X, origin.Y, target.X, target.Y);
        Vector2 dir = ArcadeMath.Heading32ToUnitVector(heading);
        return new EnemyProjectile(origin, dir * speed, spriteKey, spriteFrame, damage, lifetimeTicks)
        {
            Heading32 = heading,
            Speed = speed,
            MotionMode = ProjectileMotionMode.Linear
        };
    }

    /// <summary>
    /// Creates a linear projectile traveling along a 32-way heading.
    /// </summary>
    public static EnemyProjectile CreateFromHeading32(
        Vector2 origin,
        int heading32,
        float speed,
        string spriteKey = "combat_bomb",
        int spriteFrame = 0,
        int damage = 1,
        int lifetimeTicks = 180)
    {
        int h = heading32 & 0x1F;
        Vector2 dir = ArcadeMath.Heading32ToUnitVector(h);
        return new EnemyProjectile(origin, dir * speed, spriteKey, spriteFrame, damage, lifetimeTicks)
        {
            Heading32 = h,
            Speed = speed,
            MotionMode = ProjectileMotionMode.Linear
        };
    }

    /// <summary>
    /// Creates a gravity-affected projectile that bounces off terrain and screen walls.
    /// </summary>
    public static EnemyProjectile CreateGravityArc(
        Vector2 origin,
        Vector2 initialVelocity,
        float gravity = 0.08f,
        int maxBounces = 2,
        int lifetimeTicks = 90,
        string spriteKey = "combat_bomb",
        int spriteFrame = 0,
        int damage = 1)
    {
        return new EnemyProjectile(origin, initialVelocity, spriteKey, spriteFrame, damage, lifetimeTicks)
        {
            MotionMode = ProjectileMotionMode.GravityBounce,
            Gravity = gravity,
            BouncesRemaining = maxBounces,
            DestroyOnTerrain = true
        };
    }

    /// <summary>
    /// Creates a homing missile that periodically steers its 32-way heading toward the player.
    /// </summary>
    public static EnemyProjectile CreateSteeringMissile(
        Vector2 origin,
        int initialHeading32,
        float speed = 1.6f,
        int steerDelayTicks = 20,
        int steerBudget = 8,
        int steerIntervalTicks = 6,
        string spriteKey = "combat_bomb",
        int spriteFrame = 0,
        int damage = 1)
    {
        int h = initialHeading32 & 0x1F;
        Vector2 dir = ArcadeMath.Heading32ToUnitVector(h);
        return new EnemyProjectile(origin, dir * speed, spriteKey, spriteFrame, damage, lifetimeTicks: 240)
        {
            MotionMode = ProjectileMotionMode.SteeringMissile,
            Heading32 = h,
            Speed = speed,
            SteerDelayTicks = steerDelayTicks,
            SteerBudgetRemaining = steerBudget,
            SteerIntervalTicks = steerIntervalTicks,
            DestroyOnTerrain = false,
            DestroyOnRainbow = true
        };
    }

    /// <summary>
    /// Advances the projectile by one simulation tick, handling animation, steering,
    /// gravity, rainbow absorption, and terrain collisions.
    /// </summary>
    public void Tick(TileMap map, IRainbowField? rainbows = null, IPlayerView? player = null)
    {
        if (!IsAlive) return;

        _animTick++;
        if (SpriteKey == "combat_bomb")
            SpriteFrame = (_animTick / 4) % 10;
        else if (SpriteKey == "doh_projectile")
            SpriteFrame = (_animTick / 3) % 12;

        if (LifetimeTicks > 0)
        {
            LifetimeTicks--;
            if (LifetimeTicks == 0)
            {
                IsAlive = false;
                return;
            }
        }

        if (MotionMode == ProjectileMotionMode.SteeringMissile && player is not null && player.IsAlive)
        {
            TickSteering(player);
        }
        else if (MotionMode == ProjectileMotionMode.GravityBounce)
        {
            Velocity = new Vector2(Velocity.X, MathF.Min(Velocity.Y + Gravity, 4.0f));
        }

        Vector2 nextPos = Position + Velocity;

        // Horizontal bounds check (-8..328)
        if (nextPos.X < -8f || nextPos.X > TileMap.ScreenWidth + 8f)
        {
            if (MotionMode == ProjectileMotionMode.GravityBounce && BouncesRemaining > 0)
            {
                Velocity = new Vector2(-Velocity.X, Velocity.Y);
                BouncesRemaining--;
                nextPos.X = Math.Clamp(nextPos.X, 0f, TileMap.ScreenWidth - Width);
            }
            else
            {
                IsAlive = false;
                return;
            }
        }

        // Vertical offscreen check
        if (nextPos.Y < -32f || nextPos.Y > map.PixelHeight + 32f)
        {
            IsAlive = false;
            return;
        }

        Position = nextPos;

        // Rainbow block/absorption
        if (DestroyOnRainbow && rainbows is not null)
        {
            if (rainbows.IntersectsFormingRainbow(Bounds))
            {
                IsAlive = false;
                return;
            }

            foreach (var slot in rainbows.Slots)
            {
                if ((slot.IsSolidForStanding || slot.IsForming) && Bounds.Intersects(slot.Bounds))
                {
                    IsAlive = false;
                    return;
                }
            }
        }

        // Terrain check
        float centerX = Position.X + Width * 0.5f;
        float centerY = Position.Y + Height * 0.5f;
        float footY = Position.Y + Height - 2f;
        bool hitSide = map.IsSolidAtPixel(Velocity.X >= 0 ? Position.X + Width - 2f : Position.X + 2f, centerY);
        bool hitFloor = Velocity.Y >= 0 && map.IsSolidAtPixel(centerX, footY);

        if (hitSide || hitFloor)
        {
            if (MotionMode == ProjectileMotionMode.GravityBounce && BouncesRemaining > 0)
            {
                BouncesRemaining--;
                if (hitSide)
                {
                    Velocity = new Vector2(-Velocity.X, Velocity.Y);
                    Position = new Vector2(Position.X + Velocity.X, Position.Y);
                }
                if (hitFloor)
                {
                    float tileTop = MathF.Floor(footY / TileMap.CellSize) * TileMap.CellSize;
                    Position = new Vector2(Position.X, tileTop - Height);
                    Velocity = new Vector2(Velocity.X, -MathF.Max(1.2f, MathF.Abs(Velocity.Y) * 0.85f));
                }
            }
            else if (DestroyOnTerrain || MotionMode == ProjectileMotionMode.GravityBounce)
            {
                IsAlive = false;
            }
        }
    }

    /// <summary>
    /// Gradually turns the missile's 32-way heading toward the player within its remaining turn budget.
    /// </summary>
    private void TickSteering(IPlayerView player)
    {
        if (SteerDelayTicks > 0)
        {
            SteerDelayTicks--;
            return;
        }

        if (SteerBudgetRemaining <= 0)
            return;

        if (_steerCooldown > 0)
        {
            _steerCooldown--;
            return;
        }

        Vector2 targetCenter = new(player.Bounds.Center.X, player.Bounds.Center.Y);
        Vector2 selfCenter = new(Position.X + Width * 0.5f, Position.Y + Height * 0.5f);
        int targetHeading = ArcadeMath.GetAimHeading32(selfCenter.X, selfCenter.Y, targetCenter.X, targetCenter.Y);

        // Shortest signed difference in [-16, +15]
        int diff = (targetHeading - Heading32) & 0x1F;
        if (diff > 16)
            diff -= 32;

        if (Math.Abs(diff) > 1)
        {
            Heading32 = (Heading32 + (diff > 0 ? 1 : -1)) & 0x1F;
            SteerBudgetRemaining--;
            _steerCooldown = SteerIntervalTicks;
            float speed = Speed > 0.01f ? Speed : 1.5f;
            Velocity = ArcadeMath.Heading32ToUnitVector(Heading32) * speed;
        }
    }
}

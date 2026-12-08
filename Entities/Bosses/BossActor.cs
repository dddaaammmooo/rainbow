using Microsoft.Xna.Framework;
using RainbowIslands.Core;
using RainbowIslands.Data;
using RainbowIslands.World;

namespace RainbowIslands.Entities.Bosses;

/// <summary>
/// Base class for island bosses, handling HP, hurt cooldown, defeat explosion timing,
/// and giant clear crystal drops.
/// </summary>
public abstract class BossActor
{
    public const int DefaultHurtCooldownTicks = 4;
    public const int DefaultDefeatBlinkTicks = 180;

    public int IslandIndex { get; protected set; }
    public int Hp { get; protected set; }
    public int MaxHp { get; protected set; }
    public int Phase { get; protected set; } = 1;
    public bool IsAlive { get; protected set; } = true;
    public bool IsDefeated { get; protected set; }
    public bool DropClearItemRequested { get; protected set; }
    public bool IsHurtFlashing => HurtCooldownTicks > 0;
    public string SpriteKey { get; protected set; } = string.Empty;
    public int SpriteFrame { get; protected set; }
    public Vector2 Position { get; protected set; }
    public Vector2 Velocity { get; protected set; }
    public bool FacingRight { get; protected set; }
    public int DefeatTimerTicks { get; protected set; }

    public int SpriteWidth { get; protected set; }
    public int SpriteHeight { get; protected set; }
    public int HitboxWidth { get; protected set; }
    public int HitboxHeight { get; protected set; }

    public int HurtCooldownTicks { get; protected set; }
    public bool IsDying { get; protected set; }

    // Backward-compatible properties
    public int Health => Hp;
    public int MaxHealth => MaxHp;
    public bool IsActive => !IsDefeated;

    protected Vector2 ArenaCenter { get; set; }
    protected float ArenaTopY => ArenaCenter.Y - 112f;
    protected float ArenaFloorY => ArenaCenter.Y + 100f;
    protected int AnimTick { get; set; }
    protected virtual bool CanHurtPlayer => true;

    public virtual Rectangle Bounds => new(
        (int)MathF.Round(Position.X - HitboxWidth * 0.5f),
        (int)MathF.Round(Position.Y - HitboxHeight * 0.5f),
        HitboxWidth,
        HitboxHeight);

    /// <summary>
    /// Initializes a boss actor for the given island with its sprite dimensions, hitbox, and arena center.
    /// </summary>
    protected BossActor(
        int islandIndex,
        string spriteKey,
        int spriteWidth,
        int spriteHeight,
        int hitboxWidth,
        int hitboxHeight,
        Vector2 arenaCenter)
    {
        if (islandIndex < 0 || islandIndex >= PhysicsAndRewardTables.BossInitialHp.Length)
            throw new ArgumentOutOfRangeException(nameof(islandIndex), islandIndex, "Island index must be between 0 and 9.");

        IslandIndex = islandIndex;
        SpriteKey = spriteKey;
        SpriteWidth = spriteWidth;
        SpriteHeight = spriteHeight;
        HitboxWidth = hitboxWidth;
        HitboxHeight = hitboxHeight;
        ArenaCenter = arenaCenter;

        int initialHp = PhysicsAndRewardTables.BossInitialHp[islandIndex];
        MaxHp = initialHp;
        Hp = initialHp;
    }

    /// <summary>
    /// Resets the boss to its initial health, phase, and timers at the specified arena center.
    /// </summary>
    public virtual void Reset(Vector2 arenaCenter)
    {
        ArenaCenter = arenaCenter;
        int initialHp = PhysicsAndRewardTables.BossInitialHp[IslandIndex];
        MaxHp = initialHp;
        Hp = initialHp;
        Phase = 1;
        IsAlive = true;
        IsDefeated = false;
        IsDying = false;
        DropClearItemRequested = false;
        HurtCooldownTicks = 0;
        DefeatTimerTicks = 0;
        SpriteFrame = 0;
        AnimTick = 0;
        Velocity = Vector2.Zero;
    }

    /// <summary>
    /// Returns true when the boss's hitbox overlaps the player's bounds.
    /// </summary>
    public bool IsPlayerTouching(IPlayerView player) => Bounds.Intersects(player.Bounds);

    /// <summary>
    /// Returns true if contacting this boss should kill the player on the current tick.
    /// </summary>
    public virtual bool ShouldHurtPlayer(IPlayerView player)
    {
        return IsAlive &&
               !IsDying &&
               !IsDefeated &&
               CanHurtPlayer &&
               player.IsAlive &&
               !player.IsInvulnerable &&
               Bounds.Intersects(player.Bounds);
    }

    /// <summary>
    /// Advances the boss by one simulation tick, handling defeat timing and hurt cooldowns.
    /// </summary>
    public virtual void Tick(
        TileMap map,
        IRainbowField rainbows,
        IPlayerView player,
        ICombatEventSink events,
        bool sidewaysWaveHit = false)
    {
        if (IsDefeated)
            return;

        AnimTick++;
        bool wasInHurtCooldown = HurtCooldownTicks > 0;

        if (IsDying)
        {
            StepDefeatSequence();
            OnTickDefeat(events);
            return;
        }

        OnTickActive(map, rainbows, player, events, sidewaysWaveHit, wasInHurtCooldown);

        if (wasInHurtCooldown && HurtCooldownTicks > 0)
            HurtCooldownTicks--;
    }

    /// <summary>
    /// Runs boss-specific movement, attack, and damage logic while alive.
    /// </summary>
    protected abstract void OnTickActive(
        TileMap map,
        IRainbowField rainbows,
        IPlayerView player,
        ICombatEventSink events,
        bool sidewaysWaveHit,
        bool wasInHurtCooldown);

    /// <summary>
    /// Optional hook called each tick during the boss's defeat blink sequence.
    /// </summary>
    protected virtual void OnTickDefeat(ICombatEventSink events)
    {
    }

    /// <summary>
    /// Optional hook called once when the boss transitions into its defeat sequence.
    /// </summary>
    protected virtual void OnEnterDefeatSequence()
    {
    }

    /// <summary>
    /// Returns true if any forming or falling rainbow intersects the boss hitbox.
    /// </summary>
    protected bool CheckRainbowHit(IRainbowField rainbows)
    {
        if (rainbows.IntersectsFormingRainbow(Bounds) || rainbows.IntersectsFallingRainbow(Bounds, out _))
            return true;

        var slots = rainbows.Slots;
        for (int i = 0; i < slots.Count; i++)
        {
            var slot = slots[i];
            if ((slot.IsForming || slot.IsFalling) && slot.Bounds.Intersects(Bounds))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Applies 1 point of damage if the boss is not on hurt cooldown and is hit by a rainbow.
    /// </summary>
    protected bool TryApplyStandardRainbowHit(IRainbowField rainbows, bool wasInHurtCooldown)
    {
        if (wasInHurtCooldown || !CheckRainbowHit(rainbows))
            return false;

        ApplyDamage(1);
        return true;
    }

    /// <summary>
    /// Reduces boss HP, triggers the hurt flash cooldown, and starts the defeat sequence at 0 HP.
    /// </summary>
    protected virtual void ApplyDamage(int amount)
    {
        if (amount <= 0 || IsDying || IsDefeated)
            return;

        Hp = Math.Max(0, Hp - amount);
        HurtCooldownTicks = DefaultHurtCooldownTicks;
        if (Hp <= 0)
            StartDefeatSequence(DefaultDefeatBlinkTicks);
    }

    /// <summary>
    /// Transitions the boss into its timed defeat sequence before dropping the clear crystal.
    /// </summary>
    protected void StartDefeatSequence(int ticks = DefaultDefeatBlinkTicks)
    {
        IsDying = true;
        HurtCooldownTicks = 0;
        DefeatTimerTicks = ticks;
        Velocity = Vector2.Zero;
        OnEnterDefeatSequence();
    }

    /// <summary>
    /// Counts down the defeat timer and flags the boss as defeated once it reaches zero.
    /// </summary>
    protected void StepDefeatSequence()
    {
        if (DefeatTimerTicks <= 0)
            return;

        DefeatTimerTicks--;
        if (DefeatTimerTicks <= 0)
        {
            DefeatTimerTicks = 0;
            IsDying = false;
            IsAlive = false;
            IsDefeated = true;
            DropClearItemRequested = true;
        }
    }

    /// <summary>
    /// Computes a 32-direction unit vector aimed from source toward target.
    /// </summary>
    protected static Vector2 AimUnitVector(Vector2 source, Vector2 target)
    {
        int heading = ArcadeMath.GetAimHeading32(source.X, source.Y, target.X, target.Y);
        return ArcadeMath.Heading32ToUnitVector(heading);
    }
}

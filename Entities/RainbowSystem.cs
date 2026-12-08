using Microsoft.Xna.Framework;
using RainbowIslands.Core;
using RainbowIslands.Data;
using RainbowIslands.Systems;
using RainbowIslands.World;

namespace RainbowIslands.Entities;

/// <summary>
/// Manages the fixed 11-slot rainbow pool, multi-rainbow chains, pool-pressure eviction,
/// shatter cascades, diamond drops, and grouped crush bonuses.
/// </summary>
public sealed class RainbowSystem : IRainbowField
{
    public const int MaxSlots = 11;
    public const int MaxChainCount = 4;
    public const float ChainStepX = 45f;

    private readonly RainbowArc[] _slots;
    private readonly List<int> _activeQueue = new(MaxSlots); // FIFO active-slot queue
    private readonly List<CollectibleSpawnRequest> _tempSpawns = new(4);

    private int _nextCascadeGroupId = 1;
    private int _lastDesiredCastCount = 1;
    private int _cascadeCrushKills;

    public IReadOnlyList<IRainbowSurface> Slots => _slots;
    public IReadOnlyList<RainbowArc> Arcs => _slots;

    public int ActiveCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i].IsActiveInPool)
                    count++;
            }
            return count;
        }
    }

    public int CurrentCascadeKills => _cascadeCrushKills;

    /// <summary>
    /// Initializes the fixed-size pool of rainbow arc slots.
    /// </summary>
    public RainbowSystem()
    {
        _slots = new RainbowArc[MaxSlots];
        for (int i = 0; i < MaxSlots; i++)
            _slots[i] = new RainbowArc(i);
    }

    /// <summary>
    /// Deactivates all rainbow slots and clears active queue and cascade counters.
    /// </summary>
    public void Reset()
    {
        for (int i = 0; i < _slots.Length; i++)
            _slots[i].Deactivate();
        _activeQueue.Clear();
        _cascadeCrushKills = 0;
        _nextCascadeGroupId = 1;
        _lastDesiredCastCount = 1;
    }

    /// <summary>
    /// Casts up to 1 + ExtraRainbowCount (max 4) rainbows into available slots,
    /// triggering 30-tick pressure eviction on the oldest slots when the pool is full.
    /// </summary>
    public bool TryCast(Vector2 origin, bool facingRight, RewardSystem rewards, ICombatEventSink events)
    {
        int desiredCount = Math.Clamp(1 + rewards.ExtraRainbowCount, 1, MaxChainCount);
        _lastDesiredCastCount = desiredCount;
        bool isMultiCast = desiredCount >= 2;
        bool fastRainbow = rewards.FastRainbowEnabled;
        int groupId = _nextCascadeGroupId++;

        int spawned = 0;
        float stepX = facingRight ? ChainStepX : -ChainStepX;

        for (int c = 0; c < desiredCount; c++)
        {
            int freeIdx = FindFirstInactiveSlot();
            if (freeIdx < 0)
                break;

            Vector2 pos = new(origin.X + c * stepX, origin.Y);
            _slots[freeIdx].Spawn(pos, facingRight, isMultiCast, fastRainbow, groupId);
            _activeQueue.Add(freeIdx);
            spawned++;
        }

        if (spawned == 0)
            return false;

        ApplyPoolPressureEviction(desiredCount);
        return true;
    }

    /// <summary>
    /// When active slots exceed MaxSlots - pendingCount, shortens the oldest
    /// pendingCount slots in the FIFO queue to 30 ticks.
    /// </summary>
    private void ApplyPoolPressureEviction(int pendingCount)
    {
        int threshold = MaxSlots - pendingCount;
        int active = ActiveCount;
        if (active <= threshold)
            return;

        int evictLimit = Math.Min(pendingCount, _activeQueue.Count);
        for (int i = 0; i < evictLimit; i++)
        {
            int slotIdx = _activeQueue[i];
            if ((uint)slotIdx < MaxSlots)
                _slots[slotIdx].TriggerPoolPressureEviction();
        }
    }

    /// <summary>
    /// Returns the index of the first inactive rainbow slot, or -1 if the pool is full.
    /// </summary>
    private int FindFirstInactiveSlot()
    {
        for (int i = 0; i < _slots.Length; i++)
        {
            if (!_slots[i].IsActiveInPool)
                return i;
        }
        return -1;
    }

    /// <summary>
    /// Advances all active rainbows, resolves forming/falling enemy hits, and awards grouped crush bonuses.
    /// </summary>
    public void Tick(TileMap map, IPlayerView player, IReadOnlyList<IEnemyTarget> enemies, ICombatEventSink events)
    {
        bool anyFormingOrFalling = false;

        for (int i = 0; i < _slots.Length; i++)
        {
            var slot = _slots[i];
            if (!slot.IsActiveInPool)
                continue;

            bool awardedShatterScore = slot.Tick(map, slot.FastFormation);
            if (awardedShatterScore)
                events.AddScore(10); // Award 10 points when consuming a player shatter request
            if (!slot.IsActiveInPool)
            {
                _activeQueue.Remove(i);
                continue;
            }

            if (slot.IsForming)
            {
                anyFormingOrFalling = true;
                CheckFormingHits(slot, enemies, events);
            }
            else if (slot.IsFalling)
            {
                anyFormingOrFalling = true;
                CheckFallingCascadeAndCrushes(slot, enemies, events);
            }
        }

        // Re-check pool pressure during active waits.
        if (ActiveCount > MaxSlots - _lastDesiredCastCount)
            ApplyPoolPressureEviction(_lastDesiredCastCount);

        // Resolve grouped crush bonus once no arc is forming or falling.
        if (!anyFormingOrFalling && _cascadeCrushKills > 0)
        {
            int kills = _cascadeCrushKills;
            _cascadeCrushKills = 0;

            if (kills >= 2)
            {
                int idx = Math.Min(kills - 2, PhysicsAndRewardTables.GroupedKillBonusBcd.Length - 1);
                int bonus = (int)ArcadeMath.PackedBcdToInt(PhysicsAndRewardTables.GroupedKillBonusBcd[idx]);
                events.AddScore(bonus);

                // Spawn 3 rising BONUS popups around the player.
                events.RequestPopup(new ScorePopupEvent(player.Position + new Vector2(-22f, 0f), bonus, true));
                events.RequestPopup(new ScorePopupEvent(player.Position + new Vector2(-6f, 0f), bonus, true));
                events.RequestPopup(new ScorePopupEvent(player.Position + new Vector2(10f, 0f), bonus, true));
            }
        }
    }

    /// <summary>
    /// Checks whether a forming rainbow strikes any live enemies and awards direct-hit points.
    /// </summary>
    private static void CheckFormingHits(RainbowArc slot, IReadOnlyList<IEnemyTarget> enemies, ICombatEventSink events)
    {
        Rectangle bounds = slot.Bounds;
        for (int e = 0; e < enemies.Count; e++)
        {
            var enemy = enemies[e];
            if (!enemy.IsAlive || enemy.IsTrapped)
                continue;

            if (bounds.Intersects(enemy.Bounds))
            {
                bool wasAlive = enemy.IsAlive;
                enemy.OnHitByFormingRainbow();
                if (wasAlive && !enemy.IsAlive)
                    events.AddScore(100);
            }
        }
    }

    /// <summary>
    /// Propagates a falling rainbow shatter to overlapping arcs and crushes enemies in its path.
    /// </summary>
    private void CheckFallingCascadeAndCrushes(RainbowArc fallingSlot, IReadOnlyList<IEnemyTarget> enemies, ICombatEventSink events)
    {
        Rectangle bounds = fallingSlot.Bounds;

        // Cascade onto lower or overlapping active rainbows.
        for (int j = 0; j < _slots.Length; j++)
        {
            if (j == fallingSlot.SlotIndex)
                continue;

            var other = _slots[j];
            if (!other.IsActiveInPool || other.IsFalling || other.State == RainbowLifecycleState.Expiring)
                continue;

            if (bounds.Intersects(other.Bounds))
                other.TriggerFallCascade();
        }

        // Crush live enemies
        for (int e = 0; e < enemies.Count; e++)
        {
            var enemy = enemies[e];
            if (!enemy.IsAlive || !enemy.CanBeCrushedByFallingRainbow)
                continue;

            if (bounds.Intersects(enemy.Bounds))
            {
                _tempSpawns.Clear();
                enemy.OnCrushedByFallingRainbow(fallingSlot.SlotIndex, _tempSpawns);

                if (_tempSpawns.Count == 0)
                {
                    // Map horizontal kill position into diamond color bands 0..6 (X / 44).
                    int color = Math.Clamp(enemy.Bounds.Center.X / 44, 0, 6);
                    events.RequestCollectibleSpawn(new CollectibleSpawnRequest(
                        new Vector2(enemy.Bounds.X, enemy.Bounds.Y),
                        ItemCategory.SmallDiamond,
                        color,
                        700,
                        "diamonds_small",
                        color));
                }
                else
                {
                    for (int s = 0; s < _tempSpawns.Count; s++)
                        events.RequestCollectibleSpawn(_tempSpawns[s]);
                }

                _cascadeCrushKills++;
                events.RecordCascadeCrushKill(
                    new Vector2(enemy.Bounds.Center.X, enemy.Bounds.Center.Y),
                    fallingSlot.SlotIndex);
            }
        }
    }

    /// <summary>
    /// Returns true if any currently forming rainbow intersects bounds.
    /// </summary>
    public bool IntersectsFormingRainbow(Rectangle bounds)
    {
        for (int i = 0; i < _slots.Length; i++)
        {
            var slot = _slots[i];
            if (slot.IsForming && slot.Bounds.Intersects(bounds))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Returns true if any currently falling rainbow intersects bounds, outputting its slot index.
    /// </summary>
    public bool IntersectsFallingRainbow(Rectangle bounds, out int slotIndex)
    {
        for (int i = 0; i < _slots.Length; i++)
        {
            var slot = _slots[i];
            if (slot.IsFalling && slot.Bounds.Intersects(bounds))
            {
                slotIndex = slot.SlotIndex;
                return true;
            }
        }
        slotIndex = -1;
        return false;
    }
}

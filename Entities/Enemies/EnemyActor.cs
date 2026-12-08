using Microsoft.Xna.Framework;
using RainbowIslands.Core;
using RainbowIslands.Data;
using RainbowIslands.World;

namespace RainbowIslands.Entities.Enemies;

/// <summary>
/// Stateless per-tick AI behavior strategy executed by an EnemyActor.
/// </summary>
internal interface IEnemyBehavior
{
    /// <summary>
    /// Advances the enemy's AI state and movement for a single simulation tick.
    /// </summary>
    void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events);
}

/// <summary>
/// Base class for enemy actors implementing IEnemyTarget,
/// tilemap probes, rainbow contour traversal, and mid-life morphing.
/// </summary>
public partial class EnemyActor : IEnemyTarget
{
    public int FamilyCallbackId { get; protected set; }
    public int InitCallbackId { get; protected set; }
    public int IslandIndex { get; protected set; }
    public int GroupId { get; protected set; }

    public string SpriteKey { get; protected set; }
    public int SpriteFrame { get; protected set; }
    public int DefaultFrame { get; internal set; }
    public int SheetFrames { get; protected set; } = 1;

    public Vector2 Position { get; set; }
    public Vector2 Velocity { get; set; }
    public bool FacingRight { get; set; } = true;
    public bool IsAlive { get; set; } = true;
    public bool IsTrapped { get; protected set; }
    public bool IsIndestructible { get; protected set; }

    public virtual bool CanBeCrushedByFallingRainbow => IsAlive && !IsIndestructible;

    public int SpriteWidth { get; protected set; }
    public int SpriteHeight { get; protected set; }
    public byte ProbeReachX { get; internal set; } = 8;
    public byte ProbeReachY { get; internal set; } = 6;
    public byte FrameCount { get; protected set; } = 2;
    public byte FrameInterval { get; protected set; } = 6;
    public byte PaletteSelector { get; protected set; }
    public byte BehaviorModeFlags { get; protected set; }

    public int SubState { get; internal set; } = 0x18;
    internal int SavedSubState { get; set; } = 0x18;
    internal int StateTimer { get; set; }
    internal int PhaseIndex { get; set; }
    internal int CooldownTimer { get; set; }
    internal int ArcStep { get; set; }
    internal int MountedRainbowSlot { get; set; } = -1;
    internal int RememberedRainbowSlot { get; set; } = -1;
    internal bool LedgeTurnMode { get; set; } = true;
    internal bool NeedsAim { get; set; } = true;
    internal bool HasCompletedMorph { get; set; }
    internal bool HasReleasedMembers { get; set; }
    internal float AnchorX { get; set; }
    internal float AnchorY { get; set; }
    internal float TargetX { get; set; }
    internal int ThreadLength { get; set; }
    internal int PendingReleaseCount { get; set; }
    internal int ReleaseDelayTimer { get; set; }
    internal int HeadingIndex { get; set; }
    internal int BurstRemaining { get; set; }
    internal Vector2 BurstDir { get; set; }
    internal int? CustomFrameOverride { get; set; }

    protected internal int AnimTick;

    private IEnemyBehavior _behavior;
    private ICombatEventSink? _lastEventSink;
    private readonly List<CollectibleSpawnRequest> _pendingSpawns = [];

    public IReadOnlyList<CollectibleSpawnRequest> PendingSpawns => _pendingSpawns;

    public virtual Rectangle Bounds
    {
        get
        {
            int hitW = SpriteWidth <= 16 ? Math.Max(8, SpriteWidth - 4) : 16;
            int hitX = (int)Position.X + (SpriteWidth - hitW) / 2;
            int hitY = (int)Position.Y + (SpriteHeight - 14);
            return new Rectangle(hitX, hitY, hitW, 14);
        }
    }

    internal float CenterX => Position.X + SpriteWidth * 0.5f;
    internal float FootY => Position.Y + SpriteHeight;

    /// <summary>
    /// Creates an enemy actor at the given spawn position, aligned by its sprite bottom.
    /// </summary>
    internal EnemyActor(
        Vector2 spawn,
        int familyCallbackId,
        string spriteKey,
        int spriteWidth,
        int spriteHeight,
        IEnemyBehavior behavior,
        bool facingRight = true,
        bool isIndestructible = false)
    {
        FamilyCallbackId = familyCallbackId;
        SpriteKey = spriteKey;
        SpriteWidth = Math.Max(8, spriteWidth);
        SpriteHeight = Math.Max(8, spriteHeight);
        SheetFrames = Math.Max(1, EnemyFactory.GetSpriteFrames(spriteKey));
        FacingRight = facingRight;
        IsIndestructible = isIndestructible;
        _behavior = behavior;
        Position = new Vector2(spawn.X, spawn.Y - (SpriteHeight - 16));
        AnchorX = Position.X;
        AnchorY = Position.Y;
    }

    /// <summary>
    /// Applies stage-stream group metadata, animation parameters, probe reach, and initial sub-state.
    /// </summary>
    internal void ApplyBinding(EnemyGroupBinding binding)
    {
        IslandIndex = binding.IslandIndex;
        GroupId = binding.GroupId;
        InitCallbackId = binding.InitCallbackId;
        SheetFrames = Math.Max(1, EnemyFactory.GetSpriteFrames(binding.SpriteKey));
        DefaultFrame = Math.Clamp(binding.DefaultFrame, 0, SheetFrames - 1);
        SpriteFrame = DefaultFrame;
        PaletteSelector = binding.PaletteSelector;
        BehaviorModeFlags = binding.BehaviorModeFlags;
        FrameCount = Math.Max((byte)1, binding.FrameCount);
        FrameInterval = Math.Max((byte)1, binding.FrameInterval);
        ProbeReachX = Math.Clamp(binding.ProbeReachX, (byte)2, (byte)16);
        ProbeReachY = Math.Clamp(binding.ProbeReachY, (byte)2, (byte)12);
        SubState = binding.InitialStateSelector == 0 ? 0x18 : binding.InitialStateSelector;
    }

    /// <summary>
    /// Advances the enemy by one simulation tick, running its active behavior and updating its animation frame.
    /// </summary>
    public virtual void Tick(TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
    {
        _lastEventSink = events;
        FlushPendingEvents(events);

        if (!IsAlive) return;

        AnimTick++;
        _behavior.Tick(this, map, rainbows, player, events);

        int sheetFrames = Math.Max(1, SheetFrames);
        if (CustomFrameOverride.HasValue)
        {
            SpriteFrame = Math.Abs(CustomFrameOverride.Value) % sheetFrames;
        }
        else
        {
            int effectiveCount = Math.Clamp((int)FrameCount, 1, sheetFrames);
            int interval = Math.Max(1, (int)FrameInterval);
            SpriteFrame = (DefaultFrame + ((AnimTick / interval) % effectiveCount)) % sheetFrames;
        }
    }

    /// <summary>
    /// Handles a hit from a forming rainbow, defeating the enemy and queuing a small food drop
    /// (or triggering a bunker-exit transition for bunker soldiers).
    /// </summary>
    public virtual void OnHitByFormingRainbow()
    {
        if (!IsAlive || IsIndestructible)
            return;

        // Bunker soldier diverts to bunker-exit state before morphing on hit.
        if (FamilyCallbackId == 0x18AF0 && SubState != 0x24)
        {
            SubState = 0x24;
            StateTimer = 0;
            PhaseIndex = 0;
            CustomFrameOverride = 0;
            return;
        }

        IsAlive = false;
        IsTrapped = false;

        int foodFrame = Math.Abs((Bounds.Center.X / 8 + Bounds.Center.Y / 8 + IslandIndex * 7 + GroupId) % 60);
        int score = 100 + ((foodFrame % 8) * 50);
        var spawnRequest = new CollectibleSpawnRequest(
            new Vector2(Bounds.Center.X - 8, Bounds.Center.Y - 8),
            ItemCategory.SmallFood,
            foodFrame,
            score,
            "food_small",
            foodFrame);

        if (_lastEventSink is not null)
        {
            _lastEventSink.RequestCollectibleSpawn(spawnRequest);
        }
        else
        {
            _pendingSpawns.Add(spawnRequest);
        }
    }

    /// <summary>
    /// Handles being crushed by a falling rainbow cascade, defeating the enemy and spawning a small diamond.
    /// </summary>
    public virtual void OnCrushedByFallingRainbow(int cascadeSlotIndex, IList<CollectibleSpawnRequest> spawns)
    {
        if (!IsAlive || IsIndestructible)
            return;

        IsAlive = false;
        IsTrapped = false;

        int colorIndex = Math.Clamp(Bounds.Center.X / 44, 0, 6);
        spawns.Add(new CollectibleSpawnRequest(
            new Vector2(Bounds.Center.X - 8, Bounds.Center.Y - 8),
            ItemCategory.SmallDiamond,
            colorIndex,
            700,
            "diamonds_small",
            colorIndex));
    }

    /// <summary>
    /// Dispatches any collectible spawn requests queued before an event sink was available.
    /// </summary>
    public void FlushPendingEvents(ICombatEventSink events)
    {
        if (_pendingSpawns.Count > 0)
        {
            for (int i = 0; i < _pendingSpawns.Count; i++)
                events.RequestCollectibleSpawn(_pendingSpawns[i]);
            _pendingSpawns.Clear();
        }
    }

    /// <summary>
    /// Transforms the enemy in-place into a different behavior callback, resetting state timers
    /// and optionally swapping its sprite while preserving its foot alignment.
    /// </summary>
    internal void MorphTo(int newCallbackId, int newSubState, string? newSpriteKey = null, int? newDefaultFrame = null)
    {
        FamilyCallbackId = newCallbackId;
        _behavior = EnemyFactory.ResolveBehavior(newCallbackId);
        SubState = newSubState;
        StateTimer = 0;
        PhaseIndex = 0;
        ArcStep = 0;
        MountedRainbowSlot = -1;
        CustomFrameOverride = null;
        HasCompletedMorph = true;

        if (!string.IsNullOrEmpty(newSpriteKey))
        {
            float oldBottom = FootY;
            SpriteKey = newSpriteKey;
            var (w, h) = EnemyFactory.GetSpriteDimensions(newSpriteKey);
            SpriteWidth = w;
            SpriteHeight = h;
            SheetFrames = Math.Max(1, EnemyFactory.GetSpriteFrames(newSpriteKey));
            Position = new Vector2(Position.X, oldBottom - SpriteHeight);
        }

        int sheetFrames = Math.Max(1, SheetFrames);
        if (newDefaultFrame.HasValue)
        {
            DefaultFrame = Math.Clamp(newDefaultFrame.Value, 0, sheetFrames - 1);
            SpriteFrame = DefaultFrame;
        }
        else
        {
            DefaultFrame = Math.Clamp(DefaultFrame, 0, sheetFrames - 1);
            SpriteFrame = Math.Clamp(SpriteFrame, 0, sheetFrames - 1);
        }
    }

    /// <summary>
    /// Moves the enemy downward by fallSpeed and snaps to solid or platform floor if landed.
    /// </summary>
    internal bool StepFalling(TileMap map, float fallSpeed = 1f)
    {
        float prevBottom = FootY;
        Position = new Vector2(Position.X, Position.Y + fallSpeed);
        float? floorY = map.FindFloorY(Bounds, prevBottom, FootY);
        if (floorY.HasValue)
        {
            Position = new Vector2(Position.X, floorY.Value - SpriteHeight);
            Velocity = new Vector2(Velocity.X, 0f);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Checks whether a solid wall or screen boundary blocks horizontal movement at nextX.
    /// </summary>
    internal bool HasWallAhead(TileMap map, float nextX)
    {
        float nextCenterX = nextX + SpriteWidth * 0.5f;
        float probeX = nextCenterX + (FacingRight ? ProbeReachX : -ProbeReachX);
        if (probeX < 4f || probeX > TileMap.ScreenWidth - 4f)
            return true;

        // Only treat a tile ahead at body height as a blocking wall when it extends above the floor
        // (solid bricks inside thick platforms below FootY are part of the floor, not a wall).
        float probeY = FootY - Math.Max(4, (int)ProbeReachY);
        float upperY = probeY - TileMap.CellSize;
        return map.IsSolidAtPixel(probeX, probeY) && map.IsSolidAtPixel(probeX, upperY);
    }

    /// <summary>
    /// Returns whether the tile at the given world pixel coordinates is solid or a one-way platform.
    /// </summary>
    internal bool HasFloorAt(TileMap map, float worldX, float checkY)
    {
        int col = (int)MathF.Floor(worldX / TileMap.CellSize);
        int row = (int)MathF.Floor(checkY / TileMap.CellSize);
        return map.IsSolid(col, row) || map.IsOneWayPlatform(col, row);
    }

    /// <summary>
    /// Checks whether walkable floor exists slightly ahead of the enemy in its current facing direction.
    /// </summary>
    internal bool HasFloorAhead(TileMap map)
    {
        float aheadX = CenterX + (FacingRight ? ProbeReachX : -ProbeReachX);
        return HasFloorAt(map, aheadX, FootY + 2f);
    }

    /// <summary>
    /// Checks whether walkable floor exists directly beneath either side of the enemy's footprint.
    /// </summary>
    internal bool HasFloorBeneath(TileMap map)
    {
        float leftX = CenterX - ProbeReachX * 0.5f;
        float rightX = CenterX + ProbeReachX * 0.5f;
        return HasFloorAt(map, leftX, FootY + 2f) || HasFloorAt(map, rightX, FootY + 2f);
    }

    /// <summary>
    /// Attempts to mount an intersecting solid rainbow arc and transition into mountState.
    /// </summary>
    internal bool TryMountRainbow(IRainbowField rainbows, int mountState)
    {
        var bounds = Bounds;
        foreach (var rb in rainbows.Slots)
        {
            if (!rb.IsSolidForStanding || rb.IsFalling || rb.IsForming)
                continue;

            if (!bounds.Intersects(rb.Bounds))
                continue;

            // Near entry side of rainbow
            float localX = CenterX - rb.Bounds.Left;
            bool nearEntryEnd = FacingRight ? localX < rb.Bounds.Width * 0.45f : localX > rb.Bounds.Width * 0.55f;
            if (!nearEntryEnd && MathF.Abs(FootY - rb.GetSurfaceYAtX(CenterX)) > 12f)
                continue;

            MountedRainbowSlot = rb.SlotIndex;
            ArcStep = 0;
            SubState = mountState;
            return true;
        }
        return false;
    }

    /// <summary>
    /// Advances the enemy one step along its mounted rainbow's contour table, returning false
    /// when the traversal finishes, lands on floor early, or loses the rainbow.
    /// </summary>
    internal bool StepRainbowContour(TileMap map, IRainbowField rainbows, out bool hitFloorEarly, out bool lostRainbow)
    {
        hitFloorEarly = false;
        lostRainbow = false;

        IRainbowSurface? mounted = null;
        foreach (var rb in rainbows.Slots)
        {
            if (rb.SlotIndex == MountedRainbowSlot)
            {
                mounted = rb;
                break;
            }
        }

        if (mounted is null || !mounted.IsSolidForStanding || mounted.IsFalling)
        {
            MountedRainbowSlot = -1;
            lostRainbow = true;
            return false;
        }

        if (ArcStep >= PhysicsAndRewardTables.EnemyRainbowContour.Length)
        {
            MountedRainbowSlot = -1;
            return false;
        }

        float stepX = FacingRight ? 1f : -1f;
        float deltaY = PhysicsAndRewardTables.EnemyRainbowContour[ArcStep];
        float nextX = Math.Clamp(Position.X + stepX, 0f, TileMap.ScreenWidth - SpriteWidth);
        Position = new Vector2(nextX, Position.Y + deltaY);
        ArcStep++;

        if (ArcStep >= 35 && HasFloorBeneath(map))
        {
            MountedRainbowSlot = -1;
            hitFloorEarly = true;
            return false;
        }

        if (ArcStep >= PhysicsAndRewardTables.EnemyRainbowContour.Length)
        {
            MountedRainbowSlot = -1;
            return false;
        }

        return true;
    }

    /// <summary>
    /// Tests whether the enemy's hitbox intersects any standing or forming rainbow.
    /// </summary>
    internal bool TryCheckRainbowCollision(IRainbowField rainbows, out IRainbowSurface? hitSurface)
    {
        var bounds = Bounds;
        foreach (var rb in rainbows.Slots)
        {
            if (rb.IsFalling) continue;
            if ((rb.IsSolidForStanding || rb.IsForming) && bounds.Intersects(rb.Bounds))
            {
                hitSurface = rb;
                return true;
            }
        }
        hitSurface = null;
        return false;
    }

    /// <summary>
    /// Searches upward for a 3-tile-wide solid ceiling within maxSearchPixels to anchor a silk thread.
    /// </summary>
    internal bool TryFindOverheadAnchor(TileMap map, int maxSearchPixels, out float anchorY)
    {
        // Probe up to 16 rows in 8-pixel intervals for a solid ceiling anchor above the actor.
        float cx = CenterX;
        for (int offset = 24; offset <= maxSearchPixels; offset += TileMap.CellSize)
        {
            float probeY = Position.Y - offset;
            if (probeY < 8f) break;

            int row = (int)MathF.Floor(probeY / TileMap.CellSize);
            int col = (int)MathF.Floor(cx / TileMap.CellSize);
            if (map.IsSolid(col - 1, row) && map.IsSolid(col, row) && map.IsSolid(col + 1, row))
            {
                anchorY = (row + 1) * TileMap.CellSize;
                return true;
            }
        }

        anchorY = 0f;
        return false;
    }

    /// <summary>
    /// Updates FacingRight to face toward the player if the player is alive.
    /// </summary>
    internal void FacePlayer(IPlayerView player)
    {
        if (player.IsAlive)
            FacingRight = player.Bounds.Center.X >= Bounds.Center.X;
    }

    /// <summary>
    /// Spawns a projectile aimed toward the player along a 32-way heading.
    /// </summary>
    internal void EmitAimedProjectile(IPlayerView player, ICombatEventSink events, float speed, string spriteKey = "combat_bomb", int frame = 0)
    {
        Vector2 origin = new(Bounds.Center.X - 8, Bounds.Center.Y - 8);
        Vector2 target = new(player.Bounds.Center.X - 8, player.Bounds.Center.Y - 8);
        int heading = ArcadeMath.GetAimHeading32(origin.X, origin.Y, target.X, target.Y);
        Vector2 vel = ArcadeMath.Heading32ToUnitVector(heading) * speed;
        events.SpawnEnemyProjectile(origin, vel, spriteKey, frame, 1);
    }

    /// <summary>
    /// Spawns a projectile along a specific 32-way heading with an optional spawn offset.
    /// </summary>
    internal void EmitHeadingProjectile(int heading32, ICombatEventSink events, float speed, string spriteKey = "combat_bomb", int frame = 0, Vector2? offset = null)
    {
        Vector2 off = offset ?? Vector2.Zero;
        Vector2 origin = new(Bounds.Center.X - 8 + off.X, Bounds.Center.Y - 8 + off.Y);
        Vector2 vel = ArcadeMath.Heading32ToUnitVector(heading32 & 0x1F) * speed;
        events.SpawnEnemyProjectile(origin, vel, spriteKey, frame, 1);
    }
}

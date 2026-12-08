using Microsoft.Xna.Framework;
using RainbowIslands.Core;
using RainbowIslands.Data;
using RainbowIslands.Systems;
using RainbowIslands.World;

namespace RainbowIslands.Entities;

/// <summary>
/// Discrete gameplay and animation states for the player character.
/// </summary>
public enum PlayerState
{
    Inactive = 0x00,
    IdleOrWalk = 0x04,
    JumpAscend = 0x05,
    JumpApex = 0x06,
    Fall = 0x07,
    Hurt = 0x08,
    RainbowRide = 0x09,
    Dead = 0x0C,
    InvulnerableSpawn = 0x14,
    StageClear = 0x1C,
    GoalEnter = 0x20,
    Captured = 0x2C,
}

/// <summary>
/// Player controller handling step-stream movement, variable-height jumping, rainbow contour riding,
/// stomp shattering, and power-up abilities (Fairy Helper, Star Protection, Big Wings, Sideways Wave).
/// </summary>
public sealed partial class Player : IPlayerView
{
    public const int NormalWalkStreamIndex = 0x0E; // [1, 2, 1, 1, 2] -> 1.4 px/frame
    public const int SpeedShoesStreamIndex = 0x14; // [2] -> 2.0 px/frame
    public const int BaseJumpHeightPx = 20;
    public const int MaxJumpExtendTicks = 15;      // 20 + 15*3 = 65 px max
    public const int JumpApexFrames = 3;
    public const float FallSpeedPerTick = 3f;
    public const int SpawnInvulnerabilityTicks = 240;
    public const int SidewaysWaveDurationTicks = 20;

    private Vector2 _position;
    private Vector2 _velocity;

    private int _stepStreamCursor;
    private int _walkAnimTicks;
    private bool _isJumping;
    private bool _isAtApex;
    private bool _isFalling;
    private int _jumpTargetHeight;
    private int _jumpAscended;
    private int _jumpExtendTicks;
    private bool _jumpExtendLocked;
    private int _apexTicks;
    private bool _jumpButtonLatch;
    private bool _rainbowButtonLatch;

    private IRainbowSurface? _ridingRainbow;
    private int _deathHopTicks;
    private int _fairyOrbitStep;
    private float _castCooldown;

    public Vector2 Position
    {
        get => _position;
        set => _position = value;
    }

    public Vector2 Velocity
    {
        get => _velocity;
        set => _velocity = value;
    }

    public bool FacingRight { get; set; } = true;
    public bool IsGrounded { get; private set; }
    public bool IsAlive { get; private set; } = true;
    public PlayerState State { get; private set; } = PlayerState.IdleOrWalk;

    public int InvulnerabilityTicks { get; private set; }
    public int StarProtectionTicks { get; private set; }
    public bool IsInvulnerable => InvulnerabilityTicks > 0 || StarProtectionTicks > 0;

    public float InvulnerableTimer
    {
        get => InvulnerabilityTicks / 60f;
        set => InvulnerabilityTicks = Math.Max(0, (int)MathF.Round(value * 60f));
    }

    public float CastCooldown
    {
        get => _castCooldown;
        set => _castCooldown = Math.Max(0f, value);
    }

    public bool HasBigWings { get; private set; }
    public bool HasMirrorHelper { get; private set; }
    public bool FairyActive { get; private set; }
    public Vector2 FairyPosition { get; private set; }

    public bool SidewaysWaveActive { get; private set; }
    public int SidewaysWaveTimer { get; private set; }
    public float SidewaysWaveOffsetPx { get; private set; }
    public Rectangle SidewaysWaveLeftBounds => SidewaysWaveActive
        ? new Rectangle((int)MathF.Round(_position.X - 16f - SidewaysWaveOffsetPx), (int)MathF.Round(_position.Y - 8f), 16, 32)
        : Rectangle.Empty;
    public Rectangle SidewaysWaveRightBounds => SidewaysWaveActive
        ? new Rectangle((int)MathF.Round(_position.X + 16f + SidewaysWaveOffsetPx), (int)MathF.Round(_position.Y - 8f), 16, 32)
        : Rectangle.Empty;

    public Rectangle Bounds => new(
        (int)MathF.Round(_position.X) + 3,
        (int)MathF.Round(_position.Y) + 2,
        10,
        14);

    /// <summary>
    /// Creates a player positioned at spawn.
    /// </summary>
    public Player(Vector2 spawn)
    {
        _position = spawn;
    }

    /// <summary>
    /// Resets movement, jump, and ability state for the start of a stage or respawn.
    /// </summary>
    public void ResetForStage(Vector2 spawn, RewardSystem rewards, bool grantSpawnInvulnerability = false)
    {
        _position = spawn;
        _velocity = Vector2.Zero;
        FacingRight = true;
        IsGrounded = false;
        IsAlive = true;
        State = grantSpawnInvulnerability ? PlayerState.InvulnerableSpawn : PlayerState.IdleOrWalk;

        InvulnerabilityTicks = grantSpawnInvulnerability ? SpawnInvulnerabilityTicks : 0;
        StarProtectionTicks = rewards.ProtectionTicks;
        HasBigWings = rewards.HasBigWings;
        HasMirrorHelper = rewards.HasMirrorHelper;
        FairyActive = rewards.FairyTicks != 0 || rewards.PermanentFairyEnabled;
        FairyPosition = spawn + new Vector2(-10f, -16f);

        _stepStreamCursor = 0;
        _walkAnimTicks = 0;
        _isJumping = false;
        _isAtApex = false;
        _isFalling = false;
        _jumpTargetHeight = 0;
        _jumpAscended = 0;
        _jumpExtendTicks = 0;
        _jumpExtendLocked = false;
        _apexTicks = 0;
        _jumpButtonLatch = false;
        _rainbowButtonLatch = false;
        _ridingRainbow = null;
        _deathHopTicks = 0;
        _fairyOrbitStep = 0;
        _castCooldown = 0f;

        SidewaysWaveActive = false;
        SidewaysWaveTimer = 0;
        SidewaysWaveOffsetPx = 0f;
    }

    /// <summary>
    /// Snaps the player onto the nearest tile floor directly beneath the spawn position.
    /// </summary>
    public void SettleOnStageFloor(TileMap map)
    {
        float? supportY = map.FindFloorY(Bounds, Bounds.Bottom - 2f, Bounds.Bottom + 2f);
        if (supportY.HasValue)
        {
            _position = new Vector2(_position.X, supportY.Value - 16f);
            _velocity = Vector2.Zero;
            IsGrounded = true;
        }
    }

    /// <summary>
    /// Kills the player and initiates the upward-then-downward death hop animation.
    /// </summary>
    public void Kill()
    {
        if (!IsAlive)
            return;

        IsAlive = false;
        IsGrounded = false;
        _isJumping = false;
        _isAtApex = false;
        _isFalling = false;
        _ridingRainbow = null;
        State = PlayerState.Dead;
        _deathHopTicks = 0;
        _velocity = new Vector2(0f, -3f);
    }

    /// <summary>
    /// Freezes player movement and switches into the stage-clear state.
    /// </summary>
    public void SetStageClearState()
    {
        _isJumping = false;
        _isAtApex = false;
        _isFalling = false;
        _velocity = Vector2.Zero;
        State = PlayerState.StageClear;
    }

    /// <summary>
    /// Advances player input, rainbow casting, horizontal step-stream movement, jumping,
    /// rainbow riding, and active power-up timers by one 60 Hz tick.
    /// </summary>
    public void Tick(
        in InputSnapshot input,
        TileMap map,
        IRainbowField rainbows,
        RewardSystem rewards,
        ICombatEventSink events)
    {
        if (InvulnerabilityTicks > 0)
            InvulnerabilityTicks--;

        StarProtectionTicks = rewards.ProtectionTicks;
        HasBigWings = rewards.HasBigWings;
        HasMirrorHelper = rewards.HasMirrorHelper;
        UpdateFairyHelper(rewards);
        UpdateSidewaysWave();

        if (!IsAlive)
        {
            TickDeathAnimation();
            return;
        }

        if (State is PlayerState.StageClear or PlayerState.Captured or PlayerState.Inactive)
            return;

        // 1. Rainbow / Sideways Wave cast
        bool rainbowTrigger = input.RainbowPressed || (input.RainbowHeld && !_rainbowButtonLatch);
        _rainbowButtonLatch = input.RainbowHeld || input.RainbowPressed;
        if (rainbowTrigger)
        {
            if (rainbows is RainbowSystem rainbowSystem)
            {
                // Place the 64x32 arc flush on the floor when grounded, or 12 px lower when airborne
                // so falling onto a mid-air rainbow shatters it.
                float rx = FacingRight ? _position.X + 15f : _position.X - RainbowArc.ArcWidth + 17f;
                float ry = IsGrounded ? _position.Y - 16f : _position.Y - 8f;
                rainbowSystem.TryCast(new Vector2(rx, ry), FacingRight, rewards, events);
            }

            if (rewards.HasSidewaysWave && !SidewaysWaveActive)
            {
                SidewaysWaveActive = true;
                SidewaysWaveTimer = SidewaysWaveDurationTicks;
                SidewaysWaveOffsetPx = 0f;
            }
        }

        // 2. Horizontal movement via step streams
        int moveDir = 0;
        if (input.Left && !input.Right) moveDir = -1;
        else if (input.Right && !input.Left) moveDir = 1;

        if (moveDir != 0)
            FacingRight = moveDir > 0;

        byte[] stream = rewards.SpeedShoesEnabled
            ? PhysicsAndRewardTables.SpeedStepPatterns[SpeedShoesStreamIndex]
            : PhysicsAndRewardTables.SpeedStepPatterns[NormalWalkStreamIndex];

        int stepPx = 0;
        if (moveDir != 0)
        {
            if (_isJumping)
            {
                // Airborne lateral movement steps ~1.2 px/tick during ascent and apex.
                stepPx = (_isFalling || (_stepStreamCursor & 1) == 1) ? 1 : 1;
                if ((_stepStreamCursor & 1) == 1 && !_isFalling)
                    stepPx = 2;
                _stepStreamCursor = (_stepStreamCursor + 1) % stream.Length;
            }
            else
            {
                stepPx = stream[_stepStreamCursor % stream.Length];
                _stepStreamCursor = (_stepStreamCursor + 1) % stream.Length;
            }
            StepHorizontal(moveDir, stepPx, map);
            if (IsGrounded)
                _walkAnimTicks++;
        }
        else
        {
            _walkAnimTicks = 0;
        }

        float vx = moveDir * stepPx;

        // 3. Jump initiation and Big Wings multi-jump
        // While climbing a rainbow, jumping starts past ~25% across and awards 10 BCD.
        bool canJumpFromRainbow = _ridingRainbow is not null && (
            _ridingRainbow.FacingRight
                ? Bounds.Center.X >= _ridingRainbow.Bounds.Left + 11
                : Bounds.Center.X <= _ridingRainbow.Bounds.Right - 11);
        bool canInitiateJump = IsGrounded && _ridingRainbow is null || canJumpFromRainbow || HasBigWings;

        bool jumpTrigger = (input.JumpPressed || (input.JumpHeld && !_jumpButtonLatch)) && canInitiateJump;
        if (jumpTrigger)
        {
            _jumpButtonLatch = true;
            if (_ridingRainbow is not null)
                events.AddScore(10);
            BeginJump();
        }
        else if (!input.JumpHeld && !input.JumpPressed)
        {
            _jumpButtonLatch = false;
        }

        // 4. Vertical physics: Rainbow Riding / Jump Ascend / Apex / Fall / Grounded
        if (_isJumping)
        {
            TickJumpAndFall(in input, map, rainbows, events, vx);
        }
        else if (_ridingRainbow is not null)
        {
            TickRainbowRiding(map, rainbows, vx);
        }
        else
        {
            TickGroundedOrWalkOff(map, rainbows, events, vx);
        }

        UpdateRomState();
    }

    /// <summary>
    /// Initializes a new jump ascent from the ground or a rainbow contour.
    /// </summary>
    private void BeginJump()
    {
        _isJumping = true;
        _isAtApex = false;
        _isFalling = false;
        _jumpTargetHeight = BaseJumpHeightPx;
        _jumpAscended = 0;
        _jumpExtendTicks = 0;
        _jumpExtendLocked = false;
        _apexTicks = 0;
        IsGrounded = false;
        _ridingRainbow = null;
    }

    /// <summary>
    /// Advances variable-height jump ascent, apex hang frames, and falling physics.
    /// </summary>
    private void TickJumpAndFall(
        in InputSnapshot input,
        TileMap map,
        IRainbowField rainbows,
        ICombatEventSink events,
        float vx)
    {
        // Holding Jump extends target height (+3 px/tick up to 15 ticks, ~65 px total).
        if (!_jumpExtendLocked && input.JumpHeld && _jumpExtendTicks < MaxJumpExtendTicks)
        {
            _jumpTargetHeight += 3;
            _jumpExtendTicks++;
            if (_jumpExtendTicks >= MaxJumpExtendTicks)
                _jumpExtendLocked = true;
        }

        if (!_isAtApex && !_isFalling)
        {
            if (_jumpAscended < _jumpTargetHeight)
            {
                // Ascend at 3 px/tick below 48 px, then 2 px/tick from 48..64 px.
                int dy = _jumpAscended < 48 ? 3 : 2;
                int remaining = _jumpTargetHeight - _jumpAscended;
                if (dy > remaining)
                    dy = remaining;

                float prevY = _position.Y;
                float nextY = MathF.Max(0f, prevY - dy);
                _position = new Vector2(_position.X, nextY);
                _jumpAscended += dy;
                _velocity = new Vector2(vx, -dy);
                CheckNegativeRainbowHit(prevY, nextY, rainbows);
                return;
            }

            _isAtApex = true;
        }

        if (_isAtApex)
        {
            _velocity = new Vector2(vx, 0f);
            _apexTicks++;
            if (_apexTicks >= JumpApexFrames)
            {
                _isAtApex = false;
                _isFalling = true;
            }
            return;
        }

        // Falling at 3 px/tick
        PerformFallStep(in input, map, rainbows, events, vx);
    }

    /// <summary>
    /// Jumping up into the underside of an active rainbow shortens its remaining dissolve timer to 15 ticks.
    /// </summary>
    private void CheckNegativeRainbowHit(float prevY, float nextY, IRainbowField rainbows)
    {
        if (nextY >= prevY)
            return;

        Rectangle bounds = Bounds;
        var slots = rainbows.Slots;
        for (int i = 0; i < slots.Count; i++)
        {
            var slot = slots[i];
            if (!slot.IsSolidForStanding || slot.IsFalling)
                continue;

            Rectangle sBounds = slot.Bounds;
            if (bounds.Right <= sBounds.Left || bounds.Left >= sBounds.Right)
                continue;

            float surfaceY = slot.GetSurfaceYAtX(bounds.Center.X);
            if (prevY >= surfaceY - 4f && nextY <= surfaceY + 8f)
            {
                slot.TriggerNegativeHitExpire();
            }
        }
    }

    /// <summary>
    /// Steps downward falling movement and resolves rainbow shatter/landing or tile floor contact.
    /// </summary>
    private void PerformFallStep(
        in InputSnapshot input,
        TileMap map,
        IRainbowField rainbows,
        ICombatEventSink events,
        float vx)
    {
        float prevBottom = Bounds.Bottom;
        _position = new Vector2(_position.X, _position.Y + FallSpeedPerTick);
        float nextBottom = Bounds.Bottom;
        _velocity = new Vector2(vx, FallSpeedPerTick);

        // Check rainbow contour contact before tile floor probes.
        var slots = rainbows.Slots;
        Rectangle bounds = Bounds;
        for (int i = 0; i < slots.Count; i++)
        {
            var surface = slots[i];
            if (!surface.IsSolidForStanding)
                continue;

            Rectangle sBounds = surface.Bounds;
            if (bounds.Right <= sBounds.Left || bounds.Left >= sBounds.Right)
                continue;

            float surfY = surface.GetSurfaceYAtX(bounds.Center.X);
            if (prevBottom <= surfY + 8f && nextBottom >= surfY)
            {
                if (!input.JumpHeld)
                {
                    // Falling onto a rainbow without holding Jump triggers a shatter.
                    surface.RequestPlayerFallShatter();
                    return;
                }
                else
                {
                    // Holding Jump lands cleanly onto the rainbow contour (+10 BCD).
                    _position = new Vector2(_position.X, surfY - 16f);
                    _velocity = new Vector2(vx, 0f);
                    IsGrounded = true;
                    _isJumping = false;
                    _isFalling = false;
                    _ridingRainbow = surface;
                    events.AddScore(10);
                    return;
                }
            }
        }

        // Check tilemap floor
        float? floorY = map.FindFloorY(Bounds, prevBottom, nextBottom);
        if (floorY.HasValue)
        {
            _position = new Vector2(_position.X, floorY.Value - 16f);
            _velocity = new Vector2(vx, 0f);
            IsGrounded = true;
            _isJumping = false;
            _isFalling = false;
            _ridingRainbow = null;
            return;
        }
    }

    /// <summary>
    /// Updates player position along the currently ridden rainbow arc and handles transitions
    /// onto adjacent rainbows, tile floors, or free-fall.
    /// </summary>
    private void TickRainbowRiding(TileMap map, IRainbowField rainbows, float vx)
    {
        if (_ridingRainbow is null || !_ridingRainbow.IsSolidForStanding)
        {
            _ridingRainbow = null;
            IsGrounded = false;
            _isJumping = true;
            _isAtApex = false;
            _isFalling = true;
            return;
        }

        Rectangle bounds = Bounds;
        Rectangle sBounds = _ridingRainbow.Bounds;
        if (bounds.Right < sBounds.Left - 2 || bounds.Left > sBounds.Right + 2)
        {
            _ridingRainbow = null;
            IsGrounded = false;
            // Check if stepping onto another rainbow or tile floor
            var slots = rainbows.Slots;
            for (int i = 0; i < slots.Count; i++)
            {
                var nextSurf = slots[i];
                if (!nextSurf.IsSolidForStanding) continue;
                if (bounds.Right > nextSurf.Bounds.Left && bounds.Left < nextSurf.Bounds.Right)
                {
                    float ny = nextSurf.GetSurfaceYAtX(bounds.Center.X);
                    if (MathF.Abs(bounds.Bottom - ny) <= 8f)
                    {
                        _ridingRainbow = nextSurf;
                        _position = new Vector2(_position.X, ny - 16f);
                        IsGrounded = true;
                        _velocity = new Vector2(vx, 0f);
                        return;
                    }
                }
            }

            _isJumping = true;
            _isAtApex = false;
            _isFalling = true;
            return;
        }

        float surfY = _ridingRainbow.GetSurfaceYAtX(bounds.Center.X);
        _position = new Vector2(_position.X, surfY - 16f);
        _velocity = new Vector2(vx, 0f);
        IsGrounded = true;

        // Only dismount onto a tile floor on the descending half of the rainbow contour.
        bool onDescendingHalf = _ridingRainbow.FacingRight
            ? bounds.Center.X >= _ridingRainbow.Bounds.Center.X
            : bounds.Center.X <= _ridingRainbow.Bounds.Center.X;
        if (onDescendingHalf &&
            map.FindFloorY(Bounds, Bounds.Bottom - 2f, Bounds.Bottom + 1f) is float tileFloor &&
            tileFloor <= Bounds.Bottom + 1f)
        {
            _position = new Vector2(_position.X, tileFloor - 16f);
            _ridingRainbow = null;
        }
    }

    /// <summary>
    /// Handles grounded movement, mounting rainbows by walking into them, and walking off ledges.
    /// </summary>
    private void TickGroundedOrWalkOff(
        TileMap map,
        IRainbowField rainbows,
        ICombatEventSink events,
        float vx)
    {
        Rectangle bounds = Bounds;

        // Walking sideways into a solid rainbow mounts its contour.
        var slots = rainbows.Slots;
        for (int i = 0; i < slots.Count; i++)
        {
            var surface = slots[i];
            if (!surface.IsSolidForStanding)
                continue;

            Rectangle sBounds = surface.Bounds;
            if (bounds.Right > sBounds.Left && bounds.Left < sBounds.Right)
            {
                float surfY = surface.GetSurfaceYAtX(bounds.Center.X);
                if (MathF.Abs(bounds.Bottom - surfY) <= 10f)
                {
                    _ridingRainbow = surface;
                    _position = new Vector2(_position.X, surfY - 16f);
                    _velocity = new Vector2(vx, 0f);
                    IsGrounded = true;
                    return;
                }
            }
        }

        // Check tile support directly beneath feet
        float? supportY = map.FindFloorY(bounds, bounds.Bottom - 2f, bounds.Bottom + 2f);
        if (supportY.HasValue)
        {
            _position = new Vector2(_position.X, supportY.Value - 16f);
            _velocity = new Vector2(vx, 0f);
            IsGrounded = true;
            return;
        }

        // Walked off a ledge -> enter Fall
        IsGrounded = false;
        _isJumping = true;
        _isAtApex = false;
        _isFalling = true;
        PerformFallStep(default, map, rainbows, events, vx);
    }

    /// <summary>
    /// Advances horizontal position one pixel at a time, clamped to the playfield edges.
    /// </summary>
    private void StepHorizontal(int dir, int stepPx, TileMap map)
    {
        // Interior platforms are one-way horizontally so Bubby can walk past edges;
        // only block at screen borders or walls with no floor beneath.
        for (int s = 0; s < stepPx; s++)
        {
            float nextX = Math.Clamp(_position.X + dir, 0f, TileMap.ScreenWidth - 16f);
            _position = new Vector2(nextX, _position.Y);
        }
    }

    /// <summary>
    /// Synchronizes State with the player's current physical and invulnerability flags.
    /// </summary>
    private void UpdateRomState()
    {
        if (!IsAlive)
        {
            State = PlayerState.Dead;
            return;
        }

        if (InvulnerabilityTicks > 0 && IsGrounded && MathF.Abs(_velocity.X) < 0.1f)
        {
            State = PlayerState.InvulnerableSpawn;
            return;
        }

        if (_ridingRainbow is not null)
        {
            State = PlayerState.RainbowRide;
            return;
        }

        if (_isJumping)
        {
            if (_isFalling) State = PlayerState.Fall;
            else if (_isAtApex) State = PlayerState.JumpApex;
            else State = PlayerState.JumpAscend;
            return;
        }

        State = PlayerState.IdleOrWalk;
    }

    /// <summary>
    /// Advances the 56-tick death hop arc after the player is killed.
    /// </summary>
    private void TickDeathAnimation()
    {
        // Death arc: 28 ticks rising at -3 px/tick, then 28 ticks falling at +3 px/tick.
        if (_deathHopTicks < 28)
        {
            _position = new Vector2(_position.X, _position.Y - 3f);
            _velocity = new Vector2(0f, -3f);
        }
        else if (_deathHopTicks < 56)
        {
            _position = new Vector2(_position.X, _position.Y + 3f);
            _velocity = new Vector2(0f, 3f);
        }
        _deathHopTicks++;
    }

    /// <summary>
    /// Updates the orbiting fairy helper's active state and figure-eight position around the player.
    /// </summary>
    private void UpdateFairyHelper(RewardSystem rewards)
    {
        FairyActive = rewards.FairyTicks != 0 || rewards.PermanentFairyEnabled;
        if (!FairyActive)
            return;

        _fairyOrbitStep = (_fairyOrbitStep + 1) % 56;
        float angle = _fairyOrbitStep * (MathF.Tau / 56f);
        FairyPosition = _position + new Vector2(MathF.Cos(angle) * 14f, -14f + MathF.Sin(angle * 2f) * 5f);
    }

    /// <summary>
    /// Expands the twin sideways attack waves outward and clears them when their timer expires.
    /// </summary>
    private void UpdateSidewaysWave()
    {
        if (!SidewaysWaveActive)
            return;

        SidewaysWaveOffsetPx += 8f; // Moves outward by 8 px per tick
        SidewaysWaveTimer--;
        if (SidewaysWaveTimer <= 0)
        {
            SidewaysWaveActive = false;
            SidewaysWaveOffsetPx = 0f;
        }
    }

    /// <summary>
    /// Returns the sprite frame index for the player's current alive, airborne, or walking state.
    /// </summary>
    public int GetCurrentSpriteFrame()
    {
        if (!IsAlive)
            return 4;
        if (!IsGrounded)
            return 3;
        if (MathF.Abs(_velocity.X) > 0.1f)
            return 1 + ((_walkAnimTicks / 6) % 2);
        return 0;
    }
}

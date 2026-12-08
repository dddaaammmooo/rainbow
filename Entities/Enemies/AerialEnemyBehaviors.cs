using Microsoft.Xna.Framework;
using RainbowIslands.Core;
using RainbowIslands.World;

namespace RainbowIslands.Entities.Enemies;

/// <summary>
/// Registry of aerial, diagonal-flight, pursuit, oscillating, and bouncing enemy behaviors.
/// </summary>
internal static class AerialEnemyBehaviors
{
    public static readonly IEnemyBehavior CrowEggHatch = new CrowEggHatchBehavior();
    public static readonly IEnemyBehavior DiagonalTerrainFlyer = new DiagonalTerrainFlyerBehavior();
    public static readonly IEnemyBehavior PatrollingShooter = new PatrollingShooterBehavior();
    public static readonly IEnemyBehavior AircraftBishopCamera = new AircraftBishopCameraBehavior();
    public static readonly IEnemyBehavior AimedBurstPursuit = new AimedBurstPursuitBehavior();
    public static readonly IEnemyBehavior BatCopterPursuit = new BatCopterPursuitBehavior();
    public static readonly IEnemyBehavior DiagonalAttackFlyer = new DiagonalAttackFlyerBehavior();
    public static readonly IEnemyBehavior ParabolicBouncer = new ParabolicBouncerBehavior();
    public static readonly IEnemyBehavior VerticalOscillatorToWalker = new VerticalOscillatorToWalkerBehavior();
    public static readonly IEnemyBehavior VerticalOscillatorToPursuit = new VerticalOscillatorToPursuitBehavior();
    public static readonly IEnemyBehavior StationaryPhaseOscillator = new StationaryPhaseOscillatorBehavior();
    public static readonly IEnemyBehavior HorizontalPatrol = new HorizontalPatrolBehavior();
    public static readonly IEnemyBehavior AimedStraightFlyer = new AimedStraightFlyerBehavior();

    /// <summary>
    /// Looks up an aerial enemy behavior by its callback ID, or returns null if not registered here.
    /// </summary>
    public static IEnemyBehavior? TryGet(int callbackId) => callbackId switch
    {
        0x16A3A => CrowEggHatch,
        0x16C14 => DiagonalTerrainFlyer,
        0x186B8 => PatrollingShooter,
        0x1884C => AircraftBishopCamera,
        0x19B62 => AimedBurstPursuit,
        0x19DEA => BatCopterPursuit,
        0x1A126 => DiagonalAttackFlyer,
        0x1B2FA => ParabolicBouncer,
        0x1B4F6 => VerticalOscillatorToWalker,
        0x1B674 => VerticalOscillatorToPursuit,
        0x1B774 => StationaryPhaseOscillator,
        0x1B822 => HorizontalPatrol,
        0x1BE78 => AimedStraightFlyer,
        _ => null
    };

    /// <summary>
    /// Crow egg that falls to the floor, hatches over 55 ticks, rises slightly,
    /// and morphs into an aimed-burst aerial pursuer.
    /// </summary>
    private sealed class CrowEggHatchBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Updates falling, hatching animation, upward takeoff, and morphing into a pursuer.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            switch (actor.SubState)
            {
                case 0x18: // Fall to floor
                    if (actor.StepFalling(map, 1.5f))
                    {
                        actor.SubState = 0x1C;
                        actor.StateTimer = 0;
                        actor.CustomFrameOverride = 0;
                    }
                    break;

                case 0x1C: // 55-tick hatch sequence
                    actor.StateTimer++;
                    actor.CustomFrameOverride = Math.Min(3, actor.StateTimer / 14);
                    if (actor.StateTimer >= 55)
                    {
                        actor.SubState = 0x20;
                        actor.StateTimer = 0;
                    }
                    break;

                case 0x20: // Rise 7 steps, then morph into an aimed-burst pursuer
                    actor.StateTimer++;
                    if (actor.StateTimer <= 7)
                    {
                        actor.Position = new Vector2(actor.Position.X, actor.Position.Y - 2f);
                    }
                    else
                    {
                        actor.MorphTo(0x19B62, 0x20, "spider", 0);
                        actor.CooldownTimer = 60;
                        actor.StateTimer = 60;
                    }
                    break;

                default:
                    actor.SubState = 0x18;
                    break;
            }
        }
    }

    /// <summary>
    /// Diagonal flyer that glides along four angled headings, turns smoothly off terrain and rainbows,
    /// and optionally drops bombs when flying above the player (e.g. bee, helicopter, Arkanoid shapes).
    /// </summary>
    private sealed class DiagonalTerrainFlyerBehavior : IEnemyBehavior
    {
        private static readonly Vector2[] HeadingVectors =
        [
            new(232f / 256f, -108f / 256f),  // 0: up-right
            new(209f / 256f, 146f / 256f),   // 1: down-right
            new(-232f / 256f, 108f / 256f),  // 2: down-left
            new(-209f / 256f, -146f / 256f)  // 3: up-left
        ];

        private static readonly int[] UpperTurnMap = [1, 0, 0, 2];
        private static readonly int[] LowerTurnMap = [0, 0, 3, 0];
        private static readonly int[] SideTurnMap = [3, 2, 1, 0];

        /// <summary>
        /// Updates diagonal flight, timed terrain turns, rainbow reflections, and downward bomb drops.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            if (actor.CooldownTimer > 0)
                actor.CooldownTimer--;

            // Initialize heading from facing if newly spawned
            if (actor.PhaseIndex == 0)
            {
                actor.HeadingIndex = actor.FacingRight ? 0 : 3;
                actor.PhaseIndex = 1;
            }

            if (actor.SubState == 0x1C) // Smooth timed turn
            {
                actor.StateTimer--;
                Vector2 dir = HeadingVectors[actor.HeadingIndex & 3];
                actor.Position = new Vector2(
                    Math.Clamp(actor.Position.X + dir.X * 0.5f, 4f, TileMap.ScreenWidth - actor.SpriteWidth - 4f),
                    actor.Position.Y + dir.Y * 0.5f);

                if (actor.StateTimer <= 0)
                    actor.SubState = 0x18;
                return;
            }

            // Cruise flight
            int h = actor.HeadingIndex & 3;
            Vector2 vel = HeadingVectors[h];
            float nextX = actor.Position.X + vel.X;
            float nextY = actor.Position.Y + vel.Y;

            // Clamp horizontal bounds and turn back inward
            if (nextX < 4f)
            {
                actor.HeadingIndex = 0;
                nextX = 4f;
            }
            else if (nextX > TileMap.ScreenWidth - actor.SpriteWidth - 4f)
            {
                actor.HeadingIndex = 3;
                nextX = TileMap.ScreenWidth - actor.SpriteWidth - 4f;
            }

            if (nextY < 16f)
            {
                actor.HeadingIndex = UpperTurnMap[h];
                nextY = 16f;
            }
            else if (nextY > map.PixelHeight - actor.SpriteHeight - 16f)
            {
                actor.HeadingIndex = LowerTurnMap[h];
                nextY = map.PixelHeight - actor.SpriteHeight - 16f;
            }

            bool ascending = vel.Y < 0f;
            bool hitUpper = ascending && map.IsSolidAtPixel(actor.CenterX, nextY + 2f);
            bool hitLower = !ascending && map.IsSolidAtPixel(actor.CenterX, nextY + actor.SpriteHeight - 2f);
            bool hitSide = map.IsSolidAtPixel(vel.X >= 0f ? nextX + actor.SpriteWidth - 2f : nextX + 2f, actor.Position.Y + actor.SpriteHeight * 0.5f);

            if (hitUpper)
            {
                actor.HeadingIndex = UpperTurnMap[h];
                actor.StateTimer = 13;
                actor.SubState = 0x1C;
            }
            else if (hitLower)
            {
                actor.HeadingIndex = LowerTurnMap[h];
                actor.StateTimer = 13;
                actor.SubState = 0x1C;
            }
            else if (hitSide)
            {
                actor.HeadingIndex = SideTurnMap[h];
                actor.StateTimer = 25;
                actor.SubState = 0x1C;
            }
            else if (actor.TryCheckRainbowCollision(rainbows, out _))
            {
                // Reversing on rainbow contact flips both heading components
                actor.HeadingIndex = (h + 2) & 3;
            }
            else
            {
                actor.Position = new Vector2(nextX, nextY);
            }

            actor.FacingRight = HeadingVectors[actor.HeadingIndex & 3].X >= 0f;

            // Combat helicopter and Banebou drop bombs when flying above the player
            bool canDrop = (actor.IslandIndex == 2 && actor.GroupId == 3) || (actor.IslandIndex == 10 && actor.GroupId == 1);
            if (canDrop && actor.CooldownTimer <= 0 && player.IsAlive && actor.Position.Y < player.Position.Y)
            {
                events.SpawnEnemyProjectile(
                    new Vector2(actor.Bounds.Center.X - 8, actor.Position.Y + actor.SpriteHeight),
                    new Vector2(0f, 1.5f),
                    "combat_bomb",
                    0,
                    1);
                actor.CooldownTimer = 95;
            }
        }
    }

    /// <summary>
    /// Ground-patrolling shooter that pauses for a 50-tick windup before firing either
    /// a bouncing cannonball or a straight horizontal shot (e.g. combat cannon, toy popgun).
    /// </summary>
    private sealed class PatrollingShooterBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Updates falling, ground patrol, and firing windup states.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            if (actor.CooldownTimer > 0)
                actor.CooldownTimer--;

            switch (actor.SubState)
            {
                case 0x18: // Fall
                    if (actor.StepFalling(map, 1.5f))
                        actor.SubState = 0x1C;
                    break;

                case 0x1C: // Patrol
                {
                    if (!actor.HasFloorBeneath(map))
                    {
                        actor.SubState = 0x18;
                        break;
                    }

                    float step = actor.FacingRight ? 0.65f : -0.65f;
                    float nextX = actor.Position.X + step;

                    if (actor.HasWallAhead(map, nextX) || !actor.HasFloorAhead(map) || actor.TryCheckRainbowCollision(rainbows, out _))
                    {
                        actor.FacingRight = !actor.FacingRight;
                        break;
                    }

                    actor.Position = new Vector2(nextX, actor.Position.Y);

                    if (actor.CooldownTimer <= 0 && player.IsAlive && actor.Position.Y is >= 24f and <= 255f)
                    {
                        if (actor.IslandIndex == 4)
                            actor.FacePlayer(player);
                        actor.SubState = 0x20;
                        actor.StateTimer = 0;
                    }
                    break;
                }

                case 0x20: // 50-tick firing windup (fires at tick 30)
                    actor.StateTimer++;
                    if (actor.StateTimer == 30)
                    {
                        if (actor.IslandIndex == 2)
                        {
                            // Bouncing cannonball shot
                            float vx = actor.FacingRight ? 1.25f : -1.25f;
                            events.SpawnGravityProjectile(
                                new Vector2(actor.Bounds.Center.X - 8 + (actor.FacingRight ? 9 : -9), actor.Bounds.Center.Y - 6),
                                new Vector2(vx, -1.5f),
                                "combat_bomb",
                                0,
                                maxBounces: 2,
                                damage: 1);
                        }
                        else
                        {
                            // Straight horizontal popgun shot
                            float vx = actor.FacingRight ? 1.75f : -1.75f;
                            events.SpawnEnemyProjectile(
                                new Vector2(actor.Bounds.Center.X - 8 + (actor.FacingRight ? 18 : -18), actor.Bounds.Center.Y - 4),
                                new Vector2(vx, 0f),
                                "combat_bomb",
                                0,
                                1);
                        }
                    }
                    else if (actor.StateTimer >= 50)
                    {
                        actor.CooldownTimer = actor.IslandIndex == 2 ? 120 : 75;
                        actor.SubState = 0x1C;
                    }
                    break;

                default:
                    actor.SubState = 0x18;
                    break;
            }
        }
    }

    /// <summary>
    /// High-altitude patroller that drops downward bombs, performs curved altitude dives on later islands,
    /// and releases sub-enemies for bishop leaders (e.g. combat plane, magical bishop, spider mine).
    /// </summary>
    private sealed class AircraftBishopCameraBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Updates horizontal patrol, downward bombing, curved dives, and sub-enemy releases.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            if (actor.CooldownTimer > 0)
                actor.CooldownTimer--;

            switch (actor.SubState)
            {
                case 0x18: // Horizontal patrol
                {
                    float speed = actor.IslandIndex == 2 ? 1.1f : 0.9f;
                    float nextX = actor.Position.X + (actor.FacingRight ? speed : -speed);

                    if (actor.HasWallAhead(map, nextX) || actor.TryCheckRainbowCollision(rainbows, out _))
                    {
                        actor.FacingRight = !actor.FacingRight;
                    }
                    else
                    {
                        actor.Position = new Vector2(nextX, actor.Position.Y);
                    }

                    // Downward bomb drop
                    if (actor.CooldownTimer <= 0 && player.IsAlive && actor.Position.Y is >= 0f and < 256f)
                    {
                        events.SpawnEnemyProjectile(
                            new Vector2(actor.Bounds.Center.X - 8, actor.Position.Y + actor.SpriteHeight),
                            new Vector2(0f, 1.6f),
                            "combat_bomb",
                            0,
                            1);
                        actor.CooldownTimer = 100;
                    }

                    // Magical bishop leader releases three escort members once
                    if (actor.IslandIndex == 8 && actor.GroupId == 2 && !actor.HasReleasedMembers)
                    {
                        actor.HasReleasedMembers = true;
                        actor.PendingReleaseCount = 3;
                        actor.ReleaseDelayTimer = 15;
                        actor.SubState = 0x20;
                        break;
                    }

                    // Dive toward nearby players on Islands 8 and 9
                    if (actor.IslandIndex is 8 or 9 && player.IsAlive && (player.Position.Y - actor.Position.Y) < 48f)
                    {
                        actor.SubState = 0x1C;
                        actor.StateTimer = 0;
                    }
                    break;
                }

                case 0x1C: // Two-phase curved altitude dive
                {
                    actor.StateTimer++;
                    float stepX = actor.FacingRight ? 1.0f : -1.0f;
                    float stepY = actor.StateTimer < 20 ? 1.1f : -1.1f;
                    float nextX = actor.Position.X + stepX;

                    if (actor.HasWallAhead(map, nextX) || actor.TryCheckRainbowCollision(rainbows, out _))
                    {
                        actor.SubState = 0x18;
                        break;
                    }

                    actor.Position = new Vector2(nextX, actor.Position.Y + stepY);
                    if (actor.StateTimer >= 40)
                        actor.SubState = 0x18;
                    break;
                }

                case 0x20: // Bishop escort release
                    if (actor.ReleaseDelayTimer > 0)
                    {
                        actor.ReleaseDelayTimer--;
                        break;
                    }

                    if (actor.PendingReleaseCount > 0)
                    {
                        actor.PendingReleaseCount--;
                        int subGroupId = actor.IslandIndex switch
                        {
                            8 => 6,
                            2 => 3,
                            9 => 6,
                            _ => 6
                        };
                        events.SpawnSubEnemy(subGroupId, actor.Position, actor.FacingRight);
                        actor.ReleaseDelayTimer = 32;
                    }
                    else
                    {
                        actor.SubState = 0x18;
                    }
                    break;

                default:
                    actor.SubState = 0x18;
                    break;
            }
        }
    }

    /// <summary>
    /// Aerial pursuer that pauses to lock a 32-way bearing toward the player and then bursts forward,
    /// reflecting off rainbows (e.g. crow, monster bat, robot jet).
    /// </summary>
    private sealed class AimedBurstPursuitBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Updates startup, bat unfolding, aiming pause, burst movement, and bottom-edge recovery.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            int waitBudget = actor.IslandIndex switch
            {
                1 => 60,
                3 => 50,
                6 => 20,
                _ => 40
            };

            switch (actor.SubState)
            {
                case 0x18: // Startup
                    actor.StateTimer++;
                    if (actor.StateTimer >= 20)
                    {
                        actor.StateTimer = 20;
                        actor.SubState = (actor.IslandIndex == 3 && actor.GroupId == 4) ? 0x1C : 0x20;
                        if (actor.SubState == 0x20)
                            actor.StateTimer = waitBudget;
                    }
                    break;

                case 0x1C: // Bat unfolding
                    actor.StateTimer--;
                    if (actor.StateTimer <= 0)
                    {
                        actor.StateTimer = 20;
                        actor.SubState = 0x20;
                    }
                    break;

                case 0x20: // Wait and aim
                    if (actor.Position.Y >= 252f && map.PixelHeight <= 260)
                    {
                        actor.SubState = 0x28;
                        break;
                    }

                    if (actor.StateTimer > 0)
                    {
                        actor.StateTimer--;
                        return;
                    }

                    // Lock a 32-way bearing toward the player
                    int heading = ArcadeMath.GetAimHeading32(
                        actor.Bounds.Center.X, actor.Bounds.Center.Y,
                        player.Bounds.Center.X, player.Bounds.Center.Y);
                    actor.HeadingIndex = heading;
                    actor.BurstDir = ArcadeMath.Heading32ToUnitVector(heading);
                    actor.FacingRight = actor.BurstDir.X >= 0f;
                    actor.BurstRemaining = (actor.IslandIndex == 6 ? 11 : 21) + ((((int)actor.Position.X ^ actor.AnimTick) & 3) * 4);
                    actor.RememberedRainbowSlot = -1;
                    actor.SubState = 0x24;
                    break;

                case 0x24: // Burst move
                {
                    Vector2 prev = actor.Position;
                    actor.Position += actor.BurstDir * 1.4f;

                    // Stop burst at horizontal screen margins
                    if (actor.Position.X < 8f || actor.Position.X > TileMap.ScreenWidth - actor.SpriteWidth - 8f)
                    {
                        actor.Position = prev;
                        actor.SubState = 0x20;
                        actor.StateTimer = waitBudget;
                        return;
                    }

                    // Reflect upward off rainbows once per slot contact
                    if (actor.TryCheckRainbowCollision(rainbows, out var hitRb) && hitRb is not null)
                    {
                        if (actor.RememberedRainbowSlot != hitRb.SlotIndex)
                        {
                            actor.RememberedRainbowSlot = hitRb.SlotIndex;
                            actor.Position = prev;
                            var reflected = new Vector2(actor.BurstDir.X, -MathF.Abs(actor.BurstDir.Y) - 0.3f);
                            reflected.Normalize();
                            actor.BurstDir = reflected;
                        }
                    }
                    else
                    {
                        actor.RememberedRainbowSlot = -1;
                    }

                    actor.BurstRemaining--;
                    if (actor.BurstRemaining <= 0)
                    {
                        actor.SubState = 0x20;
                        actor.StateTimer = waitBudget;
                    }
                    break;
                }

                case 0x28: // Bottom edge recovery
                    actor.Position = new Vector2(actor.Position.X, actor.Position.Y - 1f);
                    if (actor.Position.Y < 252f)
                    {
                        actor.StateTimer = 60;
                        actor.SubState = 0x20;
                    }
                    break;

                default:
                    actor.SubState = 0x20;
                    actor.StateTimer = waitBudget;
                    break;
            }
        }
    }

    /// <summary>
    /// Aerial pursuer that alternates between aimed pursuit bursts and stopping to fire
    /// an aimed projectile at medium-to-long range (e.g. monster bat variant, mini dragon, bat ship).
    /// </summary>
    private sealed class BatCopterPursuitBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Updates pursuit bursts, reveal/hold states, attack windups, and cooldown waits.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            if (actor.CooldownTimer > 0)
                actor.CooldownTimer--;

            switch (actor.SubState)
            {
                case 0x18: // Pursuit burst
                {
                    if (actor.BurstRemaining <= 0)
                    {
                        actor.SubState = 0x2C;
                        actor.StateTimer = 25;
                        break;
                    }

                    if (actor.NeedsAim)
                    {
                        actor.NeedsAim = false;
                        int h = ArcadeMath.GetAimHeading32(
                            actor.Bounds.Center.X, actor.Bounds.Center.Y,
                            player.Bounds.Center.X, player.Bounds.Center.Y);
                        actor.BurstDir = ArcadeMath.Heading32ToUnitVector(h);
                        actor.FacingRight = actor.BurstDir.X >= 0f;
                    }

                    // Suppress firing only when the player is within a 40x40 box around the enemy
                    if (actor.CooldownTimer <= 0 && player.IsAlive)
                    {
                        float dx = MathF.Abs(player.Bounds.Center.X - actor.Bounds.Center.X);
                        float dy = MathF.Abs(player.Bounds.Center.Y - actor.Bounds.Center.Y);
                        if (dx >= 40f || dy >= 40f)
                        {
                            actor.SubState = 0x24;
                            actor.StateTimer = 20;
                            break;
                        }
                    }

                    Vector2 prev = actor.Position;
                    actor.Position += actor.BurstDir * 1.35f;

                    if (actor.Position.X < 8f || actor.Position.X > TileMap.ScreenWidth - actor.SpriteWidth - 8f)
                    {
                        actor.Position = prev;
                        actor.SubState = 0x2C;
                        actor.StateTimer = 25;
                        break;
                    }

                    if (actor.TryCheckRainbowCollision(rainbows, out _))
                    {
                        actor.Position = prev;
                        actor.BurstDir = new Vector2(actor.BurstDir.X, -actor.BurstDir.Y);
                    }

                    actor.BurstRemaining--;
                    if (actor.BurstRemaining <= 0)
                    {
                        actor.SubState = 0x2C;
                        actor.StateTimer = 25;
                    }
                    break;
                }

                case 0x1C: // Reveal
                    actor.StateTimer++;
                    if (actor.StateTimer >= 18)
                    {
                        actor.NeedsAim = true;
                        actor.BurstRemaining = 25;
                        actor.SubState = 0x18;
                    }
                    break;

                case 0x20: // Hold
                    actor.StateTimer = 60;
                    actor.SubState = 0x2C;
                    break;

                case 0x24: // Attack windup
                    actor.StateTimer--;
                    if (actor.StateTimer <= 0)
                    {
                        actor.FacePlayer(player);
                        actor.EmitAimedProjectile(player, events, 1.6f, "combat_bomb", 0);
                        actor.CooldownTimer = 110;
                        actor.StateTimer = 30;
                        actor.SubState = 0x28;
                    }
                    break;

                case 0x28: // Recovery
                    actor.StateTimer--;
                    if (actor.StateTimer <= 0)
                    {
                        actor.NeedsAim = true;
                        actor.BurstRemaining = 29;
                        actor.SubState = 0x18;
                    }
                    break;

                case 0x2C: // Wait
                    actor.StateTimer--;
                    if (actor.StateTimer <= 0)
                    {
                        actor.NeedsAim = true;
                        actor.BurstRemaining = 29;
                        actor.SubState = 0x18;
                    }
                    break;

                default:
                    actor.SubState = 0x2C;
                    actor.StateTimer = 25;
                    break;
            }
        }
    }

    /// <summary>
    /// 45-degree diagonal flyer that bounces off walls, ceilings, floors, and rainbows,
    /// and periodically pauses to fire either an aimed shot or a 6-way radial burst
    /// (e.g. cyclops, clown, wrench, orb pod, Monsta).
    /// </summary>
    private sealed class DiagonalAttackFlyerBehavior : IEnemyBehavior
    {
        private static readonly int[] RadialHeadings = [0, 5, 11, 16, 21, 27];

        /// <summary>
        /// Updates diagonal bounce flight, aimed shot windups, and 6-shot radial bursts.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            if (actor.CooldownTimer > 0)
                actor.CooldownTimer--;

            switch (actor.SubState)
            {
                case 0x28: // Single aimed shot windup
                    actor.StateTimer--;
                    if (actor.StateTimer <= 0)
                    {
                        actor.FacePlayer(player);
                        actor.EmitAimedProjectile(player, events, 1.55f, "combat_bomb", 0);
                        actor.CooldownTimer = 110;
                        actor.SubState = (player.Position.Y >= actor.Position.Y) ? 0x20 : 0x18;
                    }
                    break;

                case 0x2C: // 6-shot radial burst
                    if (actor.StateTimer > 0)
                    {
                        actor.StateTimer--;
                        return;
                    }

                    if (actor.PhaseIndex < RadialHeadings.Length)
                    {
                        actor.EmitHeadingProjectile(RadialHeadings[actor.PhaseIndex], events, 1.5f, "combat_bomb", 0);
                        actor.PhaseIndex++;
                    }

                    if (actor.PhaseIndex >= RadialHeadings.Length)
                    {
                        actor.SubState = 0x30;
                        actor.StateTimer = 18;
                        actor.PhaseIndex = 0;
                    }
                    break;

                case 0x30: // Post-burst recovery
                    actor.StateTimer--;
                    if (actor.StateTimer <= 0)
                    {
                        actor.CooldownTimer = 120;
                        actor.SubState = actor.SavedSubState is 0x18 or 0x1C or 0x20 or 0x24 ? actor.SavedSubState : 0x1C;
                    }
                    break;

                default: // Diagonal bounce flight
                {
                    if (actor.SubState is not (0x18 or 0x1C or 0x20 or 0x24))
                        actor.SubState = actor.FacingRight ? 0x1C : 0x18;

                    const float speed = 0.9f;
                    float dx = (actor.SubState is 0x1C or 0x24) ? speed : -speed;
                    float dy = (actor.SubState is 0x20 or 0x24) ? speed : -speed;
                    actor.FacingRight = dx > 0f;

                    float nextX = actor.Position.X + dx;
                    float nextY = actor.Position.Y + dy;

                    bool hitX = nextX < 8f || nextX > TileMap.ScreenWidth - actor.SpriteWidth - 8f
                        || map.IsSolidAtPixel(dx > 0f ? nextX + actor.SpriteWidth - 2f : nextX + 2f, actor.Position.Y + actor.SpriteHeight * 0.5f);
                    bool hitY = nextY < 16f || nextY > map.PixelHeight - actor.SpriteHeight - 16f
                        || map.IsSolidAtPixel(actor.CenterX, dy > 0f ? nextY + actor.SpriteHeight - 2f : nextY + 2f);

                    if (actor.TryCheckRainbowCollision(rainbows, out _))
                        hitY = true;

                    if (hitX)
                    {
                        actor.SubState = actor.SubState switch
                        {
                            0x18 => 0x1C,
                            0x1C => 0x18,
                            0x20 => 0x24,
                            0x24 => 0x20,
                            _ => 0x1C
                        };
                    }
                    else
                    {
                        actor.Position = new Vector2(nextX, actor.Position.Y);
                    }

                    if (hitY)
                    {
                        actor.SubState = actor.SubState switch
                        {
                            0x18 => 0x20,
                            0x1C => 0x24,
                            0x20 => 0x18,
                            0x24 => 0x1C,
                            _ => 0x24
                        };
                    }
                    else
                    {
                        actor.Position = new Vector2(actor.Position.X, nextY);
                    }

                    // Dispatch island-specific attacks when cooldown is ready
                    if (actor.CooldownTimer <= 0 && player.IsAlive)
                    {
                        int combinedId = (actor.IslandIndex - 1) * 10 + actor.GroupId;
                        if (combinedId is 0x56 or 0x61) // Island 9/6 darius_orb_pod, Island 10/7 bubble_monsta
                        {
                            if (actor.Position.X is >= 24f and <= 216f)
                            {
                                actor.SavedSubState = actor.SubState;
                                actor.SubState = 0x2C;
                                actor.StateTimer = 4;
                                actor.PhaseIndex = 0;
                            }
                        }
                        else if ((combinedId == 0x1A || (actor.IslandIndex == 4 && actor.GroupId == 3))
                            && MathF.Abs(player.Position.Y - actor.Position.Y) is >= 24f and < 80f)
                        {
                            actor.SubState = 0x28;
                            actor.StateTimer = 30;
                        }
                    }
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Continuously bouncing enemy that hops in parabolic arcs, rebounds off walls, floors,
    /// and rainbows, and deflects downward off ceilings (e.g. toy chomper, viking orc).
    /// </summary>
    private sealed class ParabolicBouncerBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Updates initial fall and continuous parabolic bouncing physics.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            switch (actor.SubState)
            {
                case 0x18: // Fall
                    if (actor.StepFalling(map, 1.5f))
                    {
                        actor.FacePlayer(player);
                        actor.Velocity = new Vector2(actor.FacingRight ? 1.0f : -1.0f, -3.1875f);
                        actor.SubState = 0x1C;
                    }
                    break;

                case 0x1C: // Parabolic bounce
                {
                    float prevBottom = actor.FootY;
                    actor.Velocity = new Vector2(actor.Velocity.X, MathF.Min(actor.Velocity.Y + 0.1f, 3.2f));
                    float nextX = actor.Position.X + actor.Velocity.X;

                    if (actor.HasWallAhead(map, nextX))
                    {
                        actor.Velocity = new Vector2(-actor.Velocity.X, actor.Velocity.Y);
                        actor.FacingRight = actor.Velocity.X >= 0f;
                    }
                    else
                    {
                        actor.Position = new Vector2(nextX, actor.Position.Y);
                    }

                    actor.Position = new Vector2(actor.Position.X, actor.Position.Y + actor.Velocity.Y);

                    if (actor.Velocity.Y >= 0f)
                    {
                        float? floorY = map.FindFloorY(actor.Bounds, prevBottom, actor.FootY);
                        if (floorY.HasValue)
                        {
                            actor.Position = new Vector2(actor.Position.X, floorY.Value - actor.SpriteHeight);
                            actor.Velocity = new Vector2(actor.Velocity.X, -3.1875f);
                            break;
                        }

                        if (actor.TryCheckRainbowCollision(rainbows, out _))
                            actor.Velocity = new Vector2(actor.Velocity.X, -3.0f);
                    }
                    else if (map.IsSolidAtPixel(actor.CenterX, actor.Position.Y + 2f))
                    {
                        actor.Velocity = new Vector2(actor.Velocity.X, 0.5f);
                    }
                    break;
                }

                default:
                    actor.SubState = 0x18;
                    break;
            }
        }
    }

    /// <summary>
    /// Toy boxing glove that falls to the floor, bobs vertically in place, and morphs into
    /// a hopping walker once its timer expires or the player aligns vertically.
    /// </summary>
    private sealed class VerticalOscillatorToWalkerBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Updates initial fall, vertical bobbing, and morphing into a walker.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            switch (actor.SubState)
            {
                case 0x18: // Fall
                    if (actor.StepFalling(map, 1.5f))
                    {
                        actor.AnchorY = actor.Position.Y;
                        actor.Velocity = new Vector2(0f, -0.8f);
                        actor.SubState = 0x1C;
                    }
                    break;

                case 0x1C: // Vertical oscillation before morphing into a walker
                    actor.StateTimer++;
                    actor.Position = new Vector2(actor.Position.X, actor.Position.Y + actor.Velocity.Y);
                    if (actor.Position.Y <= actor.AnchorY - 24f)
                        actor.Velocity = new Vector2(0f, 0.8f);
                    else if (actor.Position.Y >= actor.AnchorY)
                    {
                        actor.Position = new Vector2(actor.Position.X, actor.AnchorY);
                        actor.Velocity = new Vector2(0f, -0.8f);

                        if (actor.StateTimer >= 120 || (player.IsAlive && MathF.Abs(player.Position.Y - actor.Position.Y) < 24f))
                            actor.MorphTo(0x15E58, 0x1C);
                    }
                    break;

                default:
                    actor.SubState = 0x18;
                    break;
            }
        }
    }

    /// <summary>
    /// Toy teddy puppet that bobs vertically in place for 55 ticks before morphing
    /// into an aimed-burst aerial pursuer.
    /// </summary>
    private sealed class VerticalOscillatorToPursuitBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Updates vertical sine-wave bobbing and triggers the pursuit morph after 55 ticks.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            actor.StateTimer++;
            float offset = MathF.Sin(actor.StateTimer * 0.14f) * 1.2f;
            actor.Position = new Vector2(actor.Position.X, actor.Position.Y + offset);

            if (actor.StateTimer >= 55)
            {
                actor.MorphTo(0x19B62, 0x20);
                actor.StateTimer = 30;
            }
        }
    }

    /// <summary>
    /// Stationary oscillating enemy (toy slinky) that rocks back and forth horizontally
    /// across a 20-tick cycle while stepping through its animation frames.
    /// </summary>
    private sealed class StationaryPhaseOscillatorBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Advances the 20-tick horizontal rocking phase and updates the sprite frame.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            actor.StateTimer = (actor.StateTimer + 1) % 20;
            float dx = actor.StateTimer < 10 ? 0.5f : -0.5f;
            actor.Position = new Vector2(
                Math.Clamp(actor.Position.X + dx, 4f, TileMap.ScreenWidth - actor.SpriteWidth - 4f),
                actor.Position.Y);
            actor.CustomFrameOverride = actor.StateTimer / 4;
        }
    }

    /// <summary>
    /// Simple horizontal patroller that reverses direction upon hitting walls, screen edges, or rainbows.
    /// </summary>
    private sealed class HorizontalPatrolBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Steps horizontally and reverses facing on wall or rainbow contact.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            float step = actor.FacingRight ? 0.9f : -0.9f;
            float nextX = actor.Position.X + step;

            if (actor.HasWallAhead(map, nextX) || actor.TryCheckRainbowCollision(rainbows, out _))
                actor.FacingRight = !actor.FacingRight;
            else
                actor.Position = new Vector2(nextX, actor.Position.Y);
        }
    }

    /// <summary>
    /// Straight-line flyer that locks a single 32-way heading toward the player at spawn,
    /// reflects vertically off rainbows, and despawns upon leaving the screen
    /// (e.g. Arkanoid plate, magical reaper, silver fighter).
    /// </summary>
    private sealed class AimedStraightFlyerBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Locks the initial player-aimed heading on the first tick, then flies straight until offscreen.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            if (actor.NeedsAim)
            {
                actor.NeedsAim = false;
                if (actor.Position.Y >= 240f && map.PixelHeight <= 260)
                {
                    actor.IsAlive = false;
                    return;
                }

                int heading = ArcadeMath.GetAimHeading32(
                    actor.Bounds.Center.X, actor.Bounds.Center.Y,
                    player.Bounds.Center.X, player.Bounds.Center.Y);
                float speed = actor.IslandIndex == 5 ? 1.2f : 2.0f;
                actor.Velocity = ArcadeMath.Heading32ToUnitVector(heading) * speed;
                actor.FacingRight = actor.Velocity.X >= 0f;
            }

            actor.Position += actor.Velocity;
            actor.FacingRight = actor.Velocity.X >= 0f;

            // Despawn once completely outside the screen bounds
            if ((actor.Velocity.X > 0f && actor.Position.X >= TileMap.ScreenWidth + actor.ProbeReachX)
                || (actor.Velocity.X < 0f && actor.Position.X <= -actor.SpriteWidth - actor.ProbeReachX)
                || actor.Position.Y < -32f
                || actor.Position.Y > map.PixelHeight + 32f)
            {
                actor.IsAlive = false;
                return;
            }

            if (actor.TryCheckRainbowCollision(rainbows, out _))
                actor.Velocity = new Vector2(actor.Velocity.X, -actor.Velocity.Y);
        }
    }
}

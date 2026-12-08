using Microsoft.Xna.Framework;
using RainbowIslands.Core;
using RainbowIslands.Data;
using RainbowIslands.World;

namespace RainbowIslands.Entities.Enemies;

/// <summary>
/// Registry of ground, walker, cocoon, spider, hive, bunker, and ambush enemy behaviors.
/// </summary>
internal static class GroundEnemyBehaviors
{
    public static readonly IEnemyBehavior HoppingShooterWalker = new HoppingShooterWalkerBehavior();
    public static readonly IEnemyBehavior StandardWalker = new StandardWalkerBehavior();
    public static readonly IEnemyBehavior CocoonBagworm = new CocoonBagwormBehavior();
    public static readonly IEnemyBehavior RainbowMountingPursuitWalker = new RainbowMountingPursuitWalkerBehavior();
    public static readonly IEnemyBehavior SpiderThreadHopper = new SpiderThreadHopperBehavior();
    public static readonly IEnemyBehavior HiveLeader = new HiveLeaderBehavior();
    public static readonly IEnemyBehavior BunkerSoldier = new BunkerSoldierBehavior();
    public static readonly IEnemyBehavior RainbowArcWalker = new RainbowArcWalkerBehavior();
    public static readonly IEnemyBehavior PlatformShooterWalker = new PlatformShooterWalkerBehavior();
    public static readonly IEnemyBehavior PopUpAmbush = new PopUpAmbushBehavior();

    /// <summary>
    /// Looks up a ground enemy behavior by its callback ID, or returns null if not registered here.
    /// </summary>
    public static IEnemyBehavior? TryGet(int callbackId) => callbackId switch
    {
        0x15E58 => HoppingShooterWalker,
        0x161B6 => StandardWalker,
        0x163C2 => CocoonBagworm,
        0x16534 => RainbowMountingPursuitWalker,
        0x167BE => SpiderThreadHopper,
        0x16E6C => HiveLeader,
        0x18AF0 => BunkerSoldier,
        0x1965C => RainbowArcWalker,
        0x197EC => PlatformShooterWalker,
        0x19A0C => PopUpAmbush,
        _ => null
    };

    /// <summary>
    /// Ground-patrolling enemy that hops toward higher players, mounts rainbows, and fires
    /// aimed or 3-way spread shots depending on its island and group (e.g. skeleton, knight, golem, mecha walker).
    /// </summary>
    private sealed class HoppingShooterWalkerBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Updates falling, ground patrol, rainbow traversal, hopping arcs, and attack windups.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            if (actor.CooldownTimer > 0)
                actor.CooldownTimer--;

            switch (actor.SubState)
            {
                case 0x18: // Falling
                    if (actor.StepFalling(map, 2f))
                    {
                        actor.SubState = 0x1C;
                        actor.StateTimer = 0;
                    }
                    break;

                case 0x1C: // Ground step & patrol
                {
                    if (!actor.HasFloorBeneath(map))
                    {
                        actor.SubState = 0x18;
                        break;
                    }

                    float speed = actor.IslandIndex >= 8 ? 0.85f : 0.7f;
                    float step = actor.FacingRight ? speed : -speed;
                    float nextX = actor.Position.X + step;

                    if (actor.HasWallAhead(map, nextX) || !actor.HasFloorAhead(map))
                    {
                        actor.FacingRight = !actor.FacingRight;
                    }
                    else
                    {
                        actor.Position = new Vector2(nextX, actor.Position.Y);
                    }

                    if (actor.TryMountRainbow(rainbows, 0x20))
                    {
                        actor.Velocity = Vector2.Zero;
                        break;
                    }

                    // Shooter variants: Island 9 mecha walker fires 3-way, Island 8/10 shooters fire aimed shots
                    bool canShoot = actor.IslandIndex == 9 && actor.GroupId == 0
                        || actor.IslandIndex == 8 && actor.GroupId == 1
                        || actor.IslandIndex == 10 && actor.GroupId is 3 or 4;

                    if (canShoot && actor.CooldownTimer <= 0 && player.IsAlive && MathF.Abs(player.Position.Y - actor.Position.Y) < 96f)
                    {
                        actor.FacePlayer(player);
                        actor.SubState = 0x24;
                        actor.StateTimer = 30;
                        break;
                    }

                    // Periodic hop when player is above
                    actor.StateTimer++;
                    if (actor.StateTimer >= 72 && player.IsAlive && player.Position.Y < actor.Position.Y - 16f)
                    {
                        actor.StateTimer = 0;
                        actor.FacePlayer(player);
                        actor.Velocity = new Vector2(actor.FacingRight ? 1.1f : -1.1f, -2.5f);
                        actor.SubState = 0x20;
                    }
                    break;
                }

                case 0x20: // Arc hop or rainbow traversal
                {
                    if (actor.MountedRainbowSlot >= 0)
                    {
                        if (!actor.StepRainbowContour(map, rainbows, out _, out _))
                            actor.SubState = 0x18;
                        break;
                    }

                    float prevBottom = actor.FootY;
                    actor.Velocity = new Vector2(actor.Velocity.X, MathF.Min(actor.Velocity.Y + 0.12f, 3.0f));
                    float nextX = actor.Position.X + actor.Velocity.X;
                    if (actor.HasWallAhead(map, nextX))
                        actor.Velocity = new Vector2(-actor.Velocity.X, actor.Velocity.Y);
                    else
                        actor.Position = new Vector2(nextX, actor.Position.Y);

                    actor.FacingRight = actor.Velocity.X >= 0;
                    actor.Position = new Vector2(actor.Position.X, actor.Position.Y + actor.Velocity.Y);

                    if (actor.Velocity.Y >= 0)
                    {
                        float? floorY = map.FindFloorY(actor.Bounds, prevBottom, actor.FootY);
                        if (floorY.HasValue)
                        {
                            actor.Position = new Vector2(actor.Position.X, floorY.Value - actor.SpriteHeight);
                            actor.Velocity = Vector2.Zero;
                            actor.SubState = 0x1C;
                        }
                    }
                    break;
                }

                case 0x24: // Attack windup
                {
                    actor.StateTimer--;
                    if (actor.StateTimer == 15)
                    {
                        if (actor.IslandIndex == 9 && actor.GroupId == 0)
                        {
                            // 3-way spread at 32-way headings 6, 8, 10 (right) or 22, 24, 26 (left)
                            int[] headings = actor.FacingRight ? [6, 8, 10] : [22, 24, 26];
                            foreach (int h in headings)
                                actor.EmitHeadingProjectile(h, events, 1.5f, "combat_bomb", 0, new Vector2(actor.FacingRight ? 10 : -10, -4));
                        }
                        else
                        {
                            actor.EmitAimedProjectile(player, events, 1.5f, "combat_bomb", 0);
                        }
                    }
                    else if (actor.StateTimer <= 0)
                    {
                        actor.CooldownTimer = 110;
                        actor.SubState = 0x1C;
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
    /// Standard ground-patrolling walker that turns at walls and ledges, traverses mounted rainbows,
    /// and optionally fires horizontal or downward projectiles (e.g. caterpillar, tank, buggy, Pulpul).
    /// </summary>
    private sealed class StandardWalkerBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Updates falling, ground patrol, projectile firing, and rainbow contour traversal.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            if (actor.CooldownTimer > 0)
                actor.CooldownTimer--;

            switch (actor.SubState)
            {
                case 0x18: // Falling (0.8 px/tick step stream)
                {
                    int fallStep = PhysicsAndRewardTables.SpeedStepPatterns[8][actor.AnimTick % 5];
                    if (fallStep > 0 && actor.StepFalling(map, fallStep))
                    {
                        actor.SubState = 0x1C;
                        actor.FacePlayer(player);
                    }
                    break;
                }

                case 0x1C: // Ground patrol
                {
                    if (!actor.HasFloorBeneath(map))
                    {
                        actor.SubState = 0x18;
                        break;
                    }

                    // Yellow grub variant switches to ledge-turning once its initial timer expires
                    if (actor.IslandIndex == 1 && actor.GroupId == 1 && actor.StateTimer == 0)
                        actor.LedgeTurnMode = true;

                    // 0.8 px/tick fractional movement pattern [1, 1, 1, 1, 0]
                    int stepPx = PhysicsAndRewardTables.SpeedStepPatterns[8][actor.AnimTick % 5];
                    float step = actor.FacingRight ? stepPx : -stepPx;
                    float nextX = actor.Position.X + step;

                    if (actor.HasWallAhead(map, nextX))
                    {
                        actor.FacingRight = !actor.FacingRight;
                        break;
                    }

                    if (actor.TryMountRainbow(rainbows, 0x20))
                        break;

                    actor.Position = new Vector2(nextX, actor.Position.Y);

                    if (!actor.HasFloorAhead(map))
                    {
                        if (actor.LedgeTurnMode)
                            actor.FacingRight = !actor.FacingRight;
                        else
                            actor.SubState = 0x18;
                    }

                    // Armed walker variants: combat tank, Darius buggy, and Pulpul
                    bool hasShot = (actor.IslandIndex == 2 && actor.GroupId == 1)
                        || (actor.IslandIndex == 9 && actor.GroupId == 5)
                        || (actor.IslandIndex == 10 && actor.GroupId == 0);

                    if (hasShot && actor.CooldownTimer <= 0 && player.IsAlive && actor.Position.Y is >= 16f and <= 255f)
                    {
                        if (actor.IslandIndex == 10)
                        {
                            // Downward bomb drop below the enemy
                            events.SpawnEnemyProjectile(
                                new Vector2(actor.Bounds.Center.X - 8, actor.Position.Y + actor.SpriteHeight - 4),
                                new Vector2(0f, 1.5f),
                                "combat_bomb",
                                0,
                                1);
                        }
                        else
                        {
                            float dx = actor.FacingRight ? 1.5f : -1.5f;
                            float offX = actor.FacingRight ? 12f : -12f;
                            events.SpawnEnemyProjectile(
                                new Vector2(actor.Bounds.Center.X - 8 + offX, actor.Bounds.Center.Y - 10),
                                new Vector2(dx, 0f),
                                "combat_bomb",
                                0,
                                1);
                        }
                        actor.CooldownTimer = 110;
                    }
                    break;
                }

                case 0x20: // Rainbow contour walk
                    if (!actor.StepRainbowContour(map, rainbows, out _, out _))
                        actor.SubState = 0x18;
                    break;

                default:
                    actor.SubState = 0x18;
                    break;
            }
        }
    }

    /// <summary>
    /// Hanging cocoon/bagworm that bobs vertically on a tether, drops to the floor when triggered
    /// or after a timer, hatches over 70 ticks, and morphs into a standard caterpillar walker.
    /// </summary>
    private sealed class CocoonBagwormBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Updates tethered bobbing, falling, hatching animation, and morphing into a walker.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            switch (actor.SubState)
            {
                case 0x18: // Tethered oscillation (0..63 px)
                {
                    if (actor.Velocity.Y == 0f)
                        actor.Velocity = new Vector2(0f, 0.5f);

                    float nextY = actor.Position.Y + actor.Velocity.Y;
                    float ext = nextY - actor.AnchorY;
                    if (ext >= 63f)
                    {
                        nextY = actor.AnchorY + 63f;
                        actor.Velocity = new Vector2(0f, -0.5f);
                    }
                    else if (ext <= 0f)
                    {
                        nextY = actor.AnchorY;
                        actor.Velocity = new Vector2(0f, 0.5f);
                    }

                    actor.Position = new Vector2(actor.Position.X, nextY);
                    actor.StateTimer++;

                    // Release cocoon when the player approaches the tether or the timer expires
                    bool playerNearTether = player.IsAlive
                        && MathF.Abs(player.Bounds.Center.X - actor.Bounds.Center.X) < 12f
                        && player.Bounds.Center.Y >= actor.AnchorY
                        && player.Bounds.Center.Y <= actor.Position.Y + actor.SpriteHeight;

                    if (actor.StateTimer >= 180 || playerNearTether)
                    {
                        actor.SubState = 0x1C;
                        actor.StateTimer = 0;
                        actor.Velocity = Vector2.Zero;
                    }
                    break;
                }

                case 0x1C: // Drop until terrain support
                    if (actor.StepFalling(map, 1.5f))
                    {
                        actor.SubState = 0x20;
                        actor.StateTimer = 0;
                        actor.CustomFrameOverride = 0;
                    }
                    break;

                case 0x20: // 4-frame hatch sequence (70 ticks)
                    actor.StateTimer++;
                    if (actor.StateTimer < 40)
                        actor.CustomFrameOverride = 0;
                    else if (actor.StateTimer < 50)
                        actor.CustomFrameOverride = 1;
                    else if (actor.StateTimer < 60)
                        actor.CustomFrameOverride = 2;
                    else if (actor.StateTimer < 70)
                        actor.CustomFrameOverride = 3;
                    else
                    {
                        // Morph in-place into a standard caterpillar walker
                        actor.LedgeTurnMode = false;
                        actor.MorphTo(0x161B6, 0x18, "caterpillar", 0);
                    }
                    break;

                default:
                    actor.SubState = 0x18;
                    break;
            }
        }
    }

    /// <summary>
    /// Ground walker that mounts rainbows and leaps toward the player when the player is higher
    /// and horizontally offset (e.g. ladybug, robot nut-and-bolt).
    /// </summary>
    private sealed class RainbowMountingPursuitWalkerBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Updates descent, ground patrol, pursuit leaps, and rainbow contour traversal.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            if (actor.CooldownTimer > 0)
                actor.CooldownTimer--;

            switch (actor.SubState)
            {
                case 0x18: // Descent
                {
                    if (actor.StepFalling(map, 1.5f))
                    {
                        actor.SubState = 0x1C;
                        actor.FacePlayer(player);
                    }

                    // Leap toward the player if they are at least 32px away horizontally and 48px above
                    if (actor.CooldownTimer <= 0 && player.IsAlive
                        && MathF.Abs(player.Bounds.Center.X - actor.Bounds.Center.X) >= 32f
                        && actor.Bounds.Center.Y - player.Bounds.Center.Y >= 48f)
                    {
                        actor.TargetX = player.Bounds.Center.X;
                        actor.FacePlayer(player);
                        actor.Velocity = new Vector2(actor.FacingRight ? 1.25f : -1.25f, -1.6f);
                        actor.SubState = 0x20;
                        actor.CooldownTimer = 90;
                    }
                    break;
                }

                case 0x1C: // Ground patrol
                {
                    if (!actor.HasFloorBeneath(map))
                    {
                        actor.SubState = 0x18;
                        break;
                    }

                    float step = actor.FacingRight ? 0.7f : -0.7f;
                    float nextX = actor.Position.X + step;

                    if (actor.HasWallAhead(map, nextX))
                    {
                        actor.FacingRight = !actor.FacingRight;
                        break;
                    }

                    if (actor.TryMountRainbow(rainbows, 0x24))
                        break;

                    actor.Position = new Vector2(nextX, actor.Position.Y);

                    if (!actor.HasFloorAhead(map))
                    {
                        if (actor.LedgeTurnMode)
                            actor.FacingRight = !actor.FacingRight;
                        else
                            actor.SubState = 0x18;
                    }

                    if (actor.CooldownTimer <= 0 && player.IsAlive
                        && MathF.Abs(player.Bounds.Center.X - actor.Bounds.Center.X) >= 32f
                        && actor.Bounds.Center.Y - player.Bounds.Center.Y >= 48f)
                    {
                        actor.TargetX = player.Bounds.Center.X;
                        actor.FacePlayer(player);
                        actor.Velocity = new Vector2(actor.FacingRight ? 1.25f : -1.25f, -1.6f);
                        actor.SubState = 0x20;
                        actor.CooldownTimer = 90;
                    }
                    break;
                }

                case 0x20: // Pursuit leap toward saved TargetX
                {
                    float nextX = actor.Position.X + actor.Velocity.X;
                    if (nextX < actor.ProbeReachX || nextX > TileMap.ScreenWidth - actor.SpriteWidth - actor.ProbeReachX)
                    {
                        actor.Velocity = new Vector2(-actor.Velocity.X, actor.Velocity.Y);
                        actor.FacingRight = actor.Velocity.X >= 0;
                    }
                    else
                    {
                        actor.Position = new Vector2(nextX, actor.Position.Y);
                    }

                    actor.Velocity = new Vector2(actor.Velocity.X, MathF.Min(actor.Velocity.Y + 0.08f, 2.0f));
                    actor.Position = new Vector2(actor.Position.X, actor.Position.Y + actor.Velocity.Y);

                    bool crossedTarget = actor.Velocity.X < 0
                        ? actor.Bounds.Center.X <= actor.TargetX
                        : actor.Bounds.Center.X > actor.TargetX;

                    if (crossedTarget)
                        actor.SubState = 0x18;
                    break;
                }

                case 0x24: // Rainbow contour walk
                    if (!actor.StepRainbowContour(map, rainbows, out bool hitFloorEarly, out bool lostRainbow))
                    {
                        actor.SubState = hitFloorEarly ? 0x1C : (lostRainbow ? 0x18 : 0x1C);
                    }
                    break;

                default:
                    actor.SubState = 0x18;
                    break;
            }
        }
    }

    /// <summary>
    /// Hopping spider that searches for an overhead ceiling anchor when the player is above,
    /// extends a silk thread, climbs up to the ceiling, and rebounds.
    /// </summary>
    private sealed class SpiderThreadHopperBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Updates descent, parabolic hopping, silk thread extension, and ceiling climbing.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            switch (actor.SubState)
            {
                case 0x18: // Descent
                    if (actor.StepFalling(map, 1.5f))
                    {
                        actor.FacePlayer(player);
                        actor.Velocity = new Vector2(actor.FacingRight ? 1.1875f : -1.1875f, -1.5f);
                        actor.SubState = 0x1C;
                    }
                    break;

                case 0x1C: // Hop and overhead anchor search
                {
                    float prevBottom = actor.FootY;
                    actor.Velocity = new Vector2(actor.Velocity.X, MathF.Min(actor.Velocity.Y + 0.0625f, 2.5f));
                    float nextX = actor.Position.X + actor.Velocity.X;

                    if (actor.HasWallAhead(map, nextX))
                    {
                        actor.Velocity = new Vector2(-actor.Velocity.X, actor.Velocity.Y);
                        actor.FacingRight = actor.Velocity.X >= 0;
                    }
                    else
                    {
                        actor.Position = new Vector2(nextX, actor.Position.Y);
                    }

                    actor.Position = new Vector2(actor.Position.X, actor.Position.Y + actor.Velocity.Y);

                    if (actor.Velocity.Y >= 0)
                    {
                        float? floorY = map.FindFloorY(actor.Bounds, prevBottom, actor.FootY);
                        if (floorY.HasValue)
                        {
                            actor.Position = new Vector2(actor.Position.X, floorY.Value - actor.SpriteHeight);

                            // If the player is above and a 3-tile solid ceiling exists within 140px, attach a silk thread
                            if (player.IsAlive && actor.Position.Y - player.Position.Y >= 16f
                                && actor.TryFindOverheadAnchor(map, 140, out float anchorY))
                            {
                                actor.AnchorY = anchorY;
                                actor.ThreadLength = 0;
                                actor.StateTimer = 10;
                                actor.Velocity = Vector2.Zero;
                                actor.SubState = 0x20;
                                break;
                            }

                            actor.FacePlayer(player);
                            actor.Velocity = new Vector2(actor.FacingRight ? 1.1875f : -1.1875f, -1.5f);
                        }
                    }
                    break;
                }

                case 0x20: // Extend silk thread in 4 px steps
                {
                    if (actor.StateTimer > 0)
                    {
                        actor.StateTimer--;
                        if (actor.StateTimer > 0)
                            break;
                    }

                    actor.ThreadLength += 4;
                    float targetLen = MathF.Max(16f, actor.Position.Y - actor.AnchorY);
                    if (actor.ThreadLength >= targetLen)
                    {
                        actor.SubState = 0x24;
                    }
                    break;
                }

                case 0x24: // Climb silk thread up to AnchorY
                {
                    actor.Position = new Vector2(actor.Position.X, actor.Position.Y - 1f);
                    actor.ThreadLength = Math.Max(0, actor.ThreadLength - 1);

                    if (actor.Position.Y <= actor.AnchorY || map.IsSolidAtPixel(actor.CenterX, actor.Position.Y))
                    {
                        // Rebound upward upon reaching the ceiling anchor
                        actor.Velocity = new Vector2(0f, -2.5f);
                        actor.SubState = 0x1C;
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
    /// Beehive spawner that hovers briefly, drops onto terrain, releases three bees, and then retires.
    /// </summary>
    private sealed class HiveLeaderBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Updates hover hold, drop to terrain, bee spawning, and retirement.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            switch (actor.SubState)
            {
                case 0x18: // Proximity hold / timer release
                {
                    actor.StateTimer++;
                    bool playerOutsideBox = !player.IsAlive
                        || MathF.Abs(player.Bounds.Center.X - actor.Bounds.Center.X) >= actor.ProbeReachX + 8
                        || MathF.Abs(player.Bounds.Center.Y - actor.Bounds.Center.Y) >= actor.ProbeReachY + 8;

                    if (actor.StateTimer >= 90 || playerOutsideBox)
                    {
                        actor.SubState = 0x1C;
                        actor.StateTimer = 0;
                    }
                    break;
                }

                case 0x1C: // Drop to aligned terrain
                    if (actor.StepFalling(map, 1.5f))
                    {
                        actor.SubState = 0x20;
                        actor.PendingReleaseCount = 3;
                        actor.ReleaseDelayTimer = 10;
                    }
                    break;

                case 0x20: // Release bee members
                    if (actor.ReleaseDelayTimer > 0)
                    {
                        actor.ReleaseDelayTimer--;
                        break;
                    }

                    if (actor.PendingReleaseCount > 0)
                    {
                        actor.PendingReleaseCount--;
                        events.SpawnSubEnemy(9, actor.Position, actor.FacingRight);
                        actor.ReleaseDelayTimer = 36;
                    }
                    else
                    {
                        actor.SubState = 0x24;
                        actor.StateTimer = 18;
                    }
                    break;

                case 0x24: // Exit sequence
                    actor.StateTimer--;
                    if (actor.StateTimer <= 0)
                        actor.IsAlive = false;
                    break;

                default:
                    actor.SubState = 0x18;
                    break;
            }
        }
    }

    /// <summary>
    /// Stationary bunker soldier that periodically launches paired bouncing projectiles left and right,
    /// and exits its bunker to morph into a hopping walker when struck by a forming rainbow.
    /// </summary>
    private sealed class BunkerSoldierBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Updates descent, bunker hold, paired shot windup, and bunker-exit morphing.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            if (actor.CooldownTimer > 0)
                actor.CooldownTimer--;

            switch (actor.SubState)
            {
                case 0x18: // Descent
                    if (actor.StepFalling(map, 1.5f))
                    {
                        actor.SubState = 0x1C;
                        actor.CooldownTimer = 45;
                    }
                    break;

                case 0x1C: // Hold on terrain
                    if (!actor.HasFloorBeneath(map))
                    {
                        actor.SubState = 0x18;
                        break;
                    }

                    if (actor.CooldownTimer <= 0 && actor.Position.Y is >= 24f and <= 255f)
                    {
                        actor.SubState = 0x20;
                        actor.StateTimer = 60; // 12+12+12+12+6+6 = 60 updates
                    }
                    break;

                case 0x20: // Attack windup
                    actor.StateTimer--;
                    if (actor.StateTimer <= 0)
                    {
                        // Launch paired bouncing shots to the left and right
                        Vector2 spawnPos = new(actor.Bounds.Center.X - 8, actor.Position.Y + actor.SpriteHeight - 14);
                        events.SpawnGravityProjectile(spawnPos, new Vector2(1.25f, -1.5f), "combat_bomb", 0, maxBounces: 2, damage: 1);
                        events.SpawnGravityProjectile(spawnPos, new Vector2(-1.25f, -1.5f), "combat_bomb", 0, maxBounces: 2, damage: 1);
                        actor.CooldownTimer = 90;
                        actor.SubState = 0x1C;
                    }
                    break;

                case 0x24: // Bunker exit -> morph into a hopping walker
                    actor.StateTimer++;
                    if (actor.StateTimer >= 30)
                    {
                        actor.ProbeReachX = 4;
                        actor.ProbeReachY = 4;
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
    /// Ground walker that patrols without turning at ledges and climbs onto intersecting rainbow arcs.
    /// </summary>
    private sealed class RainbowArcWalkerBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Updates falling, ground patrol, and rainbow contour traversal.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            switch (actor.SubState)
            {
                case 0x18: // Fall
                    if (actor.StepFalling(map, 1.5f))
                    {
                        actor.SubState = 0x1C;
                        actor.FacePlayer(player);
                    }
                    break;

                case 0x1C: // Patrol
                {
                    if (!actor.HasFloorBeneath(map))
                    {
                        actor.SubState = 0x18;
                        break;
                    }

                    float step = actor.FacingRight ? 0.75f : -0.75f;
                    float nextX = actor.Position.X + step;

                    if (actor.HasWallAhead(map, nextX))
                    {
                        actor.FacingRight = !actor.FacingRight;
                        break;
                    }

                    if (actor.TryMountRainbow(rainbows, 0x20))
                        break;

                    actor.Position = new Vector2(nextX, actor.Position.Y);
                    break;
                }

                case 0x20: // Rainbow-arc traversal
                    if (!actor.StepRainbowContour(map, rainbows, out _, out _))
                        actor.SubState = 0x18;
                    break;

                default:
                    actor.SubState = 0x18;
                    break;
            }
        }
    }

    /// <summary>
    /// Platform-patrolling shooter that turns at walls and ledges, mounts rainbows,
    /// and periodically stops to fire a horizontal projectile (e.g. wolfman kid, robot walker, oni).
    /// </summary>
    private sealed class PlatformShooterWalkerBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Updates falling, platform patrol, rainbow traversal, shot windup, and recovery.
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

                case 0x1C: // Platform patrol
                {
                    if (!actor.HasFloorBeneath(map))
                    {
                        actor.SubState = 0x18;
                        break;
                    }

                    float step = actor.FacingRight ? 0.75f : -0.75f;
                    float nextX = actor.Position.X + step;

                    if (actor.HasWallAhead(map, nextX) || !actor.HasFloorAhead(map))
                    {
                        actor.FacingRight = !actor.FacingRight;
                        break;
                    }

                    if (actor.TryMountRainbow(rainbows, 0x20))
                        break;

                    actor.Position = new Vector2(nextX, actor.Position.Y);

                    if (actor.CooldownTimer <= 0 && player.IsAlive && actor.Position.Y is >= 16f and <= 224f)
                    {
                        actor.FacePlayer(player);
                        actor.SubState = 0x24;
                        actor.StateTimer = 16;
                    }
                    break;
                }

                case 0x20: // Rainbow arc
                    if (!actor.StepRainbowContour(map, rainbows, out _, out _))
                        actor.SubState = 0x18;
                    break;

                case 0x24: // Windup and fire
                    actor.StateTimer--;
                    if (actor.StateTimer <= 0)
                    {
                        float vx = actor.FacingRight ? 1.6f : -1.6f;
                        events.SpawnEnemyProjectile(
                            new Vector2(actor.Bounds.Center.X - 8 + (actor.FacingRight ? 10 : -10), actor.Bounds.Center.Y - 8),
                            new Vector2(vx, 0f),
                            "combat_bomb",
                            0,
                            1);
                        actor.CooldownTimer = 100;
                        actor.StateTimer = 20;
                        actor.SubState = 0x28;
                    }
                    break;

                case 0x28: // Post-attack recovery
                    actor.StateTimer--;
                    if (actor.StateTimer <= 0)
                        actor.SubState = 0x1C;
                    break;

                default:
                    actor.SubState = 0x18;
                    break;
            }
        }
    }

    /// <summary>
    /// Ambush enemy that waits until the player is vertically nearby, pops upward in three steps,
    /// and falls to the floor before morphing into a hopping walker.
    /// </summary>
    private sealed class PopUpAmbushBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Updates proximity wait, 3-stage pop-up, and landing morph.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            switch (actor.SubState)
            {
                case 0x1C: // Wait stationary
                    if (player.IsAlive && MathF.Abs(player.Position.Y - actor.Position.Y) <= 100f)
                    {
                        actor.SubState = 0x20;
                        actor.StateTimer = 0;
                        actor.PhaseIndex = 0;
                    }
                    break;

                case 0x20: // 3-stage pop-up
                    actor.StateTimer++;
                    if (actor.StateTimer % 4 == 0)
                    {
                        actor.Position = new Vector2(actor.Position.X, actor.Position.Y - 4f);
                        actor.PhaseIndex++;
                    }
                    if (actor.PhaseIndex >= 3)
                    {
                        actor.SubState = 0x18;
                        actor.StateTimer = 0;
                    }
                    break;

                case 0x18: // Fall to floor and morph into a hopping walker
                    if (actor.StepFalling(map, 1.5f))
                        actor.MorphTo(0x15E58, 0x1C);
                    break;

                default:
                    actor.SubState = 0x1C;
                    break;
            }
        }
    }
}

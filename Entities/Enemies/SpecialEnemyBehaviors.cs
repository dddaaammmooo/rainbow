using Microsoft.Xna.Framework;
using RainbowIslands.Core;
using RainbowIslands.World;

namespace RainbowIslands.Entities.Enemies;

/// <summary>
/// Registry of special-purpose enemy behaviors: jumping shooters, landing-transform slimes,
/// stationary missile turrets, ground vehicle shooters, ballistic jumpers, and the Hurry-Up pursuer.
/// </summary>
internal static class SpecialEnemyBehaviors
{
    public const int HurryUpPursuerCallbackId = 0x042DA;

    public static readonly IEnemyBehavior JumpingShooterWalker = new JumpingShooterWalkerBehavior();
    public static readonly IEnemyBehavior LandingTransformWalker = new LandingTransformWalkerBehavior();
    public static readonly IEnemyBehavior StationaryMissileTurret = new StationaryMissileTurretBehavior();
    public static readonly IEnemyBehavior GroundVehicleShooter = new GroundVehicleShooterBehavior();
    public static readonly IEnemyBehavior SingleStateBallisticJumper = new SingleStateBallisticJumperBehavior();
    public static readonly IEnemyBehavior CallbackHurryUp = new HurryUpPursuerBehavior();

    /// <summary>
    /// Looks up a special enemy behavior by its callback ID, or returns null if not registered here.
    /// </summary>
    public static IEnemyBehavior? TryGet(int callbackId) => callbackId switch
    {
        0x1C0E0 => JumpingShooterWalker,
        0x1C71A => LandingTransformWalker,
        0x1CD54 => StationaryMissileTurret,
        0x1CFFA => GroundVehicleShooter,
        0x1D2DA => SingleStateBallisticJumper,
        HurryUpPursuerCallbackId => CallbackHurryUp,
        _ => null
    };

    /// <summary>
    /// Ground-patrolling enemy that leaps across ledges toward higher players, mounts rainbows,
    /// and fires aimed projectiles (e.g. gold knight, wizard, Zen-chan, Drunk).
    /// </summary>
    private sealed class JumpingShooterWalkerBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Updates falling, patrol, rainbow traversal, shot windup, and ballistic leap states.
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

                case 0x1C: // Ground patrol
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

                    if (!actor.HasFloorAhead(map))
                    {
                        if (player.IsAlive && player.Position.Y <= actor.Position.Y)
                        {
                            actor.FacePlayer(player);
                            actor.Velocity = new Vector2(actor.FacingRight ? 1.15f : -1.15f, -2.75f);
                            actor.SubState = 0x28;
                            break;
                        }
                        actor.FacingRight = !actor.FacingRight;
                        break;
                    }

                    actor.Position = new Vector2(nextX, actor.Position.Y);

                    if (actor.CooldownTimer <= 0 && player.IsAlive && MathF.Abs(player.Position.Y - actor.Position.Y) < 48f)
                    {
                        actor.FacePlayer(player);
                        actor.SubState = 0x24;
                        actor.StateTimer = 30;
                    }
                    break;
                }

                case 0x20: // Rainbow-arc walk
                    if (!actor.StepRainbowContour(map, rainbows, out _, out _))
                        actor.SubState = 0x18;
                    break;

                case 0x24: // Shot windup (fires halfway through countdown)
                    actor.StateTimer--;
                    if (actor.StateTimer == 15)
                        actor.EmitAimedProjectile(player, events, 1.6f, "combat_bomb", 0);
                    else if (actor.StateTimer <= 0)
                    {
                        actor.CooldownTimer = 100;
                        actor.SubState = 0x1C;
                    }
                    break;

                case 0x28: // Ballistic leap
                {
                    float prevBottom = actor.FootY;
                    actor.Velocity = new Vector2(actor.Velocity.X, MathF.Min(actor.Velocity.Y + 0.12f, 3.0f));
                    float nextX = actor.Position.X + actor.Velocity.X;

                    if (actor.HasWallAhead(map, nextX))
                        actor.Velocity = new Vector2(-actor.Velocity.X, actor.Velocity.Y);
                    else
                        actor.Position = new Vector2(nextX, actor.Position.Y);

                    actor.FacingRight = actor.Velocity.X >= 0f;
                    actor.Position = new Vector2(actor.Position.X, actor.Position.Y + actor.Velocity.Y);

                    if (actor.Velocity.Y >= 0f)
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

                default:
                    actor.SubState = 0x18;
                    break;
            }
        }
    }

    /// <summary>
    /// Slime-style walker that plays a short landing transform animation upon touching down,
    /// then patrols ledges and walks across mounted rainbows.
    /// </summary>
    private sealed class LandingTransformWalkerBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Updates falling, landing transform animation, ground patrol, and rainbow traversal.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            switch (actor.SubState)
            {
                case 0x18: // Fall
                    if (actor.StepFalling(map, 1.5f))
                    {
                        actor.SubState = 0x1C;
                        actor.StateTimer = 24;
                    }
                    break;

                case 0x1C: // Landing transform frames
                    actor.StateTimer--;
                    actor.CustomFrameOverride = Math.Clamp(3 - (actor.StateTimer / 8), 0, 3);
                    if (actor.StateTimer <= 0)
                    {
                        actor.CustomFrameOverride = null;
                        actor.DefaultFrame = 0;
                        actor.SubState = 0x20;
                    }
                    break;

                case 0x20: // Ground patrol
                {
                    if (!actor.HasFloorBeneath(map))
                    {
                        actor.SubState = 0x18;
                        break;
                    }

                    float step = actor.FacingRight ? 0.65f : -0.65f;
                    float nextX = actor.Position.X + step;

                    if (actor.HasWallAhead(map, nextX) || !actor.HasFloorAhead(map))
                    {
                        actor.FacingRight = !actor.FacingRight;
                        break;
                    }

                    if (actor.TryMountRainbow(rainbows, 0x24))
                        break;

                    actor.Position = new Vector2(nextX, actor.Position.Y);
                    break;
                }

                case 0x24: // Rainbow contour walk
                    if (!actor.StepRainbowContour(map, rainbows, out bool hitFloorEarly, out bool lostRainbow))
                        actor.SubState = hitFloorEarly ? 0x20 : (lostRainbow ? 0x18 : 0x20);
                    break;

                default:
                    actor.SubState = 0x18;
                    break;
            }
        }
    }

    /// <summary>
    /// Stationary turret that periodically launches steering missiles toward the player.
    /// </summary>
    private sealed class StationaryMissileTurretBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Ticks the firing cooldown and launches a steering missile when the player is alive.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            if (actor.PhaseIndex == 0)
            {
                actor.CooldownTimer = 60;
                actor.PhaseIndex = 1;
            }

            if (actor.Position.Y is < 25f or > 231f)
                return;

            if (actor.CooldownTimer > 0)
            {
                actor.CooldownTimer--;
                return;
            }

            if (player.IsAlive)
            {
                actor.FacePlayer(player);
                int heading = actor.FacingRight ? 8 : 24;
                Vector2 offset = new(actor.FacingRight ? 16f : -16f, -4f);
                Vector2 spawnPos = new(actor.Bounds.Center.X - 8 + offset.X, actor.Bounds.Center.Y - 8 + offset.Y);
                Vector2 initialVel = ArcadeMath.Heading32ToUnitVector(heading) * 1.55f;
                events.SpawnSteeringMissile(spawnPos, initialVel, "combat_bomb", 0, turnIntervalTicks: 6, damage: 1);
                actor.CooldownTimer = 90;
            }
        }
    }

    /// <summary>
    /// Ground-patrolling turret vehicle that turns at walls and ledges while firing horizontal shots.
    /// </summary>
    private sealed class GroundVehicleShooterBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Updates falling, horizontal patrol, and periodic horizontal firing.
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

                case 0x1C: // Ground patrol
                {
                    if (!actor.HasFloorBeneath(map))
                    {
                        actor.SubState = 0x18;
                        break;
                    }

                    float step = actor.FacingRight ? 0.7f : -0.7f;
                    float nextX = actor.Position.X + step;

                    if (actor.HasWallAhead(map, nextX) || !actor.HasFloorAhead(map))
                        actor.FacingRight = !actor.FacingRight;
                    else
                        actor.Position = new Vector2(nextX, actor.Position.Y);

                    if (actor.CooldownTimer <= 0 && player.IsAlive && actor.Position.Y is >= 24f and <= 255f)
                    {
                        Vector2 spawnPos = new(actor.Bounds.Center.X - 8 + (actor.FacingRight ? 14f : -14f), actor.Bounds.Center.Y + 2f);
                        events.SpawnEnemyProjectile(
                            spawnPos,
                            new Vector2(actor.FacingRight ? 1.5f : -1.5f, 0f),
                            "combat_bomb",
                            0,
                            1);
                        actor.CooldownTimer = 95;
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
    /// Continuously hopping enemy that bounces off walls and reorients toward the player at the apex of each jump.
    /// </summary>
    private sealed class SingleStateBallisticJumperBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Advances ballistic jump physics, wall bounces, apex facing flips, and floor rebounds.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            if (actor.PhaseIndex == 0)
            {
                actor.Velocity = new Vector2(actor.FacingRight ? 1.05f : -1.05f, -2.6f);
                actor.PhaseIndex = 1;
            }

            float prevBottom = actor.FootY;
            bool wasAscending = actor.Velocity.Y < 0f;
            actor.Velocity = new Vector2(actor.Velocity.X, MathF.Min(actor.Velocity.Y + 0.1f, 3.0f));

            if (wasAscending && actor.Velocity.Y >= 0f && !actor.HasCompletedMorph)
            {
                // Reorient toward the player once per jump at the apex
                actor.HasCompletedMorph = true;
                actor.FacePlayer(player);
            }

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
                    actor.HasCompletedMorph = false;
                    actor.Velocity = new Vector2(actor.FacingRight ? 1.05f : -1.05f, -2.6f);
                }
            }
        }
    }

    /// <summary>
    /// Indestructible Hurry-Up pursuer that flies directly toward the player through terrain and rainbows.
    /// </summary>
    private sealed class HurryUpPursuerBehavior : IEnemyBehavior
    {
        /// <summary>
        /// Moves the pursuer directly toward the player, accelerating when far away.
        /// </summary>
        public void Tick(EnemyActor actor, TileMap map, IRainbowField rainbows, IPlayerView player, ICombatEventSink events)
        {
            if (!player.IsAlive) return;

            Vector2 delta = new(
                player.Bounds.Center.X - actor.Bounds.Center.X,
                player.Bounds.Center.Y - actor.Bounds.Center.Y);
            float dist = delta.Length();
            if (dist < 0.01f) return;

            float speed = dist > 96f ? 1.45f : 1.15f;
            Vector2 vel = (delta / dist) * speed;
            actor.Velocity = vel;
            actor.Position += vel;
            actor.FacingRight = vel.X >= 0f;
        }
    }
}

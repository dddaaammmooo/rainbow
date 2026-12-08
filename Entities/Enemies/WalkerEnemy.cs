using Microsoft.Xna.Framework;

namespace RainbowIslands.Entities.Enemies;

/// <summary>
/// Ground-walking enemy (caterpillar, ladybug, tank): falls to the floor, patrols,
/// and mounts intersecting rainbow arcs.
/// </summary>
public sealed partial class WalkerEnemy : EnemyActor
{
    /// <summary>
    /// Movement states for a standard ground-walking enemy.
    /// </summary>
    public enum State
    {
        Falling = 0x18,
        GroundPatrol = 0x1C,
        RainbowArcMount = 0x20,
    }

    public State CurrentState => SubState switch
    {
        0x1C => State.GroundPatrol,
        0x20 => State.RainbowArcMount,
        _ => State.Falling,
    };

    /// <summary>
    /// Creates a ground-walking enemy at the given spawn position.
    /// </summary>
    public WalkerEnemy(
        Vector2 spawn,
        bool turnAtLedge = true,
        int spriteWidth = 16,
        int spriteHeight = 16,
        string spriteKey = "ladybug",
        int callbackId = 0x161B6)
        : base(
            spawn,
            callbackId,
            spriteKey,
            spriteWidth,
            spriteHeight,
            EnemyFactory.ResolveBehavior(callbackId))
    {
        LedgeTurnMode = turnAtLedge;
        SubState = 0x18;
    }
}

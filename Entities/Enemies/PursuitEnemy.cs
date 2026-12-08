using Microsoft.Xna.Framework;

namespace RainbowIslands.Entities.Enemies;

/// <summary>
/// Aimed-pursuit enemy (crow, bat, robot head) that alternates between pausing to aim
/// along a 32-way bearing and bursting toward the player.
/// </summary>
public sealed partial class PursuitEnemy : EnemyActor
{
    /// <summary>
    /// Active pursuit phases for an aimed-burst enemy.
    /// </summary>
    public enum State
    {
        WaitAndAim = 0x20,
        BurstMove = 0x24,
    }

    public State CurrentState => SubState == 0x24 ? State.BurstMove : State.WaitAndAim;
    public int WaitBudget { get; }
    public int BurstBase { get; }

    /// <summary>
    /// Creates an aimed-pursuit enemy at the given spawn position with its pause and burst timings.
    /// </summary>
    public PursuitEnemy(
        Vector2 spawn,
        int waitBudget = 50,
        int burstBase = 25,
        int spriteWidth = 32,
        int spriteHeight = 32,
        string spriteKey = "monster_bat",
        int callbackId = 0x19B62)
        : base(
            spawn,
            callbackId,
            spriteKey,
            spriteWidth,
            spriteHeight,
            EnemyFactory.ResolveBehavior(callbackId))
    {
        WaitBudget = waitBudget;
        BurstBase = burstBase;
        SubState = 0x20;
        StateTimer = waitBudget;
    }
}

using Microsoft.Xna.Framework;

namespace RainbowIslands.Entities.Enemies;

/// <summary>
/// Diagonal-flight enemy (bee, helicopter, cyclops) that bounces off terrain,
/// screen edges, and rainbows.
/// </summary>
public sealed partial class DiagonalFlyerEnemy : EnemyActor
{
    /// <summary>
    /// Diagonal travel headings encoded as sub-state values.
    /// </summary>
    public enum Heading
    {
        UpLeft = 0x18,
        UpRight = 0x1C,
        DownLeft = 0x20,
        DownRight = 0x24,
    }

    public Heading CurrentHeading => SubState switch
    {
        0x18 => Heading.UpLeft,
        0x1C => Heading.UpRight,
        0x20 => Heading.DownLeft,
        0x24 => Heading.DownRight,
        _ => Heading.UpRight,
    };

    public float Speed { get; }

    /// <summary>
    /// Creates a diagonal-flight enemy at the given spawn position with an initial heading and speed.
    /// </summary>
    public DiagonalFlyerEnemy(
        Vector2 spawn,
        Heading initial = Heading.UpRight,
        float speed = 0.85f,
        int spriteWidth = 16,
        int spriteHeight = 16,
        string spriteKey = "bee",
        int callbackId = 0x1A126)
        : base(
            spawn,
            callbackId,
            spriteKey,
            spriteWidth,
            spriteHeight,
            EnemyFactory.ResolveBehavior(callbackId))
    {
        Speed = speed;
        SubState = (int)initial;
        FacingRight = initial is Heading.UpRight or Heading.DownRight;
    }
}

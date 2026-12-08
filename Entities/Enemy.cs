using Microsoft.Xna.Framework;
using RainbowIslands.World;

namespace RainbowIslands.Entities;

/// <summary>
/// Simple patrol enemy used for lightweight tests and fallback behavior.
/// </summary>
public sealed partial class Enemy
{
    public Vector2 Position;
    public Vector2 Velocity;
    public bool FacingRight = true;
    public bool IsAlive = true;

    public int SpriteWidth { get; }
    public int SpriteHeight { get; }

    private float _animTimer;

    public Rectangle Bounds => new(
        (int)Position.X + 2,
        (int)Position.Y + (SpriteHeight - 14),
        Math.Max(4, SpriteWidth - 4),
        14);

    /// <summary>
    /// Creates a patrolling enemy at the specified spawn position and sprite dimensions.
    /// </summary>
    public Enemy(Vector2 spawn, int spriteWidth = 16, int spriteHeight = 16)
    {
        SpriteWidth = Math.Max(8, spriteWidth);
        SpriteHeight = Math.Max(8, spriteHeight);
        Position = new Vector2(spawn.X, spawn.Y - (SpriteHeight - 16));
        Velocity = new Vector2(36f, 0f);
    }

    /// <summary>
    /// Advances horizontal patrol, gravity, and ledge turn-around physics.
    /// </summary>
    public void Update(float dt, TileMap map)
    {
        if (!IsAlive) return;

        _animTimer += dt;
        var prev = Bounds;

        // Horizontal patrol with wall/ledge turn-around
        float nextX = Position.X + Velocity.X * dt;
        float probeX = Velocity.X > 0 ? nextX + SpriteWidth - 2 : nextX + 2;
        if (map.IsSolidAtPixel(probeX, Position.Y + SpriteHeight - 8))
        {
            Velocity.X = -Velocity.X;
            FacingRight = Velocity.X > 0;
        }
        else
        {
            Position.X = nextX;
        }

        // Gravity & platform landing
        Velocity.Y = MathF.Min(Velocity.Y + 420f * dt, 220f);
        Position.Y += Velocity.Y * dt;

        if (map.TryGetPlatformTop(prev, Bounds, out float landingY))
        {
            Position.Y = landingY - SpriteHeight;
            Velocity.Y = 0f;

            // Turn around at platform edges
            float footAheadX = Velocity.X > 0 ? Position.X + SpriteWidth - 1f : Position.X + 1f;
            int tx = (int)(footAheadX / TileMap.CellSize);
            int ty = (int)((Position.Y + SpriteHeight + 2f) / TileMap.CellSize);
            if (!map.IsSolid(tx, ty) && !map.IsOneWayPlatform(tx, ty))
            {
                Velocity.X = -Velocity.X;
                FacingRight = Velocity.X > 0;
            }
        }
    }
}

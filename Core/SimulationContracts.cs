using Microsoft.Xna.Framework;

namespace RainbowIslands.Core;

/// <summary>
/// High-level screen and gameplay states in the arcade flow state machine.
/// </summary>
public enum GameFlowMode
{
    Boot,
    TitleAndAttract,
    IslandIntroMap,
    RoundIntroBanner,
    ActivePlay,
    BossFight,
    StageClearBanner,
    RoundClearBonus,
    SecretRoom,
    ContinuePrompt,
    GameOver,
    NormalEnding,
    TrueEnding
}

/// <summary>
/// Categories of collectible items, powerups, and bonus pickups.
/// </summary>
public enum ItemCategory
{
    SmallFood,
    LargeFood,
    SmallDiamond,
    BigDiamond,
    ExtraRainbowPotion,
    FastRainbowPotion,
    SpeedShoes,
    StarShower,
    FairyHelper,
    SecretMirror,
    ExtraLife,
    SpecialBonus
}

/// <summary>
/// Request to spawn a collectible item at a world position with its sprite and score metadata.
/// </summary>
public readonly record struct CollectibleSpawnRequest(
    Vector2 Position,
    ItemCategory Category,
    int SubIndex,
    int ScoreValue,
    string SpriteKey,
    int SpriteFrame);

/// <summary>
/// Floating score popup event emitted at a world position.
/// </summary>
public readonly record struct ScorePopupEvent(
    Vector2 WorldPosition,
    int Points,
    bool IsLarge);

/// <summary>
/// Read-only view of player state exposed to enemies, rainbows, and simulation systems.
/// </summary>
public interface IPlayerView
{
    Vector2 Position { get; }
    Rectangle Bounds { get; }
    Vector2 Velocity { get; }
    bool FacingRight { get; }
    bool IsAlive { get; }
    bool IsInvulnerable { get; }
    bool HasBigWings { get; }
}

/// <summary>
/// Contract for a single rainbow arc slot that the player can stand on or shatter into a falling cascade.
/// </summary>
public interface IRainbowSurface
{
    int SlotIndex { get; }
    Rectangle Bounds { get; }
    bool FacingRight { get; }
    bool IsSolidForStanding { get; }
    bool IsForming { get; }
    bool IsFalling { get; }
    /// <summary>
    /// Returns the walkable top surface Y coordinate of the rainbow arc at the given world X.
    /// </summary>
    float GetSurfaceYAtX(float worldX);

    /// <summary>
    /// Triggers this rainbow arc to collapse and fall downward.
    /// </summary>
    void TriggerFallCascade();

    /// <summary>
    /// Shatters this rainbow arc when the player lands on it from above.
    /// </summary>
    void RequestPlayerFallShatter() => TriggerFallCascade();

    /// <summary>
    /// Expires a forming rainbow early when it hits an obstacle or invalid surface.
    /// </summary>
    void TriggerNegativeHitExpire() { }
}

/// <summary>
/// Read-only query interface over all active rainbow slots in the stage.
/// </summary>
public interface IRainbowField
{
    IReadOnlyList<IRainbowSurface> Slots { get; }

    /// <summary>
    /// Returns true if the given bounds overlap any currently forming rainbow arc.
    /// </summary>
    bool IntersectsFormingRainbow(Rectangle bounds);

    /// <summary>
    /// Returns true if the given bounds overlap a falling rainbow arc, outputting its slot index.
    /// </summary>
    bool IntersectsFallingRainbow(Rectangle bounds, out int slotIndex);
}

/// <summary>
/// Contract for an enemy actor that can be hit by forming rainbows or crushed by falling cascades.
/// </summary>
public interface IEnemyTarget
{
    int FamilyCallbackId { get; }
    Rectangle Bounds { get; }
    bool IsAlive { get; }
    bool IsTrapped { get; }
    bool CanBeCrushedByFallingRainbow { get; }

    /// <summary>
    /// Handles a direct hit from a forming rainbow arc.
    /// </summary>
    void OnHitByFormingRainbow();

    /// <summary>
    /// Handles being crushed by a falling rainbow cascade and queues any dropped collectibles.
    /// </summary>
    void OnCrushedByFallingRainbow(int cascadeSlotIndex, IList<CollectibleSpawnRequest> spawns);
}

/// <summary>
/// Callback sink used by entities to emit score, collectibles, popups, projectiles, and sub-enemies.
/// </summary>
public interface ICombatEventSink
{
    /// <summary>
    /// Awards points to the active player's score.
    /// </summary>
    void AddScore(int points);

    /// <summary>
    /// Records an enemy crushed during a falling rainbow cascade for chain-bonus tracking.
    /// </summary>
    void RecordCascadeCrushKill(Vector2 position, int cascadeGroupId);

    /// <summary>
    /// Queues a collectible item to be spawned in the world.
    /// </summary>
    void RequestCollectibleSpawn(CollectibleSpawnRequest request);

    /// <summary>
    /// Queues a floating score popup at a world position.
    /// </summary>
    void RequestPopup(ScorePopupEvent popup);

    /// <summary>
    /// Spawns a linear enemy projectile moving at constant velocity.
    /// </summary>
    void SpawnEnemyProjectile(Vector2 position, Vector2 velocity, string spriteKey, int frame, int damage = 1);

    /// <summary>
    /// Spawns a gravity-affected enemy projectile that can bounce off platforms.
    /// </summary>
    void SpawnGravityProjectile(Vector2 position, Vector2 velocity, string spriteKey, int frame, int maxBounces = 2, int damage = 1)
        => SpawnEnemyProjectile(position, velocity, spriteKey, frame, damage);

    /// <summary>
    /// Spawns a homing enemy projectile that periodically steers toward the player.
    /// </summary>
    void SpawnSteeringMissile(Vector2 position, Vector2 initialVelocity, string spriteKey, int frame, int turnIntervalTicks = 8, int damage = 1)
        => SpawnEnemyProjectile(position, initialVelocity, spriteKey, frame, damage);

    /// <summary>
    /// Spawns a secondary enemy actor from another enemy or spawner.
    /// </summary>
    void SpawnSubEnemy(int callbackOrGroupId, Vector2 position, bool facingRight);
}

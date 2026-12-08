using Microsoft.Xna.Framework;
using RainbowIslands.Data;

namespace RainbowIslands.World;

/// <summary>
/// Immutable stage layout containing the tilemap, spawn points, scroll-triggered streams, and timer.
/// </summary>
public sealed record LevelData(
    int StageIndex,
    int IslandIndex,
    int RoundInIsland,
    bool IsSecretRoom,
    string Name,
    TileMap Map,
    Vector2 PlayerSpawn,
    int BoundaryHeightPx,
    int StageTimerTicks,
    IReadOnlyList<StageSpawnEntry> StreamSpawns,
    IReadOnlyList<StageItemSpawnEntry> ItemStreamSpawns,
    IReadOnlyList<Vector2> EnemySpawns,
    IReadOnlyList<(Vector2 Position, int SpriteIndex, int Points)> ItemSpawns,
    float GoalY)
{
    public string IslandName => Name;
}

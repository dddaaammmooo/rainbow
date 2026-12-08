using Microsoft.Xna.Framework;
using RainbowIslands.Data;

namespace RainbowIslands.World;

/// <summary>
/// Builds a playable 8x8 TileMap and spawn layout from stage data.
/// </summary>
public static class LevelBuilder
{
    /// <summary>
    /// Decodes the tilemap, spawn streams, player start, goal height, and timer for the given stage.
    /// </summary>
    public static LevelData BuildStage(int stageIndex, int difficultyMode = 0)
    {
        StageInfo info = StageData.GetStageInfo(stageIndex);
        ushort[,] rawGrid = StageData.DecodeStageTiles(stageIndex);

        var map = new TileMap(StageData.ColumnsPerRow, info.RowCount);
        for (int y = 0; y < info.RowCount; y++)
        {
            for (int x = 0; x < StageData.ColumnsPerRow; x++)
                map.SetRawTile(x, y, rawGrid[x, y]);
        }

        // Normal stages spawn the player at X=96 on row 7; secret rooms spawn at X=48 on row 1.
        Vector2 playerSpawn = info.IsSecretRoom
            ? new Vector2(48f, Math.Max(16f, map.PixelHeight - 32f))
            : new Vector2(96f, Math.Max(16f, map.PixelHeight - 80f));

        float goalY = info.IsSecretRoom
            ? 16f
            : Math.Max(24f, map.PixelHeight - (info.BoundaryHeightPx - 140));

        IReadOnlyList<StageSpawnEntry> enemyStream = StageStreamData.GetEnemyStream(stageIndex);
        IReadOnlyList<StageItemSpawnEntry> itemStream = StageStreamData.GetItemStream(stageIndex);

        var legacyEnemies = new List<Vector2>(enemyStream.Count);
        foreach (var entry in enemyStream)
        {
            float wy = Math.Clamp(map.PixelHeight - Math.Max(64, entry.TriggerScrollY - 128), 24f, map.PixelHeight - 72f);
            float wx = Math.Clamp(entry.X, 16f, map.PixelWidth - 32f);
            legacyEnemies.Add(new Vector2(wx, wy));
        }

        var legacyItems = new List<(Vector2 Position, int SpriteIndex, int Points)>(itemStream.Count);
        foreach (var entry in itemStream)
        {
            if (entry.RequiresRainbowReveal)
                continue;
            float wy = Math.Clamp(map.PixelHeight - Math.Max(64, entry.TriggerScrollY - 128), 24f, map.PixelHeight - 72f);
            float wx = Math.Clamp(entry.X, 16f, map.PixelWidth - 24f);
            int spriteIdx = entry.ItemId % 60;
            legacyItems.Add((new Vector2(wx, wy), spriteIdx, 200));
        }

        int timerTicks = StageData.GetStageTimerTicks(stageIndex, difficultyMode);

        return new LevelData(
            info.StageIndex,
            info.IslandIndex,
            info.RoundInIsland,
            info.IsSecretRoom,
            info.Name,
            map,
            playerSpawn,
            info.BoundaryHeightPx,
            timerTicks,
            enemyStream,
            itemStream,
            legacyEnemies,
            legacyItems,
            goalY);
    }

    /// <summary>
    /// Convenience helper that builds Island 1, Round 1 (stage index 0).
    /// </summary>
    public static LevelData BuildIslandOne() => BuildStage(0);
}

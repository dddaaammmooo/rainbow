namespace RainbowIslands.Data;

/// <summary>
/// Stage metadata including island/round indices, dimensions, goal height, and countdown timer.
/// </summary>
public readonly record struct StageInfo(
    int StageIndex,
    int IslandIndex,
    int RoundInIsland,
    bool IsSecretRoom,
    string Name,
    int RomAddress,
    int RowCount,
    int BoundaryHeightPx,
    byte CountdownByte,
    int DefaultTimerTicks);

/// <summary>
/// Stage 0 (Island 1, Round 1: Insect Island) tilemap and stage metadata.
/// </summary>
public static class StageData
{
    public const int TotalStages = 1;
    public const int OrdinaryStageCount = 1;
    public const int ColumnsPerRow = 40;
    public const int SecretRoomTimerTicks = 0x384;

    public static readonly string[] IslandNames =
    [
        "ISLAND 1 - INSECT ISLAND"
    ];

    public static readonly int[] BoundaryHeights = [732];
    public static readonly byte[] StageCountdownBytes = [0x37];
    public static readonly int[] TimerModeMultipliers = [60, 50, 40, 20, 20];

    private const int Stage0RowCount = 108;

    private static readonly byte[] Stage0TileGridBytes = File.ReadAllBytes(
        Path.Combine(AppContext.BaseDirectory, "Assets", "Data", "stage0_tilegrid.bin"));

    /// <summary>
    /// Returns the stage metadata for the specified stage index.
    /// </summary>
    public static StageInfo GetStageInfo(int stageIndex)
    {
        int clamped = Math.Clamp(stageIndex, 0, OrdinaryStageCount - 1);
        return new StageInfo(
            clamped,
            0,
            0,
            false,
            "ISLAND 1 - INSECT ISLAND (ROUND 1)",
            0x030000,
            Stage0RowCount,
            BoundaryHeights[0],
            StageCountdownBytes[0],
            GetStageTimerTicks(0));
    }

    /// <summary>
    /// Computes the stage countdown timer in 60 Hz ticks for the given difficulty mode.
    /// </summary>
    public static int GetStageTimerTicks(int stageIndex, int difficultyMode = 0)
    {
        int mode = Math.Clamp(difficultyMode, 0, TimerModeMultipliers.Length - 1);
        return StageCountdownBytes[0] * TimerModeMultipliers[mode];
    }

    /// <summary>
    /// Decodes the big-endian binary tilemap into a 40x108 grid of raw 16-bit tile words.
    /// </summary>
    public static ushort[,] DecodeStageTiles(int stageIndex)
    {
        var grid = new ushort[ColumnsPerRow, Stage0RowCount];
        for (int row = 0; row < Stage0RowCount; row++)
        {
            for (int col = 0; col < ColumnsPerRow; col++)
            {
                int idx = (row * ColumnsPerRow + col) * 2;
                grid[col, row] = (ushort)((Stage0TileGridBytes[idx] << 8) | Stage0TileGridBytes[idx + 1]);
            }
        }
        return grid;
    }
}

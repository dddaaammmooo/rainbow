namespace RainbowIslands.Data;

/// <summary>
/// Scroll-triggered enemy spawn record from the stage stream.
/// </summary>
public readonly record struct StageSpawnEntry(
    byte GroupId,
    byte Flags,
    int TriggerScrollY,
    int X,
    bool FacingRight);

/// <summary>
/// Scroll-triggered collectible item spawn record, including hidden rainbow-reveal items.
/// </summary>
public readonly record struct StageItemSpawnEntry(
    byte Flags,
    byte ItemId,
    int TriggerScrollY,
    int X,
    bool RequiresRainbowReveal);

/// <summary>
/// Maps an island enemy group ID to its behavior callbacks, animation timing, and sprite key.
/// </summary>
public readonly record struct EnemyGroupBinding(
    int IslandIndex,
    int GroupId,
    int UpdateCallbackId,
    int InitCallbackId,
    byte InitialStateSelector,
    byte BehaviorModeFlags,
    byte PaletteSelector,
    byte FrameCount,
    byte FrameInterval,
    byte ProbeReachX,
    byte ProbeReachY,
    string SpriteKey,
    int DefaultFrame);

/// <summary>
/// Stage 0 (Island 1, Round 1: Insect Island) enemy and item spawn streams.
/// </summary>
public static class StageStreamData
{
    private static readonly StageSpawnEntry[] Stage0Enemies =
        [new(0, 0x00, 272, 160, false), new(0, 0x01, 320, 304, true), new(0, 0x01, 360, 192, true), new(0, 0x00, 416, 24, false), new(0, 0x01, 544, 304, true), new(0, 0x00, 624, 16, false), new(0, 0x01, 624, 304, true), new(2, 0x01, 640, 128, true)];

    private static readonly StageItemSpawnEntry[] Stage0Items =
        [new(0x00, 0x15, 200, 304, false), new(0x00, 0x15, 200, 288, false), new(0x00, 0x15, 200, 16, false), new(0x00, 0x15, 200, 32, false), new(0x06, 0x00, 200, 64, true), new(0x06, 0x00, 200, 80, true), new(0x06, 0x00, 200, 96, true), new(0x06, 0x00, 200, 112, true), new(0x06, 0x00, 200, 128, true), new(0x06, 0x00, 200, 144, true), new(0x06, 0x00, 200, 160, true), new(0x06, 0x00, 200, 176, true), new(0x06, 0x00, 200, 192, true), new(0x06, 0x00, 200, 208, true), new(0x06, 0x00, 200, 224, true), new(0x06, 0x00, 200, 240, true), new(0x06, 0x00, 200, 256, true), new(0x06, 0x00, 200, 272, true), new(0x06, 0x00, 200, 48, true), new(0x00, 0x14, 232, 304, false), new(0x00, 0x23, 232, 256, false), new(0x00, 0x14, 232, 16, false), new(0x06, 0x00, 232, 288, true), new(0x06, 0x00, 232, 64, true), new(0x06, 0x00, 232, 48, true), new(0x06, 0x00, 232, 32, true), new(0x06, 0x00, 232, 272, true), new(0x00, 0x17, 272, 120, false), new(0x00, 0x17, 272, 200, false), new(0x06, 0x00, 272, 152, true), new(0x06, 0x00, 272, 168, true), new(0x06, 0x00, 272, 184, true), new(0x06, 0x00, 272, 216, true), new(0x06, 0x00, 272, 104, true), new(0x06, 0x00, 272, 136, true), new(0x00, 0x1B, 320, 256, false), new(0x06, 0x00, 320, 48, true), new(0x06, 0x00, 320, 32, true), new(0x06, 0x00, 320, 16, true), new(0x06, 0x00, 320, 272, true), new(0x06, 0x00, 320, 288, true), new(0x06, 0x00, 320, 304, true), new(0x00, 0x1B, 320, 64, false), new(0x00, 0x13, 360, 128, false), new(0x00, 0x0C, 360, 96, false), new(0x00, 0x10, 360, 112, false), new(0x06, 0x00, 360, 168, true), new(0x06, 0x00, 360, 184, true), new(0x06, 0x00, 360, 200, true), new(0x06, 0x00, 360, 216, true), new(0x06, 0x00, 360, 152, true), new(0x06, 0x00, 392, 296, true), new(0x06, 0x00, 392, 312, true), new(0x06, 0x00, 392, 280, true), new(0x00, 0x15, 416, 184, false), new(0x00, 0x67, 448, 240, false), new(0x00, 0x67, 448, 192, false), new(0x00, 0x68, 448, 144, false), new(0x00, 0x16, 464, 32, false), new(0x00, 0x16, 464, 16, false), new(0x06, 0x00, 496, 312, true), new(0x06, 0x00, 496, 296, true), new(0x06, 0x00, 496, 280, true), new(0x06, 0x00, 496, 264, true), new(0x06, 0x00, 496, 248, true), new(0x06, 0x00, 496, 232, true), new(0x06, 0x00, 496, 216, true), new(0x06, 0x00, 496, 200, true), new(0x06, 0x00, 496, 184, true), new(0x06, 0x00, 496, 168, true), new(0x06, 0x00, 496, 152, true), new(0x06, 0x00, 496, 136, true), new(0x06, 0x00, 496, 120, true), new(0x06, 0x00, 496, 104, true), new(0x06, 0x00, 496, 88, true), new(0x00, 0x17, 544, 288, false), new(0x06, 0x00, 544, 32, true), new(0x06, 0x00, 544, 16, true), new(0x06, 0x00, 544, 304, true), new(0x00, 0x17, 544, 256, false), new(0x00, 0x03, 592, 176, false), new(0x00, 0x03, 592, 160, false), new(0x06, 0x00, 592, 136, true), new(0x06, 0x00, 592, 120, true), new(0x00, 0x35, 624, 288, false), new(0x00, 0x0C, 624, 56, false), new(0x00, 0x0C, 624, 40, false), new(0x00, 0x40, 624, 16, false), new(0x06, 0x00, 624, 304, true), new(0x06, 0x00, 624, 272, true), new(0x00, 0x68, 632, 224, false), new(0x06, 0x00, 640, 288, true), new(0x06, 0x00, 656, 288, true), new(0x00, 0x35, 672, 128, false), new(0x00, 0x35, 672, 144, false), new(0x00, 0x35, 672, 112, false)];

    public static readonly EnemyGroupBinding[] AllEnemyBindings =
    [
        new(1, 0, 0x161B6, 0x180E8, 0x18, 0x03, 0, 2, 5, 8, 4, "caterpillar", 0),
        new(1, 2, 0x163C2, 0x181D2, 0x18, 0x03, 2, 2, 20, 8, 4, "insect_cocoon", 0)
    ];

    private static readonly Dictionary<(int IslandIndex, int GroupId), EnemyGroupBinding> BindingLookup =
        AllEnemyBindings.ToDictionary(b => (b.IslandIndex, b.GroupId));

    /// <summary>
    /// Returns the ordered enemy spawn stream for the given stage.
    /// </summary>
    public static IReadOnlyList<StageSpawnEntry> GetEnemyStream(int stageIndex) => Stage0Enemies;

    /// <summary>
    /// Returns the ordered collectible item spawn stream for the given stage.
    /// </summary>
    public static IReadOnlyList<StageItemSpawnEntry> GetItemStream(int stageIndex) => Stage0Items;

    /// <summary>
    /// Looks up the enemy group binding for an island and group ID, or returns null if unmapped.
    /// </summary>
    public static EnemyGroupBinding? GetEnemyBinding(int islandIndex, int groupId) =>
        BindingLookup.TryGetValue((islandIndex, groupId), out var b) ? b : null;
}

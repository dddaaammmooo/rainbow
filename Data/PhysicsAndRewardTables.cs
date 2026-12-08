namespace RainbowIslands.Data;

/// <summary>
/// Pixel offset of a rainbow construction-tip sparkle relative to the arc origin.
/// </summary>
public readonly record struct SparkleOffset(int Dx, int Dy);

/// <summary>
/// Threshold count and reward ID pair for unlocking a special bonus item.
/// </summary>
public readonly record struct RewardThresholdEntry(int SlotIndex, int Threshold, byte RewardId);

/// <summary>
/// Descriptor mapping a reward ID to its tile word, score table offset, and effect ID.
/// </summary>
public readonly record struct RewardDescriptorEntry(int RewardId, ushort TileWord, ushort ScoreTableOffset, uint EffectId);

/// <summary>
/// Score popup tile word and packed BCD point value for a collectible reward.
/// </summary>
public readonly record struct ScoreTableEntry(ushort TileWord, uint BcdPoints);

/// <summary>
/// Metadata describing a permanent ability unlocked by clearing a secret room.
/// </summary>
public readonly record struct SecretRoomAbilityInfo(
    int BitIndex,
    int SecretStageIndex,
    int IslandIndex,
    string Description);

/// <summary>
/// Movement step streams, rainbow contour curves, sparkle timings, reward tables,
/// boss HP values, and secret-room ability flags.
/// </summary>
public static class PhysicsAndRewardTables
{
    /// <summary>
    /// 41 repeating pixel-per-frame step patterns representing speeds from 0.0 to 4.0 px/frame
    /// in 0.1 px/frame increments. Index 14 (1.4 px/frame) is normal walk; index 20 (2.0 px/frame) is speed shoes.
    /// </summary>
    public static readonly byte[][] SpeedStepPatterns =
    [
        [0],                                     // 0.0 px/frame
        [1, 0, 0, 0, 0, 0, 0, 0, 0, 0],          // 0.1 px/frame
        [1, 0, 0, 0, 0],                         // 0.2 px/frame
        [1, 0, 0, 1, 0, 0, 1, 0, 0, 0],          // 0.3 px/frame
        [1, 0, 1, 0, 0],                         // 0.4 px/frame
        [1, 0],                                  // 0.5 px/frame
        [1, 0, 1, 0, 1],                         // 0.6 px/frame
        [1, 1, 0, 1, 1, 0, 1, 1, 0, 1],          // 0.7 px/frame
        [1, 1, 1, 1, 0],                         // 0.8 px/frame
        [1, 1, 1, 1, 1, 1, 1, 1, 1, 0],          // 0.9 px/frame
        [1],                                     // 1.0 px/frame
        [1, 1, 1, 1, 1, 1, 1, 1, 1, 2],          // 1.1 px/frame
        [1, 1, 1, 1, 2],                         // 1.2 px/frame
        [2, 1, 1, 1, 2, 1, 1, 1, 2, 1],          // 1.3 px/frame
        [1, 2, 1, 1, 2],                         // 1.4 px/frame (normal walk)
        [1, 2],                                  // 1.5 px/frame
        [2, 1, 2, 1, 2],                         // 1.6 px/frame
        [2, 2, 2, 2, 1, 2, 2, 2, 1, 1],          // 1.7 px/frame
        [1, 2, 2, 2, 2],                         // 1.8 px/frame
        [2, 2, 2, 2, 2, 2, 2, 2, 2, 1],          // 1.9 px/frame
        [2],                                     // 2.0 px/frame (speed shoes)
        [3, 2, 2, 2, 2, 2, 2, 2, 2, 2],          // 2.1 px/frame
        [2, 2, 2, 2, 3],                         // 2.2 px/frame
        [3, 2, 2, 2, 3, 2, 2, 2, 3, 2],          // 2.3 px/frame
        [2, 3, 2, 2, 3],                         // 2.4 px/frame
        [2, 3],                                  // 2.5 px/frame
        [3, 2, 3, 2, 3],                         // 2.6 px/frame
        [3, 3, 3, 3, 2, 3, 3, 3, 2, 2],          // 2.7 px/frame
        [2, 3, 3, 3, 3],                         // 2.8 px/frame
        [3, 3, 3, 3, 3, 2, 3, 3, 3, 3],          // 2.9 px/frame
        [3],                                     // 3.0 px/frame
        [4, 3, 3, 3, 3, 3, 3, 3, 3, 3],          // 3.1 px/frame
        [3, 3, 3, 3, 4],                         // 3.2 px/frame
        [4, 3, 3, 3, 4, 3, 3, 3, 4, 3],          // 3.3 px/frame
        [3, 4, 3, 3, 4],                         // 3.4 px/frame
        [3, 4],                                  // 3.5 px/frame
        [4, 3, 4, 3, 4],                         // 3.6 px/frame
        [4, 4, 4, 4, 3, 4, 4, 4, 3, 3],          // 3.7 px/frame
        [3, 4, 4, 4, 4],                         // 3.8 px/frame
        [4, 4, 4, 4, 4, 3, 4, 4, 4, 4],          // 3.9 px/frame
        [4]                                      // 4.0 px/frame
    ];

    /// <summary>
    /// 32 compass-direction step patterns. Each byte packs a signed 4-bit dx (high nibble)
    /// and signed 4-bit dy (low nibble), where 0x0 = 0, 0x1 = +1, and 0xF = -1.
    /// Headings run counter-clockwise from 0 = Down (+Y), 8 = Right (+X), 16 = Up (-Y), 24 = Left (-X).
    /// </summary>
    public static readonly byte[][] CompassStepPatterns =
    [
        [0x01],                                                                // 0: Down (+Y)
        [0x11, 0x01, 0x01, 0x01, 0x01],                                        // 1: Down-South-East
        [0x11, 0x01, 0x11, 0x01, 0x01, 0x11, 0x01, 0x11, 0x01, 0x00],          // 2: South-South-East
        [0x11, 0x01, 0x11, 0x01, 0x10],                                        // 3: South-East-by-South
        [0x11, 0x11, 0x00, 0x11, 0x11, 0x00, 0x11, 0x11, 0x00, 0x11],          // 4: Down-Right (45 deg)
        [0x11, 0x10, 0x11, 0x10, 0x01],                                        // 5: South-East-by-East
        [0x11, 0x10, 0x11, 0x10, 0x10, 0x11, 0x10, 0x11, 0x10, 0x00],          // 6: East-South-East
        [0x11, 0x10, 0x10, 0x10, 0x10],                                        // 7: East-by-South
        [0x10],                                                                // 8: Right (+X)
        [0x1F, 0x10, 0x10, 0x10, 0x10],                                        // 9: East-by-North
        [0x1F, 0x10, 0x1F, 0x10, 0x10, 0x1F, 0x10, 0x1F, 0x10, 0x00],          // 10: East-North-East
        [0x1F, 0x1F, 0x10, 0x1F, 0x00],                                        // 11: North-East-by-East
        [0x1F, 0x1F, 0x00, 0x1F, 0x1F, 0x00, 0x1F, 0x1F, 0x00, 0x1F],          // 12: Up-Right (45 deg)
        [0x1F, 0x0F, 0x1F, 0x0F, 0x10],                                        // 13: North-East-by-North
        [0x1F, 0x0F, 0x0F, 0x1F, 0x0F, 0x0F, 0x1F, 0x0F, 0x0F, 0x10],          // 14: North-North-East
        [0x1F, 0x0F, 0x0F, 0x0F, 0x0F],                                        // 15: North-by-East
        [0x0F],                                                                // 16: Up (-Y)
        [0xFF, 0x0F, 0x0F, 0x0F, 0x0F],                                        // 17: North-by-West
        [0xFF, 0x0F, 0xFF, 0x0F, 0x0F, 0xFF, 0x0F, 0xFF, 0x0F, 0x00],          // 18: North-North-West
        [0xFF, 0x0F, 0xFF, 0x0F, 0xF0],                                        // 19: North-West-by-North
        [0xFF, 0xFF, 0x00, 0xFF, 0xFF, 0x00, 0xFF, 0xFF, 0x00, 0xFF],          // 20: Up-Left (45 deg)
        [0xFF, 0xF0, 0xFF, 0xF0, 0x0F],                                        // 21: North-West-by-West
        [0xFF, 0xF0, 0xFF, 0xF0, 0xF0, 0xFF, 0xF0, 0xFF, 0xF0, 0x00],          // 22: West-North-West
        [0xFF, 0xF0, 0xF0, 0xF0, 0xF0],                                        // 23: West-by-North
        [0xF0],                                                                // 24: Left (-X)
        [0xF1, 0xF0, 0xF0, 0xF0, 0xF0],                                        // 25: West-by-South
        [0xF1, 0xF0, 0xF1, 0xF0, 0xF0, 0xF1, 0xF0, 0xF1, 0xF0, 0x00],          // 26: West-South-West
        [0xF1, 0xF1, 0xF0, 0xF1, 0x00],                                        // 27: South-West-by-West
        [0xF1, 0xF1, 0x00, 0xF1, 0xF1, 0x00, 0xF1, 0xF1, 0x00, 0xF1],          // 28: Down-Left (45 deg)
        [0xF1, 0x01, 0xF1, 0x01, 0xF0],                                        // 29: South-West-by-South
        [0xF1, 0x01, 0x01, 0xF1, 0x01, 0x01, 0xF1, 0x01, 0x01, 0xF0],          // 30: South-South-West
        [0xF1, 0x01, 0x01, 0x01, 0x01]                                         // 31: South-by-West
    ];

    /// <summary>70 signed vertical deltas for player rainbow contour walking.</summary>
    public static readonly short[] PlayerRainbowContour =
    [
        -3, -3, -3, -3, -2, -1, -2, -1, -1, -1, -1, -1, 0, -1, 0, -1, -1, 0, 0, -1, 0, -1, 0, -1, 0, 0, 0, -1, 0, 0, 0, 0, -1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 1, 0, 1, 0, 1, 0, 0, 1, 1, 0, 1, 0, 1, 1, 1, 1, 1, 2, 1, 2, 3, 3, 3, 3
    ];

    /// <summary>69 signed vertical deltas for enemy rainbow contour walking (sum == 0).</summary>
    public static readonly short[] EnemyRainbowContour =
    [
        0, -2, -2, -2, -2, -1, -2, -2, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, 0, -1, 0, -1, 0, 0, -1, 0, -1, 0, -1, 0, 0, 0, 0, 0, 0, 0, 1, 0, 1, 0, 1, 0, 0, 1, 0, 1, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 2, 2, 2, 1, 2, 2, 2, 2, 1
    ];

    /// <summary>16 construction-tip sparkle offsets relative to the arc origin (32, 16).</summary>
    public static readonly SparkleOffset[] SparkleOffsets =
    [
        new(-23, 8), new(-22, 6), new(-21, 2), new(-18, -2), new(-15, -5), new(-10, -9), new(-5, -10), new(0, -11), new(5, -10), new(10, -9), new(15, -5), new(18, -2), new(21, 2), new(22, 6), new(23, 8), new(23, 8)
    ];

    /// <summary>24 raw sparkle sequence bytes for the 16 spin + 8 burst ticks.</summary>
    public static readonly byte[] SparkleFramesRaw =
    [
        0x00, 0x00, 0x00, 0x00, 0x02, 0x02, 0x02, 0x02, 0x04, 0x04, 0x04, 0x04, 0x06, 0x06, 0x06, 0x06, 0x10, 0x10, 0x12, 0x12, 0x14, 0x14, 0x16, 0x20
    ];

    /// <summary>Mapped frame indices into rainbow_sparkle.png.</summary>
    public static readonly int[] SparkleAtlasFrames =
        [0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 5, 5, 6, 6, 7, 8];

    /// <summary>41 special-reward threshold and reward ID pairs.</summary>
    public static readonly RewardThresholdEntry[] RewardThresholds =
    [
        new(0, 77, 0x6A),        // At 77 -> Boss Giant Clear Crystal
        new(1, 33, 0x90),        // At 33 -> Secret orb
        new(2, 30, 0x81),        // At 30 -> 1UP Rainbow Medal
        new(3, 2, 0x82),         // At 2 -> Random Roulette star
        new(4, 3, 0x7F),         // At 3 -> Super Rainbow crest
        new(5, 2, 0x80),         // At 2 -> Gold Cross (Star Shower)
        new(6, 25, 0x62),        // At 25 -> Big Wings potion
        new(7, 10, 0x66),        // At 10 -> Star Shower vest
        new(8, 45, 0x84),        // At 45 -> Trophy
        new(9, 6, 0x83),         // At 6 -> Fairy Helper feather
        new(10, 6, 0x5C),        // At 6 -> Sceptre / wand 1
        new(11, 8, 0x5D),        // At 8 -> Sceptre / wand 2
        new(12, 10, 0x5E),       // At 10 -> Sceptre / wand 3
        new(13, 2, 0x5F),        // At 2 -> Balloon 1
        new(14, 8, 0x6D),        // At 8 -> Spellbook
        new(15, 3, 0x65),        // At 3 -> Clock / speed
        new(16, 120, 0x59),      // At 120 -> Ring 1
        new(17, 2, 0x5A),        // At 2 -> Ring 2
        new(18, 30, 0x5B),       // At 30 -> Ring 3
        new(19, 20, 0x64),       // At 20 -> Bell
        new(20, 2, 0x69),        // At 2 -> Striped wand
        new(21, 20, 0x7E),       // At 20 -> Lamp 3
        new(22, 10, 0x7C),       // At 10 -> Lamp 1
        new(23, 5, 0x7D),        // At 5 -> Lamp 2
        new(24, 3, 0x78),        // At 3 -> Ring 4
        new(25, 3, 0x79),        // At 3 -> Ring 5
        new(26, 3, 0x7A),        // At 3 -> Ring 6
        new(27, 7, 0x70),        // At 7 -> Red key / diamond
        new(28, 7, 0x71),        // At 7 -> Orange key / diamond
        new(29, 7, 0x72),        // At 7 -> Yellow key / diamond
        new(30, 7, 0x73),        // At 7 -> Green key / diamond
        new(31, 7, 0x74),        // At 7 -> Cyan key / diamond
        new(32, 7, 0x75),        // At 7 -> Blue key / diamond
        new(33, 7, 0x76),        // At 7 -> Violet key / diamond
        new(34, 2, 0x85),        // At 2 -> Red potion
        new(35, 2, 0x86),        // At 2 -> Orange potion
        new(36, 2, 0x87),        // At 2 -> Yellow potion
        new(37, 2, 0x88),        // At 2 -> Green potion
        new(38, 2, 0x89),        // At 2 -> Cyan potion
        new(39, 2, 0x8A),        // At 2 -> Blue potion
        new(40, 2, 0x8B)         // At 2 -> Violet potion
    ];

    /// <summary>145 reward descriptor entries: tile word, score table offset, and effect callback ID.</summary>
    public static readonly RewardDescriptorEntry[] RewardDescriptors =
    [
        // 0x00..0x50: Standard food, flowers, and treasure items
        new(0x00, 0x0641, 0x0000, 0x0000A9D6u),      // Empty / default item (10 pts)
        new(0x01, 0x0AC3, 0x0000, 0x0000A9D6u),      // Green pepper (10 pts)
        new(0x02, 0x0AC4, 0x0006, 0x0000A9D6u),      // Eggplant (20 pts)
        new(0x03, 0x0AC5, 0x000C, 0x0000A9D6u),      // Carrot (30 pts)
        new(0x04, 0x0AC6, 0x0012, 0x0000A9D6u),      // Onion (40 pts)
        new(0x05, 0x0AC7, 0x0018, 0x0000A9D6u),      // Radish (50 pts)
        new(0x06, 0x0AC8, 0x001E, 0x0000A9D6u),      // Turnip (60 pts)
        new(0x07, 0x0AC9, 0x0024, 0x0000A9D6u),      // Daikon (70 pts)
        new(0x08, 0x0ACA, 0x002A, 0x0000A9D6u),      // Cucumber (80 pts)
        new(0x09, 0x0ACB, 0x0030, 0x0000A9D6u),      // Pea pod (90 pts)
        new(0x0A, 0x0ACC, 0x0036, 0x0000A9D6u),      // Mushroom (100 pts)
        new(0x0B, 0x0B05, 0x0036, 0x0000A9D6u),      // Mitarashi dango (100 pts)
        new(0x0C, 0x0B0B, 0x0036, 0x0000A9D6u),      // Pink blossom (100 pts)
        new(0x0D, 0x0ACD, 0x003C, 0x0000A9D6u),      // Corn on the cob (150 pts)
        new(0x0E, 0x0ACE, 0x0042, 0x0000A9D6u),      // Fried egg (200 pts)
        new(0x0F, 0x0B06, 0x0042, 0x0000A9D6u),      // Anko dango (200 pts)
        new(0x10, 0x0B0C, 0x0042, 0x0000A9D6u),      // Orange blossom (200 pts)
        new(0x11, 0x0ACF, 0x0048, 0x0000A9D6u),      // Chestnut (250 pts)
        new(0x12, 0x0AD0, 0x004E, 0x0000A9D6u),      // Persimmon (300 pts)
        new(0x13, 0x0B0D, 0x004E, 0x0000A9D6u),      // Yellow blossom (300 pts)
        new(0x14, 0x0AD1, 0x0054, 0x0000A9D6u),      // Lemon (350 pts)
        new(0x15, 0x0AD2, 0x005A, 0x0000A9D6u),      // Orange (400 pts)
        new(0x16, 0x0B00, 0x005A, 0x0000A9D6u),      // Cherries (400 pts)
        new(0x17, 0x0B12, 0x005A, 0x0000A9D6u),      // White daisy (400 pts)
        new(0x18, 0x0AD3, 0x0060, 0x0000A9D6u),      // Peach (450 pts)
        new(0x19, 0x0AD4, 0x0066, 0x0000A9D6u),      // Bananas (500 pts)
        new(0x1A, 0x0B02, 0x0066, 0x0000A9D6u),      // Tomato (500 pts)
        new(0x1B, 0x0B0E, 0x0066, 0x0000A9D6u),      // Green sprout (500 pts)
        new(0x1C, 0x0AD5, 0x006C, 0x0000A9D6u),      // Yellow watermelon (550 pts)
        new(0x1D, 0x0AD6, 0x0072, 0x0000A9D6u),      // Red watermelon (600 pts)
        new(0x1E, 0x0B03, 0x0072, 0x0000A9D6u),      // Apple (600 pts)
        new(0x1F, 0x0B0F, 0x0072, 0x0000A9D6u),      // Four-leaf clover (600 pts)
        new(0x20, 0x0AD7, 0x0078, 0x0000A9D6u),      // Chocolate popsicle (650 pts)
        new(0x21, 0x0AD8, 0x007E, 0x0000A9D6u),      // Soda popsicle (700 pts)
        new(0x22, 0x0B04, 0x007E, 0x0000A9D6u),      // Chocolate bar (700 pts)
        new(0x23, 0x0B11, 0x007E, 0x0000A9D6u),      // Red tulip (700 pts)
        new(0x24, 0x0AD9, 0x0084, 0x0000A9D6u),      // Strawberry shaved ice (750 pts)
        new(0x25, 0x0ADA, 0x008A, 0x0000A9D6u),      // Lemon shaved ice (800 pts)
        new(0x26, 0x0AFF, 0x008A, 0x0000A9D6u),      // Chocolate cake (800 pts)
        new(0x27, 0x0B10, 0x008A, 0x0000A9D6u),      // Bamboo shoot (800 pts)
        new(0x28, 0x0ADB, 0x0090, 0x0000A9D6u),      // Melon shaved ice (850 pts)
        new(0x29, 0x0ADC, 0x0096, 0x0000A9D6u),      // Uji kintoki shaved ice (900 pts)
        new(0x2A, 0x0B07, 0x0096, 0x0000A9D6u),      // Melon cupcake (900 pts)
        new(0x2B, 0x0ADD, 0x009C, 0x0000A9D6u),      // Soft-serve ice cream (950 pts)
        new(0x2C, 0x0ADE, 0x00A2, 0x0000A9D6u),      // Triple-scoop ice cream cone (1,000 pts)
        new(0x2D, 0x0ADF, 0x00A2, 0x0000A9D6u),      // Donut (1,000 pts)
        new(0x2E, 0x0AE0, 0x00A2, 0x0000A9D6u),      // French fries (1,000 pts)
        new(0x2F, 0x0B01, 0x0096, 0x0000A9D6u),      // Strawberry (900 pts)
        new(0x30, 0x0B09, 0x00A2, 0x0000A9D6u),      // Pineapple (1,000 pts)
        new(0x31, 0x0AE1, 0x00A8, 0x0000A9D6u),      // Corn dog (2,000 pts)
        new(0x32, 0x0AE2, 0x00A8, 0x0000A9D6u),      // Custard pudding (2,000 pts)
        new(0x33, 0x0AE3, 0x00A8, 0x0000A9D6u),      // Hamburger (2,000 pts)
        new(0x34, 0x0AE4, 0x00A8, 0x0000A9D6u),      // Strawberry shortcake (2,000 pts)
        new(0x35, 0x0AE5, 0x00AE, 0x0000A9D6u),      // Chocolate cupcake (3,000 pts)
        new(0x36, 0x0AE6, 0x00AE, 0x0000A9D6u),      // Fried chicken leg (3,000 pts)
        new(0x37, 0x0AE7, 0x00AE, 0x0000A9D6u),      // Cocktail glass (3,000 pts)
        new(0x38, 0x0AE8, 0x00AE, 0x0000A9D6u),      // Tamago sushi (3,000 pts)
        new(0x39, 0x0AE9, 0x00B4, 0x0000A9D6u),      // Shrimp sushi (4,000 pts)
        new(0x3A, 0x0AEA, 0x00B4, 0x0000A9D6u),      // Tuna sushi (4,000 pts)
        new(0x3B, 0x0AEB, 0x00B4, 0x0000A9D6u),      // Eel sushi (4,000 pts)
        new(0x3C, 0x0AEC, 0x00B4, 0x0000A9D6u),      // Beer mug (4,000 pts)
        new(0x3D, 0x0B08, 0x00B4, 0x0000A9D6u),      // Purple grapes (4,000 pts)
        new(0x3E, 0x0AED, 0x00BA, 0x0000A9D6u),      // Pancakes (5,000 pts)
        new(0x3F, 0x0AEE, 0x00BA, 0x0000A9D6u),      // Crystal 1 (5,000 pts)
        new(0x40, 0x0AEF, 0x00BA, 0x0000A9D6u),      // Melon cake (5,000 pts)
        new(0x41, 0x0AF0, 0x00BA, 0x0000A9D6u),      // Hot dog (5,000 pts)
        new(0x42, 0x0AF1, 0x00C0, 0x0000A9D6u),      // Crystal 2 (6,000 pts)
        new(0x43, 0x0AF2, 0x00C0, 0x0000A9D6u),      // Necklace 1 (6,000 pts)
        new(0x44, 0x0AF3, 0x00C0, 0x0000A9D6u),      // Green grapes (6,000 pts)
        new(0x45, 0x0AF4, 0x00C6, 0x0000A9D6u),      // Crystal 3 (7,000 pts)
        new(0x46, 0x0AF5, 0x00C6, 0x0000A9D6u),      // Necklace 2 (7,000 pts)
        new(0x47, 0x0AF6, 0x00C6, 0x0000A9D6u),      // Ramen bowl (7,000 pts)
        new(0x48, 0x0AF7, 0x00CC, 0x0000A9D6u),      // Necklace 3 (8,000 pts)
        new(0x49, 0x0AF8, 0x00CC, 0x0000A9D6u),      // Taiyaki (8,000 pts)
        new(0x4A, 0x0AF9, 0x00CC, 0x0000AD92u),      // Crown 1 (8,000 pts)
        new(0x4B, 0x0AFA, 0x00CC, 0x0000AD92u),      // Crown 2 (8,000 pts)
        new(0x4C, 0x0AFB, 0x00D2, 0x0000AD9Au),      // Crown 3 (9,000 pts)
        new(0x4D, 0x0AFC, 0x00D2, 0x0000AD9Au),      // Crown 4 (9,000 pts)
        new(0x4E, 0x0AFD, 0x00D8, 0x0000ADA2u),      // Crown 5 (10,000 pts)
        new(0x4F, 0x0AFE, 0x00D8, 0x0000ADA2u),      // Crown 6 (10,000 pts)
        new(0x50, 0x0B0A, 0x00D8, 0x0000A9D6u),      // Money bag (10,000 pts)
        new(0x51, 0x0642, 0x0000, 0x0000A9D6u),      // Cycle wrap placeholder (10 pts)
        // 0x52..0x58: 7 stage diamonds (red through violet)
        new(0x52, 0x0B13, 0x007E, 0x0000A984u),      // Red diamond (700 pts)
        new(0x53, 0x0B14, 0x007E, 0x0000A98Eu),      // Orange diamond (700 pts)
        new(0x54, 0x0B15, 0x007E, 0x0000A998u),      // Yellow diamond (700 pts)
        new(0x55, 0x0B16, 0x007E, 0x0000A9A2u),      // Green diamond (700 pts)
        new(0x56, 0x0B17, 0x007E, 0x0000A9ACu),      // Cyan diamond (700 pts)
        new(0x57, 0x0B18, 0x007E, 0x0000A9B6u),      // Blue diamond (700 pts)
        new(0x58, 0x0B19, 0x007E, 0x0000A9C0u),      // Violet diamond (700 pts)
        // 0x59..0x6F: Special rings, wands, powerups, and boss clear crystal (0x6A)
        new(0x59, 0x0B1A, 0x0036, 0x0000A9CAu),      // Ring 1 (100 pts)
        new(0x5A, 0x0B1B, 0x0036, 0x0000A9D8u),      // Ring 2 (100 pts)
        new(0x5B, 0x0B1C, 0x0036, 0x0000A9F2u),      // Ring 3 (100 pts)
        new(0x5C, 0x0B1D, 0x00A8, 0x0000AA06u),      // Sceptre / wand 1 (2,000 pts)
        new(0x5D, 0x0B1E, 0x00A8, 0x0000AA0Eu),      // Sceptre / wand 2 (2,000 pts)
        new(0x5E, 0x0B1F, 0x00A8, 0x0000AA16u),      // Sceptre / wand 3 (2,000 pts)
        new(0x5F, 0x0B20, 0x0042, 0x0000AA1Eu),      // Balloon 1 (200 pts)
        new(0x60, 0x0B21, 0x0042, 0x0000AA1Eu),      // Balloon 2 (200 pts)
        new(0x61, 0x0B22, 0x0042, 0x0000AA1Eu),      // Balloon 3 (200 pts)
        new(0x62, 0x0B24, 0x00AE, 0x0000AA26u),      // Big Wings potion (3,000 pts)
        new(0x63, 0x0B25, 0x00BA, 0x0000AA2Eu),      // Crystal ball (5,000 pts)
        new(0x64, 0x0B26, 0x00A8, 0x0000AA36u),      // Bell (2,000 pts)
        new(0x65, 0x0B27, 0x0042, 0x0000AA3Eu),      // Clock / speed (200 pts)
        new(0x66, 0x0B28, 0x0066, 0x0000AA46u),      // Star Shower vest (500 pts)
        new(0x67, 0x0B29, 0x0036, 0x0000AA78u),      // Yellow star (100 pts)
        new(0x68, 0x0B2D, 0x0042, 0x0000AAA6u),      // Red star (200 pts)
        new(0x69, 0x0B31, 0x0072, 0x0000AA6Au),      // Striped wand (600 pts)
        new(0x6A, 0x0B32, 0x00C0, 0x0000AAD4u),      // Boss Giant Clear Crystal (6,000 pts)
        new(0x6B, 0x0B33, 0x0036, 0x0000AAF8u),      // Extra Rainbow potion (100 pts)
        new(0x6C, 0x0B34, 0x0036, 0x0000AB1Au),      // Fast Rainbow potion (100 pts)
        new(0x6D, 0x0B35, 0x00A2, 0x0000AB36u),      // Spellbook (1,000 pts)
        new(0x6E, 0x0B36, 0x00B4, 0x0000A9D6u),      // Scroll (4,000 pts)
        new(0x6F, 0x0B37, 0x00BA, 0x0000A9D6u),      // Heart (5,000 pts)
        // 0x70..0x76: 7 colored keys / secret-door diamonds
        new(0x70, 0x0B3E, 0x0066, 0x0000AB3Eu),      // Red key / diamond (500 pts)
        new(0x71, 0x0B3F, 0x0066, 0x0000AB58u),      // Orange key / diamond (500 pts)
        new(0x72, 0x0B40, 0x0066, 0x0000AB72u),      // Yellow key / diamond (500 pts)
        new(0x73, 0x0B41, 0x0066, 0x0000AB8Cu),      // Green key / diamond (500 pts)
        new(0x74, 0x0B42, 0x0066, 0x0000ABA6u),      // Cyan key / diamond (500 pts)
        new(0x75, 0x0B43, 0x0066, 0x0000ABC0u),      // Blue key / diamond (500 pts)
        new(0x76, 0x0B44, 0x0066, 0x0000ABDAu),      // Violet key / diamond (500 pts)
        // 0x77..0x90: Speed shoes (0x77), rings, lamps, 1UP (0x81), roulette (0x82), fairy (0x83), potions, orbs
        new(0x77, 0x0B45, 0x0036, 0x0000ABF4u),      // Speed Shoes (100 pts)
        new(0x78, 0x0B46, 0x00A2, 0x0000AC16u),      // Ring 4 (1,000 pts)
        new(0x79, 0x0B47, 0x00A2, 0x0000AC24u),      // Ring 5 (1,000 pts)
        new(0x7A, 0x0B48, 0x00A2, 0x0000AC32u),      // Ring 6 (1,000 pts)
        new(0x7B, 0x0B49, 0x00AE, 0x0000A9D6u),      // Special potion (3,000 pts)
        new(0x7C, 0x0B4C, 0x00A8, 0x0000AC40u),      // Lamp 1 (2,000 pts)
        new(0x7D, 0x0B4D, 0x00A8, 0x0000AC4Eu),      // Lamp 2 (2,000 pts)
        new(0x7E, 0x0B4E, 0x00A8, 0x0000AC5Cu),      // Lamp 3 (2,000 pts)
        new(0x7F, 0x0B4F, 0x00AE, 0x0000AC6Eu),      // Super Rainbow crest (3,000 pts)
        new(0x80, 0x0B50, 0x00AE, 0x0000AC7Cu),      // Gold Cross (Star Shower) (3,000 pts)
        new(0x81, 0x0B51, 0x00DE, 0x0000AC8Au),      // 1UP Rainbow Medal (1UP / special)
        new(0x82, 0x0B52, 0x0000, 0x0000ACCCu),      // Random Roulette star (10 pts)
        new(0x83, 0x0B53, 0x005A, 0x0000AD00u),      // Fairy Helper feather (400 pts)
        new(0x84, 0x0B54, 0x00D8, 0x0000AD08u),      // Trophy (10,000 pts)
        new(0x85, 0x0B55, 0x004E, 0x0000AD26u),      // Red potion (300 pts)
        new(0x86, 0x0B56, 0x004E, 0x0000AD2Eu),      // Orange potion (300 pts)
        new(0x87, 0x0B57, 0x004E, 0x0000AD36u),      // Yellow potion (300 pts)
        new(0x88, 0x0B58, 0x004E, 0x0000AD3Eu),      // Green potion (300 pts)
        new(0x89, 0x0B59, 0x004E, 0x0000AD46u),      // Cyan potion (300 pts)
        new(0x8A, 0x0B5A, 0x004E, 0x0000AD4Eu),      // Blue potion (300 pts)
        new(0x8B, 0x0B5B, 0x004E, 0x0000AD56u),      // Violet potion (300 pts)
        new(0x8C, 0x0B71, 0x0036, 0x0000A9D6u),      // Orb 1 (100 pts)
        new(0x8D, 0x0B72, 0x0066, 0x0000A9D6u),      // Orb 2 (500 pts)
        new(0x8E, 0x0B81, 0x00A2, 0x0000A9D6u),      // Orb 3 (1,000 pts)
        new(0x8F, 0x0B82, 0x0000, 0x0000A9D6u),      // Orb 4 (10 pts)
        new(0x90, 0x0B91, 0x0000, 0x0000AD5Eu)       // Secret orb (10 pts)
    ];

    /// <summary>
    /// 38 reward score entries pairing a popup sprite tile word with its packed BCD point value.
    /// Indexed by RewardDescriptorEntry.ScoreTableOffset / 6.
    /// </summary>
    public static readonly ScoreTableEntry[] RewardScores =
    [
        new(0x0EB7, 0x00000010u), // 10 pts
        new(0x0EB8, 0x00000020u), // 20 pts
        new(0x0EB9, 0x00000030u), // 30 pts
        new(0x0EBA, 0x00000040u), // 40 pts
        new(0x0EBB, 0x00000050u), // 50 pts
        new(0x0EBC, 0x00000060u), // 60 pts
        new(0x0EBD, 0x00000070u), // 70 pts
        new(0x0EBE, 0x00000080u), // 80 pts
        new(0x0EBF, 0x00000090u), // 90 pts
        new(0x0EC0, 0x00000100u), // 100 pts
        new(0x0EC1, 0x00000150u), // 150 pts
        new(0x0EC2, 0x00000200u), // 200 pts
        new(0x0EC3, 0x00000250u), // 250 pts
        new(0x0EC4, 0x00000300u), // 300 pts
        new(0x0EC5, 0x00000350u), // 350 pts
        new(0x0EC6, 0x00000400u), // 400 pts
        new(0x0EC7, 0x00000450u), // 450 pts
        new(0x0EC8, 0x00000500u), // 500 pts
        new(0x0EC9, 0x00000550u), // 550 pts
        new(0x0ECA, 0x00000600u), // 600 pts
        new(0x0ECB, 0x00000650u), // 650 pts
        new(0x0ECC, 0x00000700u), // 700 pts
        new(0x0ECD, 0x00000750u), // 750 pts
        new(0x0ECE, 0x00000800u), // 800 pts
        new(0x0ECF, 0x00000850u), // 850 pts
        new(0x0ED0, 0x00000900u), // 900 pts
        new(0x0ED1, 0x00000950u), // 950 pts
        new(0x0ED2, 0x00001000u), // 1,000 pts
        new(0x0ED3, 0x00002000u), // 2,000 pts
        new(0x0ED4, 0x00003000u), // 3,000 pts
        new(0x0ED5, 0x00004000u), // 4,000 pts
        new(0x0ED6, 0x00005000u), // 5,000 pts
        new(0x0ED7, 0x00006000u), // 6,000 pts
        new(0x0ED8, 0x00007000u), // 7,000 pts
        new(0x0ED9, 0x00008000u), // 8,000 pts
        new(0x0EDA, 0x00009000u), // 9,000 pts
        new(0x0EDB, 0x00010000u), // 10,000 pts
        new(0x0EDC, 0x00000000u)  // Special / 1UP (no direct score)
    ];

    /// <summary>
    /// Grouped rainbow crush BCD bonus table for 2 through 8+ simultaneous kills
    /// (2,000 / 4,000 / 8,000 / 16,000 / 32,000 / 64,000 / 100,000 pts).
    /// </summary>
    public static readonly uint[] GroupedKillBonusBcd =
    [
        0x00002000u, // 2,000 pts
        0x00004000u, // 4,000 pts
        0x00008000u, // 2,000 pts
        0x00016000u, // 16,000 pts
        0x00032000u, // 32,000 pts
        0x00064000u, // 64,000 pts
        0x00100000u  // 100,000 pts
    ];

    /// <summary>Initial boss HP for Islands 1 through 10.</summary>
    public static readonly int[] BossInitialHp =
    [
        10, // Level 1
        12, // Level 2
        15, // Level 3
        17, // Level 4
        18, // Level 5
        15, // Level 6
        17, // Level 7
        20, // Level 8
        20, // Level 9
        20  // Level 10
    ];

    /// <summary>All 10 permanent secret-room ability flags (bits 0..9).</summary>
    public static readonly SecretRoomAbilityInfo[] SecretRoomAbilities =
    [
        new(0, 40, 0, "Island 1 Secret Room: Permanent speed shoes"),
        new(1, 41, 1, "Island 2 Secret Room: Permanent +1 rainbow chain"),
        new(2, 42, 2, "Island 3 Secret Room: Permanent fast rainbow"),
        new(3, 46, 6, "Island 7 Secret Room: Late-stage continue eligibility"),
        new(4, 49, 9, "Island 10 Secret Room: Score cap raised to 99,999,990"),
        new(5, 47, 7, "Island 8 Secret Room: Special stage-start helper"),
        new(6, 45, 5, "Island 6 Secret Room: Permanent Fairy Helper"),
        new(7, 48, 8, "Island 9 Secret Room: Sideways Wave attack"),
        new(8, 44, 4, "Island 5 Secret Room: Saved stage progress restore"),
        new(9, 43, 3, "Island 4 Secret Room: Paired mirror-sprite helper"),
    ];
}

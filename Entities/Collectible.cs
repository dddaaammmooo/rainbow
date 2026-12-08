using Microsoft.Xna.Framework;
using RainbowIslands.Core;
using RainbowIslands.Data;
using RainbowIslands.Systems;
using RainbowIslands.World;

namespace RainbowIslands.Entities;

/// <summary>
/// Collectible item entity supporting scroll alignment, gravity/bounce physics, and lifetime expiry.
/// </summary>
public sealed partial class Collectible
{
    public const int DefaultLifetimeTicks = 600; // 10 seconds at 60 Hz
    public const float MaxFallSpeedPerTick = 3f;
    public const float GravityPerTick = 0.25f;

    public Vector2 Position { get; set; }
    public Vector2 Velocity { get; set; }
    public ItemCategory Category { get; }
    public int SubIndex { get; }
    public int RewardId { get; }
    public int ScoreValue { get; }
    public int Points => ScoreValue;
    public string SpriteKey { get; }
    public int SpriteFrame { get; }
    public int SpriteIndex => SpriteFrame;
    public bool IsCollected { get; set; }
    public bool IsExpired { get; private set; }
    public int AgeTicks { get; private set; }
    public int LifetimeTicks { get; }
    public bool IsGrounded { get; private set; }

    public Rectangle Bounds => new(
        (int)MathF.Round(Position.X) + 2,
        (int)MathF.Round(Position.Y) + 2,
        12,
        12);

    /// <summary>
    /// Creates a collectible item at the given position with its reward metadata and lifetime.
    /// </summary>
    public Collectible(
        Vector2 position,
        ItemCategory category,
        int subIndex,
        int scoreValue,
        string spriteKey,
        int spriteFrame,
        int rewardId = 0,
        int lifetimeTicks = DefaultLifetimeTicks)
    {
        Position = position;
        Category = category;
        SubIndex = subIndex;
        RewardId = rewardId;
        ScoreValue = scoreValue;
        SpriteKey = spriteKey;
        SpriteFrame = spriteFrame;
        LifetimeTicks = lifetimeTicks;
        Velocity = new Vector2(0f, -1.5f);
    }

    /// <summary>
    /// Creates a collectible item from a deferred spawn request.
    /// </summary>
    public Collectible(CollectibleSpawnRequest request, int rewardId = 0, int lifetimeTicks = DefaultLifetimeTicks)
        : this(request.Position, request.Category, request.SubIndex, request.ScoreValue, request.SpriteKey, request.SpriteFrame, rewardId, lifetimeTicks)
    {
    }

    /// <summary>
    /// Aligns the low 3 bits of Y with scrollShadow, shifting up 8 px if embedded in a solid tile.
    /// </summary>
    public void AlignToScrollShadow(TileMap map, int scrollShadow)
    {
        int y = (int)MathF.Round(Position.Y);
        y = (y & ~7) | (scrollShadow & 7);
        Position = new Vector2(Position.X, y);

        if (map.IsSolidAtPixel(Position.X + 8f, Position.Y + 15f))
            Position = new Vector2(Position.X, MathF.Max(0f, Position.Y - 8f));
    }

    /// <summary>
    /// Marks a stream-spawned collectible as resting on its initial surface without a launch hop.
    /// </summary>
    public void SnapToStreamRest()
    {
        Velocity = Vector2.Zero;
        IsGrounded = true;
    }

    /// <summary>
    /// Advances the collectible's lifetime, gravity, and floor bounce physics by one tick.
    /// </summary>
    public void Tick(TileMap map)
    {
        if (IsCollected || IsExpired)
            return;

        AgeTicks++;
        if (LifetimeTicks > 0 && AgeTicks >= LifetimeTicks)
        {
            IsExpired = true;
            return;
        }

        if (!IsGrounded)
        {
            float prevBottom = Bounds.Bottom;
            float nextVy = MathF.Min(Velocity.Y + GravityPerTick, MaxFallSpeedPerTick);
            float nextX = Math.Clamp(Position.X + Velocity.X, 0f, TileMap.ScreenWidth - 16f);
            float nextY = Math.Min(Position.Y + nextVy, map.PixelHeight - 16f);

            Position = new Vector2(nextX, nextY);
            Velocity = new Vector2(Velocity.X * 0.95f, nextVy);

            if (nextVy >= 0f)
            {
                float? floorY = map.FindFloorY(Bounds, prevBottom, Bounds.Bottom);
                if (floorY.HasValue)
                {
                    Position = new Vector2(Position.X, floorY.Value - 16f);
                    if (nextVy > 1.5f)
                    {
                        Velocity = new Vector2(0f, -nextVy * 0.35f);
                    }
                    else
                    {
                        Velocity = Vector2.Zero;
                        IsGrounded = true;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Applies this item's reward or power-up effect to the player and emits a score popup if applicable.
    /// </summary>
    public void Collect(RewardSystem rewards, Player player, ICombatEventSink? events = null)
    {
        if (IsCollected || IsExpired)
            return;

        IsCollected = true;

        switch (Category)
        {
            case ItemCategory.SmallDiamond:
                rewards.CollectDiamond(SubIndex);
                break;

            case ItemCategory.BigDiamond:
                rewards.CollectGiantDiamond();
                if (ScoreValue > 0)
                    rewards.AddScore(ScoreValue);
                break;

            case ItemCategory.ExtraRainbowPotion:
                if (SubIndex >= 3)
                    rewards.GrantSuperRainbowUpgrade();
                else
                    rewards.GrantRainbowCountUpgrade();
                if (ScoreValue > 0)
                    rewards.AddScore(ScoreValue);
                break;

            case ItemCategory.FastRainbowPotion:
                rewards.GrantRainbowSpeedUpgrade();
                if (ScoreValue > 0)
                    rewards.AddScore(ScoreValue);
                break;

            case ItemCategory.SpeedShoes:
                rewards.GrantSpeedShoes();
                if (ScoreValue > 0)
                    rewards.AddScore(ScoreValue);
                break;

            case ItemCategory.StarShower:
                rewards.GrantTimedProtection(600);
                if (ScoreValue > 0)
                    rewards.AddScore(ScoreValue);
                break;

            case ItemCategory.FairyHelper:
                rewards.GrantFairyHelper(900);
                if (ScoreValue > 0)
                    rewards.AddScore(ScoreValue);
                break;

            case ItemCategory.ExtraLife:
                rewards.GrantExtraLife();
                if (ScoreValue > 0)
                    rewards.AddScore(ScoreValue);
                break;

            case ItemCategory.SpecialBonus:
                if (RewardId > 0)
                    rewards.CollectReward(RewardId);
                else if (ScoreValue > 0)
                    rewards.AddScore(ScoreValue);
                break;

            case ItemCategory.SmallFood:
            case ItemCategory.LargeFood:
            case ItemCategory.SecretMirror:
            default:
                if (ScoreValue > 0)
                    rewards.AddScore(ScoreValue);
                break;
        }

        _ = player;
        if (ScoreValue > 0)
            events?.RequestPopup(new ScorePopupEvent(Position, ScoreValue, Category == ItemCategory.BigDiamond || Category == ItemCategory.LargeFood));
    }

    /// <summary>
    /// Resolves a reward descriptor ID (0x00..0x90) into a Collectible with its sprite mapping.
    /// </summary>
    public static Collectible CreateFromRewardId(Vector2 position, int rewardId, int lifetimeTicks = DefaultLifetimeTicks)
    {
        int clampedId = Math.Clamp(rewardId, 0, PhysicsAndRewardTables.RewardDescriptors.Length - 1);
        var desc = PhysicsAndRewardTables.RewardDescriptors[clampedId];
        int scoreIdx = desc.ScoreTableOffset / 6;
        int score = (uint)scoreIdx < (uint)PhysicsAndRewardTables.RewardScores.Length
            ? (int)ArcadeMath.PackedBcdToInt(PhysicsAndRewardTables.RewardScores[scoreIdx].BcdPoints)
            : 100;

        (ItemCategory cat, int sub, string key, int frame) = MapRewardIdToVisual(clampedId);
        return new Collectible(position, cat, sub, score, key, frame, clampedId, lifetimeTicks);
    }

    /// <summary>
    /// Maps a reward descriptor ID to its item category, sub-index, sprite sheet key, and frame.
    /// </summary>
    private static (ItemCategory Category, int SubIndex, string SpriteKey, int SpriteFrame) MapRewardIdToVisual(int rewardId)
    {
        return rewardId switch
        {
            // 0x01..0x50: 80 stage-stream & cycle food/flower/treasure items
            0x01 => (ItemCategory.SmallFood, 0, "food_small", 0),
            0x02 => (ItemCategory.SmallFood, 1, "food_small", 1),
            0x03 => (ItemCategory.SmallFood, 2, "food_small", 2),
            0x04 => (ItemCategory.SmallFood, 3, "food_small", 3),
            0x05 => (ItemCategory.SmallFood, 4, "food_small", 4),
            0x06 => (ItemCategory.SmallFood, 5, "food_small", 5),
            0x07 => (ItemCategory.SmallFood, 6, "food_small", 6),
            0x08 => (ItemCategory.SmallFood, 7, "food_small", 7),
            0x09 => (ItemCategory.SmallFood, 8, "food_small", 8),
            0x0A => (ItemCategory.SmallFood, 9, "food_small", 9),
            0x0B => (ItemCategory.SmallFood, 54, "food_small", 54),
            0x0C => (ItemCategory.SmallFood, 0, "flowers_and_clovers", 0), // Pink blossom
            0x0D => (ItemCategory.SmallFood, 10, "food_small", 10),
            0x0E => (ItemCategory.SmallFood, 11, "food_small", 11),
            0x0F => (ItemCategory.SmallFood, 55, "food_small", 55),
            0x10 => (ItemCategory.SmallFood, 1, "flowers_and_clovers", 1), // Orange blossom
            0x11 => (ItemCategory.SmallFood, 12, "food_small", 12),
            0x12 => (ItemCategory.SmallFood, 13, "food_small", 13),
            0x13 => (ItemCategory.SmallFood, 2, "flowers_and_clovers", 2), // Yellow blossom
            0x14 => (ItemCategory.SmallFood, 14, "food_small", 14),        // Lemon
            0x15 => (ItemCategory.SmallFood, 15, "food_small", 15),        // Orange
            0x16 => (ItemCategory.SmallFood, 49, "food_small", 49),        // Cherries
            0x17 => (ItemCategory.SmallFood, 6, "flowers_and_clovers", 6), // White daisy
            0x18 => (ItemCategory.SmallFood, 16, "food_small", 16),        // Peach
            0x19 => (ItemCategory.SmallFood, 17, "food_small", 17),        // Bananas
            0x1A => (ItemCategory.SmallFood, 51, "food_small", 51),        // Persimmon/Tomato
            0x1B => (ItemCategory.SmallFood, 3, "flowers_and_clovers", 3), // Green sprout
            0x1C => (ItemCategory.SmallFood, 18, "food_small", 18),        // Yellow watermelon
            0x1D => (ItemCategory.SmallFood, 19, "food_small", 19),        // Red watermelon
            0x1E => (ItemCategory.SmallFood, 52, "food_small", 52),        // Apple
            0x1F => (ItemCategory.SmallFood, 4, "flowers_and_clovers", 4), // Four-leaf clover
            0x20 => (ItemCategory.SmallFood, 20, "food_small", 20),        // Choco popsicle
            0x21 => (ItemCategory.SmallFood, 21, "food_small", 21),        // Soda popsicle
            0x22 => (ItemCategory.SmallFood, 53, "food_small", 53),        // Chocolate bar
            0x23 => (ItemCategory.SmallFood, 5, "flowers_and_clovers", 5), // Red tulip
            0x24 => (ItemCategory.SmallFood, 22, "food_small", 22),
            0x25 => (ItemCategory.SmallFood, 23, "food_small", 23),
            0x26 => (ItemCategory.SmallFood, 48, "food_small", 48),
            0x27 => (ItemCategory.SmallFood, 59, "food_small", 59),
            0x28 => (ItemCategory.SmallFood, 24, "food_small", 24),
            0x29 => (ItemCategory.SmallFood, 25, "food_small", 25),
            0x2A => (ItemCategory.SmallFood, 56, "food_small", 56),
            0x2B => (ItemCategory.SmallFood, 26, "food_small", 26),
            0x2C => (ItemCategory.SmallFood, 27, "food_small", 27),
            0x2D => (ItemCategory.SmallFood, 28, "food_small", 28),
            0x2E => (ItemCategory.SmallFood, 29, "food_small", 29),
            0x2F => (ItemCategory.SmallFood, 50, "food_small", 50),
            0x30 => (ItemCategory.SmallFood, 58, "food_small", 58),
            0x31 => (ItemCategory.SmallFood, 30, "food_small", 30),
            0x32 => (ItemCategory.SmallFood, 31, "food_small", 31),
            0x33 => (ItemCategory.SmallFood, 32, "food_small", 32),
            0x34 => (ItemCategory.SmallFood, 33, "food_small", 33),
            0x35 => (ItemCategory.SmallFood, 34, "food_small", 34),
            0x36 => (ItemCategory.SmallFood, 35, "food_small", 35),
            0x37 => (ItemCategory.SmallFood, 36, "food_small", 36),
            0x38 => (ItemCategory.SmallFood, 37, "food_small", 37),
            0x39 => (ItemCategory.SmallFood, 38, "food_small", 38),
            0x3A => (ItemCategory.SmallFood, 39, "food_small", 39),
            0x3B => (ItemCategory.SmallFood, 40, "food_small", 40),
            0x3C => (ItemCategory.SmallFood, 41, "food_small", 41),
            0x3D => (ItemCategory.SmallFood, 57, "food_small", 57),
            0x3E => (ItemCategory.SmallFood, 42, "food_small", 42),
            0x3F => (ItemCategory.SpecialBonus, rewardId, "crystals", 0),
            0x40 => (ItemCategory.SmallFood, 43, "food_small", 43),
            0x41 => (ItemCategory.SmallFood, 44, "food_small", 44),
            0x42 => (ItemCategory.SpecialBonus, rewardId, "crystals", 1),
            0x43 => (ItemCategory.SpecialBonus, rewardId, "necklaces", 0),
            0x44 => (ItemCategory.SmallFood, 45, "food_small", 45),
            0x45 => (ItemCategory.SpecialBonus, rewardId, "crystals", 2),
            0x46 => (ItemCategory.SpecialBonus, rewardId, "necklaces", 1),
            0x47 => (ItemCategory.SmallFood, 46, "food_small", 46),
            0x48 => (ItemCategory.SpecialBonus, rewardId, "necklaces", 2),
            0x49 => (ItemCategory.SmallFood, 47, "food_small", 47),
            0x4A => (ItemCategory.SpecialBonus, rewardId, "crowns", 0),
            0x4B => (ItemCategory.SpecialBonus, rewardId, "crowns", 1),
            0x4C => (ItemCategory.SpecialBonus, rewardId, "crowns", 2),
            0x4D => (ItemCategory.SpecialBonus, rewardId, "crowns", 3),
            0x4E => (ItemCategory.SpecialBonus, rewardId, "crowns", 4),
            0x4F => (ItemCategory.SpecialBonus, rewardId, "crowns", 5),
            0x50 => (ItemCategory.SpecialBonus, rewardId, "trophies_and_medals", 4), // $10,000 Money Bag

            // 0x52..0x58: 7 stage diamonds
            >= 0x52 and <= 0x58 => (ItemCategory.SmallDiamond, rewardId - 0x52, "diamonds_small", rewardId - 0x52),

            // 0x59..0x6F: Special rings, wands, balloons, potions, powerups, and boss clear crystal
            >= 0x59 and <= 0x5B => (ItemCategory.SpecialBonus, rewardId, "rings", rewardId - 0x59),
            >= 0x5C and <= 0x5E => (ItemCategory.SpecialBonus, rewardId, "sceptres_and_wands", rewardId - 0x5C),
            >= 0x5F and <= 0x61 => (ItemCategory.SpecialBonus, rewardId, "stars_and_balloons", rewardId - 0x5F),
            0x62 => (ItemCategory.SpecialBonus, rewardId, "potions_small", 7),        // Wing/magic potion
            0x63 => (ItemCategory.SpecialBonus, rewardId, "powerups_small", 0),       // Crystal ball
            0x64 => (ItemCategory.SpecialBonus, rewardId, "powerups_small", 1),       // Bell
            0x65 => (ItemCategory.SpeedShoes, 0, "powerups_small", 2),                // Clock/speed
            0x66 => (ItemCategory.StarShower, 0, "powerups_small", 3),                // Vest/protection
            0x67 => (ItemCategory.SpecialBonus, rewardId, "stars_and_balloons", 4),   // Yellow star
            0x68 => (ItemCategory.SpecialBonus, rewardId, "stars_and_balloons", 8),   // Red star
            0x69 => (ItemCategory.SpecialBonus, rewardId, "sceptres_and_wands", 3),   // Striped wand
            0x6A => (ItemCategory.BigDiamond, 0, "diamonds_large", 0),                // Boss Giant Diamond
            0x6B => (ItemCategory.ExtraRainbowPotion, 0, "potions_small", 8),         // Red Rainbow Potion
            0x6C => (ItemCategory.FastRainbowPotion, 0, "potions_small", 9),          // Yellow Fast Potion
            0x6D => (ItemCategory.SpecialBonus, rewardId, "powerups_small", 4),       // Spellbook
            0x6E => (ItemCategory.SpecialBonus, rewardId, "powerups_small", 5),       // Scroll
            0x6F => (ItemCategory.SpecialBonus, rewardId, "hearts", 0),               // Heart

            // 0x70..0x76: 7 colored keys / diamonds
            >= 0x70 and <= 0x76 => (ItemCategory.SmallDiamond, rewardId - 0x70, "diamonds_small", rewardId - 0x70),

            // 0x77..0x90: Speed Shoes, Rings, Lamps, Cross/Super, 1UP, Roulette, Feather/Fairy, Trophy, Coloured Potions, Orbs
            0x77 => (ItemCategory.SpeedShoes, 0, "powerups_small", 6),                // Red Speed Shoe
            >= 0x78 and <= 0x7A => (ItemCategory.SpecialBonus, rewardId, "rings", 3 + (rewardId - 0x78)),
            0x7B => (ItemCategory.SpecialBonus, rewardId, "potions_small", 10),
            >= 0x7C and <= 0x7E => (ItemCategory.SpecialBonus, rewardId, "lamps", rewardId - 0x7C),
            0x7F => (ItemCategory.ExtraRainbowPotion, 3, "sceptres_and_wands", 5),    // Rainbow Crest Super
            0x80 => (ItemCategory.StarShower, 0, "trophies_and_medals", 1),           // Gold Cross
            0x81 => (ItemCategory.ExtraLife, 0, "trophies_and_medals", 2),            // 1UP Rainbow Medal
            0x82 => (ItemCategory.SpecialBonus, rewardId, "trophies_and_medals", 3),  // Roulette Ribbon Star
            0x83 => (ItemCategory.FairyHelper, 0, "sceptres_and_wands", 6),           // Peacock Feather Fairy
            0x84 => (ItemCategory.SecretMirror, 0, "trophies_and_medals", 0),         // Chalice/Trophy
            >= 0x85 and <= 0x8B => (ItemCategory.SpecialBonus, rewardId, "potions_small", rewardId - 0x85),
            >= 0x8C and <= 0x8F => (ItemCategory.SpecialBonus, rewardId, "orbs_and_crests", rewardId - 0x8C),
            0x90 => (ItemCategory.SpecialBonus, rewardId, "orbs_and_crests", 6),
            _ => (ItemCategory.SpecialBonus, rewardId, "orbs_and_crests", rewardId % 10),
        };
    }
}

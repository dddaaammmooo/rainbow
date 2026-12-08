using Microsoft.Xna.Framework;
using RainbowIslands.Core;
using RainbowIslands.Data;
using RainbowIslands.Entities;
using RainbowIslands.Entities.Enemies;
using RainbowIslands.World;

namespace RainbowIslands.Systems;

/// <summary>
/// Manages per-stage runtime state: level layout, enemy/item stream spawning,
/// stage countdown and hurry-up trigger, and secret doors.
/// </summary>
public sealed class StageController
{
    public const float HurryUpBannerStartY = 224f;
    public const float HurryUpBannerEndY = -64f;
    public const float HurryUpBannerRiseSpeedPerTick = 3f;

    public LevelData CurrentLevel { get; private set; } = null!;
    public int StageIndex => CurrentLevel.StageIndex;
    public int IslandIndex => CurrentLevel.IslandIndex;
    public int RoundInIsland => CurrentLevel.RoundInIsland;
    public bool IsSecretRoom => CurrentLevel.IsSecretRoom;

    public int StageTimerTicks { get; private set; }
    public int BannerTimerTicks { get; set; }
    public int ContinueTimerTicks { get; set; }

    public bool HurryUpWarningActive { get; private set; }
    public bool HurryUpTriggered { get; private set; }
    public bool HurryUpBannerRising { get; private set; }
    public float HurryUpBannerY { get; private set; } = HurryUpBannerStartY;
    public bool HurryUpPursuerSpawned { get; set; }

    public bool Stage40DoorSpawned { get; private set; }
    public Rectangle Stage40DoorBounds { get; private set; }

    public bool SecretDoorSpawned { get; private set; }
    public Rectangle SecretDoorBounds { get; private set; }

    public bool SecretTreasureSpawned { get; set; }
    public Rectangle SecretTreasureBounds { get; set; }

    public bool BossClearCrystalSpawned { get; set; }

    private bool[] _enemySpawned = [];
    private bool[] _itemSpawned = [];
    private int _lastEnemyPollScrollShadow;
    private int _lastItemPollScrollShadow;
    private readonly List<(int Index, StageItemSpawnEntry Entry, Rectangle RevealBounds)> _hiddenItemSpots = [];

    public int NextEnemyStreamIndex { get; private set; }
    public int NextItemStreamIndex { get; private set; }

    /// <summary>Initializes the stage controller and loads stage 0.</summary>
    public StageController()
    {
        Load(0, isSecretRoom: false);
    }

    /// <summary>Builds and initializes runtime state for the specified stage or secret room.</summary>
    public void Load(int stageIndex, bool isSecretRoom = false, int difficultyMode = 0)
    {
        int resolvedStage = isSecretRoom
            ? Math.Clamp(stageIndex >= 40 ? stageIndex : 40 + stageIndex, 40, StageData.TotalStages - 1)
            : Math.Clamp(stageIndex, 0, StageData.OrdinaryStageCount - 1);

        CurrentLevel = LevelBuilder.BuildStage(resolvedStage, difficultyMode);
        StageTimerTicks = CurrentLevel.IsSecretRoom
            ? StageData.SecretRoomTimerTicks
            : CurrentLevel.StageTimerTicks;

        HurryUpWarningActive = false;
        HurryUpTriggered = false;
        HurryUpBannerRising = false;
        HurryUpBannerY = HurryUpBannerStartY;
        HurryUpPursuerSpawned = false;

        Stage40DoorSpawned = false;
        Stage40DoorBounds = Rectangle.Empty;

        SecretDoorSpawned = false;
        SecretDoorBounds = Rectangle.Empty;

        SecretTreasureSpawned = false;
        SecretTreasureBounds = Rectangle.Empty;

        BossClearCrystalSpawned = false;

        _enemySpawned = new bool[CurrentLevel.StreamSpawns.Count];
        _itemSpawned = new bool[CurrentLevel.ItemStreamSpawns.Count];
        _lastEnemyPollScrollShadow = 0;
        _lastItemPollScrollShadow = 0;
        _hiddenItemSpots.Clear();
        NextEnemyStreamIndex = 0;
        NextItemStreamIndex = 0;
    }

    /// <summary>
    /// Decrements the stage countdown in active play and advances the rising HURRY UP! banner.
    /// Returns true on the frame Hurry-Up triggers.
    /// </summary>
    public bool TickStageTimer()
    {
        bool justTriggered = false;

        if (!HurryUpTriggered && StageTimerTicks > 0)
        {
            StageTimerTicks--;
            if (StageTimerTicks <= 0xB4)
                HurryUpWarningActive = true;

            if (StageTimerTicks == 0)
            {
                HurryUpTriggered = true;
                HurryUpBannerRising = true;
                HurryUpBannerY = HurryUpBannerStartY;
                justTriggered = true;
            }
        }

        if (HurryUpBannerRising)
        {
            HurryUpBannerY -= HurryUpBannerRiseSpeedPerTick;
            if (HurryUpBannerY <= HurryUpBannerEndY)
            {
                HurryUpBannerY = HurryUpBannerEndY;
                HurryUpBannerRising = false;
            }
        }

        return justTriggered;
    }

    /// <summary>Decrements the 900-tick Secret Room timer and returns true when expired.</summary>
    public bool TickSecretRoomTimer()
    {
        if (StageTimerTicks > 0)
            StageTimerTicks--;
        return StageTimerTicks <= 0;
    }

    /// <summary>
    /// Polls enemy stream entries whose TriggerScrollY has been reached by the camera scroll.
    /// </summary>
    public void PollEnemyStreamSpawns(Camera2D camera, TileMap map, IList<EnemyActor> outputEnemies, bool initialPrepopulate = false)
    {
        var stream = CurrentLevel.StreamSpawns;
        int scrollShadow = camera.ScrollShadow;
        int prevScroll = initialPrepopulate ? 0 : _lastEnemyPollScrollShadow;
        _lastEnemyPollScrollShadow = Math.Max(_lastEnemyPollScrollShadow, scrollShadow);
        int oneBasedIsland = IslandIndex + 1;

        for (int i = 0; i < stream.Count; i++)
        {
            if (_enemySpawned[i])
                continue;

            StageSpawnEntry entry = stream[i];
            if (initialPrepopulate)
            {
                if (entry.TriggerScrollY > scrollShadow)
                    continue;
            }
            else
            {
                // Spawn if TriggerScrollY is within [prevScroll - 8 .. scrollShadow] so multi-pixel / teleport climbs never skip bins
                if (entry.TriggerScrollY > scrollShadow || entry.TriggerScrollY < prevScroll - 8)
                    continue;
            }

            _enemySpawned[i] = true;
            while (NextEnemyStreamIndex < _enemySpawned.Length && _enemySpawned[NextEnemyStreamIndex])
                NextEnemyStreamIndex++;

            EnemyGroupBinding? binding = StageStreamData.GetEnemyBinding(oneBasedIsland, entry.GroupId)
                ?? StageStreamData.GetEnemyBinding(10, entry.GroupId);
            var (actorW, _) = binding is { } b
                ? EnemyFactory.GetSpriteDimensions(b.SpriteKey)
                : (32, 32);

            // Spawn 4 px above the platform surface so the actor drops onto it and faces the player on landing.
            float spawnX = entry.X - actorW * 0.5f;
            float spawnY = (camera.StartCameraBottomY - TileMap.ScreenHeight)
                + (Camera2D.InitialScrollShadow - entry.TriggerScrollY - 20);

            EnemyActor actor = EnemyFactory.CreateFromBinding(
                oneBasedIsland,
                entry.GroupId,
                new Vector2(spawnX, spawnY),
                entry.FacingRight);
            outputEnemies.Add(actor);
        }
    }

    /// <summary>
    /// Polls item stream spawns and reveals hidden rainbow-reveal spots within the active 32-pixel scroll bin.
    /// </summary>
    public void PollItemStreamSpawns(
        Camera2D camera,
        TileMap map,
        IRainbowField rainbows,
        IList<Collectible> outputCollectibles,
        RewardSystem? rewards = null,
        bool initialPrepopulate = false)
    {
        var items = CurrentLevel.ItemStreamSpawns;
        int scrollShadow = camera.ScrollShadow;
        int prevScroll = initialPrepopulate ? 0 : _lastItemPollScrollShadow;
        _lastItemPollScrollShadow = Math.Max(_lastItemPollScrollShadow, scrollShadow);

        for (int i = 0; i < items.Count; i++)
        {
            if (_itemSpawned[i])
                continue;

            StageItemSpawnEntry entry = items[i];
            if (initialPrepopulate)
            {
                if (entry.TriggerScrollY > scrollShadow)
                    continue;
                if (!entry.RequiresRainbowReveal && CountActiveStageItems(outputCollectibles) >= 10)
                    continue;
            }
            else
            {
                if (entry.TriggerScrollY > scrollShadow || entry.TriggerScrollY < prevScroll - 8)
                    continue;
                if (!entry.RequiresRainbowReveal && CountActiveStageItems(outputCollectibles) >= 10)
                    continue;
            }

            _itemSpawned[i] = true;
            while (NextItemStreamIndex < _itemSpawned.Length && _itemSpawned[NextItemStreamIndex])
                NextItemStreamIndex++;

            // entry.X is horizontal center (top-left = entry.X - 8)
            // worldTopY = (StartCameraBottomY - 224) + (376 - entry.TriggerScrollY - 24) = StartCameraBottomY + 128 - entry.TriggerScrollY.
            float spawnX = entry.X - 8f;
            float spawnY = (camera.StartCameraBottomY - TileMap.ScreenHeight)
                + (Camera2D.InitialScrollShadow - entry.TriggerScrollY - 24);

            if (entry.RequiresRainbowReveal)
            {
                _hiddenItemSpots.Add((i, entry, new Rectangle((int)spawnX - 4, (int)spawnY - 4, 24, 24)));
            }
            else
            {
                var item = Collectible.CreateFromRewardId(new Vector2(spawnX, spawnY), entry.ItemId);
                item.AlignToScrollShadow(map, scrollShadow);
                item.SnapToStreamRest();
                outputCollectibles.Add(item);
            }
        }

        // Hidden rainbow-reveal pickups are blocked while 10 active stage pickups already exist.
        for (int h = _hiddenItemSpots.Count - 1; h >= 0; h--)
        {
            if (CountActiveStageItems(outputCollectibles) >= 10)
                break;

            var (_, entry, rect) = _hiddenItemSpots[h];
            if (rainbows.IntersectsFormingRainbow(rect))
            {
                int rewardId = ResolveHiddenItemRewardId(entry, rewards);
                var item = Collectible.CreateFromRewardId(new Vector2(rect.X + 4, rect.Y + 4), rewardId);
                item.AlignToScrollShadow(map, scrollShadow);
                outputCollectibles.Add(item);
                _hiddenItemSpots.RemoveAt(h);
            }
        }
    }

    /// <summary>Resolves the reward ID for a hidden rainbow-reveal item based on its flags and current stage.</summary>
    private int ResolveHiddenItemRewardId(StageItemSpawnEntry entry, RewardSystem? rewards)
    {
        // Flags bit 2 (0x04) selects a special stage or cycle reward ID.
        if ((entry.Flags & 0x04) != 0)
        {
            if ((rewards?.HasSpecialHelperField ?? false) || StageIndex == 39)
                return 0x50;
            if ((StageIndex & 0x1C) == 0x1C)
                return 0x35;
            if (StageIndex == 35)
                return 0x3C;
            return rewards is not null ? rewards.AdvanceRewardCycle() : 1;
        }

        if ((entry.Flags & 0x08) != 0 || entry.ItemId == 0)
            return rewards is not null ? rewards.AdvanceRewardCycle() : 1;

        return entry.ItemId;
    }

    /// <summary>Counts active non-diamond stage collectibles toward the 10-item screen cap.</summary>
    private static int CountActiveStageItems(IList<Collectible> collectibles)
    {
        int count = 0;
        for (int i = 0; i < collectibles.Count; i++)
        {
            Collectible c = collectibles[i];
            if (!c.IsCollected && !c.IsExpired && c.Category != ItemCategory.SmallDiamond)
                count++;
        }
        return count;
    }

    /// <summary>Spawns the Stage 40 goal door near the top of the current camera view if not already spawned.</summary>
    public void SpawnStage40Door(int cameraTopY)
    {
        if (Stage40DoorSpawned)
            return;

        Stage40DoorSpawned = true;
        Stage40DoorBounds = new Rectangle(144, Math.Max(8, cameraTopY + 16), 32, 32);
    }

    /// <summary>Spawns the unlocked secret room door near the top of the current camera view if not already spawned.</summary>
    public void SpawnSecretDoor(int cameraTopY)
    {
        if (SecretDoorSpawned)
            return;

        SecretDoorSpawned = true;
        SecretDoorBounds = new Rectangle(144, Math.Max(8, cameraTopY + 32), 32, 32);
    }
}

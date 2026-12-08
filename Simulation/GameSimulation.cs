using Microsoft.Xna.Framework;
using RainbowIslands.Core;
using RainbowIslands.Data;
using RainbowIslands.Entities;
using RainbowIslands.Entities.Bosses;
using RainbowIslands.Entities.Enemies;
using RainbowIslands.Systems;
using RainbowIslands.World;

namespace RainbowIslands.Simulation;

/// <summary>
/// Headless 60 Hz game simulation coordinating stage flow, player, rainbows,
/// enemies, bosses, collectibles, rising water, and rewards without GPU or input dependencies.
/// </summary>
public sealed class GameSimulation : ICombatEventSink
{
    private const int PopupLifetimeTicks = 40; // 40 ticks rising at -1 px/tick

    private readonly GameStateMachine _stateMachine;
    private readonly StageController _stageController;

    private readonly List<EnemyActor> _enemies = [];
    private readonly List<IEnemyTarget> _enemyTargets = [];
    private readonly List<EnemyActor> _pendingSubEnemies = [];
    private readonly List<EnemyProjectile> _projectiles = [];
    private readonly List<EnemyProjectile> _pendingProjectiles = [];
    private readonly List<Collectible> _collectibles = [];
    private readonly List<ScorePopupEvent> _activePopups = [];
    private readonly List<int> _popupTtls = [];

    private bool _bossStageClearedByCrystal;
    private bool _secretRoomCompleted;

    public GameFlowMode Mode => _stateMachine.Mode;
    public int ActivePlayerIndex => Rewards.ActivePlayerBankIndex;
    public bool TwoPlayerMode => _stateMachine.TwoPlayerMode;
    public int Credits => _stateMachine.Credits;
    public int[] PlayerStageIndices => _stateMachine.PlayerStageIndices;

    public int StageIndex => _stageController.StageIndex;
    public int IslandIndex => _stageController.IslandIndex;
    public int RoundInIsland => _stageController.RoundInIsland;
    public bool IsSecretRoom => _stageController.IsSecretRoom;
    public long FrameCount { get; private set; }

    public Player Player { get; }
    public RewardSystem Rewards { get; }
    public TileMap CurrentMap => _stageController.CurrentLevel.Map;
    public LevelData CurrentLevel => _stageController.CurrentLevel;
    public Camera2D Camera { get; }
    public RisingWaterState Water { get; }
    public RainbowSystem Rainbows { get; }

    public IReadOnlyList<EnemyActor> Enemies => _enemies;
    public IReadOnlyList<EnemyProjectile> Projectiles => _projectiles;
    public IReadOnlyList<Collectible> Collectibles => _collectibles;
    public BossActor? ActiveBoss { get; private set; }
    public IReadOnlyList<ScorePopupEvent> ActivePopups => _activePopups;

    public int BannerTimerTicks => _stageController.BannerTimerTicks;
    public int StageTimerTicks => _stageController.StageTimerTicks;
    public int ContinueTimerTicks => _stageController.ContinueTimerTicks;
    public float HurryUpBannerY => _stageController.HurryUpBannerY;
    public bool HurryUpTriggered => _stageController.HurryUpTriggered;
    public bool HurryUpBannerRising => _stageController.HurryUpBannerRising;

    public bool Stage40DoorSpawned => _stageController.Stage40DoorSpawned;
    public Rectangle Stage40DoorBounds => _stageController.Stage40DoorBounds;
    public bool SecretDoorSpawned => _stageController.SecretDoorSpawned;
    public Rectangle SecretDoorBounds => _stageController.SecretDoorBounds;
    public bool SecretTreasureSpawned => _stageController.SecretTreasureSpawned;
    public Rectangle SecretTreasureBounds => _stageController.SecretTreasureBounds;

    public bool FreePlay
    {
        get => _stateMachine.FreePlay;
        set => _stateMachine.FreePlay = value;
    }

    public int LastRoundClearBonus { get; private set; }
    public bool LastRoundClearOneUp { get; private set; }

    public ArcadeRng Rng { get; }
    public GameStateMachine StateMachine => _stateMachine;
    public StageController StageController => _stageController;

    /// <summary>
    /// Initializes a new headless game simulation with the specified flow mode, starting stage, and RNG seed.
    /// </summary>
    public GameSimulation(
        bool freePlay = true,
        int initialStageIndex = 0,
        GameFlowMode initialMode = GameFlowMode.ActivePlay,
        int rngSeed = 0x5249424F)
    {
        Rng = new ArcadeRng(unchecked((uint)rngSeed));
        Rewards = new RewardSystem();
        Rewards.ResetForNewGame(1);

        _stateMachine = new GameStateMachine(freePlay, initialMode, initialStageIndex);
        _stageController = new StageController();

        Camera = new Camera2D(TileMap.ScreenWidth, TileMap.ScreenHeight);
        Water = new RisingWaterState();
        Rainbows = new RainbowSystem();
        Player = new Player(Vector2.Zero);

        if (initialMode is GameFlowMode.Boot or GameFlowMode.TitleAndAttract)
        {
            LoadStageInternal(_stateMachine.AttractStageIndex, isSecretRoom: false, grantSpawnInvulnerability: false, preserveMode: true);
        }
        else if (initialMode == GameFlowMode.SecretRoom || initialStageIndex >= 40)
        {
            int secretStage = initialStageIndex >= 40 ? initialStageIndex : 40 + Math.Clamp(initialStageIndex, 0, 9);
            LoadStageInternal(secretStage, isSecretRoom: true, grantSpawnInvulnerability: false, preserveMode: true);
        }
        else
        {
            LoadStageInternal(initialStageIndex, isSecretRoom: false, grantSpawnInvulnerability: false, preserveMode: true);
            if (initialMode == GameFlowMode.BossFight)
                ForceTriggerBossFight();
        }

        SyncModeTimers();
    }

    /// <summary>
    /// Starts a fresh 1-player or 2-player game from the given stage index.
    /// </summary>
    public void StartNewGame(int playerCount = 1, int startStageIndex = 0)
    {
        _stateMachine.BeginNewGame(playerCount, startStageIndex, Rewards, enterIntroFlow: true);
        LastRoundClearBonus = 0;
        LastRoundClearOneUp = false;
        LoadStageInternal(startStageIndex, isSecretRoom: false, grantSpawnInvulnerability: false, preserveMode: true);
        SyncModeTimers();
    }

    /// <summary>
    /// Directly loads a stage or secret room and switches the flow mode to match.
    /// </summary>
    public void LoadStage(int stageIndex, bool isSecretRoom = false)
    {
        LoadStageInternal(stageIndex, isSecretRoom, grantSpawnInvulnerability: false, preserveMode: false);
    }

    /// <summary>
    /// Enters the secret room associated with islandIndex.
    /// </summary>
    public void TriggerSecretRoom(int islandIndex)
    {
        int clampedIsland = Math.Clamp(islandIndex, 0, 9);
        _stateMachine.EnterSecretRoom(clampedIsland);
        LoadStageInternal(40 + clampedIsland, isSecretRoom: true, grantSpawnInvulnerability: false, preserveMode: true);
        SyncModeTimers();
    }

    /// <summary>
    /// Immediately transitions the current stage into its boss fight state.
    /// </summary>
    public void ForceTriggerBossFight()
    {
        EnterBossFightState();
    }

    /// <summary>
    /// Advances the entire simulation by one 60 Hz frame using the provided input snapshot.
    /// </summary>
    public void StepFrame(in InputSnapshot input)
    {
        FrameCount++;

        if (input.CoinPressed)
            _stateMachine.AddCoin();

        switch (Mode)
        {
            case GameFlowMode.Boot:
                StepBootMode(in input);
                break;

            case GameFlowMode.TitleAndAttract:
                StepTitleAndAttractMode(in input);
                break;

            case GameFlowMode.IslandIntroMap:
                if (_stateMachine.TickIslandIntro())
                    SyncModeTimers();
                else
                    SyncModeTimers();
                break;

            case GameFlowMode.RoundIntroBanner:
                // Actors drop onto platforms and walk during the final 22 ticks of RoundIntroBanner.
                if (_stateMachine.ModeTimerTicks <= 22)
                    TickEnemiesAndProjectiles();
                _stateMachine.TickRoundIntro();
                SyncModeTimers();
                break;

            case GameFlowMode.ActivePlay:
            case GameFlowMode.BossFight:
            case GameFlowMode.SecretRoom:
                StepGameplayFrame(in input);
                break;

            case GameFlowMode.StageClearBanner:
                if (_stateMachine.TickStageClearBanner())
                {
                    LastRoundClearBonus = Rewards.ComputeStageClearDiamondBonus(out bool oneUp);
                    LastRoundClearOneUp = oneUp;
                }
                SyncModeTimers();
                break;

            case GameFlowMode.RoundClearBonus:
                if (_stateMachine.TickRoundClearBonus())
                    CompleteRoundClearBonus();
                SyncModeTimers();
                break;

            case GameFlowMode.ContinuePrompt:
                StepContinuePromptMode(in input);
                break;

            case GameFlowMode.GameOver:
                if (_stateMachine.TickGameOver())
                    LoadStageInternal(_stateMachine.AttractStageIndex, isSecretRoom: false, grantSpawnInvulnerability: false, preserveMode: true);
                SyncModeTimers();
                break;

            case GameFlowMode.NormalEnding:
            case GameFlowMode.TrueEnding:
                if (input.Start1Pressed && _stateMachine.TryConsumeStartCredits(1))
                    StartNewGame(1, 0);
                else if (input.Start2Pressed && _stateMachine.TryConsumeStartCredits(2))
                    StartNewGame(2, 0);
                SyncModeTimers();
                break;
        }
    }

    /// <summary>
    /// Handles start-button checks and boot timer countdown before entering attract mode.
    /// </summary>
    private void StepBootMode(in InputSnapshot input)
    {
        if (TryHandleStartButtons(in input))
            return;

        if (_stateMachine.TickBoot())
            LoadStageInternal(_stateMachine.AttractStageIndex, isSecretRoom: false, grantSpawnInvulnerability: false, preserveMode: true);

        SyncModeTimers();
    }

    /// <summary>
    /// Handles start-button checks, attract-stage rotation, and deterministic demo playback.
    /// </summary>
    private void StepTitleAndAttractMode(in InputSnapshot input)
    {
        if (TryHandleStartButtons(in input))
            return;

        bool rotated = _stateMachine.TickAttract(out InputSnapshot attractInput, playerDied: !Player.IsAlive);
        if (rotated)
        {
            LoadStageInternal(_stateMachine.AttractStageIndex, isSecretRoom: false, grantSpawnInvulnerability: false, preserveMode: true);
            SyncModeTimers();
            return;
        }

        // Run deterministic attract-mode gameplay preview without mutating real player game state
        StepAttractGameplay(in attractInput);
        SyncModeTimers();
    }

    /// <summary>
    /// Starts a 1P or 2P game if a start button was pressed and sufficient credits are available.
    /// </summary>
    private bool TryHandleStartButtons(in InputSnapshot input)
    {
        if (input.Start1Pressed && _stateMachine.TryConsumeStartCredits(1))
        {
            StartNewGame(1, 0);
            return true;
        }

        if (input.Start2Pressed && _stateMachine.TryConsumeStartCredits(2))
        {
            StartNewGame(2, 0);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Steps player, camera, rainbows, and enemies during the title attract-mode preview.
    /// </summary>
    private void StepAttractGameplay(in InputSnapshot attractInput)
    {
        Player.Tick(in attractInput, CurrentMap, Rainbows, Rewards, this);
        Camera.FollowPlayerScroll(Player.Position.Y, CurrentMap.PixelHeight);

        SyncEnemyTargets();
        Rainbows.Tick(CurrentMap, Player, _enemyTargets, this);

        _stageController.PollEnemyStreamSpawns(Camera, CurrentMap, _enemies);
        FlushPendingSpawns();
        TickEnemiesAndProjectiles();
        TickCollectiblesAndPopups(allowPickups: false);
    }

    /// <summary>
    /// Processes continue input or counts down the continue timer until timeout.
    /// </summary>
    private void StepContinuePromptMode(in InputSnapshot input)
    {
        if (input.ContinuePressed || input.Start1Pressed || input.Start2Pressed)
        {
            if (_stateMachine.TryAcceptContinue(Rewards, out int resumeStage))
            {
                LoadStageInternal(resumeStage, isSecretRoom: false, grantSpawnInvulnerability: true, preserveMode: true);
                SyncModeTimers();
                return;
            }
        }

        if (_stateMachine.TickContinueTimer())
        {
            DeathResolution timeoutResolution = _stateMachine.HandleContinueTimeout(Rewards);
            if (timeoutResolution.Kind == DeathResolutionKind.SwapToOtherPlayer)
                LoadStageInternal(timeoutResolution.StageIndex, isSecretRoom: false, grantSpawnInvulnerability: true, preserveMode: true);
        }

        SyncModeTimers();
    }

    /// <summary>
    /// Advances active gameplay by one fixed 60 Hz simulation tick.
    /// </summary>
    private void StepGameplayFrame(in InputSnapshot input)
    {
        // Advance stage timer and trigger hurry-up water when it expires.
        bool secretTimerExpired = false;
        if (Mode == GameFlowMode.ActivePlay)
        {
            if (_stageController.TickStageTimer())
            {
                Water.Arm(Camera.CameraBottomY);
                SpawnHurryUpPursuer();
            }
        }
        else if (Mode == GameFlowMode.SecretRoom)
        {
            secretTimerExpired = _stageController.TickSecretRoomTimer();
        }

        // Update player, camera scroll, star shower, and fairy helper.
        bool starScreenClear = Rewards.ConsumeStarScreenClearRequest();
        Rewards.Tick();
        Player.Tick(in input, CurrentMap, Rainbows, Rewards, this);
        Camera.FollowPlayerScroll(Player.Position.Y, CurrentMap.PixelHeight);
        if (!Water.IsArmed)
            Water.Reset(Camera.CameraBottomY);

        if (starScreenClear)
            ExecuteStarShowerClear();

        if (Player.IsAlive && Player.FairyActive)
            ProcessFairyHelperHits();

        // Update rainbows, sideways wave, and hidden item reveals.
        SyncEnemyTargets();
        Rainbows.Tick(CurrentMap, Player, _enemyTargets, this);

        if (Player.IsAlive && Player.SidewaysWaveActive)
            ProcessSidewaysWaveEnemyHits();

        // Item streams are disabled in secret rooms.
        if (Mode == GameFlowMode.ActivePlay)
            _stageController.PollItemStreamSpawns(Camera, CurrentMap, Rainbows, _collectibles, Rewards);

        // Spawn enemies from stream, tick enemies/projectiles, and check player contact.
        if (Mode == GameFlowMode.ActivePlay)
            _stageController.PollEnemyStreamSpawns(Camera, CurrentMap, _enemies);

        FlushPendingSpawns();
        TickEnemiesAndProjectiles();
        CheckPlayerEnemyAndProjectileContacts();

        // Update boss during boss fights.
        if (Mode == GameFlowMode.BossFight && ActiveBoss is not null)
        {
            bool sidewaysWaveHitBoss = Player.IsAlive &&
                Player.SidewaysWaveActive &&
                (Player.SidewaysWaveLeftBounds.Intersects(ActiveBoss.Bounds) ||
                 Player.SidewaysWaveRightBounds.Intersects(ActiveBoss.Bounds));

            ActiveBoss.Tick(CurrentMap, Rainbows, Player, this, sidewaysWaveHitBoss);
            FlushPendingSpawns();

            if (ActiveBoss.ShouldHurtPlayer(Player))
                Player.Kill();

            if (ActiveBoss.DropClearItemRequested && !_stageController.BossClearCrystalSpawned)
                SpawnBossClearCrystal();
        }

        // Update collectibles, pending rewards, and score popups.
        TickCollectiblesAndPopups(allowPickups: Player.IsAlive);
        CheckAndSpawnPendingReward();

        // Update rising water and check for drowning.
        if (Mode == GameFlowMode.ActivePlay)
        {
            Water.Tick();
            if (Player.IsAlive && Water.IsSubmerged(Player.Bounds.Bottom, Player.IsInvulnerable))
                Player.Kill();
        }

        // Resolve end-of-tick state transitions (death takes priority over stage clear).
        if (!Player.IsAlive)
        {
            HandlePlayerDeathArbitration();
            SyncModeTimers();
            return;
        }

        EvaluateGoalAndStageProgression(secretTimerExpired);
        SyncModeTimers();
    }

    /// <summary>
    /// Spawns the indestructible hurry-up pursuer once the stage timer expires.
    /// </summary>
    private void SpawnHurryUpPursuer()
    {
        if (_stageController.HurryUpPursuerSpawned)
            return;

        _stageController.HurryUpPursuerSpawned = true;
        bool spawnFromRight = Player.Position.X < TileMap.ScreenWidth * 0.5f;
        float spawnX = spawnFromRight ? TileMap.ScreenWidth - 32f : 16f;
        float spawnY = Math.Max(16f, Camera.CameraTopY + 24f);
        string spriteKey = (IslandIndex % 2 == 0) ? "monster_ghost" : "monster_skeleton";

        EnemyActor pursuer = EnemyFactory.CreateHurryUpPursuer(
            new Vector2(spawnX, spawnY),
            facingRight: !spawnFromRight,
            spriteKey: spriteKey);
        _enemies.Add(pursuer);
    }

    /// <summary>
    /// Strikes all destructible on-screen enemies when a star shower screen clear triggers.
    /// </summary>
    private void ExecuteStarShowerClear()
    {
        for (int i = 0; i < _enemies.Count; i++)
        {
            EnemyActor enemy = _enemies[i];
            if (!enemy.IsAlive || enemy.IsIndestructible)
                continue;

            enemy.OnHitByFormingRainbow();
            enemy.FlushPendingEvents(this);
        }
    }

    /// <summary>
    /// Checks collisions between the player's orbiting fairy helper and live enemies.
    /// </summary>
    private void ProcessFairyHelperHits()
    {
        Rectangle fairyRect = new(
            (int)MathF.Round(Player.FairyPosition.X),
            (int)MathF.Round(Player.FairyPosition.Y),
            16,
            16);

        for (int i = 0; i < _enemies.Count; i++)
        {
            EnemyActor enemy = _enemies[i];
            if (!enemy.IsAlive || enemy.IsIndestructible)
                continue;

            if (fairyRect.Intersects(enemy.Bounds))
            {
                enemy.OnHitByFormingRainbow();
                enemy.FlushPendingEvents(this);
            }
        }
    }

    /// <summary>
    /// Checks collisions between the player's twin sideways waves and live enemies.
    /// </summary>
    private void ProcessSidewaysWaveEnemyHits()
    {
        Rectangle left = Player.SidewaysWaveLeftBounds;
        Rectangle right = Player.SidewaysWaveRightBounds;

        for (int i = 0; i < _enemies.Count; i++)
        {
            EnemyActor enemy = _enemies[i];
            if (!enemy.IsAlive || enemy.IsIndestructible)
                continue;

            if (left.Intersects(enemy.Bounds) || right.Intersects(enemy.Bounds))
            {
                enemy.OnHitByFormingRainbow();
                enemy.FlushPendingEvents(this);
            }
        }
    }

    /// <summary>
    /// Rebuilds the read-only enemy target list passed to the rainbow system each tick.
    /// </summary>
    private void SyncEnemyTargets()
    {
        _enemyTargets.Clear();
        for (int i = 0; i < _enemies.Count; i++)
            _enemyTargets.Add(_enemies[i]);
    }

    /// <summary>
    /// Moves queued sub-enemies and projectiles into the active simulation lists.
    /// </summary>
    private void FlushPendingSpawns()
    {
        if (_pendingSubEnemies.Count > 0)
        {
            _enemies.AddRange(_pendingSubEnemies);
            _pendingSubEnemies.Clear();
        }

        if (_pendingProjectiles.Count > 0)
        {
            _projectiles.AddRange(_pendingProjectiles);
            _pendingProjectiles.Clear();
        }
    }

    /// <summary>
    /// Ticks all active enemies and projectiles and removes any that are no longer alive.
    /// </summary>
    private void TickEnemiesAndProjectiles()
    {
        for (int i = 0; i < _enemies.Count; i++)
        {
            EnemyActor enemy = _enemies[i];
            if (enemy.IsAlive)
                enemy.Tick(CurrentMap, Rainbows, Player, this);
            enemy.FlushPendingEvents(this);
        }

        FlushPendingSpawns();

        for (int i = _enemies.Count - 1; i >= 0; i--)
        {
            if (!_enemies[i].IsAlive)
                _enemies.RemoveAt(i);
        }

        for (int i = 0; i < _projectiles.Count; i++)
        {
            EnemyProjectile proj = _projectiles[i];
            if (proj.IsAlive)
                proj.Tick(CurrentMap, Rainbows, Player);
        }

        for (int i = _projectiles.Count - 1; i >= 0; i--)
        {
            if (!_projectiles[i].IsAlive)
                _projectiles.RemoveAt(i);
        }
    }

    /// <summary>
    /// Kills the player if they touch a live, untrapped enemy or an active enemy projectile.
    /// </summary>
    private void CheckPlayerEnemyAndProjectileContacts()
    {
        if (!Player.IsAlive || Player.IsInvulnerable)
            return;

        Rectangle pBounds = Player.Bounds;

        for (int i = 0; i < _enemies.Count; i++)
        {
            EnemyActor enemy = _enemies[i];
            if (!enemy.IsAlive || enemy.IsTrapped)
                continue;

            if (pBounds.Intersects(enemy.Bounds))
            {
                Player.Kill();
                return;
            }
        }

        for (int i = 0; i < _projectiles.Count; i++)
        {
            EnemyProjectile proj = _projectiles[i];
            if (!proj.IsAlive)
                continue;

            if (pBounds.Intersects(proj.Bounds))
            {
                proj.IsAlive = false;
                Player.Kill();
                return;
            }
        }
    }

    /// <summary>
    /// Spawns the giant clear crystal at the top of the arena after a boss is defeated.
    /// </summary>
    private void SpawnBossClearCrystal()
    {
        _stageController.BossClearCrystalSpawned = true;
        Vector2 spawnPos = new(TileMap.ScreenWidth * 0.5f - 8f, Math.Max(8f, Camera.CameraTopY + 8f));
        var crystal = Collectible.CreateFromRewardId(spawnPos, 0x6A, lifetimeTicks: 0);
        crystal.Velocity = new Vector2(0f, 1.5f);
        _collectibles.Add(crystal);
    }

    /// <summary>
    /// Updates collectible physics, player pickups, and rising score popup lifetimes.
    /// </summary>
    private void TickCollectiblesAndPopups(bool allowPickups)
    {
        Rectangle playerBounds = Player.Bounds;
        float bossFloorLimitY = Camera.CameraTopY + 184f;

        for (int i = _collectibles.Count - 1; i >= 0; i--)
        {
            Collectible item = _collectibles[i];
            item.Tick(CurrentMap);

            if (Mode == GameFlowMode.BossFight &&
                item.Category == ItemCategory.BigDiamond &&
                item.Position.Y > bossFloorLimitY)
            {
                item.Position = new Vector2(item.Position.X, bossFloorLimitY);
                item.Velocity = Vector2.Zero;
            }

            if (Mode == GameFlowMode.SecretRoom && item.Category == ItemCategory.SecretMirror)
                _stageController.SecretTreasureBounds = item.Bounds;

            if (allowPickups && !item.IsCollected && !item.IsExpired && playerBounds.Intersects(item.Bounds))
            {
                item.Collect(Rewards, Player, this);

                if (Mode == GameFlowMode.BossFight && item.Category == ItemCategory.BigDiamond)
                    _bossStageClearedByCrystal = true;

                if (Mode == GameFlowMode.SecretRoom && item.Category == ItemCategory.SecretMirror)
                {
                    if (IslandIndex == 4 && Rewards.SavedStageByte == 0)
                        Rewards.SavedStageByte = 24;
                    _secretRoomCompleted = true;
                }
            }

            if (item.IsCollected || item.IsExpired)
                _collectibles.RemoveAt(i);
        }

        for (int i = _popupTtls.Count - 1; i >= 0; i--)
        {
            _popupTtls[i]--;
            if (_popupTtls[i] <= 0)
            {
                _popupTtls.RemoveAt(i);
                _activePopups.RemoveAt(i);
            }
            else
            {
                ScorePopupEvent p = _activePopups[i];
                _activePopups[i] = p with { WorldPosition = new Vector2(p.WorldPosition.X, p.WorldPosition.Y - 1f) };
            }
        }
    }

    /// <summary>
    /// Spawns any pending milestone or diamond-order reward item near the top of the camera view.
    /// </summary>
    private void CheckAndSpawnPendingReward()
    {
        byte pendingId = Rewards.EvaluatePendingReward(StageIndex);
        if (pendingId == 0)
            return;

        Vector2 spawnPos = new(
            Math.Clamp(Player.Position.X, 16f, TileMap.ScreenWidth - 32f),
            Math.Max(16f, Camera.CameraTopY + 24f));
        var rewardItem = Collectible.CreateFromRewardId(spawnPos, pendingId);
        rewardItem.AlignToScrollShadow(CurrentMap, Camera.ScrollShadow);
        _collectibles.Add(rewardItem);
        Rewards.ClearPendingReward();
    }

    /// <summary>
    /// Resolves respawn, player swap, continue prompt, or game over after the player dies.
    /// </summary>
    private void HandlePlayerDeathArbitration()
    {
        DeathResolution resolution = _stateMachine.HandlePlayerDeath(Rewards);
        switch (resolution.Kind)
        {
            case DeathResolutionKind.RespawnSamePlayer:
            case DeathResolutionKind.SwapToOtherPlayer:
                LoadStageInternal(resolution.StageIndex, isSecretRoom: false, grantSpawnInvulnerability: true, preserveMode: true);
                break;

            case DeathResolutionKind.EnterContinuePrompt:
            case DeathResolutionKind.EnterGameOver:
                break;
        }
    }

    /// <summary>
    /// Evaluates secret room completion, boss clear crystals, secret/Stage 40 doors, and goal height.
    /// </summary>
    private void EvaluateGoalAndStageProgression(bool secretTimerExpired)
    {
        if (Mode == GameFlowMode.SecretRoom)
        {
            bool touchedTreasure = _stageController.SecretTreasureSpawned &&
                                   Player.Bounds.Intersects(_stageController.SecretTreasureBounds);
            if (_secretRoomCompleted || touchedTreasure || secretTimerExpired)
            {
                StageAdvanceResolution res = _stateMachine.CompleteSecretRoom(IslandIndex, Rewards);
                ApplyStageAdvanceResolution(res);
            }
            return;
        }

        if (Mode == GameFlowMode.BossFight)
        {
            if (_bossStageClearedByCrystal)
            {
                // Clearing a boss round advances to the next island or ending.
                Rewards.ActiveBank.SecretDoorUnlocked = false;
                Player.SetStageClearState();
                _stateMachine.EnterStageClearBanner(wasBossFight: true);
            }
            return;
        }

        // Compare climbed height minus player screen Y against the stage goal boundary.
        float playerScreenY = Player.Position.Y - Camera.CameraTopY;
        float romProgressHeight = Camera.ScrollShadow - playerScreenY;

        if (Rewards.SecretDoorUnlocked &&
            !_stageController.SecretDoorSpawned &&
            RoundInIsland < 3 &&
            romProgressHeight >= Math.Max(0, CurrentLevel.BoundaryHeightPx - 32))
        {
            _stageController.SpawnSecretDoor(Camera.CameraTopY);
        }

        if (_stageController.SecretDoorSpawned && Player.Bounds.Intersects(_stageController.SecretDoorBounds))
        {
            Player.SetStageClearState();
            _stateMachine.EnterStageClearBanner(wasBossFight: false);
            return;
        }

        if (_stageController.Stage40DoorSpawned &&
            !Rewards.HasClearedStage40Door &&
            Player.Bounds.Intersects(_stageController.Stage40DoorBounds))
        {
            Rewards.HasClearedStage40Door = true;
            EnterBossFightState();
            return;
        }

        bool reachedGoal = romProgressHeight >= CurrentLevel.BoundaryHeightPx;
        if (!reachedGoal)
            return;

        if (RoundInIsland == 3)
        {
            if (StageIndex == 39 && !Rewards.HasClearedStage40Door)
            {
                _stageController.SpawnStage40Door(Camera.CameraTopY);
                return;
            }

            EnterBossFightState();
            return;
        }

        Player.SetStageClearState();
        _stateMachine.EnterStageClearBanner(wasBossFight: false);
    }

    /// <summary>
    /// Advances to a secret room or the next stage after the round-clear bonus tally finishes.
    /// </summary>
    private void CompleteRoundClearBonus()
    {
        if (!_stateMachine.LastClearWasBoss && Rewards.SecretDoorUnlocked)
        {
            TriggerSecretRoom(IslandIndex);
            return;
        }

        StageAdvanceResolution res = _stateMachine.ResolveAfterRoundClear(
            StageIndex,
            Rewards,
            _stateMachine.LastClearWasBoss);
        ApplyStageAdvanceResolution(res);
    }

    /// <summary>
    /// Loads the next stage indicated by res unless an ending mode was reached.
    /// </summary>
    private void ApplyStageAdvanceResolution(StageAdvanceResolution res)
    {
        if (res.NextMode is GameFlowMode.NormalEnding or GameFlowMode.TrueEnding)
            return;

        LoadStageInternal(res.NextStageIndex, isSecretRoom: false, grantSpawnInvulnerability: false, preserveMode: true);
    }

    /// <summary>
    /// Clears normal stage entities, clamps the player into the boss arena, and enters boss fight mode.
    /// </summary>
    private void EnterBossFightState()
    {
        _stateMachine.EnterBossFight();
        _enemies.Clear();
        _pendingSubEnemies.Clear();
        _projectiles.Clear();
        _pendingProjectiles.Clear();
        _bossStageClearedByCrystal = false;
        _stageController.BossClearCrystalSpawned = false;

        // Ensure camera sits inside valid arena and player is within visible arena bounds
        if (Player.Position.Y < Camera.CameraTopY + 16f || Player.Position.Y > Camera.CameraBottomY - 16f)
        {
            float clampedY = Math.Clamp(Player.Position.Y, Camera.CameraTopY + 24f, Camera.CameraBottomY - 32f);
            Player.Position = new Vector2(Player.Position.X, clampedY);
        }

        ActiveBoss = null;
        SyncModeTimers();
    }

    /// <summary>
    /// Loads stage geometry, resets all runtime entities and pools, and pre-populates initial streams.
    /// </summary>
    private void LoadStageInternal(
        int stageIndex,
        bool isSecretRoom,
        bool grantSpawnInvulnerability,
        bool preserveMode)
    {
        bool resolvedSecret = isSecretRoom || stageIndex >= 40;
        _stageController.Load(stageIndex, resolvedSecret);

        if (!preserveMode)
        {
            GameFlowMode nextMode = resolvedSecret ? GameFlowMode.SecretRoom : GameFlowMode.ActivePlay;
            _stateMachine.EnterModeDirect(nextMode, _stageController.StageIndex);
        }

        Rewards.OnStageStart(clearDiamonds: true);
        Rainbows.Reset();
        _enemies.Clear();
        _enemyTargets.Clear();
        _pendingSubEnemies.Clear();
        _projectiles.Clear();
        _pendingProjectiles.Clear();
        _collectibles.Clear();
        _activePopups.Clear();
        _popupTtls.Clear();
        ActiveBoss = null;
        _bossStageClearedByCrystal = false;
        _secretRoomCompleted = false;

        Camera.ResetForStage(CurrentMap.PixelHeight, CurrentLevel.IsSecretRoom);
        Water.Reset(Camera.CameraBottomY);
        Player.ResetForStage(CurrentLevel.PlayerSpawn, Rewards, grantSpawnInvulnerability);
        Player.SettleOnStageFloor(CurrentMap);

        if (CurrentLevel.IsSecretRoom)
        {
            float treasureY = Math.Max(24f, Camera.CameraBottomY - 48f);
            var mirror = new Collectible(
                new Vector2(TileMap.ScreenWidth * 0.5f - 8f, treasureY),
                ItemCategory.SecretMirror,
                IslandIndex,
                5000,
                "secret_mirrors_large",
                IslandIndex % 3,
                lifetimeTicks: 0);
            mirror.Velocity = Vector2.Zero;
            _collectibles.Add(mirror);

            _stageController.SecretTreasureSpawned = true;
            _stageController.SecretTreasureBounds = mirror.Bounds;
        }
        else
        {
            // Pre-populate initial visible enemy and item streams so they appear during RoundIntroBanner.
            _stageController.PollItemStreamSpawns(Camera, CurrentMap, Rainbows, _collectibles, Rewards, initialPrepopulate: true);
            _stageController.PollEnemyStreamSpawns(Camera, CurrentMap, _enemies, initialPrepopulate: true);
            for (int i = 0; i < _collectibles.Count; i++)
                _collectibles[i].SnapToStreamRest();
        }

        SyncModeTimers();
    }

    /// <summary>
    /// Mirrors the active state-machine banner and continue timers onto StageController.
    /// </summary>
    private void SyncModeTimers()
    {
        _stageController.BannerTimerTicks = Mode is GameFlowMode.RoundIntroBanner or GameFlowMode.StageClearBanner
            ? _stateMachine.ModeTimerTicks
            : 0;
        _stageController.ContinueTimerTicks = Mode == GameFlowMode.ContinuePrompt
            ? _stateMachine.ModeTimerTicks
            : 0;
    }

    /// <inheritdoc />
    public void AddScore(int points)
    {
        if (Mode is GameFlowMode.TitleAndAttract or GameFlowMode.Boot)
            return;

        Rewards.AddScore(points);
    }

    /// <inheritdoc />
    public void RecordCascadeCrushKill(Vector2 position, int cascadeGroupId)
    {
        _ = position;
        _ = cascadeGroupId;
    }

    /// <inheritdoc />
    public void RequestCollectibleSpawn(CollectibleSpawnRequest request)
    {
        var item = new Collectible(request);
        item.AlignToScrollShadow(CurrentMap, Camera.ScrollShadow);
        _collectibles.Add(item);
    }

    /// <inheritdoc />
    public void RequestPopup(ScorePopupEvent popup)
    {
        _activePopups.Add(popup);
        _popupTtls.Add(PopupLifetimeTicks);
    }

    /// <inheritdoc />
    public void SpawnEnemyProjectile(Vector2 position, Vector2 velocity, string spriteKey, int frame, int damage = 1)
    {
        _pendingProjectiles.Add(new EnemyProjectile(position, velocity, spriteKey, frame, damage));
    }

    /// <inheritdoc />
    public void SpawnGravityProjectile(Vector2 position, Vector2 velocity, string spriteKey, int frame, int maxBounces = 2, int damage = 1)
    {
        _pendingProjectiles.Add(EnemyProjectile.CreateGravityArc(
            position,
            velocity,
            gravity: 0.08f,
            maxBounces: maxBounces,
            lifetimeTicks: 120,
            spriteKey: spriteKey,
            spriteFrame: frame,
            damage: damage));
    }

    /// <inheritdoc />
    public void SpawnSteeringMissile(Vector2 position, Vector2 initialVelocity, string spriteKey, int frame, int turnIntervalTicks = 8, int damage = 1)
    {
        int heading32 = ArcadeMath.GetAimHeading32(0f, 0f, initialVelocity.X, initialVelocity.Y);
        float speed = initialVelocity.Length();
        if (speed < 0.05f)
            speed = 1.6f;

        _pendingProjectiles.Add(EnemyProjectile.CreateSteeringMissile(
            position,
            heading32,
            speed: speed,
            steerDelayTicks: 12,
            steerBudget: 10,
            steerIntervalTicks: Math.Max(1, turnIntervalTicks),
            spriteKey: spriteKey,
            spriteFrame: frame,
            damage: damage));
    }

    /// <inheritdoc />
    public void SpawnSubEnemy(int callbackOrGroupId, Vector2 position, bool facingRight)
    {
        EnemyActor subEnemy;
        if (callbackOrGroupId >= 0x1000)
        {
            string spriteKey = IslandIndex switch
            {
                0 => "bee",
                7 => "magical_bishop",
                _ => "bee"
            };
            int resolvedCallback = EnemyFactory.IsSupportedCallback(callbackOrGroupId) ? callbackOrGroupId : 0x16C14;
            subEnemy = EnemyFactory.CreateFromCallback(resolvedCallback, position, facingRight, spriteKey);
        }
        else
        {
            subEnemy = EnemyFactory.CreateFromBinding(IslandIndex + 1, callbackOrGroupId, position, facingRight);
        }

        _pendingSubEnemies.Add(subEnemy);
    }
}

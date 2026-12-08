using RainbowIslands.Core;

namespace RainbowIslands.Systems;

/// <summary>Outcome of a player death resolved by GameStateMachine.</summary>
public enum DeathResolutionKind
{
    RespawnSamePlayer,
    SwapToOtherPlayer,
    EnterContinuePrompt,
    EnterGameOver
}

/// <summary>Result of handling a player death, including the target stage to load or resume.</summary>
public readonly record struct DeathResolution(DeathResolutionKind Kind, int StageIndex);

/// <summary>Result of advancing past a cleared stage or secret room.</summary>
public readonly record struct StageAdvanceResolution(GameFlowMode NextMode, int NextStageIndex);

/// <summary>
/// Top-level game flow state machine managing title/attract mode, credits, 1P/2P turns,
/// island intros, active play, boss fights, secret rooms, continues, and endings.
/// </summary>
public sealed class GameStateMachine
{
    public const int MaxCredits = 9;
    public const int BootDurationTicks = 2;
    public const int AttractCycleTicks = 480;
    public const int IslandIntroDurationTicks = 60;
    public const int RoundIntroDurationTicks = 120;  // $78 ($3F8E)
    public const int StageClearDurationTicks = 360;  // $168 ($5FF2)
    public const int RoundClearBonusDurationTicks = 60;
    public const int ContinueDurationTicks = 600;    // 10 seconds at 60 Hz
    public const int GameOverDurationTicks = 180;

    public const uint Island7GateMask = 0x7Fu;       // $1BA0: exact equality cmpi.l #$7f
    public const uint TrueEndingSecretMask = 0x380u; // $1BE6: Islands 8, 9, 10 (bits 7, 8, 9)

    /// <summary>Attract-mode stage sequence (Level 1 only).</summary>
    public static readonly int[] AttractStageIndices = [0];

    private static readonly (int DurationTicks, InputSnapshot Input)[] AttractScript2790 =
    [
        (24, new InputSnapshot(false, true, false, false, false, false, false, false, false, false, false, false)),
        (12, new InputSnapshot(false, true, false, false, true, true, false, false, false, false, false, false)),
        (18, new InputSnapshot(false, true, false, false, true, false, false, false, false, false, false, false)),
        (6,  new InputSnapshot(false, false, false, false, false, false, true, true, false, false, false, false)),
        (20, new InputSnapshot(true, false, false, false, false, false, false, false, false, false, false, false)),
        (14, new InputSnapshot(true, false, false, false, true, true, false, false, false, false, false, false)),
        (10, new InputSnapshot(false, true, false, false, false, false, true, true, false, false, false, false)),
        (16, new InputSnapshot(false, false, false, false, false, false, false, false, false, false, false, false)),
    ];

    private int _attractSequenceCursor;
    private int _attractTimerTicks;
    private int _attractScriptSegmentIndex;
    private int _attractScriptSegmentTick;

    public GameFlowMode Mode { get; private set; }
    public int Credits { get; private set; }
    public bool FreePlay { get; set; }
    public bool TwoPlayerMode { get; private set; }
    public int[] PlayerStageIndices { get; } = new int[2];
    public int CurrentStageIndex { get; private set; }
    public int SavedReturnStageIndex { get; private set; }
    public bool LastClearWasBoss { get; set; }

    public int ModeTimerTicks { get; private set; }

    public int AttractStageIndex => AttractStageIndices[_attractSequenceCursor % AttractStageIndices.Length];

    /// <summary>Initializes the state machine with the specified coin mode, starting flow mode, and stage index.</summary>
    public GameStateMachine(bool freePlay = true, GameFlowMode initialMode = GameFlowMode.ActivePlay, int initialStageIndex = 0)
    {
        FreePlay = freePlay;
        Mode = initialMode;
        CurrentStageIndex = Math.Clamp(initialStageIndex, 0, 49);
        SavedReturnStageIndex = CurrentStageIndex < 40 ? CurrentStageIndex : 0;
        PlayerStageIndices[0] = SavedReturnStageIndex;
        PlayerStageIndices[1] = SavedReturnStageIndex;

        ModeTimerTicks = initialMode switch
        {
            GameFlowMode.Boot => BootDurationTicks,
            GameFlowMode.IslandIntroMap => IslandIntroDurationTicks,
            GameFlowMode.RoundIntroBanner => RoundIntroDurationTicks,
            GameFlowMode.StageClearBanner => StageClearDurationTicks,
            GameFlowMode.RoundClearBonus => RoundClearBonusDurationTicks,
            GameFlowMode.ContinuePrompt => ContinueDurationTicks,
            GameFlowMode.GameOver => GameOverDurationTicks,
            _ => 0
        };
    }

    /// <summary>Inserts a coin, incrementing credits up to MaxCredits.</summary>
    public void AddCoin()
    {
        if (Credits < MaxCredits)
            Credits++;
    }

    /// <summary>Returns whether enough credits are available (or free play is enabled) to start a game for the given player count.</summary>
    public bool CanStart(int playerCount)
    {
        if (FreePlay)
            return true;
        int required = playerCount >= 2 ? 2 : 1;
        return Credits >= required;
    }

    /// <summary>Consumes the credits required for the requested player count, returning false if insufficient.</summary>
    public bool TryConsumeStartCredits(int playerCount)
    {
        int required = playerCount >= 2 ? 2 : 1;
        if (!FreePlay)
        {
            if (Credits < required)
                return false;
            Credits -= required;
        }
        return true;
    }

    /// <summary>Resets player progress and begins a new 1P or 2P game at the specified stage.</summary>
    public void BeginNewGame(int playerCount, int startStageIndex, RewardSystem rewards, bool enterIntroFlow = true)
    {
        int clampedPlayers = Math.Clamp(playerCount, 1, 2);
        int clampedStage = Math.Clamp(startStageIndex, 0, 39);

        TwoPlayerMode = clampedPlayers == 2;
        rewards.ResetForNewGame(clampedPlayers);
        PlayerStageIndices[0] = clampedStage;
        PlayerStageIndices[1] = clampedStage;
        CurrentStageIndex = clampedStage;
        SavedReturnStageIndex = clampedStage;
        LastClearWasBoss = false;

        if (!enterIntroFlow)
        {
            Mode = GameFlowMode.ActivePlay;
            ModeTimerTicks = 0;
            return;
        }

        // Display IslandIntroMap on Round 1 of each island (stageIndex % 4 == 0).
        if (clampedStage % 4 == 0)
        {
            Mode = GameFlowMode.IslandIntroMap;
            ModeTimerTicks = IslandIntroDurationTicks;
        }
        else
        {
            Mode = GameFlowMode.RoundIntroBanner;
            ModeTimerTicks = RoundIntroDurationTicks;
        }
    }

    /// <summary>Transitions to title and attract mode and resets the demo playback cursor.</summary>
    public void EnterTitleAndAttract()
    {
        Mode = GameFlowMode.TitleAndAttract;
        _attractSequenceCursor = 0;
        _attractTimerTicks = AttractCycleTicks;
        _attractScriptSegmentIndex = 0;
        _attractScriptSegmentTick = 0;
        CurrentStageIndex = AttractStageIndices[0];
        ModeTimerTicks = AttractCycleTicks;
    }

    /// <summary>Forces the state machine directly into a given flow mode, stage index, and optional timer.</summary>
    public void EnterModeDirect(GameFlowMode mode, int stageIndex, int timerTicks = 0)
    {
        Mode = mode;
        CurrentStageIndex = stageIndex;
        if (stageIndex < 40)
            SavedReturnStageIndex = stageIndex;
        ModeTimerTicks = timerTicks;
    }

    /// <summary>Transitions into active boss-fight mode.</summary>
    public void EnterBossFight()
    {
        Mode = GameFlowMode.BossFight;
        ModeTimerTicks = 0;
    }

    /// <summary>Transitions into the stage-clear banner state and records whether a boss was defeated.</summary>
    public void EnterStageClearBanner(bool wasBossFight)
    {
        LastClearWasBoss = wasBossFight;
        Mode = GameFlowMode.StageClearBanner;
        ModeTimerTicks = StageClearDurationTicks;
    }

    /// <summary>Transitions into the round-clear bonus tally state.</summary>
    public void EnterRoundClearBonus()
    {
        Mode = GameFlowMode.RoundClearBonus;
        ModeTimerTicks = RoundClearBonusDurationTicks;
    }

    /// <summary>Enters the secret room for the specified island, saving the current stage for return.</summary>
    public void EnterSecretRoom(int islandIndex)
    {
        int clampedIsland = Math.Clamp(islandIndex, 0, 9);
        if (CurrentStageIndex < 40)
            SavedReturnStageIndex = CurrentStageIndex;
        CurrentStageIndex = 40 + clampedIsland;
        Mode = GameFlowMode.SecretRoom;
        ModeTimerTicks = 0;
    }

    /// <summary>Advances the boot timer and transitions to title/attract mode when it expires.</summary>
    public bool TickBoot()
    {
        if (Mode != GameFlowMode.Boot)
            return false;

        if (ModeTimerTicks > 0)
            ModeTimerTicks--;

        if (ModeTimerTicks <= 0)
        {
            EnterTitleAndAttract();
            return true;
        }
        return false;
    }

    /// <summary>
    /// Advances deterministic attract-mode demo input and cycles attract stages.
    /// Returns true if the attract stage rotated and should be reloaded.
    /// </summary>
    public bool TickAttract(out InputSnapshot scriptedInput, bool playerDied = false)
    {
        var segment = AttractScript2790[_attractScriptSegmentIndex];
        scriptedInput = segment.Input;

        _attractScriptSegmentTick++;
        if (_attractScriptSegmentTick >= segment.DurationTicks)
        {
            _attractScriptSegmentTick = 0;
            _attractScriptSegmentIndex = (_attractScriptSegmentIndex + 1) % AttractScript2790.Length;
        }

        _attractTimerTicks--;
        if (_attractTimerTicks <= 0 || playerDied)
        {
            _attractSequenceCursor = (_attractSequenceCursor + 1) % AttractStageIndices.Length;
            _attractTimerTicks = AttractCycleTicks;
            _attractScriptSegmentIndex = 0;
            _attractScriptSegmentTick = 0;
            CurrentStageIndex = AttractStageIndices[_attractSequenceCursor];
            return true;
        }

        return false;
    }

    /// <summary>Advances the island intro map timer and transitions to the round intro banner when done.</summary>
    public bool TickIslandIntro()
    {
        if (Mode != GameFlowMode.IslandIntroMap)
            return false;

        if (ModeTimerTicks > 0)
            ModeTimerTicks--;

        if (ModeTimerTicks <= 0)
        {
            Mode = GameFlowMode.RoundIntroBanner;
            ModeTimerTicks = RoundIntroDurationTicks;
            return true;
        }
        return false;
    }

    /// <summary>Advances the round intro banner timer and transitions to active play when done.</summary>
    public bool TickRoundIntro()
    {
        if (Mode != GameFlowMode.RoundIntroBanner)
            return false;

        if (ModeTimerTicks > 0)
            ModeTimerTicks--;

        if (ModeTimerTicks <= 0)
        {
            Mode = GameFlowMode.ActivePlay;
            ModeTimerTicks = 0;
            return true;
        }
        return false;
    }

    /// <summary>Advances the stage clear banner timer and transitions to the round clear bonus when done.</summary>
    public bool TickStageClearBanner()
    {
        if (Mode != GameFlowMode.StageClearBanner)
            return false;

        if (ModeTimerTicks > 0)
            ModeTimerTicks--;

        if (ModeTimerTicks <= 0)
        {
            EnterRoundClearBonus();
            return true;
        }
        return false;
    }

    /// <summary>Advances the round clear bonus timer and returns true once it expires.</summary>
    public bool TickRoundClearBonus()
    {
        if (Mode != GameFlowMode.RoundClearBonus)
            return false;

        if (ModeTimerTicks > 0)
            ModeTimerTicks--;

        return ModeTimerTicks <= 0;
    }

    /// <summary>Advances the continue countdown timer and returns true once it expires.</summary>
    public bool TickContinueTimer()
    {
        if (Mode != GameFlowMode.ContinuePrompt)
            return false;

        if (ModeTimerTicks > 0)
            ModeTimerTicks--;

        return ModeTimerTicks <= 0;
    }

    /// <summary>Advances the game-over timer and returns to title/attract mode when it expires.</summary>
    public bool TickGameOver()
    {
        if (Mode != GameFlowMode.GameOver)
            return false;

        if (ModeTimerTicks > 0)
            ModeTimerTicks--;

        if (ModeTimerTicks <= 0)
        {
            EnterTitleAndAttract();
            return true;
        }
        return false;
    }

    /// <summary>
    /// Islands 1..7 are always continue-eligible; Islands 8..10 require late-continue eligibility.
    /// </summary>
    public static bool IsContinueEligible(int stageIndex, RewardSystem rewards) =>
        stageIndex < 28 || rewards.HasLateContinueEligibility;

    /// <summary>
    /// Evaluates progression gates after clearing an ordinary round.
    /// </summary>
    public StageAdvanceResolution ResolveAfterRoundClear(
        int clearedStageIndex,
        RewardSystem rewards,
        bool bossDefeatedOnStage = false)
    {
        // Standalone Level 1 build: completing Level 1 transitions to the Level 1 Clear screen.
        CurrentStageIndex = 0;
        SavedReturnStageIndex = 0;
        LastClearWasBoss = false;
        Mode = GameFlowMode.NormalEnding;
        ModeTimerTicks = 0;
        return new StageAdvanceResolution(GameFlowMode.NormalEnding, 0);
    }

    /// <summary>
    /// Completes a Secret Room, granting its permanent ability and advancing to the return stage.
    /// </summary>
    public StageAdvanceResolution CompleteSecretRoom(int islandIndex, RewardSystem rewards)
    {
        if (islandIndex == 4 && rewards.SavedStageByte == 0)
            rewards.SavedStageByte = 24; // Island 5 secret room saves Island 7 Round 1 as the return stage

        rewards.GrantSecretRoomAbility(islandIndex);
        rewards.ActiveBank.ResetStageLocal();

        if (rewards.ConsumeSavedStageRestore(out byte savedStage) && savedStage < 40)
        {
            int restoredStage = savedStage == 0 ? SavedReturnStageIndex + 1 : savedStage;
            if (restoredStage >= 40)
                return ResolveAfterRoundClear(SavedReturnStageIndex, rewards, LastClearWasBoss);

            PlayerStageIndices[rewards.ActivePlayerBankIndex] = restoredStage;
            CurrentStageIndex = restoredStage;
            SavedReturnStageIndex = restoredStage;
            LastClearWasBoss = false;

            Mode = restoredStage % 4 == 0 ? GameFlowMode.IslandIntroMap : GameFlowMode.RoundIntroBanner;
            ModeTimerTicks = Mode == GameFlowMode.IslandIntroMap ? IslandIntroDurationTicks : RoundIntroDurationTicks;
            return new StageAdvanceResolution(Mode, restoredStage);
        }

        return ResolveAfterRoundClear(SavedReturnStageIndex, rewards, LastClearWasBoss);
    }

    /// <summary>Resolves a player death by respawning, swapping turns in 2P mode, prompting to continue, or ending the game.</summary>
    public DeathResolution HandlePlayerDeath(RewardSystem rewards)
    {
        int currentOrdinalStage = CurrentStageIndex < 40 ? CurrentStageIndex : SavedReturnStageIndex;
        int currentBank = rewards.ActivePlayerBankIndex;
        PlayerStageIndices[currentBank] = currentOrdinalStage;

        bool hasLivesLeft = rewards.LoseLife();

        if (!TwoPlayerMode)
        {
            if (hasLivesLeft)
            {
                CurrentStageIndex = currentOrdinalStage;
                SavedReturnStageIndex = currentOrdinalStage;
                Mode = GameFlowMode.ActivePlay;
                ModeTimerTicks = 0;
                return new DeathResolution(DeathResolutionKind.RespawnSamePlayer, currentOrdinalStage);
            }

            if (IsContinueEligible(currentOrdinalStage, rewards))
            {
                CurrentStageIndex = currentOrdinalStage;
                SavedReturnStageIndex = currentOrdinalStage;
                Mode = GameFlowMode.ContinuePrompt;
                ModeTimerTicks = ContinueDurationTicks;
                return new DeathResolution(DeathResolutionKind.EnterContinuePrompt, currentOrdinalStage);
            }

            rewards.OnGameOver();
            Mode = GameFlowMode.GameOver;
            ModeTimerTicks = GameOverDurationTicks;
            return new DeathResolution(DeathResolutionKind.EnterGameOver, currentOrdinalStage);
        }

        // 2P turn swap
        int otherBank = 1 - currentBank;
        if (hasLivesLeft)
        {
            if (rewards.Banks[otherBank].Lives > 0)
            {
                rewards.SwapActivePlayerBank();
                int otherStage = PlayerStageIndices[rewards.ActivePlayerBankIndex];
                CurrentStageIndex = otherStage;
                SavedReturnStageIndex = otherStage;
                Mode = GameFlowMode.ActivePlay;
                ModeTimerTicks = 0;
                return new DeathResolution(DeathResolutionKind.SwapToOtherPlayer, otherStage);
            }

            CurrentStageIndex = currentOrdinalStage;
            SavedReturnStageIndex = currentOrdinalStage;
            Mode = GameFlowMode.ActivePlay;
            ModeTimerTicks = 0;
            return new DeathResolution(DeathResolutionKind.RespawnSamePlayer, currentOrdinalStage);
        }

        // Current player hit 0 lives in 2P mode
        if (IsContinueEligible(currentOrdinalStage, rewards))
        {
            CurrentStageIndex = currentOrdinalStage;
            SavedReturnStageIndex = currentOrdinalStage;
            Mode = GameFlowMode.ContinuePrompt;
            ModeTimerTicks = ContinueDurationTicks;
            return new DeathResolution(DeathResolutionKind.EnterContinuePrompt, currentOrdinalStage);
        }

        if (rewards.Banks[otherBank].Lives > 0)
        {
            rewards.SwapActivePlayerBank();
            int otherStage = PlayerStageIndices[rewards.ActivePlayerBankIndex];
            CurrentStageIndex = otherStage;
            SavedReturnStageIndex = otherStage;
            Mode = GameFlowMode.ActivePlay;
            ModeTimerTicks = 0;
            return new DeathResolution(DeathResolutionKind.SwapToOtherPlayer, otherStage);
        }

        rewards.OnGameOver();
        Mode = GameFlowMode.GameOver;
        ModeTimerTicks = GameOverDurationTicks;
        return new DeathResolution(DeathResolutionKind.EnterGameOver, currentOrdinalStage);
    }

    /// <summary>Attempts to accept the continue prompt by spending a credit and restoring the player's stage.</summary>
    public bool TryAcceptContinue(RewardSystem rewards, out int resumeStageIndex)
    {
        if (Mode != GameFlowMode.ContinuePrompt || !TryConsumeStartCredits(1))
        {
            resumeStageIndex = CurrentStageIndex;
            return false;
        }

        rewards.ApplyContinue();
        resumeStageIndex = PlayerStageIndices[rewards.ActivePlayerBankIndex];
        CurrentStageIndex = resumeStageIndex;
        SavedReturnStageIndex = resumeStageIndex;
        Mode = GameFlowMode.ActivePlay;
        ModeTimerTicks = 0;
        return true;
    }

    /// <summary>Handles expiration of the continue countdown by swapping to the other player in 2P mode or entering game over.</summary>
    public DeathResolution HandleContinueTimeout(RewardSystem rewards)
    {
        if (TwoPlayerMode)
        {
            int otherBank = 1 - rewards.ActivePlayerBankIndex;
            if (rewards.Banks[otherBank].Lives > 0)
            {
                rewards.SwapActivePlayerBank();
                int otherStage = PlayerStageIndices[rewards.ActivePlayerBankIndex];
                CurrentStageIndex = otherStage;
                SavedReturnStageIndex = otherStage;
                Mode = GameFlowMode.ActivePlay;
                ModeTimerTicks = 0;
                return new DeathResolution(DeathResolutionKind.SwapToOtherPlayer, otherStage);
            }
        }

        rewards.OnGameOver();
        Mode = GameFlowMode.GameOver;
        ModeTimerTicks = GameOverDurationTicks;
        return new DeathResolution(DeathResolutionKind.EnterGameOver, CurrentStageIndex);
    }
}

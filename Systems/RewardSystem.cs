using RainbowIslands.Core;
using RainbowIslands.Data;

namespace RainbowIslands.Systems;

/// <summary>
/// Per-player persistent state swapped between players in 2P mode.
/// </summary>
public sealed class PlayerRewardBank
{
    public uint ScoreBcd { get; internal set; }
    public int Lives { get; internal set; } = RewardSystem.InitialLives;
    public int ContinuesUsed { get; internal set; }
    public uint ExtraLifeThresholdBcd { get; internal set; } = RewardSystem.ExtraLifeThresholdsBcd[0];
    public int ExtraLifeThresholdIndex { get; internal set; }

    public uint PermanentAbilitiesMask { get; internal set; } // $103E bits 0..9
    public uint SecretRoomsClearedMask { get; internal set; } // $1052 bits 0..9
    public byte SavedStageByte { get; internal set; }         // $105B
    public bool HasClearedStage40Door { get; set; }          // $103C

    public int ExtraRainbowCount { get; internal set; }      // $105E (0..2 normal, 3 via $AC6E)
    public bool FastRainbowEnabled { get; internal set; }    // $1060
    public bool SpeedShoesEnabled { get; internal set; }     // $1061
    public byte RewardCycleIndex { get; internal set; } = 1; // $1065 (1..80)

    public bool HasBigWings { get; internal set; }           // $11C3
    public bool HasSidewaysWave { get; internal set; }       // $103E bit 7
    public bool PermanentFairyEnabled { get; internal set; } // $103E bit 6 / $AD00
    public bool SpecialHelperFieldEnabled { get; internal set; } // $103E bit 5 / $A5D4

    public int[] StageDiamonds { get; } = new int[7];        // $104A..$1050
    public bool SecretDoorUnlocked { get; internal set; }    // $1056
    public byte SeenDiamondMask { get; internal set; }       // $1057
    public bool SequenceBroken { get; internal set; }        // $1058
    public byte NextExpectedDiamondIndex { get; internal set; } // $1059

    public bool StageDiamondBonusClaimed { get; internal set; } // $220C / $221C

    /// <summary>Resets all persistent and stage-local state in this player bank to new-game defaults.</summary>
    public void Reset()
    {
        ScoreBcd = 0;
        Lives = RewardSystem.InitialLives;
        ContinuesUsed = 0;
        ExtraLifeThresholdBcd = RewardSystem.ExtraLifeThresholdsBcd[0];
        ExtraLifeThresholdIndex = 0;

        PermanentAbilitiesMask = 0;
        SecretRoomsClearedMask = 0;
        SavedStageByte = 0;
        HasClearedStage40Door = false;

        ExtraRainbowCount = 0;
        FastRainbowEnabled = false;
        SpeedShoesEnabled = false;
        RewardCycleIndex = 1;

        HasBigWings = false;
        HasSidewaysWave = false;
        PermanentFairyEnabled = false;
        SpecialHelperFieldEnabled = false;

        Array.Clear(StageDiamonds);
        SecretDoorUnlocked = false;
        SeenDiamondMask = 0;
        SequenceBroken = false;
        NextExpectedDiamondIndex = 0;
        StageDiamondBonusClaimed = false;
    }

    /// <summary>Clears per-stage diamond tracking and secret-door state while preserving persistent upgrades.</summary>
    public void ResetStageLocal()
    {
        Array.Clear(StageDiamonds);
        SecretDoorUnlocked = false;
        SeenDiamondMask = 0;
        SequenceBroken = false;
        NextExpectedDiamondIndex = 0;
        StageDiamondBonusClaimed = false;
    }
}

/// <summary>
/// Manages packed BCD scoring, 2P player bank swapping, 7-diamond secret door progression,
/// permanent secret-room abilities, reward thresholds, and round-clear bonus tallies.
/// </summary>
public sealed class RewardSystem
{
    public const int InitialLives = 3;
    public const int MaxLives = 9;
    public const int MaxExtraRainbows = 2; // $105E normal upgrade cap (1 + 2 = 3 rainbows; $AC6E sets 3 -> 4)
    public const int MaxSuperExtraRainbows = 3;

    // Extra-life score thresholds: 100,000 BCD and 1,000,000 BCD
    public static readonly uint[] ExtraLifeThresholdsBcd = [0x00100000u, 0x01000000u];

    // Cumulative prefix masks for the ordered 0..6 diamond sequence
    private static readonly byte[] DiamondPrefixMasks = [0x01, 0x03, 0x07, 0x0F, 0x1F, 0x3F, 0x7F];

    // 8-way Random Roulette reward table (rewardId 0x82)
    private static readonly uint[] RouletteCallbacks =
    [
        0x0000A9D8u,
        0x0000AA26u,
        0x0000AA3Eu,
        0x0000AAD4u,
        0x0000AC6Eu,
        0x0000AC7Cu,
        0x0000AC8Au,
        0x0000AC5Cu,
    ];

    private readonly PlayerRewardBank[] _banks = [new PlayerRewardBank(), new PlayerRewardBank()];
    private readonly int[] _totalDiamonds = new int[7];        // $1B44..$1B50
    private readonly int[] _rewardSlotCounters = new int[41];  // $1B0E..$1B5E
    private int _rouletteCounter;

    public int ActivePlayerBankIndex { get; private set; }
    public int PlayerCount { get; private set; } = 1;
    public PlayerRewardBank ActiveBank => _banks[ActivePlayerBankIndex];
    public IReadOnlyList<PlayerRewardBank> Banks => _banks;

    public uint HighScoreBcd { get; private set; } = 0x00100000u; // Default top score: 100,000 pts
    public long HighScore => ArcadeMath.PackedBcdToInt(HighScoreBcd);

    public uint ScoreBcd => ActiveBank.ScoreBcd;
    public long ScoreLong => ArcadeMath.PackedBcdToInt(ActiveBank.ScoreBcd);
    public int Score => (int)ArcadeMath.PackedBcdToInt(ActiveBank.ScoreBcd);

    public int Lives
    {
        get => ActiveBank.Lives;
        private set => ActiveBank.Lives = value;
    }

    public int ContinuesUsed => ActiveBank.ContinuesUsed;
    public int ExtraRainbowCount => ActiveBank.ExtraRainbowCount;
    public int MaxRainbowChain => 1 + ActiveBank.ExtraRainbowCount;
    public bool FastRainbowEnabled => ActiveBank.FastRainbowEnabled;
    public bool SpeedShoesEnabled => ActiveBank.SpeedShoesEnabled || (ActiveBank.PermanentAbilitiesMask & (1u << 0)) != 0;
    public bool HasBigWings => ActiveBank.HasBigWings;
    public bool HasSidewaysWave => ActiveBank.HasSidewaysWave || (ActiveBank.PermanentAbilitiesMask & (1u << 7)) != 0;
    public bool PermanentFairyEnabled => ActiveBank.PermanentFairyEnabled || (ActiveBank.PermanentAbilitiesMask & (1u << 6)) != 0;
    public bool HasExtendedScoreCap => (ActiveBank.PermanentAbilitiesMask & (1u << 4)) != 0;
    public bool HasLateContinueEligibility => (ActiveBank.PermanentAbilitiesMask & (1u << 3)) != 0;
    public bool HasSpecialHelperField => ActiveBank.SpecialHelperFieldEnabled || (ActiveBank.PermanentAbilitiesMask & (1u << 5)) != 0;
    public bool HasSavedStageRestore => (ActiveBank.PermanentAbilitiesMask & (1u << 8)) != 0;
    public bool HasMirrorHelper => (ActiveBank.PermanentAbilitiesMask & (1u << 9)) != 0;

    public uint SecretRoomsClearedMask => ActiveBank.SecretRoomsClearedMask;
    public uint PermanentAbilitiesMask => ActiveBank.PermanentAbilitiesMask;
    public byte SavedStageByte
    {
        get => ActiveBank.SavedStageByte;
        set => ActiveBank.SavedStageByte = value;
    }

    public bool HasClearedStage40Door
    {
        get => ActiveBank.HasClearedStage40Door;
        set => ActiveBank.HasClearedStage40Door = value;
    }

    public IReadOnlyList<int> StageDiamonds => ActiveBank.StageDiamonds;
    public IReadOnlyList<int> TotalDiamonds => _totalDiamonds;
    public bool HasAllSevenDiamonds
    {
        get
        {
            for (int i = 0; i < 7; i++)
            {
                if (ActiveBank.StageDiamonds[i] <= 0)
                    return false;
            }
            return true;
        }
    }

    public bool SecretDoorUnlocked => ActiveBank.SecretDoorUnlocked;
    public byte SeenDiamondMask => ActiveBank.SeenDiamondMask;
    public bool SequenceBroken => ActiveBank.SequenceBroken;
    public byte NextExpectedDiamondIndex => ActiveBank.NextExpectedDiamondIndex;

    public int ProtectionTicks { get; private set; } // $11FC / $11FE
    public int FairyTicks { get; private set; }      // $1F2A (900 ticks or -1 when permanent)
    public byte PendingRewardId { get; private set; } // $1B0C
    public bool StarScreenClearRequested { get; private set; }

    /// <summary>Resets both player banks, reward counters, and temporary timers for a fresh game.</summary>
    public void ResetForNewGame(int playerCount = 1)
    {
        PlayerCount = Math.Clamp(playerCount, 1, 2);
        ActivePlayerBankIndex = 0;
        _banks[0].Reset();
        _banks[1].Reset();
        PendingRewardId = 0;
        Array.Clear(_rewardSlotCounters);
        _rouletteCounter = 0;
        ProtectionTicks = 0;
        FairyTicks = 0;
        StarScreenClearRequested = false;
    }

    /// <summary>Swaps the active player bank in 2P mode.</summary>
    public void SwapActivePlayerBank()
    {
        ActivePlayerBankIndex = ActivePlayerBankIndex == 0 ? 1 : 0;
        ProtectionTicks = 0;
        FairyTicks = PermanentFairyEnabled ? -1 : 0;
    }

    /// <summary>Converts an integer point value to packed BCD and adds it to the active player's score.</summary>
    public void AddScore(int bcdOrIntPoints)
    {
        if (bcdOrIntPoints <= 0)
            return;
        uint bcd = ArcadeMath.IntToPackedBcd(bcdOrIntPoints);
        AddPackedBcdScore(bcd);
    }

    /// <summary>Adds packed BCD points to the active player's score, updating high score and extra-life thresholds.</summary>
    public void AddPackedBcdScore(uint bcdPoints)
    {
        if (bcdPoints == 0)
            return;

        ActiveBank.ScoreBcd = ArcadeMath.AddPackedBcd(ActiveBank.ScoreBcd, bcdPoints, HasExtendedScoreCap);
        if (ActiveBank.ScoreBcd > HighScoreBcd)
            HighScoreBcd = ActiveBank.ScoreBcd;

        CheckExtraLife();
    }

    /// <summary>Checks packed BCD score against extra-life thresholds, capping at MaxLives.</summary>
    private void CheckExtraLife()
    {
        while (ActiveBank.ExtraLifeThresholdIndex < ExtraLifeThresholdsBcd.Length &&
               ActiveBank.ScoreBcd >= ExtraLifeThresholdsBcd[ActiveBank.ExtraLifeThresholdIndex])
        {
            ActiveBank.ExtraLifeThresholdIndex++;
            ActiveBank.ExtraLifeThresholdBcd = ActiveBank.ExtraLifeThresholdIndex < ExtraLifeThresholdsBcd.Length
                ? ExtraLifeThresholdsBcd[ActiveBank.ExtraLifeThresholdIndex]
                : uint.MaxValue;

            if (Lives < MaxLives)
                Lives++;
        }
    }

    /// <summary>Awards 700 BCD for a diamond and checks the ordered 0..6 sequence for secret door unlock.</summary>
    public void CollectDiamond(int colorIndex)
    {
        if (colorIndex < 0 || colorIndex >= 7)
            return;

        ActiveBank.StageDiamonds[colorIndex]++;
        _totalDiamonds[colorIndex]++;
        IncrementRewardSlotCounter(27 + colorIndex);

        if (!ActiveBank.SequenceBroken)
        {
            ActiveBank.SeenDiamondMask |= (byte)(1 << colorIndex);
            if (colorIndex >= ActiveBank.NextExpectedDiamondIndex)
            {
                if (ActiveBank.SeenDiamondMask == DiamondPrefixMasks[colorIndex])
                {
                    ActiveBank.NextExpectedDiamondIndex++;
                    if (colorIndex == 6)
                    {
                        ActiveBank.SecretDoorUnlocked = true; // $1056 = 1
                        ActiveBank.SequenceBroken = true;     // $1058 = 1
                    }
                }
                else
                {
                    ActiveBank.SequenceBroken = true; // $1058 = 1
                }
            }
        }

        AddPackedBcdScore(0x00000700u); // $14DC6: 700 BCD
    }

    /// <summary>Fills all 7 stage diamonds and unlocks the secret door.</summary>
    public void CollectGiantDiamond()
    {
        for (int i = 0; i < 7; i++)
        {
            if (ActiveBank.StageDiamonds[i] == 0)
                ActiveBank.StageDiamonds[i] = 1;
            _totalDiamonds[i]++;
        }

        ActiveBank.SeenDiamondMask = 0x7F;
        ActiveBank.NextExpectedDiamondIndex = 7;
        ActiveBank.SequenceBroken = true;
        ActiveBank.SecretDoorUnlocked = true;
    }

    /// <summary>Marks the island's secret room cleared and grants its permanent ability.</summary>
    public void GrantSecretRoomAbility(int islandIndex)
    {
        if (islandIndex < 0 || islandIndex >= 10)
            return;

        ActiveBank.SecretRoomsClearedMask |= 1u << islandIndex;

        foreach (var info in PhysicsAndRewardTables.SecretRoomAbilities)
        {
            if (info.IslandIndex == islandIndex)
            {
                ActiveBank.PermanentAbilitiesMask |= 1u << info.BitIndex;
                ApplyPermanentBit(info.BitIndex);
                break;
            }
        }
    }

    /// <summary>Applies the gameplay effect associated with a single permanent-ability bit index.</summary>
    private void ApplyPermanentBit(int bitIndex)
    {
        switch (bitIndex)
        {
            case 0:
                ActiveBank.SpeedShoesEnabled = true; // $ABF4
                break;
            case 1:
                GrantRainbowCountUpgrade(); // $AAF8
                break;
            case 2:
                ActiveBank.FastRainbowEnabled = true; // $AB1A
                break;
            case 5:
                ActiveBank.SpecialHelperFieldEnabled = true; // $A5D4
                break;
            case 6:
                ActiveBank.PermanentFairyEnabled = true; // $AD00
                FairyTicks = -1;
                break;
            case 7:
                ActiveBank.HasSidewaysWave = true; // $507A
                break;
        }
    }

    /// <summary>Reapplies all unlocked permanent abilities from the active player's bitmask.</summary>
    public void ReapplyPermanentAbilities()
    {
        uint mask = ActiveBank.PermanentAbilitiesMask;
        for (int bit = 0; bit <= 9; bit++)
        {
            if ((mask & (1u << bit)) != 0)
                ApplyPermanentBit(bit);
        }
    }

    /// <summary>Consumes the one-shot saved-stage restore flag if set, outputting the saved stage byte.</summary>
    public bool ConsumeSavedStageRestore(out byte savedStage)
    {
        if ((ActiveBank.PermanentAbilitiesMask & (1u << 8)) != 0)
        {
            ActiveBank.PermanentAbilitiesMask &= ~(1u << 8);
            savedStage = ActiveBank.SavedStageByte;
            return true;
        }

        savedStage = 0;
        return false;
    }

    /// <summary>Increments rainbow chain count up to MaxExtraRainbows.</summary>
    public void GrantRainbowCountUpgrade()
    {
        IncrementRewardSlotCounter(8);
        IncrementRewardSlotCounter(24);
        if (ActiveBank.ExtraRainbowCount < MaxExtraRainbows)
            ActiveBank.ExtraRainbowCount++;
    }

    /// <summary>Grants 3 extra rainbows (4-chain) and fast rainbow casting.</summary>
    public void GrantSuperRainbowUpgrade()
    {
        ActiveBank.ExtraRainbowCount = MaxSuperExtraRainbows;
        ActiveBank.FastRainbowEnabled = true;
    }

    /// <summary>Enables fast rainbow casting.</summary>
    public void GrantRainbowSpeedUpgrade()
    {
        IncrementRewardSlotCounter(8);
        IncrementRewardSlotCounter(25);
        ActiveBank.FastRainbowEnabled = true;
    }

    /// <summary>Enables Speed Shoes.</summary>
    public void GrantSpeedShoes()
    {
        IncrementRewardSlotCounter(14);
        IncrementRewardSlotCounter(26);
        ActiveBank.SpeedShoesEnabled = true;
    }

    /// <summary>Grants Big Wings multi-jump flight.</summary>
    public void GrantBigWings()
    {
        IncrementRewardSlotCounter(6);
        ActiveBank.HasBigWings = true;
    }

    /// <summary>Grants Star Shower timed protection and triggers a screen clear.</summary>
    public void GrantTimedProtection(int ticks = 600)
    {
        IncrementRewardSlotCounter(20);
        ProtectionTicks = Math.Max(ProtectionTicks, ticks);
        StarScreenClearRequested = true;
    }

    /// <summary>Consumes and returns whether a Star Shower screen clear was requested.</summary>
    public bool ConsumeStarScreenClearRequest()
    {
        if (!StarScreenClearRequested)
            return false;
        StarScreenClearRequested = false;
        return true;
    }

    /// <summary>Activates Fairy Helper for 900 ticks (or permanently if unlocked).</summary>
    public void GrantFairyHelper(int ticks = 900)
    {
        FairyTicks = PermanentFairyEnabled ? -1 : Math.Max(FairyTicks, ticks);
    }

    /// <summary>Grants an extra life up to MaxLives.</summary>
    public void GrantExtraLife()
    {
        if (Lives < MaxLives)
            Lives++;
    }

    /// <summary>Increments the reward cycle index (1..80, wrapping to 1).</summary>
    public byte AdvanceRewardCycle()
    {
        ActiveBank.RewardCycleIndex++;
        if (ActiveBank.RewardCycleIndex >= 0x51)
            ActiveBank.RewardCycleIndex = 1;
        return ActiveBank.RewardCycleIndex;
    }

    /// <summary>Increments the specified reward threshold slot counter if within range.</summary>
    public void IncrementRewardSlotCounter(int slotIndex)
    {
        if ((uint)slotIndex < (uint)_rewardSlotCounters.Length)
            _rewardSlotCounters[slotIndex]++;
    }

    /// <summary>
    /// Scans the 41 reward threshold counters in ascending order, clears the first triggered counter,
    /// and sets PendingRewardId.
    /// </summary>
    public byte EvaluatePendingReward(int stageIndex = 0)
    {
        if (PendingRewardId == 0)
        {
            foreach (var entry in PhysicsAndRewardTables.RewardThresholds)
            {
                if (_rewardSlotCounters[entry.SlotIndex] >= entry.Threshold)
                {
                    _rewardSlotCounters[entry.SlotIndex] = 0;
                    PendingRewardId = entry.RewardId;
                    break;
                }
            }
        }

        if (stageIndex == 39 && PendingRewardId == 0x66)
            PendingRewardId = 0;

        return PendingRewardId;
    }

    /// <summary>Clears any queued pending reward ID.</summary>
    public void ClearPendingReward() => PendingRewardId = 0;

    /// <summary>Applies the packed BCD score and effect callback for a reward descriptor ID.</summary>
    public void CollectReward(int rewardId)
    {
        if (rewardId < 0 || rewardId >= PhysicsAndRewardTables.RewardDescriptors.Length)
            return;

        var desc = PhysicsAndRewardTables.RewardDescriptors[rewardId];
        int scoreIdx = desc.ScoreTableOffset / 6;
        if ((uint)scoreIdx < (uint)PhysicsAndRewardTables.RewardScores.Length)
            AddPackedBcdScore(PhysicsAndRewardTables.RewardScores[scoreIdx].BcdPoints);

        ApplyRewardEffect(desc.EffectId);
    }

    /// <summary>Applies the gameplay upgrade or effect for a reward effect ID.</summary>
    private void ApplyRewardEffect(uint effectId)
    {
        switch (effectId)
        {
            case 0x0000A9D8u:
                GrantRainbowCountUpgrade();
                break;
            case 0x0000AA26u:
                GrantBigWings();
                break;
            case 0x0000AA3Eu:
                GrantSpeedShoes();
                break;
            case 0x0000AA46u:
                GrantTimedProtection(600);
                break;
            case 0x0000AAD4u:
                CollectGiantDiamond();
                break;
            case 0x0000AAF8u:
                GrantRainbowCountUpgrade();
                break;
            case 0x0000AB1Au:
                GrantRainbowSpeedUpgrade();
                break;
            case 0x0000ABF4u:
                GrantSpeedShoes();
                break;
            case 0x0000AC5Cu:
                GrantFairyHelper(900);
                break;
            case 0x0000AC6Eu:
                GrantSuperRainbowUpgrade();
                break;
            case 0x0000AC7Cu:
                GrantTimedProtection(600);
                break;
            case 0x0000AC8Au:
                GrantExtraLife();
                break;
            case 0x0000AD00u:
                GrantFairyHelper(900);
                break;
            case 0x0000AD5Eu:
                ActiveBank.PermanentAbilitiesMask |= (1u << 9) | (1u << 0) | (1u << 2) | (1u << 1) | (1u << 6);
                ReapplyPermanentAbilities();
                break;
            case 0x0000ACCCu:
                uint selectedCallback = RouletteCallbacks[(ActiveBank.RewardCycleIndex + _rouletteCounter++) & 7];
                if (selectedCallback != 0x0000ACCCu)
                    ApplyRewardEffect(selectedCallback);
                break;
        }
    }

    /// <summary>
    /// Computes the round-clear diamond bonus, awards a 1UP if all 7 colors were collected,
    /// and clears stage diamond counters.
    /// </summary>
    public int ComputeStageClearDiamondBonus(out bool grantedOneUp)
    {
        grantedOneUp = false;
        int uniqueColors = 0;
        for (int i = 0; i < 7; i++)
        {
            if (ActiveBank.StageDiamonds[i] > 0)
                uniqueColors++;
        }

        int bonus = uniqueColors * 1000;
        if (uniqueColors == 7)
        {
            IncrementRewardSlotCounter(2); // $44AA: reward 0x81 progress
            ActiveBank.StageDiamondBonusClaimed = true;
            if (Lives < MaxLives)
            {
                Lives++;
                grantedOneUp = true;
            }
            else
            {
                bonus = 100_000; // $48A8 -> $1F2D=6 -> $BEAE[6]
            }
        }

        if (bonus > 0)
            AddScore(bonus);

        Array.Clear(ActiveBank.StageDiamonds);
        return bonus;
    }

    /// <summary>Advances active timed powerup counters (star protection and fairy helper) by one tick.</summary>
    public void Tick()
    {
        if (ProtectionTicks > 0)
            ProtectionTicks--;

        if (FairyTicks > 0)
            FairyTicks--;
        else if (FairyTicks == 0 && PermanentFairyEnabled)
            FairyTicks = -1;
    }

    /// <summary>Decrements lives, strips non-permanent powerups, and returns whether the player still has lives remaining.</summary>
    public bool LoseLife()
    {
        Lives--;
        ProtectionTicks = 0;
        if (!PermanentFairyEnabled)
            FairyTicks = 0;
        ActiveBank.HasBigWings = false;
        if ((ActiveBank.PermanentAbilitiesMask & (1u << 0)) == 0)
            ActiveBank.SpeedShoesEnabled = false;
        if ((ActiveBank.PermanentAbilitiesMask & (1u << 1)) == 0)
            ActiveBank.ExtraRainbowCount = 0;
        if ((ActiveBank.PermanentAbilitiesMask & (1u << 2)) == 0)
            ActiveBank.FastRainbowEnabled = false;

        return Lives > 0;
    }

    /// <summary>Accepts a continue, restoring 3 lives and incrementing the continue counter (1..9).</summary>
    public void ApplyContinue()
    {
        ActiveBank.Lives = InitialLives;
        if (ActiveBank.ContinuesUsed < 9)
            ActiveBank.ContinuesUsed++;
        ActiveBank.ScoreBcd = 0;
        ActiveBank.ExtraLifeThresholdIndex = 0;
        ActiveBank.ExtraLifeThresholdBcd = ExtraLifeThresholdsBcd[0];
        ReapplyPermanentAbilities();
    }

    /// <summary>Preserves pending rewards across stage/life transitions and reapplies permanent upgrades.</summary>
    public void OnStageStart(bool clearDiamonds = true)
    {
        if (clearDiamonds)
            ActiveBank.ResetStageLocal();
        ReapplyPermanentAbilities();
    }

    /// <summary>Clears the active player's ability bank while preserving high score and cumulative diamond totals.</summary>
    public void OnGameOver()
    {
        ActiveBank.Reset();
        ProtectionTicks = 0;
        FairyTicks = 0;
        StarScreenClearRequested = false;
    }
}

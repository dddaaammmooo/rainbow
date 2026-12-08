using Microsoft.Xna.Framework;

namespace RainbowIslands.Core;

/// <summary>
/// Packed BCD score arithmetic, 32-direction aim lookup, and deterministic PRNGs.
/// </summary>
public static class ArcadeMath
{
    public const uint NormalScoreCapBcd = 0x09999990u;
    public const uint ExtendedScoreCapBcd = 0x99999990u;

    private static readonly byte[] AimQuadrantLut = File.ReadAllBytes(
        Path.Combine(AppContext.BaseDirectory, "Assets", "Data", "aim_quadrant_lut.bin"));

    /// <summary>
    /// Adds two 4-byte packed BCD values and saturates at the active score cap.
    /// </summary>
    public static uint AddPackedBcd(uint currentBcd, uint addBcd, bool extendedCap = false)
    {
        uint result = 0;
        uint carry = 0;
        for (int byteIndex = 0; byteIndex < 4; byteIndex++)
        {
            int shift = byteIndex * 8;
            uint a = (currentBcd >> shift) & 0xFFu;
            uint b = (addBcd >> shift) & 0xFFu;

            uint low = (a & 0x0Fu) + (b & 0x0Fu) + carry;
            uint lowCarry = 0;
            if (low >= 10u)
            {
                low -= 10u;
                lowCarry = 1u;
            }

            uint high = ((a >> 4) & 0x0Fu) + ((b >> 4) & 0x0Fu) + lowCarry;
            if (high >= 10u)
            {
                high -= 10u;
                carry = 1u;
            }
            else
            {
                carry = 0u;
            }

            result |= ((high << 4) | low) << shift;
        }

        if (extendedCap)
            return (carry != 0 || result > ExtendedScoreCapBcd) ? ExtendedScoreCapBcd : result;

        return (carry != 0 || result > NormalScoreCapBcd) ? NormalScoreCapBcd : result;
    }

    /// <summary>
    /// Converts a 4-byte packed BCD value into its integer equivalent.
    /// </summary>
    public static long PackedBcdToInt(uint bcd)
    {
        long value = 0;
        long mult = 1;
        for (int i = 0; i < 8; i++)
        {
            uint digit = (bcd >> (i * 4)) & 0x0Fu;
            if (digit > 9u) digit = 9u;
            value += digit * mult;
            mult *= 10;
        }
        return value;
    }

    /// <summary>
    /// Converts a non-negative integer into 4-byte packed BCD, clamped to 8 decimal digits.
    /// </summary>
    public static uint IntToPackedBcd(long value)
    {
        if (value <= 0) return 0u;
        long clamped = Math.Min(value, 99_999_999L);
        uint bcd = 0;
        for (int i = 0; i < 8 && clamped > 0; i++)
        {
            uint digit = (uint)(clamped % 10);
            bcd |= digit << (i * 4);
            clamped /= 10;
        }
        return bcd;
    }

    /// <summary>
    /// Maps the vector from source to target to one of 32 fixed directions.
    /// Encoding: 0 = down (+Y), 8 = right (+X), 16 = up (-Y), 24 = left (-X).
    /// </summary>
    public static int GetAimHeading32(float sourceX, float sourceY, float targetX, float targetY)
    {
        int dx = (int)MathF.Round(targetX - sourceX);
        int dy = (int)MathF.Round(targetY - sourceY);

        bool negX = dx < 0;
        bool negY = dy < 0;
        int absDx = negX ? -dx : dx;
        int absDy = negY ? -dy : dy;

        int col = Math.Clamp(absDx >> 3, 0, 55);
        int row = Math.Clamp(absDy >> 3, 0, 55);

        byte packed = AimQuadrantLut[row * 28 + (col >> 1)];
        int heading = (col & 1) == 0 ? (packed >> 4) & 0x0F : packed & 0x0F;

        if (negY)
            heading = (-heading + 16) & 0xFF;
        if (negX)
            heading = (-heading) & 0xFF;

        return heading & 0x1F;
    }

    /// <summary>
    /// Converts a 32-direction heading into a unit direction vector.
    /// </summary>
    public static Vector2 Heading32ToUnitVector(int heading)
    {
        int h = heading & 0x1F;
        // 0 = down (+Y), 8 = right (+X), 16 = up (-Y), 24 = left (-X)
        float rad = h * (MathF.Tau / 32f);
        return new Vector2(MathF.Sin(rad), MathF.Cos(rad));
    }
}

/// <summary>
/// Deterministic arcade PRNGs: a 32-bit LCG for general gameplay and a 16-bit multiplicative generator for actors.
/// </summary>
public sealed class ArcadeRng
{
    public const ushort DefaultActorSeed = 0x3619;

    public uint MainState { get; private set; }
    public ushort ActorState { get; private set; }

    /// <summary>
    /// Initializes both the main LCG and actor PRNG with deterministic seeds.
    /// </summary>
    public ArcadeRng(uint mainSeed = 0x19870001u, ushort actorSeed = DefaultActorSeed)
    {
        MainState = mainSeed;
        ActorState = actorSeed;
    }

    /// <summary>
    /// Resets both the main LCG and actor PRNG to the given seeds.
    /// </summary>
    public void Reset(uint mainSeed = 0x19870001u, ushort actorSeed = DefaultActorSeed)
    {
        MainState = mainSeed;
        ActorState = actorSeed;
    }

    /// <summary>
    /// Resets only the 16-bit actor PRNG to the specified seed.
    /// </summary>
    public void ResetActorRng(ushort actorSeed = DefaultActorSeed) => ActorState = actorSeed;

    /// <summary>Advances the 32-bit LCG and returns a 15-bit positive word.</summary>
    public int NextMainWord()
    {
        MainState = unchecked(MainState * 0x41C64E6Du + 0x3039u);
        return (int)((MainState >> 16) & 0x7FFFu);
    }

    /// <summary>Advances the 16-bit actor PRNG and returns the new state.</summary>
    public ushort NextActorWord()
    {
        ActorState = unchecked((ushort)(ActorState * 0x0805u));
        return ActorState;
    }
}

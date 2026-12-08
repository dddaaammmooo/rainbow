namespace RainbowIslands.Core;

/// <summary>
/// Pure simulation input frame independent of MonoGame keyboard or gamepad state.
/// </summary>
public readonly record struct InputSnapshot(
    bool Left,
    bool Right,
    bool Up,
    bool Down,
    bool JumpHeld,
    bool JumpPressed,
    bool RainbowPressed,
    bool RainbowHeld,
    bool Start1Pressed,
    bool Start2Pressed,
    bool CoinPressed,
    bool ContinuePressed);

using Microsoft.Xna.Framework.Input;

namespace RainbowIslands.Core;

/// <summary>
/// Edge-triggered keyboard input helper producing pure InputSnapshot values for GameSimulation.
/// </summary>
public sealed class InputState
{
    private KeyboardState _prevKey;
    private KeyboardState _currKey;

    /// <summary>
    /// Captures the current keyboard state and shifts the previous frame's state for edge detection.
    /// </summary>
    public void Update()
    {
        _prevKey = _currKey;
        _currKey = Keyboard.GetState();
    }

    /// <summary>
    /// Returns true if any of the specified keys are currently held down.
    /// </summary>
    public bool IsHeld(params Keys[] keys)
    {
        foreach (var k in keys)
            if (_currKey.IsKeyDown(k)) return true;
        return false;
    }

    /// <summary>
    /// Returns true if any of the specified keys transitioned from up to down this frame.
    /// </summary>
    public bool WasPressed(params Keys[] keys)
    {
        foreach (var k in keys)
            if (_currKey.IsKeyDown(k) && _prevKey.IsKeyUp(k)) return true;
        return false;
    }

    public float MoveX
    {
        get
        {
            float x = 0f;
            if (IsHeld(Keys.Left, Keys.A)) x -= 1f;
            if (IsHeld(Keys.Right, Keys.D)) x += 1f;
            return x;
        }
    }

    public bool JumpPressed => WasPressed(Keys.Up, Keys.W, Keys.Space, Keys.Z);
    public bool RainbowPressed => WasPressed(Keys.X, Keys.J, Keys.LeftControl, Keys.RightControl);
    public bool RestartPressed => WasPressed(Keys.R, Keys.Enter);
    public bool ExitPressed => WasPressed(Keys.Escape);

    /// <summary>
    /// Maps the current keyboard state into a pure InputSnapshot for the simulation.
    /// </summary>
    public InputSnapshot ToSnapshot()
    {
        return new InputSnapshot(
            Left: IsHeld(Keys.Left, Keys.A),
            Right: IsHeld(Keys.Right, Keys.D),
            Up: IsHeld(Keys.Up, Keys.W),
            Down: IsHeld(Keys.Down, Keys.S),
            JumpHeld: IsHeld(Keys.Space, Keys.Z, Keys.Up, Keys.W),
            JumpPressed: WasPressed(Keys.Space, Keys.Z, Keys.Up, Keys.W),
            RainbowPressed: WasPressed(Keys.X, Keys.J, Keys.LeftControl, Keys.RightControl),
            RainbowHeld: IsHeld(Keys.X, Keys.J, Keys.LeftControl, Keys.RightControl),
            Start1Pressed: WasPressed(Keys.Enter, Keys.D1),
            Start2Pressed: WasPressed(Keys.D2),
            CoinPressed: WasPressed(Keys.C, Keys.D5),
            ContinuePressed: WasPressed(Keys.Enter, Keys.R));
    }
}

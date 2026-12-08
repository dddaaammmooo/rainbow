using Microsoft.Xna.Framework;

namespace RainbowIslands.Core;

/// <summary>
/// Vertical-scrolling camera clamped to the tower bounds, tracking total climbed height in pixels.
/// </summary>
public sealed class Camera2D
{
    public const int InitialScrollShadow = 0x178;
    public const int ScrollTriggerScreenY = 0x78;

    public float Y { get; private set; }
    public int ViewportWidth { get; }
    public int ViewportHeight { get; }

    public int StartCameraBottomY { get; private set; }
    public int CameraTopY => (int)MathF.Round(Y);
    public int CameraBottomY => CameraTopY + ViewportHeight;
    public int ClimbedHeightPx { get; private set; }
    public int ScrollShadow => InitialScrollShadow + ClimbedHeightPx;

    /// <summary>
    /// Creates a camera sized to the given virtual viewport dimensions.
    /// </summary>
    public Camera2D(int viewportWidth, int viewportHeight)
    {
        ViewportWidth = viewportWidth;
        ViewportHeight = viewportHeight;
    }

    /// <summary>
    /// Positions the camera at the bottom of a stage and resets climbed height tracking.
    /// </summary>
    public void ResetForStage(int worldHeightPx, bool isSecretRoom = false)
    {
        // Ordinary stages start with row 0 (8 px) below the visible 224-px window so row 7 sits at Y=184.
        int startBottom = isSecretRoom
            ? Math.Max(ViewportHeight, worldHeightPx)
            : Math.Max(ViewportHeight, worldHeightPx - 8);

        StartCameraBottomY = startBottom;
        Y = Math.Max(0, startBottom - ViewportHeight);
        ClimbedHeightPx = 0;
    }

    /// <summary>
    /// Scrolls the camera upward whenever the player climbs above the scroll trigger line (never scrolling back down).
    /// </summary>
    public void FollowPlayerScroll(float playerWorldY, int worldHeightPx)
    {
        if (StartCameraBottomY == 0)
            ResetForStage(worldHeightPx);

        float screenY = playerWorldY - Y;
        if (screenY < ScrollTriggerScreenY)
        {
            float maxStartTop = Math.Max(0f, StartCameraBottomY - ViewportHeight);
            float desiredTop = Math.Clamp(playerWorldY - ScrollTriggerScreenY, 0f, maxStartTop);
            int flooredTop = (int)MathF.Floor(desiredTop);
            if (flooredTop < (int)MathF.Round(Y))
                Y = flooredTop;
        }

        ClimbedHeightPx = Math.Max(0, StartCameraBottomY - CameraBottomY);
    }

    /// <summary>
    /// Immediately positions the camera around the target Y coordinate within world bounds.
    /// </summary>
    public void SnapTo(float targetY, float worldHeight)
    {
        if (StartCameraBottomY == 0)
            StartCameraBottomY = (int)MathF.Round(Math.Max(ViewportHeight, worldHeight));

        float maxTop = Math.Max(0f, worldHeight - ViewportHeight);
        Y = MathHelper.Clamp(targetY - ViewportHeight * 0.6f, 0f, maxTop);
        ClimbedHeightPx = Math.Max(0, StartCameraBottomY - CameraBottomY);
    }

    /// <summary>
    /// Smoothly interpolates the camera toward the target Y coordinate within world bounds.
    /// </summary>
    public void Follow(float targetY, float worldHeight, float dt)
    {
        if (StartCameraBottomY == 0)
            StartCameraBottomY = (int)MathF.Round(Math.Max(ViewportHeight, worldHeight));

        float maxTop = Math.Max(0f, worldHeight - ViewportHeight);
        float desired = MathHelper.Clamp(targetY - ViewportHeight * 0.55f, 0f, maxTop);
        Y = MathHelper.Lerp(Y, desired, 1f - MathF.Exp(-8f * dt));
        ClimbedHeightPx = Math.Max(0, StartCameraBottomY - CameraBottomY);
    }

    /// <summary>
    /// Returns the pixel-snapped vertical translation matrix for SpriteBatch world rendering.
    /// </summary>
    public Matrix GetTransform() => Matrix.CreateTranslation(0f, -MathF.Round(Y), 0f);
}

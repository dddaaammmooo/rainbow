using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace RainbowIslands.Core;

/// <summary>
/// Wraps a uniform-grid spritesheet texture with optional frame-count, margin, and ASCII glyph metadata.
/// </summary>
public sealed class SpriteSheet : IDisposable
{
    public Texture2D Texture { get; }
    public int TileWidth { get; }
    public int TileHeight { get; }
    public int Columns { get; }
    public int Rows { get; }
    public int Frames { get; }
    public int Margin { get; }
    public int? FirstAscii { get; }

    /// <summary>
    /// Creates a sprite sheet descriptor over an existing texture grid.
    /// </summary>
    public SpriteSheet(
        Texture2D texture,
        int tileWidth,
        int tileHeight,
        int? cols = null,
        int? rows = null,
        int? frames = null,
        int margin = 0,
        int? firstAscii = null)
    {
        Texture = texture;
        TileWidth = Math.Max(1, tileWidth);
        TileHeight = Math.Max(1, tileHeight);
        Margin = Math.Max(0, margin);
        int strideX = TileWidth + Margin;
        int strideY = TileHeight + Margin;
        Columns = Math.Max(1, cols ?? ((texture.Width + Margin) / strideX));
        Rows = Math.Max(1, rows ?? ((texture.Height + Margin) / strideY));
        int maxGridFrames = Math.Max(1, Columns * Rows);
        Frames = Math.Clamp(frames ?? maxGridFrames, 1, maxGridFrames);
        FirstAscii = firstAscii;
    }

    /// <summary>
    /// Loads a texture from disk and wraps it in a uniform-grid SpriteSheet.
    /// </summary>
    public static SpriteSheet FromFile(
        GraphicsDevice device,
        string path,
        int tileWidth,
        int tileHeight,
        int? cols = null,
        int? rows = null,
        int? frames = null,
        int margin = 0,
        int? firstAscii = null)
    {
        using var stream = File.OpenRead(path);
        var texture = Texture2D.FromStream(device, stream);
        return new SpriteSheet(texture, tileWidth, tileHeight, cols, rows, frames, margin, firstAscii);
    }

    /// <summary>
    /// Clamps negative indices to zero and wraps indices past the end of the sheet.
    /// </summary>
    public int ClampFrameIndex(int index)
    {
        if (Frames <= 1)
            return 0;
        if (index < 0)
            return 0;
        if (index >= Frames)
            return index % Frames;
        return index;
    }

    /// <summary>
    /// Computes the pixel source rectangle for the given frame index.
    /// </summary>
    public Rectangle GetSourceRect(int index)
    {
        int safeIndex = ClampFrameIndex(index);
        int col = safeIndex % Columns;
        int row = safeIndex / Columns;
        int strideX = TileWidth + Margin;
        int strideY = TileHeight + Margin;
        return new Rectangle(col * strideX, row * strideY, TileWidth, TileHeight);
    }

    /// <summary>
    /// Draws a single frame from the sprite sheet at the specified screen or world position.
    /// </summary>
    public void Draw(
        SpriteBatch spriteBatch,
        int index,
        Vector2 position,
        Color? color = null,
        SpriteEffects effects = SpriteEffects.None,
        float scale = 1f)
    {
        spriteBatch.Draw(
            Texture,
            position,
            GetSourceRect(index),
            color ?? Color.White,
            0f,
            Vector2.Zero,
            scale,
            effects,
            0f);
    }

    /// <summary>
    /// Disposes the underlying GPU texture.
    /// </summary>
    public void Dispose() => Texture.Dispose();
}

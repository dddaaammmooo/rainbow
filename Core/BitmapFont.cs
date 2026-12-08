using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace RainbowIslands.Core;

/// <summary>
/// Renders 8x8 arcade text from HUD/font_arcade_8x8.png (first_ascii: 32, 64 glyphs ASCII 32..95).
/// </summary>
public sealed class BitmapFont
{
    private readonly SpriteSheet _tiles;
    private readonly int _firstAscii;

    public int GlyphWidth => _tiles.TileWidth;
    public int GlyphHeight => _tiles.TileHeight;
    public int FirstAscii => _firstAscii;
    public int GlyphCount => _tiles.Frames;

    /// <summary>
    /// Creates a bitmap font backed by a fixed-width glyph sprite sheet.
    /// </summary>
    public BitmapFont(SpriteSheet tiles, int? firstAscii = null)
    {
        _tiles = tiles;
        _firstAscii = firstAscii ?? tiles.FirstAscii ?? 32;
    }

    /// <summary>
    /// Measures the pixel width and height of single- or multi-line text at the given scale.
    /// </summary>
    public Vector2 MeasureString(string text, float scale = 1f)
    {
        if (string.IsNullOrEmpty(text))
            return Vector2.Zero;

        int maxCols = 0;
        int curCols = 0;
        int lines = 1;

        foreach (char raw in text)
        {
            if (raw == '\n')
            {
                if (curCols > maxCols) maxCols = curCols;
                curCols = 0;
                lines++;
                continue;
            }
            curCols++;
        }

        if (curCols > maxCols)
            maxCols = curCols;

        return new Vector2(maxCols * _tiles.TileWidth * scale, lines * _tiles.TileHeight * scale);
    }

    /// <summary>
    /// Draws uppercase arcade text starting at the given top-left position.
    /// </summary>
    public void DrawString(SpriteBatch spriteBatch, string text, Vector2 position, Color color, float scale = 1f)
    {
        if (string.IsNullOrEmpty(text))
            return;

        float x = MathF.Round(position.X);
        float y = MathF.Round(position.Y);
        float startX = x;
        float step = _tiles.TileWidth * scale;

        foreach (char raw in text)
        {
            if (raw == '\n')
            {
                x = startX;
                y += _tiles.TileHeight * scale;
                continue;
            }

            char c = char.ToUpperInvariant(raw);
            int glyphIdx = c - _firstAscii;
            if (c != ' ' && glyphIdx >= 0 && glyphIdx < _tiles.Frames)
            {
                _tiles.Draw(spriteBatch, glyphIdx, new Vector2(x, y), color, SpriteEffects.None, scale);
            }

            x += step;
        }
    }

    /// <summary>
    /// Draws text horizontally centered around centerX at vertical position y.
    /// </summary>
    public void DrawCentered(SpriteBatch spriteBatch, string text, float centerX, float y, Color color, float scale = 1f)
    {
        Vector2 size = MeasureString(text, scale);
        DrawString(spriteBatch, text, new Vector2(MathF.Round(centerX - size.X * 0.5f), y), color, scale);
    }
}

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RainbowIslands.Core;
using RainbowIslands.Data;
using RainbowIslands.Simulation;
using RainbowIslands.Systems;
using RainbowIslands.World;

namespace RainbowIslands.Rendering;

/// <summary>Color theme used for island sky, block accents, and rising water overlays.</summary>
public readonly record struct IslandPalette(
    Color SkyTop,
    Color SkyBottom,
    Color DecorTint,
    Color BlockBody,
    Color BlockDark,
    Color TopCap,
    Color TopHighlight,
    Color WaterFill,
    Color WaterCrest);

/// <summary>
/// Renders 8x8 tilemaps from 4bpp tile data and xBGR555 stage palettes,
/// including stage fade-in, secret doors, and animated rising water.
/// </summary>
public sealed class TileMapRenderer : IDisposable
{
    private const int AtlasTilesPerRow = 64;
    private const int AtlasRows = (TileGraphicsData.UniqueTileCount + AtlasTilesPerRow - 1) / AtlasTilesPerRow; // 32
    private const int AtlasWidth = AtlasTilesPerRow * TileMap.CellSize;  // 512
    private const int AtlasHeight = AtlasRows * TileMap.CellSize;        // 256

    private static readonly IslandPalette[] IslandPalettes =
    [
        new(new Color(0, 0, 197), new Color(0, 0, 197), new Color(64, 152, 92, 96),
            new Color(142, 88, 46), new Color(96, 56, 26), new Color(60, 188, 68), new Color(148, 240, 120),
            new Color(28, 104, 224, 165), new Color(190, 242, 255)),
        new(new Color(247, 148, 0), new Color(247, 148, 0), new Color(78, 92, 72, 104),
            new Color(102, 108, 86), new Color(64, 68, 52), new Color(144, 156, 98), new Color(196, 204, 142),
            new Color(26, 86, 178, 168), new Color(166, 224, 245)),
        new(new Color(0, 0, 0), new Color(0, 0, 0), new Color(84, 62, 118, 110),
            new Color(92, 82, 112), new Color(56, 48, 74), new Color(104, 144, 96), new Color(158, 200, 144),
            new Color(38, 62, 168, 172), new Color(164, 198, 255)),
        new(new Color(0, 0, 247), new Color(0, 0, 247), new Color(212, 120, 172, 96),
            new Color(214, 72, 92), new Color(148, 40, 58), new Color(252, 208, 68), new Color(255, 244, 156),
            new Color(36, 132, 242, 160), new Color(210, 248, 255)),
        new(new Color(0, 0, 0), new Color(0, 0, 0), new Color(68, 96, 180, 100),
            new Color(62, 118, 198), new Color(32, 68, 128), new Color(104, 224, 248), new Color(214, 252, 255),
            new Color(24, 92, 212, 170), new Color(144, 244, 255)),
        new(new Color(0, 0, 0), new Color(0, 0, 0), new Color(86, 114, 126, 104),
            new Color(118, 128, 142), new Color(70, 78, 92), new Color(224, 168, 52), new Color(252, 222, 124),
            new Color(26, 98, 192, 168), new Color(172, 236, 252)),
        new(new Color(0, 0, 0), new Color(0, 0, 0), new Color(142, 86, 68, 104),
            new Color(156, 84, 58), new Color(102, 48, 34), new Color(68, 168, 118), new Color(148, 228, 176),
            new Color(36, 84, 188, 172), new Color(188, 232, 255)),
        new(new Color(0, 0, 0), new Color(0, 0, 0), new Color(140, 92, 208, 104),
            new Color(116, 72, 174), new Color(72, 40, 118), new Color(236, 192, 74), new Color(255, 240, 168),
            new Color(42, 78, 212, 168), new Color(196, 228, 255)),
        new(new Color(0, 0, 0), new Color(0, 0, 0), new Color(82, 58, 122, 104),
            new Color(88, 96, 128), new Color(48, 54, 78), new Color(216, 84, 112), new Color(255, 164, 182),
            new Color(22, 74, 188, 176), new Color(152, 228, 255)),
        new(new Color(0, 0, 0), new Color(0, 0, 0), new Color(78, 102, 186, 104),
            new Color(172, 78, 56), new Color(114, 44, 32), new Color(84, 212, 96), new Color(168, 248, 164),
            new Color(30, 96, 224, 168), new Color(184, 240, 255)),
    ];

    private static readonly IslandPalette SecretRoomPalette = new(
        new Color(0, 0, 0), new Color(0, 0, 0), new Color(118, 86, 168, 92),
        new Color(128, 104, 164), new Color(76, 56, 108), new Color(246, 204, 80), new Color(255, 244, 180),
        new Color(40, 88, 200, 160), new Color(180, 232, 255));

    private Texture2D? _tileAtlas;
    private readonly Color[] _atlasBuffer = new Color[AtlasWidth * AtlasHeight];
    private int _bakedStageIndex = -1;
    private int _bakedFadeStep = -1;
    private Color _activeBackdropColor = Color.Black;

    /// <summary>Returns the color palette for the specified island index or secret room.</summary>
    public IslandPalette GetPalette(int islandIndex, bool isSecretRoom)
    {
        if (isSecretRoom)
            return SecretRoomPalette;
        int idx = Math.Clamp(islandIndex, 0, IslandPalettes.Length - 1);
        return IslandPalettes[idx];
    }

    /// <summary>Computes the 0..15 palette fade-in step during the round intro transition.</summary>
    private static int ResolveStageFadeStep(GameSimulation sim)
    {
        if (sim.Mode == GameFlowMode.RoundIntroBanner)
        {
            // 15-step palette fade-in runs during the final ticks of RoundIntroBanner into ActivePlay.
            if (sim.BannerTimerTicks > 24)
                return 0;
            return Math.Clamp(24 - sim.BannerTimerTicks, 0, 15);
        }

        return 15;
    }

    /// <summary>Bakes or re-bakes the GPU tile atlas whenever the active stage or fade step changes.</summary>
    private void EnsureTileAtlas(GraphicsDevice device, GameSimulation sim)
    {
        int stageIndex = sim.StageIndex;
        int fadeStep = ResolveStageFadeStep(sim);
        if (_tileAtlas is not null && _bakedStageIndex == stageIndex && _bakedFadeStep == fadeStep)
            return;

        _tileAtlas ??= new Texture2D(device, AtlasWidth, AtlasHeight);

        ushort[] palWords = TileGraphicsData.GetPaletteWordsForStage(stageIndex, fadeStep);
        Span<Color> palColors = stackalloc Color[TileGraphicsData.ColorsPerPalette];
        for (int c = 0; c < TileGraphicsData.ColorsPerPalette; c++)
        {
            var (r, g, b) = TileGraphicsData.DecodeXbgr555(palWords[c]);
            palColors[c] = c == 0 ? Color.Transparent : new Color(r, g, b, (byte)255);
        }

        var (bgR, bgG, bgB) = TileGraphicsData.DecodeXbgr555(palWords[0]);
        _activeBackdropColor = new Color(bgR, bgG, bgB, (byte)255);

        ReadOnlySpan<byte> allTiles = TileGraphicsData.GetAllTileBytes();
        Array.Clear(_atlasBuffer, 0, _atlasBuffer.Length);

        for (int slot = 0; slot < TileGraphicsData.UniqueTileCount; slot++)
        {
            int tileCol = slot % AtlasTilesPerRow;
            int tileRow = slot / AtlasTilesPerRow;
            int baseX = tileCol * TileMap.CellSize;
            int baseY = tileRow * TileMap.CellSize;
            int tileByteBase = slot * TileGraphicsData.BytesPerTile;

            for (int py = 0; py < 8; py++)
            {
                int rowOff = tileByteBase + py * 4;
                // 16-bit word-swapped 4bpp nibble order: [b1, b0, b3, b2]
                byte b0 = allTiles[rowOff + 1];
                byte b1 = allTiles[rowOff + 0];
                byte b2 = allTiles[rowOff + 3];
                byte b3 = allTiles[rowOff + 2];

                int dstIdx = (baseY + py) * AtlasWidth + baseX;
                _atlasBuffer[dstIdx + 0] = palColors[(b0 >> 4) & 0x0F];
                _atlasBuffer[dstIdx + 1] = palColors[b0 & 0x0F];
                _atlasBuffer[dstIdx + 2] = palColors[(b1 >> 4) & 0x0F];
                _atlasBuffer[dstIdx + 3] = palColors[b1 & 0x0F];
                _atlasBuffer[dstIdx + 4] = palColors[(b2 >> 4) & 0x0F];
                _atlasBuffer[dstIdx + 5] = palColors[b2 & 0x0F];
                _atlasBuffer[dstIdx + 6] = palColors[(b3 >> 4) & 0x0F];
                _atlasBuffer[dstIdx + 7] = palColors[b3 & 0x0F];
            }
        }

        _tileAtlas.SetData(_atlasBuffer);
        _bakedStageIndex = stageIndex;
        _bakedFadeStep = fadeStep;
    }

    /// <summary>Fills the screen with the current stage's decoded backdrop color.</summary>
    public void DrawBackground(SpriteBatch spriteBatch, Texture2D pixel, GameSimulation sim)
    {
        EnsureTileAtlas(spriteBatch.GraphicsDevice, sim);
        spriteBatch.Draw(
            pixel,
            new Rectangle(0, 0, TileMap.ScreenWidth, TileMap.ScreenHeight),
            _activeBackdropColor);
    }

    /// <summary>Draws visible tilemap rows for the current camera viewport along with any spawned exit or secret doors.</summary>
    public void DrawWorld(SpriteBatch spriteBatch, Texture2D pixel, GameSimulation sim, BitmapFont font)
    {
        EnsureTileAtlas(spriteBatch.GraphicsDevice, sim);
        if (_tileAtlas is null)
            return;

        TileMap map = sim.CurrentMap;

        int cameraTop = sim.Camera.CameraTopY;
        int firstRow = Math.Max(0, cameraTop / TileMap.CellSize - 1);
        int lastRow = Math.Min(map.Height - 1, (cameraTop + TileMap.ScreenHeight) / TileMap.CellSize + 1);

        for (int row = firstRow; row <= lastRow; row++)
        {
            for (int col = 0; col < map.Width; col++)
            {
                ushort raw = map.GetRawTile(col, row);
                int tileId = raw & 0x3FFF;
                if (tileId == 0)
                    continue;

                int slot = TileGraphicsData.LookupTileSlot(tileId);
                if (slot <= 0)
                    continue;

                var srcRect = new Rectangle(
                    (slot % AtlasTilesPerRow) * TileMap.CellSize,
                    (slot / AtlasTilesPerRow) * TileMap.CellSize,
                    TileMap.CellSize,
                    TileMap.CellSize);

                var dstRect = new Rectangle(
                    col * TileMap.CellSize,
                    row * TileMap.CellSize,
                    TileMap.CellSize,
                    TileMap.CellSize);

                SpriteEffects flip = SpriteEffects.None;
                if ((raw & 0x4000) != 0)
                    flip |= SpriteEffects.FlipHorizontally;
                if ((raw & 0x8000) != 0)
                    flip |= SpriteEffects.FlipVertically;

                spriteBatch.Draw(_tileAtlas, dstRect, srcRect, Color.White, 0f, Vector2.Zero, flip, 0f);
            }
        }

        // Stage 40 door
        if (sim.Stage40DoorSpawned)
            DrawDoor(spriteBatch, pixel, font, sim.Stage40DoorBounds, new Color(255, 212, 64), "EXIT", sim.FrameCount);

        // Secret door
        if (sim.SecretDoorSpawned)
            DrawDoor(spriteBatch, pixel, font, sim.SecretDoorBounds, new Color(120, 240, 255), "SECRET", sim.FrameCount);
    }

    /// <summary>Draws the translucent rising water body and animated surface crest when Hurry-Up water is armed.</summary>
    public void DrawWaterOverlay(SpriteBatch spriteBatch, Texture2D pixel, GameSimulation sim)
    {
        if (sim.Mode != GameFlowMode.ActivePlay || !sim.Water.IsArmed)
            return;

        IslandPalette pal = GetPalette(sim.IslandIndex, sim.IsSecretRoom);
        int surfaceY = (int)MathF.Round(sim.Water.SurfaceY);
        int bottomY = sim.Camera.CameraBottomY + 32;
        if (surfaceY >= bottomY)
            return;

        int height = Math.Max(4, bottomY - surfaceY);
        spriteBatch.Draw(pixel, new Rectangle(0, surfaceY + 2, TileMap.ScreenWidth, height), pal.WaterFill);

        int wavePhase = (int)(sim.FrameCount / 8) % 4;
        for (int x = 0; x < TileMap.ScreenWidth; x += 8)
        {
            int offset = ((x / 8 + wavePhase) % 2 == 0) ? 0 : 1;
            spriteBatch.Draw(pixel, new Rectangle(x, surfaceY + offset, 8, 2), pal.WaterCrest);
        }
    }

    /// <summary>Draws a pulsing framed archway door with a centered label above it.</summary>
    private static void DrawDoor(
        SpriteBatch spriteBatch,
        Texture2D pixel,
        BitmapFont font,
        Rectangle bounds,
        Color archColor,
        string label,
        long frameCount)
    {
        bool pulse = ((frameCount / 8) % 2) == 0;
        Color frameCol = pulse ? archColor : Color.White;
        spriteBatch.Draw(pixel, bounds, new Color(20, 16, 36));
        spriteBatch.Draw(pixel, new Rectangle(bounds.X, bounds.Y, bounds.Width, 3), frameCol);
        spriteBatch.Draw(pixel, new Rectangle(bounds.X, bounds.Y, 3, bounds.Height), frameCol);
        spriteBatch.Draw(pixel, new Rectangle(bounds.Right - 3, bounds.Y, 3, bounds.Height), frameCol);
        spriteBatch.Draw(pixel, new Rectangle(bounds.X + 5, bounds.Y + 6, bounds.Width - 10, bounds.Height - 8), new Color(255, 244, 180, 160));
        font.DrawCentered(spriteBatch, label, bounds.Center.X, bounds.Y - 10, frameCol);
    }

    /// <summary>Disposes the baked GPU tile atlas texture.</summary>
    public void Dispose()
    {
        _tileAtlas?.Dispose();
        _tileAtlas = null;
    }
}

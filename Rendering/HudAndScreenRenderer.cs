using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RainbowIslands.Core;
using RainbowIslands.Data;
using RainbowIslands.Entities.Bosses;
using RainbowIslands.Simulation;
using RainbowIslands.World;

namespace RainbowIslands.Rendering;

/// <summary>
/// Renders the top arcade HUD (1UP/2UP/HI-SCORE, Lives, Round/Island, 7 Stage Diamonds,
/// active powerups, Stage Timer / Boss HP bar), world ScorePopupEvents, rising HURRY UP! banner,
/// and all GameFlowMode screen overlays.
/// </summary>
public sealed class HudAndScreenRenderer : IDisposable
{
    private static readonly Color ArcadeWhite = new(247, 247, 247);
    private static readonly Color ArcadeGreen = new(0, 247, 0);
    private static readonly Color ArcadeRed = new(247, 0, 0);

    // 16x16 mini-rainbow life icon bitmap
    private static readonly string[] LifeIconRows =
    [
        "0000000000000000",
        "0000000000000000",
        "0000000000000000",
        "0000000000000000",
        "0000000000000000",
        "0000008888880000",
        "0000887777778800",
        "0008774444447780",
        "0087445555554478",
        "0087455111155480",
        "0874551EEEE15800",
        "087451EE88EE8000",
        "087451E800880000",
        "087451E800000000",
        "087451E800000000",
        "0888888800000000",
    ];

    private Texture2D? _lifeIconTexture;
    private static readonly Color[] RainbowTextColors =
    [
        new(255, 76, 76),
        new(255, 168, 48),
        new(255, 240, 64),
        new(88, 232, 96),
        new(84, 212, 255),
        new(148, 128, 255),
        new(244, 108, 240)
    ];

    /// <summary>Draws world-space rising score popups and the rising HURRY UP! banner.</summary>
    public void DrawWorldPopupsAndBanners(
        SpriteBatch spriteBatch,
        AtlasRegistry atlas,
        GameSimulation sim)
    {
        BitmapFont font = atlas.Font;

        // Rising ScorePopupEvents
        var popups = sim.ActivePopups;
        SpriteSheet? smallPopups = atlas.GetHud("score_popups");
        SpriteSheet? largePopups = atlas.GetHud("score_popups_large");

        for (int i = 0; i < popups.Count; i++)
        {
            ScorePopupEvent popup = popups[i];
            if (popup.IsLarge && largePopups is not null && TryGetLargePopupFrame(popup.Points, out int largeFrame))
            {
                largePopups.Draw(spriteBatch, largeFrame, popup.WorldPosition - new Vector2(16f, 8f), Color.White);
            }
            else if (!popup.IsLarge && smallPopups is not null && TryGetSmallPopupFrame(popup.Points, out int smallFrame))
            {
                smallPopups.Draw(spriteBatch, smallFrame, popup.WorldPosition, Color.White);
            }
            else
            {
                Color c = popup.IsLarge ? Color.Yellow : Color.White;
                font.DrawCentered(spriteBatch, popup.Points.ToString(), popup.WorldPosition.X + 8f, popup.WorldPosition.Y, c);
            }
        }

        // Rising HURRY UP! banner
        if (sim.HurryUpBannerRising)
        {
            float y = sim.HurryUpBannerY;
            SpriteSheet? banners = atlas.GetHud("status_banners");
            if (banners is not null)
                banners.Draw(spriteBatch, 2, new Vector2(TileMap.ScreenWidth * 0.5f - 48f, y), Color.White);
            else
                font.DrawCentered(spriteBatch, "HURRY UP!", TileMap.ScreenWidth * 0.5f, y, Color.LimeGreen);
        }
    }

    /// <summary>Draws the top arcade HUD and the active screen overlay for the current game flow mode.</summary>
    public void DrawHudAndOverlays(
        SpriteBatch spriteBatch,
        Texture2D pixel,
        AtlasRegistry atlas,
        GameSimulation sim)
    {
        BitmapFont font = atlas.Font;

        if (sim.Mode != GameFlowMode.Boot)
            DrawTopArcadeHud(spriteBatch, pixel, atlas, font, sim);

        switch (sim.Mode)
        {
            case GameFlowMode.Boot:
                DrawBootOverlay(spriteBatch, pixel, font);
                break;

            case GameFlowMode.TitleAndAttract:
                DrawTitleAndAttractOverlay(spriteBatch, pixel, font, sim);
                break;

            case GameFlowMode.IslandIntroMap:
                DrawIslandIntroMapOverlay(spriteBatch, pixel, atlas, font, sim);
                break;

            case GameFlowMode.RoundIntroBanner:
                DrawRoundIntroOverlay(spriteBatch, pixel, font, sim);
                break;

            case GameFlowMode.StageClearBanner:
                DrawStageClearOverlay(spriteBatch, pixel, atlas, font, sim);
                break;

            case GameFlowMode.RoundClearBonus:
                DrawRoundClearBonusOverlay(spriteBatch, pixel, atlas, font, sim);
                break;

            case GameFlowMode.ContinuePrompt:
                DrawContinueOverlay(spriteBatch, pixel, font, sim);
                break;

            case GameFlowMode.GameOver:
                DrawGameOverOverlay(spriteBatch, pixel, font, sim);
                break;

            case GameFlowMode.NormalEnding:
                DrawEndingOverlay(spriteBatch, pixel, atlas, font, sim, isTrueEnding: false);
                break;

            case GameFlowMode.TrueEnding:
                DrawEndingOverlay(spriteBatch, pixel, atlas, font, sim, isTrueEnding: true);
                break;
        }
    }

    /// <summary>Draws the arcade score header (1UP, HIGH SCORE, 2UP) and bottom-left reserve life icons.</summary>
    private void DrawTopArcadeHud(
        SpriteBatch spriteBatch,
        Texture2D pixel,
        AtlasRegistry atlas,
        BitmapFont font,
        GameSimulation sim)
    {
        _ = pixel;
        _ = atlas;

        long p1Score = ArcadeMath.PackedBcdToInt(sim.Rewards.Banks[0].ScoreBcd);
        long hiScore = sim.Rewards.HighScore;
        long p2Score = ArcadeMath.PackedBcdToInt(sim.Rewards.Banks[1].ScoreBcd);

        // Top HUD bar: "1UP" at (40, 0) blinks every 24 frames across RoundIntroBanner and ActivePlay.
        bool show1Up = sim.Mode is not GameFlowMode.ActivePlay and not GameFlowMode.BossFight and not GameFlowMode.SecretRoom
            || (((sim.FrameCount + 12) / 24) % 2 == 1);
        if (show1Up)
            font.DrawString(spriteBatch, "1UP", new Vector2(40, 0), ArcadeGreen);
        font.DrawString(spriteBatch, "HIGH SCORE", new Vector2(120, 0), ArcadeRed);

        string p1ScoreText = FormatArcadeScore(p1Score);
        font.DrawString(spriteBatch, p1ScoreText, new Vector2(80 - p1ScoreText.Length * 8, 8), ArcadeWhite);

        string hiScoreText = FormatArcadeScore(hiScore);
        font.DrawString(spriteBatch, hiScoreText, new Vector2(184 - hiScoreText.Length * 8, 8), ArcadeWhite);

        if (sim.TwoPlayerMode)
        {
            font.DrawString(spriteBatch, "2UP", new Vector2(232, 0), ArcadeGreen);
            string p2ScoreText = FormatArcadeScore(p2Score);
            font.DrawString(spriteBatch, p2ScoreText, new Vector2(272 - p2ScoreText.Length * 8, 8), ArcadeWhite);
        }

        // Bottom-left 16x16 mini-rainbow reserve life icons
        if (sim.Mode is not GameFlowMode.TitleAndAttract and not GameFlowMode.GameOver)
        {
            Texture2D lifeTex = EnsureLifeIconTexture(spriteBatch.GraphicsDevice);
            int reserveLives = Math.Clamp(sim.Rewards.Lives - 1, 0, 8);
            for (int i = 0; i < reserveLives; i++)
                spriteBatch.Draw(lifeTex, new Vector2(i * 16, 208), Color.White);
        }
    }

    /// <summary>Formats a score value in arcade style, displaying "00" when zero.</summary>
    private static string FormatArcadeScore(long score) =>
        score <= 0 ? "00" : score.ToString();

    /// <summary>Lazily creates and caches the 16x16 mini-rainbow reserve life icon texture.</summary>
    private Texture2D EnsureLifeIconTexture(GraphicsDevice device)
    {
        if (_lifeIconTexture is not null)
            return _lifeIconTexture;

        _lifeIconTexture = new Texture2D(device, 16, 16);
        var pixels = new Color[16 * 16];
        for (int y = 0; y < 16; y++)
        {
            string row = LifeIconRows[y];
            for (int x = 0; x < 16; x++)
            {
                pixels[y * 16 + x] = row[x] switch
                {
                    '8' => new Color(132, 0, 0, 255),
                    '7' => new Color(247, 0, 99, 255),
                    '4' => new Color(247, 247, 0, 255),
                    '5' => new Color(0, 247, 0, 255),
                    '1' => new Color(0, 115, 247, 255),
                    'E' => new Color(247, 0, 247, 255),
                    _ => Color.Transparent
                };
            }
        }

        _lifeIconTexture.SetData(pixels);
        return _lifeIconTexture;
    }

    /// <summary>Draws the initial boot splash screen.</summary>
    private static void DrawBootOverlay(SpriteBatch spriteBatch, Texture2D pixel, BitmapFont font)
    {
        spriteBatch.Draw(pixel, new Rectangle(0, 0, TileMap.ScreenWidth, TileMap.ScreenHeight), Color.Black);
        font.DrawCentered(spriteBatch, "RAINBOW ISLANDS", TileMap.ScreenWidth * 0.5f, 96, Color.Cyan);
        font.DrawCentered(spriteBatch, "TAITO CORP. 1987", TileMap.ScreenWidth * 0.5f, 112, Color.White);
    }

    /// <summary>Draws the title marquee, start prompts, and credit status over the attract-mode demo.</summary>
    private static void DrawTitleAndAttractOverlay(
        SpriteBatch spriteBatch,
        Texture2D pixel,
        BitmapFont font,
        GameSimulation sim)
    {
        // Translucent title marquee over live attract demo
        spriteBatch.Draw(pixel, new Rectangle(24, 34, 272, 48), new Color(10, 14, 42, 200));
        DrawRainbowText(spriteBatch, font, "RAINBOW ISLANDS", 52, 42, sim.FrameCount);
        font.DrawCentered(spriteBatch, "THE STORY OF BUBBLE BOBBLE 2", TileMap.ScreenWidth * 0.5f, 58, Color.White);
        font.DrawCentered(spriteBatch, "LEVEL 1 - INSECT ISLAND", TileMap.ScreenWidth * 0.5f, 70, Color.Yellow);

        // Prompt box near bottom
        spriteBatch.Draw(pixel, new Rectangle(28, 154, 264, 54), new Color(10, 14, 42, 205));
        bool blink = (sim.FrameCount / 20) % 2 == 0;
        if (blink)
            font.DrawCentered(spriteBatch, "PRESS ENTER OR 1 FOR 1P", TileMap.ScreenWidth * 0.5f, 162, Color.Yellow);
        font.DrawCentered(spriteBatch, "PRESS 2 FOR 2P", TileMap.ScreenWidth * 0.5f, 174, Color.Cyan);

        string creditLabel = sim.FreePlay
            ? "FREE PLAY  (C: ADD COIN)"
            : $"CREDIT {sim.Credits}  (PRESS C FOR COIN)";
        font.DrawCentered(spriteBatch, creditLabel, TileMap.ScreenWidth * 0.5f, 190, Color.LightGreen);
    }

    /// <summary>Draws the 10-island overview map highlighting the current island and cleared secret rooms.</summary>
    private static void DrawIslandIntroMapOverlay(
        SpriteBatch spriteBatch,
        Texture2D pixel,
        AtlasRegistry atlas,
        BitmapFont font,
        GameSimulation sim)
    {
        spriteBatch.Draw(pixel, new Rectangle(0, 22, TileMap.ScreenWidth, TileMap.ScreenHeight - 22), new Color(14, 26, 68, 232));
        DrawRainbowText(spriteBatch, font, "ISLAND MAP", 120, 34, sim.FrameCount);

        // Draw 10 island nodes in two rows of 5
        SpriteSheet? diamondSheet = atlas.GetItem("diamonds_small");
        for (int i = 0; i < 10; i++)
        {
            int col = i % 5;
            int row = i / 5;
            int nx = 44 + col * 58;
            int ny = 66 + row * 46;
            bool isCurrent = i == sim.IslandIndex;
            bool isCleared = i < sim.IslandIndex;
            bool secretDone = (sim.Rewards.SecretRoomsClearedMask & (1u << i)) != 0;

            Color boxColor = isCurrent
                ? ((sim.FrameCount / 6) % 2 == 0 ? Color.Yellow : Color.Orange)
                : (isCleared ? Color.LimeGreen : new Color(70, 90, 140));

            spriteBatch.Draw(pixel, new Rectangle(nx - 14, ny - 10, 28, 24), boxColor);
            spriteBatch.Draw(pixel, new Rectangle(nx - 12, ny - 8, 24, 20), new Color(22, 34, 82));
            font.DrawCentered(spriteBatch, $"{i + 1}", nx, ny - 2, isCurrent ? Color.Yellow : Color.White);

            if (secretDone && diamondSheet is not null)
                diamondSheet.Draw(spriteBatch, i % 7, new Vector2(nx + 4, ny + 4), Color.White, SpriteEffects.None, 0.5f);
        }

        string islandTitle = StageData.IslandNames[Math.Clamp(sim.IslandIndex, 0, StageData.IslandNames.Length - 1)];
        font.DrawCentered(spriteBatch, islandTitle, TileMap.ScreenWidth * 0.5f, 168, Color.Cyan);
        font.DrawCentered(spriteBatch, $"PLAYER {sim.ActivePlayerIndex + 1} START!", TileMap.ScreenWidth * 0.5f, 186, Color.White);
    }

    /// <summary>Draws the round or secret-room READY banner before active play begins.</summary>
    private static void DrawRoundIntroOverlay(
        SpriteBatch spriteBatch,
        Texture2D pixel,
        BitmapFont font,
        GameSimulation sim)
    {
        _ = pixel;
        if (sim.IsSecretRoom)
        {
            font.DrawCentered(spriteBatch, $"SECRET ROOM {sim.IslandIndex + 1}", TileMap.ScreenWidth * 0.5f, 104, ArcadeWhite);
            font.DrawCentered(spriteBatch, "READY !", TileMap.ScreenWidth * 0.5f, 120, ArcadeWhite);
            return;
        }

        // Centered island/round banner coordinates
        string roundNum = $"{sim.StageIndex + 1,2}";
        font.DrawString(spriteBatch, $"ROUND {roundNum}", new Vector2(128, 104), ArcadeWhite);
        font.DrawString(spriteBatch, "READY !", new Vector2(128, 120), ArcadeWhite);
    }

    /// <summary>Draws the GOAL IN / ROUND CLEAR celebration overlay.</summary>
    private static void DrawStageClearOverlay(
        SpriteBatch spriteBatch,
        Texture2D pixel,
        AtlasRegistry atlas,
        BitmapFont font,
        GameSimulation sim)
    {
        spriteBatch.Draw(pixel, new Rectangle(40, 76, 240, 64), new Color(8, 14, 40, 215));
        DrawRainbowText(spriteBatch, font, "GOAL IN!", 128, 86, sim.FrameCount);
        SpriteSheet? banners = atlas.GetHud("status_banners");
        if (banners is not null)
            banners.Draw(spriteBatch, 3, new Vector2(TileMap.ScreenWidth * 0.5f - 48f, 102), Color.White);
        else
            font.DrawCentered(spriteBatch, "ROUND CLEAR!", TileMap.ScreenWidth * 0.5f, 104, Color.Yellow);

        font.DrawCentered(spriteBatch, $"PLAYER {sim.ActivePlayerIndex + 1}", TileMap.ScreenWidth * 0.5f, 124, Color.White);
    }

    /// <summary>Draws the end-of-round diamond bonus tally and 1UP notification.</summary>
    private static void DrawRoundClearBonusOverlay(
        SpriteBatch spriteBatch,
        Texture2D pixel,
        AtlasRegistry atlas,
        BitmapFont font,
        GameSimulation sim)
    {
        spriteBatch.Draw(pixel, new Rectangle(32, 58, 256, 104), new Color(10, 14, 44, 225));
        font.DrawCentered(spriteBatch, "ROUND CLEAR BONUS", TileMap.ScreenWidth * 0.5f, 68, Color.Yellow);

        SpriteSheet? diamondSheet = atlas.GetItem("diamonds_small");
        for (int d = 0; d < 7; d++)
        {
            Vector2 pos = new(64 + d * 28, 88);
            if (diamondSheet is not null)
                diamondSheet.Draw(spriteBatch, d, pos, Color.White);
        }

        font.DrawCentered(spriteBatch, $"BONUS {sim.LastRoundClearBonus} PTS", TileMap.ScreenWidth * 0.5f, 118, Color.White);
        if (sim.LastRoundClearOneUp)
            font.DrawCentered(spriteBatch, "ALL 7 DIAMONDS! 1UP!", TileMap.ScreenWidth * 0.5f, 136, Color.LimeGreen);
    }

    /// <summary>Draws the continue countdown prompt and remaining credit count.</summary>
    private static void DrawContinueOverlay(
        SpriteBatch spriteBatch,
        Texture2D pixel,
        BitmapFont font,
        GameSimulation sim)
    {
        int seconds = Math.Clamp((sim.StateMachine.ModeTimerTicks + 59) / 60, 0, 10);
        spriteBatch.Draw(pixel, new Rectangle(36, 68, 248, 86), new Color(16, 8, 28, 230));
        font.DrawCentered(spriteBatch, $"PLAYER {sim.ActivePlayerIndex + 1} CONTINUE?", TileMap.ScreenWidth * 0.5f, 78, Color.Yellow);
        font.DrawCentered(spriteBatch, $"{seconds}", TileMap.ScreenWidth * 0.5f, 98, Color.OrangeRed, scale: 2f);
        font.DrawCentered(spriteBatch, "PRESS ENTER OR R", TileMap.ScreenWidth * 0.5f, 126, Color.White);

        string creditLabel = sim.FreePlay ? "FREE PLAY" : $"CREDIT {sim.Credits}";
        font.DrawCentered(spriteBatch, creditLabel, TileMap.ScreenWidth * 0.5f, 140, Color.Cyan);
    }

    /// <summary>Draws the GAME OVER panel with final and high scores.</summary>
    private static void DrawGameOverOverlay(
        SpriteBatch spriteBatch,
        Texture2D pixel,
        BitmapFont font,
        GameSimulation sim)
    {
        spriteBatch.Draw(pixel, new Rectangle(48, 78, 224, 62), new Color(18, 0, 0, 225));
        font.DrawCentered(spriteBatch, "GAME OVER", TileMap.ScreenWidth * 0.5f, 90, Color.Red);
        font.DrawCentered(spriteBatch, $"SCORE {sim.Rewards.Score:D7}", TileMap.ScreenWidth * 0.5f, 108, Color.White);
        font.DrawCentered(spriteBatch, $"HIGH  {sim.Rewards.HighScore:D7}", TileMap.ScreenWidth * 0.5f, 122, Color.Yellow);
    }

    /// <summary>Draws either the Level 1 Clear screen or the True Ending celebration overlay.</summary>
    private static void DrawEndingOverlay(
        SpriteBatch spriteBatch,
        Texture2D pixel,
        AtlasRegistry atlas,
        BitmapFont font,
        GameSimulation sim,
        bool isTrueEnding)
    {
        spriteBatch.Draw(pixel, new Rectangle(0, 22, TileMap.ScreenWidth, TileMap.ScreenHeight - 22), new Color(12, 14, 42, 235));

        if (isTrueEnding)
        {
            DrawRainbowText(spriteBatch, font, "TRUE ENDING!", 112, 48, sim.FrameCount);
            SpriteSheet? banners = atlas.GetHud("status_banners");
            if (banners is not null)
                banners.Draw(spriteBatch, 3, new Vector2(TileMap.ScreenWidth * 0.5f - 48f, 68), Color.White);

            font.DrawCentered(spriteBatch, "ALL RAINBOW ISLANDS SAVED!", TileMap.ScreenWidth * 0.5f, 96, Color.Yellow);
            font.DrawCentered(spriteBatch, "SECRET ISLANDS MASTERED!", TileMap.ScreenWidth * 0.5f, 112, Color.Cyan);
        }
        else
        {
            DrawRainbowText(spriteBatch, font, "LEVEL 1 CLEAR!", 104, 48, sim.FrameCount);
            font.DrawCentered(spriteBatch, "CONGRATULATIONS!", TileMap.ScreenWidth * 0.5f, 74, Color.Yellow);
            font.DrawCentered(spriteBatch, "INSECT ISLAND - ROUND 1", TileMap.ScreenWidth * 0.5f, 96, Color.LightGreen);
            font.DrawCentered(spriteBatch, "COMPLETED!", TileMap.ScreenWidth * 0.5f, 110, Color.LightGreen);
        }

        font.DrawCentered(spriteBatch, $"FINAL SCORE {sim.Rewards.Score:D7}", TileMap.ScreenWidth * 0.5f, 140, Color.White);
        font.DrawCentered(spriteBatch, $"HIGH SCORE  {sim.Rewards.HighScore:D7}", TileMap.ScreenWidth * 0.5f, 154, Color.Yellow);
        font.DrawCentered(spriteBatch, "PRESS ENTER TO PLAY AGAIN", TileMap.ScreenWidth * 0.5f, 180, Color.Cyan);
    }

    /// <summary>Draws a string with each non-space character cycling through rainbow colors over time.</summary>
    private static void DrawRainbowText(
        SpriteBatch spriteBatch,
        BitmapFont font,
        string text,
        int startX,
        int y,
        long frameCount)
    {
        int x = startX;
        int shift = (int)(frameCount / 6);
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (ch != ' ')
            {
                Color c = RainbowTextColors[(i + shift) % RainbowTextColors.Length];
                font.DrawString(spriteBatch, ch.ToString(), new Vector2(x, y), c);
            }
            x += 8;
        }
    }

    /// <summary>Maps a small score popup point value to its sprite frame index, if available.</summary>
    private static bool TryGetSmallPopupFrame(int points, out int frame)
    {
        if (points is >= 10 and <= 90 && points % 10 == 0)
        {
            frame = (points / 10) - 1; // 0..8
            return true;
        }
        if (points is >= 100 and <= 950 && points % 50 == 0)
        {
            frame = 9 + ((points - 100) / 50); // 9..26
            return true;
        }
        if (points is >= 1000 and <= 9000 && points % 1000 == 0)
        {
            frame = 27 + ((points / 1000) - 1); // 27..35
            return true;
        }
        if (points == 10000)
        {
            frame = 36;
            return true;
        }

        frame = 0;
        return false;
    }

    /// <summary>Maps a large bonus score point value to its sprite frame index, if available.</summary>
    private static bool TryGetLargePopupFrame(int points, out int frame)
    {
        frame = points switch
        {
            2000 => 0,
            4000 => 1,
            8000 => 2,
            16000 => 3,
            32000 => 4,
            64000 => 5,
            100000 => 6,
            _ => -1
        };
        return frame >= 0;
    }

    /// <summary>Disposes the cached reserve life icon texture.</summary>
    public void Dispose()
    {
        _lifeIconTexture?.Dispose();
        _lifeIconTexture = null;
    }
}

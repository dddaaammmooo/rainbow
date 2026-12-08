using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RainbowIslands.Core;
using RainbowIslands.Data;
using RainbowIslands.Entities;
using RainbowIslands.Entities.Bosses;
using RainbowIslands.Entities.Enemies;
using RainbowIslands.Simulation;

namespace RainbowIslands.Rendering;

/// <summary>
/// Renders simulation entities (rainbows, sparkles, collectibles, enemies, projectiles,
/// bosses, and player effects) using AtlasRegistry sheets.
/// </summary>
public sealed class EntityRenderer
{
    /// <summary>Draws all world-space simulation entities in back-to-front layer order.</summary>
    public void DrawWorldEntities(
        SpriteBatch spriteBatch,
        Texture2D pixel,
        AtlasRegistry atlas,
        GameSimulation sim)
    {
        DrawRainbows(spriteBatch, atlas, sim.Rainbows);
        DrawCollectibles(spriteBatch, pixel, atlas, sim.Collectibles, sim.FrameCount);
        DrawEnemies(spriteBatch, pixel, atlas, sim.Enemies);
        DrawProjectiles(spriteBatch, pixel, atlas, sim.Projectiles);
        DrawBoss(spriteBatch, pixel, atlas, sim.ActiveBoss, sim.Camera.CameraTopY);
        DrawPlayer(spriteBatch, pixel, atlas, sim);
    }

    /// <summary>Draws active rainbow arcs and their formation sparkles.</summary>
    private static void DrawRainbows(SpriteBatch spriteBatch, AtlasRegistry atlas, RainbowSystem rainbows)
    {
        SpriteSheet? arcSheet = atlas.GetRainbow("rainbow_arc");
        SpriteSheet? sparkleSheet = atlas.GetRainbow("rainbow_sparkle");
        if (arcSheet is null)
            return;

        var arcs = rainbows.Arcs;
        for (int i = 0; i < arcs.Count; i++)
        {
            RainbowArc arc = arcs[i];
            if (!arc.IsActiveInPool)
                continue;

            int frame = arc.GetCurrentArcSpriteFrame();
            var flip = arc.FacingRight ? SpriteEffects.None : SpriteEffects.FlipHorizontally;
            arcSheet.Draw(spriteBatch, frame, arc.Position, Color.White, flip);

            if (sparkleSheet is not null && arc.IsForming)
            {
                if (arc.TryGetSparkleState(out int sparkleFrame, out Vector2 sparklePos))
                {
                    sparkleSheet.Draw(spriteBatch, sparkleFrame, sparklePos, Color.White, flip);
                }
                else
                {
                    var offsets = PhysicsAndRewardTables.SparkleOffsets;
                    var frames = PhysicsAndRewardTables.SparkleAtlasFrames;
                    int step = Math.Clamp(arc.FormationStep, 0, frames.Length - 1);
                    var tip = offsets[Math.Clamp(step, 0, offsets.Length - 1)];
                    int dx = arc.FacingRight ? tip.Dx : -tip.Dx;
                    Vector2 fallbackPos = arc.Position + new Vector2(
                        RainbowArc.ArcWidth * 0.5f + dx - 16f,
                        RainbowArc.ArcHeight * 0.5f + tip.Dy - 16f);
                    sparkleSheet.Draw(spriteBatch, frames[step], fallbackPos, Color.White, flip);
                }
            }
        }
    }

    /// <summary>Draws active collectibles with pre-expiry blink.</summary>
    private static void DrawCollectibles(
        SpriteBatch spriteBatch,
        Texture2D pixel,
        AtlasRegistry atlas,
        IReadOnlyList<Collectible> collectibles,
        long frameCount)
    {
        for (int i = 0; i < collectibles.Count; i++)
        {
            Collectible item = collectibles[i];
            if (item.IsCollected || item.IsExpired)
                continue;

            // Blink during last 90 ticks before expiry
            if (item.LifetimeTicks > 0 && item.LifetimeTicks - item.AgeTicks <= 90 && (frameCount / 4) % 2 == 0)
                continue;

            SpriteSheet? sheet = atlas.GetItem(item.SpriteKey);
            if (sheet is not null)
            {
                Vector2 drawPos = item.Position;
                if (sheet.TileWidth > 16 || sheet.TileHeight > 16)
                {
                    drawPos = new Vector2(
                        item.Position.X - (sheet.TileWidth - 16) * 0.5f,
                        item.Position.Y - (sheet.TileHeight - 16));
                }

                sheet.Draw(spriteBatch, item.SpriteFrame, drawPos, Color.White);
            }
            else
            {
                spriteBatch.Draw(pixel, item.Bounds, Color.Gold);
            }
        }
    }

    /// <summary>Draws all living enemies with horizontal facing flip and foot alignment offsets.</summary>
    private static void DrawEnemies(
        SpriteBatch spriteBatch,
        Texture2D pixel,
        AtlasRegistry atlas,
        IReadOnlyList<EnemyActor> enemies)
    {
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyActor enemy = enemies[i];
            if (!enemy.IsAlive)
                continue;

            SpriteSheet? sheet = atlas.GetEnemy(enemy.SpriteKey);
            if (sheet is not null)
            {
                // Enemy sprites face right natively; flip horizontally when facing left.
                var flip = enemy.FacingRight ? SpriteEffects.None : SpriteEffects.FlipHorizontally;

                Vector2 drawPos = new(enemy.Position.X, enemy.Position.Y + ResolveEnemyFootVisualOffsetY(enemy.SpriteKey));
                sheet.Draw(spriteBatch, enemy.SpriteFrame, drawPos, Color.White, flip);
            }
            else
            {
                spriteBatch.Draw(pixel, enemy.Bounds, Color.Magenta);
            }
        }
    }

    /// <summary>Draws active enemy projectiles centered on their collision bounds.</summary>
    private static void DrawProjectiles(
        SpriteBatch spriteBatch,
        Texture2D pixel,
        AtlasRegistry atlas,
        IReadOnlyList<EnemyProjectile> projectiles)
    {
        for (int i = 0; i < projectiles.Count; i++)
        {
            EnemyProjectile proj = projectiles[i];
            if (!proj.IsAlive)
                continue;

            if (atlas.TryGetAny(proj.SpriteKey, out SpriteSheet? sheet) && sheet is not null)
            {
                Vector2 drawPos = proj.Position;
                if (sheet.TileWidth != proj.Width || sheet.TileHeight != proj.Height)
                {
                    Rectangle b = proj.Bounds;
                    drawPos = new Vector2(b.Center.X - sheet.TileWidth * 0.5f, b.Center.Y - sheet.TileHeight * 0.5f);
                }

                var flip = proj.Velocity.X < -0.05f ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
                sheet.Draw(spriteBatch, proj.SpriteFrame, drawPos, Color.White, flip);
            }
            else
            {
                spriteBatch.Draw(pixel, proj.Bounds, Color.OrangeRed);
            }
        }
    }

    /// <summary>Draws the active stage boss with hurt flash and defeat blink.</summary>
    private static void DrawBoss(
        SpriteBatch spriteBatch,
        Texture2D pixel,
        AtlasRegistry atlas,
        BossActor? boss,
        int cameraTopY)
    {
        if (boss is null || boss.IsDefeated)
            return;

        if (boss.IsDying && (boss.DefeatTimerTicks / 4) % 2 == 0)
            return;

        Color tint = boss.IsHurtFlashing ? Color.OrangeRed : Color.White;
        SpriteSheet? sheet = atlas.GetBoss(boss.SpriteKey);
        if (sheet is not null)
        {
            Vector2 drawPos = boss.Position - new Vector2(sheet.TileWidth * 0.5f, sheet.TileHeight * 0.5f);
            SpriteEffects flip = boss.SpriteKey switch
            {
                "giant_helicopter" or "giant_robot" or "giant_dragon" =>
                    boss.FacingRight ? SpriteEffects.None : SpriteEffects.FlipHorizontally,
                "giant_devil" or "king_fossil" or "giant_bubble_dragon" =>
                    boss.FacingRight ? SpriteEffects.FlipHorizontally : SpriteEffects.None,
                _ => SpriteEffects.None
            };
            sheet.Draw(spriteBatch, boss.SpriteFrame, drawPos, tint, flip);
        }
        else
        {
            spriteBatch.Draw(pixel, boss.Bounds, tint);
        }
    }

    /// <summary>Draws the player sprite along with active powerup visuals (mirror helper, wings, star protection, fairy, and wave).</summary>
    private static void DrawPlayer(
        SpriteBatch spriteBatch,
        Texture2D pixel,
        AtlasRegistry atlas,
        GameSimulation sim)
    {
        Player player = sim.Player;
        // 1P (Bubby) wears green overalls (bobby.png); 2P (Bobby) wears blue overalls (bubby.png).
        string playerKey = sim.ActivePlayerIndex == 1 ? "bubby" : "bobby";
        SpriteSheet? playerSheet = atlas.GetPlayer(playerKey) ?? atlas.GetPlayer("bubby");
        if (playerSheet is null)
            return;

        // The 32x32 player sprite has 4px transparent bottom padding, so feet align at Position.Y - 12.
        Vector2 spritePos = new(player.Position.X - 8f, player.Position.Y - 12f);
        var flip = player.FacingRight ? SpriteEffects.None : SpriteEffects.FlipHorizontally;

        // Paired mirror helper
        if (player.IsAlive && player.HasMirrorHelper)
        {
            float mirrorOffset = player.FacingRight ? -10f : 10f;
            playerSheet.Draw(
                spriteBatch,
                player.GetCurrentSpriteFrame(),
                spritePos + new Vector2(mirrorOffset, 0f),
                new Color(140, 220, 255, 130),
                flip);
        }

        // Big Wings visual
        if (player.IsAlive && player.HasBigWings)
        {
            float wingBob = ((sim.FrameCount / 4) % 2 == 0) ? -2f : 1f;
            SpriteSheet? largePowerups = atlas.GetItem("powerups_large");
            if (largePowerups is not null)
            {
                Vector2 wingPos = new(
                    player.Position.X + (player.FacingRight ? -8f : 10f),
                    player.Position.Y - 6f + wingBob);
                largePowerups.Draw(spriteBatch, 1, wingPos, Color.White * 0.9f, flip, scale: 0.5f);
            }
            else
            {
                spriteBatch.Draw(pixel, new Rectangle((int)player.Position.X - 4, (int)(player.Position.Y + wingBob), 6, 8), Color.LightGreen);
            }
        }

        // Player sprite with invulnerability blink
        bool blinkSkip = player.IsAlive && player.IsInvulnerable && (sim.FrameCount / 3) % 2 == 0;
        if (!blinkSkip)
        {
            Color tint = player.StarProtectionTicks > 0 && (sim.FrameCount / 2) % 2 == 0
                ? new Color(255, 240, 140)
                : Color.White;
            playerSheet.Draw(spriteBatch, player.GetCurrentSpriteFrame(), spritePos, tint, flip);
        }

        // Star Protection orbiting stars shimmer
        if (player.IsAlive && player.StarProtectionTicks > 0)
        {
            SpriteSheet? starSheet = atlas.GetItem("stars_and_balloons");
            if (starSheet is not null)
            {
                for (int s = 0; s < 3; s++)
                {
                    float angle = (sim.FrameCount * 0.14f) + s * (MathF.Tau / 3f);
                    Vector2 starPos = new(
                        player.Position.X + MathF.Cos(angle) * 14f,
                        player.Position.Y + MathF.Sin(angle) * 10f);
                    starSheet.Draw(spriteBatch, s % 2, starPos, Color.White * 0.9f, SpriteEffects.None, scale: 0.65f);
                }
            }
        }

        // Fairy Helper
        if (player.IsAlive && player.FairyActive)
        {
            SpriteSheet? smallPowerups = atlas.GetItem("powerups_small");
            int fairyFrame = 7 + (int)((sim.FrameCount / 6) % 2);
            if (smallPowerups is not null)
                smallPowerups.Draw(spriteBatch, fairyFrame, player.FairyPosition, Color.White);
            else
                spriteBatch.Draw(pixel, new Rectangle((int)player.FairyPosition.X, (int)player.FairyPosition.Y, 8, 8), Color.Cyan);
        }

        // Sideways Wave attack
        if (player.IsAlive && player.SidewaysWaveActive)
        {
            SpriteSheet? smallPowerups = atlas.GetItem("powerups_small");
            int waveFrame = 9 + (int)((sim.FrameCount / 3) % 2);
            Rectangle left = player.SidewaysWaveLeftBounds;
            Rectangle right = player.SidewaysWaveRightBounds;
            if (smallPowerups is not null)
            {
                smallPowerups.Draw(spriteBatch, waveFrame, new Vector2(left.X, left.Y + 8), Color.White, SpriteEffects.FlipHorizontally);
                smallPowerups.Draw(spriteBatch, waveFrame, new Vector2(right.X, right.Y + 8), Color.White, SpriteEffects.None);
            }
            else
            {
                spriteBatch.Draw(pixel, left, Color.Yellow);
                spriteBatch.Draw(pixel, right, Color.Yellow);
            }
        }
    }

    /// <summary>Returns the vertical pixel offset needed to align an enemy sprite's feet with its hitbox bottom.</summary>
    private static float ResolveEnemyFootVisualOffsetY(string spriteKey) => spriteKey switch
    {
        "caterpillar" or "yellow_grub" or "combat_tank" or "combat_missile_truck" or "combat_cannon"
            or "combat_plane" or "darius_buggy" or "darius_silver_fighter" or "dragon_slime"
            or "monster_bat" or "robot_nut_and_bolt" or "toy_popgun" or "bubble_banebou"
            or "bubble_drunk" or "bubble_hidegons" or "bubble_invader" or "bubble_mighta"
            or "bubble_monsta" or "bubble_pulpul" or "bubble_zenchan" => 8f,
        "spider" or "monster_ghost" => 9f,
        "combat_helicopter" => 6f,
        "dragon_mini" or "monster_cyclops" => 5f,
        "combat_bunker_soldier" or "dragon_gold_knight" or "dragon_oni" or "dragon_silver_knight"
            or "dragon_viking_orc" or "frankenstein_kid" or "insect_cocoon" or "monster_vampire"
            or "robot_box" or "robot_walker" or "robot_wrench" or "toy_boxing_glove"
            or "toy_chomper" or "toy_clown" or "wolfman_kid" => 4f,
        "darius_mecha_walker" or "darius_orb_pod" or "magical_horned_knight" or "magical_reaper" => 3f,
        "arkanoid_pyramid" or "combat_bomb" or "darius_spider_mine" or "dragon_lantern_ghost"
            or "magical_golem" or "magical_wizard" or "monster_skeleton" => 2f,
        "arkanoid_cube" or "arkanoid_molecule" or "arkanoid_sphere" or "bee" or "darius_bat_ship"
            or "magical_bishop" or "robot_jet" => 1f,
        _ => 0f
    };
}

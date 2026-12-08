using Microsoft.Xna.Framework;
using RainbowIslands.Data;

namespace RainbowIslands.Entities.Enemies;

/// <summary>
/// Constructs EnemyActor instances from stage stream bindings,
/// update callback IDs, mid-life morphs, and hurry-up pursuers.
/// </summary>
public static class EnemyFactory
{
    public const int HurryUpPursuerCallbackId = SpecialEnemyBehaviors.HurryUpPursuerCallbackId;

    /// <summary>
    /// Creates an enemy actor from a stage stream binding for the given island and group.
    /// </summary>
    public static EnemyActor CreateFromBinding(int islandIndex, int groupId, Vector2 position, bool facingRight)
    {
        if (islandIndex < 1 || islandIndex > 10)
            throw new ArgumentOutOfRangeException(nameof(islandIndex), islandIndex, "Island index must be between 1 and 10.");

        EnemyGroupBinding? binding = StageStreamData.GetEnemyBinding(islandIndex, groupId)
            ?? StageStreamData.GetEnemyBinding(10, groupId);

        if (binding is not { } b)
            return CreateFromCallback(0x15E58, position, facingRight, "monster_skeleton");

        IEnemyBehavior behavior = ResolveBehavior(b.UpdateCallbackId);
        var (w, h) = GetSpriteDimensions(b.SpriteKey);

        var actor = new EnemyActor(
            position,
            b.UpdateCallbackId,
            b.SpriteKey,
            w,
            h,
            behavior,
            facingRight,
            isIndestructible: false);

        actor.ApplyBinding(b);
        actor.LedgeTurnMode = b.InitCallbackId switch
        {
            0x1827E => false, // Ladybug variant: steps off ledges instead of turning around
            0x18290 => false, // Nut-and-bolt variant: steps off ledges instead of turning around
            _ => true
        };

        return actor;
    }

    /// <summary>
    /// Creates an enemy actor directly from a behavior callback ID and sprite key.
    /// </summary>
    public static EnemyActor CreateFromCallback(
        int callbackId,
        Vector2 position,
        bool facingRight,
        string spriteKey = "caterpillar")
    {
        if (callbackId == HurryUpPursuerCallbackId)
        {
            string key = spriteKey == "caterpillar" ? "monster_ghost" : spriteKey;
            return CreateHurryUpPursuer(position, facingRight, key);
        }

        IEnemyBehavior behavior = ResolveBehavior(callbackId);
        var (w, h) = GetSpriteDimensions(spriteKey);

        var actor = new EnemyActor(
            position,
            callbackId,
            spriteKey,
            w,
            h,
            behavior,
            facingRight,
            isIndestructible: false);

        actor.SubState = callbackId is 0x19B62 or 0x19A0C ? 0x20 : 0x18;
        if (callbackId == 0x19A0C)
            actor.SubState = 0x1C;
        if (callbackId == 0x19B62)
            actor.StateTimer = 40;

        return actor;
    }

    /// <summary>
    /// Creates an indestructible Hurry-Up pursuer that chases the player through terrain and rainbows.
    /// </summary>
    public static EnemyActor CreateHurryUpPursuer(
        Vector2 position,
        bool facingRight,
        string spriteKey = "monster_ghost")
    {
        var (w, h) = GetSpriteDimensions(spriteKey);
        return new EnemyActor(
            position,
            HurryUpPursuerCallbackId,
            spriteKey,
            w,
            h,
            SpecialEnemyBehaviors.CallbackHurryUp,
            facingRight,
            isIndestructible: true);
    }

    /// <summary>
    /// Returns whether the given behavior callback ID is registered with any enemy behavior table.
    /// </summary>
    public static bool IsSupportedCallback(int callbackId) =>
        GroundEnemyBehaviors.TryGet(callbackId) is not null
        || AerialEnemyBehaviors.TryGet(callbackId) is not null
        || SpecialEnemyBehaviors.TryGet(callbackId) is not null;

    /// <summary>
    /// Resolves a behavior callback ID to its shared IEnemyBehavior instance.
    /// </summary>
    internal static IEnemyBehavior ResolveBehavior(int callbackId)
    {
        IEnemyBehavior? behavior = GroundEnemyBehaviors.TryGet(callbackId)
            ?? AerialEnemyBehaviors.TryGet(callbackId)
            ?? SpecialEnemyBehaviors.TryGet(callbackId);

        if (behavior is null)
            throw new ArgumentException($"Unsupported ROM enemy update callback 0x{callbackId:X}.", nameof(callbackId));

        return behavior;
    }

    /// <summary>
    /// Returns the sprite width and height in pixels for the given enemy sprite key.
    /// </summary>
    public static (int Width, int Height) GetSpriteDimensions(string spriteKey) => spriteKey switch
    {
        "ladybug" => (16, 16),
        "bee" => (16, 16),
        "combat_bomb" => (16, 16),
        "arkanoid_plate" => (16, 16),
        "arkanoid_cone" => (16, 16),
        "arkanoid_cube" => (16, 16),
        "arkanoid_sphere" => (16, 16),
        "arkanoid_pyramid" => (16, 16),
        "arkanoid_molecule" => (16, 16),
        "darius_turret" => (16, 16),
        "insect_cocoon" => (32, 16),
        "toy_slinky" => (32, 16),
        _ => (32, 32)
    };

    /// <summary>
    /// Returns the total number of animation frames in the sprite sheet for the given enemy sprite key.
    /// </summary>
    public static int GetSpriteFrames(string spriteKey) => spriteKey switch
    {
        "caterpillar" => 8,
        "yellow_grub" => 8,
        "insect_cocoon" => 4,
        "ladybug" => 14,
        "bee" => 6,
        "spider" => 8,
        "combat_tank" => 8,
        "combat_missile_truck" => 8,
        "combat_helicopter" => 6,
        "combat_plane" => 4,
        "combat_cannon" => 6,
        "combat_bunker_soldier" => 7,
        "combat_bomb" => 10,
        "frankenstein_kid" => 8,
        "wolfman_kid" => 8,
        "monster_ghost" => 3,
        "monster_skeleton" => 4,
        "monster_bat" => 9,
        "monster_vampire" => 5,
        "monster_cyclops" => 4,
        "toy_chomper" => 4,
        "toy_boxing_glove" => 2,
        "toy_clown" => 8,
        "toy_popgun" => 3,
        "toy_teddy_puppet" => 5,
        "toy_slinky" => 5,
        "arkanoid_plate" => 12,
        "arkanoid_cone" => 8,
        "arkanoid_cube" => 6,
        "arkanoid_sphere" => 4,
        "arkanoid_pyramid" => 11,
        "arkanoid_molecule" => 7,
        "robot_walker" => 8,
        "robot_box" => 6,
        "robot_jet" => 3,
        "robot_wrench" => 4,
        "robot_nut_and_bolt" => 8,
        "robot_rocket" => 6,
        "dragon_oni" => 6,
        "dragon_silver_knight" => 6,
        "dragon_gold_knight" => 6,
        "dragon_mini" => 4,
        "dragon_viking_orc" => 4,
        "dragon_lantern_ghost" => 4,
        "dragon_slime" => 6,
        "magical_horned_knight" => 8,
        "magical_golem" => 8,
        "magical_bishop" => 8,
        "magical_wizard" => 7,
        "magical_reaper" => 4,
        "darius_mecha_walker" => 4,
        "darius_spider_mine" => 3,
        "darius_silver_fighter" => 8,
        "darius_buggy" => 8,
        "darius_orb_pod" => 4,
        "darius_bat_ship" => 3,
        "darius_turret" => 5,
        "bubble_pulpul" => 2,
        "bubble_banebou" => 4,
        "bubble_zenchan" => 4,
        "bubble_mighta" => 4,
        "bubble_hidegons" => 4,
        "bubble_drunk" => 3,
        "bubble_invader" => 4,
        "bubble_monsta" => 2,
        _ => 1
    };
}

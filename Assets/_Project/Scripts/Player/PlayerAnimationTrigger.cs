using TowerOfBabel.Players;

namespace TowerOfBabel
{
    /// <summary>
    /// One-shot or held animation actions a player avatar can play. The byte value is replicated in
    /// <see cref="PlayerStateSnapshot"/> and doubles as the animator's <c>ActionId</c>, so values are fixed: append new
    /// entries inside their group's range and never renumber. Bit 7 (<see cref="PlayerAnimationTriggers.MirrorFlag"/>)
    /// marks a mirrored (left-handed) work action; see <see cref="PlayerAnimationTriggers"/>.
    /// </summary>
    public enum PlayerAnimationTrigger : byte
    {
        None = 0,
        CancelAnimation = 1,
        Jump = 2,

        // Construction, chosen by how high the part being built is (10-19).
        BuildGround = 10,
        BuildKnee = 11,
        BuildChest = 12,
        BuildHead = 13,

        // Gathering, chosen by where the resource node sits (20-29).
        GatherGround = 20,
        GatherKnee = 21,
        GatherChest = 22,
        GatherHead = 23,
        // Mining rock with the pickaxe, by the same reach bands (still gathering, so it mirrors and reports Gather).
        MineGround = 24,
        MineKnee = 25,
        MineChest = 26,
        MineHead = 27,

        // Processing, one per machine process kind (30-39), in ProcessorMachineAnimation.ProcessKind order.
        ProcessCrush = 30,
        ProcessMelt = 31,
        ProcessMill = 32,
        ProcessPress = 33,
        ProcessSpin = 34,
        ProcessGrow = 35,
        ProcessSmelt = 36,

        // Emote wheel dances (40-59).
        DanceGrooveBounce = 40,
        DanceKneePop = 41,
        DanceDiscoPoint = 42,
        DanceIslandSway = 43,
        DanceSkyWave = 44,
        DanceSprinkler = 45,
        DanceSpinStep = 46,
        DanceWhirlwind = 47,
        DanceHighKick = 48,
        DanceAirplaneGlide = 49,

        // Fishing at the lakes (60-69). The rod, line and fish are drawn by FishingPresenter.
        /// <summary>Throw the line, then wait holding the rod.</summary>
        FishCast = 60,
        /// <summary>Fight a hooked fish during the skill check.</summary>
        FishFight = 61,
        /// <summary>Yank the fish out of the water, then hold it up in both hands to show it off.</summary>
        FishLand = 62,
        /// <summary>Reel the line back in (after a miss, or when giving up).</summary>
        FishReel = 63
    }

    public enum PlayerAnimationCategory : byte { None, System, Build, Gather, Process, Dance, Fish }

    /// <summary>The tool an avatar holds while an action plays.</summary>
    public enum HeldTool : byte { None, Hammer, Pickaxe }

    /// <summary>Classification and presentation data shared by the local avatar, remote avatars and the animator builder.</summary>
    public static class PlayerAnimationTriggers
    {
        public const byte MirrorFlag = 0x80;

        public static bool IsMirrored(PlayerAnimationTrigger trigger) => ((byte)trigger & MirrorFlag) != 0;

        public static PlayerAnimationTrigger WithoutMirror(PlayerAnimationTrigger trigger) =>
            (PlayerAnimationTrigger)((byte)trigger & ~MirrorFlag);

        /// <summary>The left-handed version of a work action. Other actions are returned unchanged.</summary>
        public static PlayerAnimationTrigger Mirrored(PlayerAnimationTrigger trigger)
        {
            PlayerAnimationCategory category = Category(trigger);
            return category is PlayerAnimationCategory.Build or PlayerAnimationCategory.Gather
                ? (PlayerAnimationTrigger)((byte)WithoutMirror(trigger) | MirrorFlag)
                : trigger;
        }

        public static PlayerAnimationCategory Category(PlayerAnimationTrigger trigger)
        {
            byte id = (byte)WithoutMirror(trigger);
            if (id == 0) return PlayerAnimationCategory.None;
            if (id < 10) return PlayerAnimationCategory.System;
            if (id < 20) return PlayerAnimationCategory.Build;
            if (id < 30) return PlayerAnimationCategory.Gather;
            if (id < 40) return PlayerAnimationCategory.Process;
            if (id < 60) return PlayerAnimationCategory.Dance;
            if (id < 70) return PlayerAnimationCategory.Fish;
            return PlayerAnimationCategory.None;
        }

        public static bool IsDance(PlayerAnimationTrigger trigger) =>
            Category(trigger) == PlayerAnimationCategory.Dance && System.Enum.IsDefined(typeof(PlayerAnimationTrigger), trigger);

        /// <summary>True for the fishing actions (cast, fight, land, reel).</summary>
        public static bool IsFishing(PlayerAnimationTrigger trigger) =>
            Category(trigger) == PlayerAnimationCategory.Fish && System.Enum.IsDefined(typeof(PlayerAnimationTrigger), trigger);

        public static bool IsWork(PlayerAnimationTrigger trigger) =>
            Category(trigger) is PlayerAnimationCategory.Build or PlayerAnimationCategory.Gather or PlayerAnimationCategory.Process
            && System.Enum.IsDefined(typeof(PlayerAnimationTrigger), WithoutMirror(trigger));

        /// <summary>The replicated state an action reports while it plays.</summary>
        public static PlayerAnimationState StateFor(PlayerAnimationTrigger trigger) => Category(trigger) switch
        {
            PlayerAnimationCategory.Build => PlayerAnimationState.Build,
            PlayerAnimationCategory.Gather => PlayerAnimationState.Gather,
            PlayerAnimationCategory.Process => PlayerAnimationState.Process,
            PlayerAnimationCategory.Dance => PlayerAnimationState.Dance,
            PlayerAnimationCategory.Fish => PlayerAnimationState.Fish,
            _ => WithoutMirror(trigger) == PlayerAnimationTrigger.Jump ? PlayerAnimationState.Jump : PlayerAnimationState.Idle
        };

        /// <summary>
        /// Metres both hands are raised by IK on top of the clip, for reach bands no clip strikes exactly: a kneeling
        /// hammer stroke lifted to knee height, the wall stroke lifted to head height, the standing pick lifted overhead.
        /// </summary>
        public static float HandLift(PlayerAnimationTrigger trigger) => WithoutMirror(trigger) switch
        {
            PlayerAnimationTrigger.BuildKnee => .25f,
            PlayerAnimationTrigger.BuildChest => .1f,
            PlayerAnimationTrigger.BuildHead => .25f,
            PlayerAnimationTrigger.GatherHead => .3f,
            PlayerAnimationTrigger.MineHead => .15f,
            _ => 0f
        };

        /// <summary>True for the pickaxe swings used on rock nodes.</summary>
        public static bool IsMining(PlayerAnimationTrigger trigger) =>
            WithoutMirror(trigger) is >= PlayerAnimationTrigger.MineGround and <= PlayerAnimationTrigger.MineHead;

        /// <summary>
        /// The hammer for every build step and for forging at the smelter's anvil, the pickaxe for mining rock, empty
        /// hands otherwise.
        /// </summary>
        public static HeldTool ToolFor(PlayerAnimationTrigger trigger) =>
            Category(trigger) == PlayerAnimationCategory.Build || WithoutMirror(trigger) == PlayerAnimationTrigger.ProcessSmelt ? HeldTool.Hammer
            : IsMining(trigger) ? HeldTool.Pickaxe
            : HeldTool.None;

        /// <summary>Walking off cancels everything but the jump.</summary>
        public static bool IsCancelableByMovement(PlayerAnimationTrigger trigger) =>
            trigger != PlayerAnimationTrigger.None &&
            trigger != PlayerAnimationTrigger.Jump &&
            trigger != PlayerAnimationTrigger.CancelAnimation;
    }
}

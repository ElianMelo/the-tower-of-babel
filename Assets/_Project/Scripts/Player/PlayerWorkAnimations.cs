using System.Collections.Generic;
using TowerOfBabel.Resources.Interaction;
using UnityEngine;

namespace TowerOfBabel
{
    /// <summary>How high above the player's feet a work target is.</summary>
    public enum ReachHeight : byte { Ground, Knee, Chest, Head }

    /// <summary>
    /// Picks the work animation for building, gathering and processing from where the target is. Heights are metres
    /// above the player's feet; the bands follow where the FrutigirGirl avatar's hands land in each clip (kneeling
    /// hammer stroke 0.3 m, squatting pick 0.6 m, standing pick 1.3 m, wall stroke 1.4 m).
    /// </summary>
    public static class PlayerWorkAnimations
    {
        public const float KneeHeight = .3f, ChestHeight = .8f, HeadHeight = 1.45f;
        /// <summary>Targets closer than this to the body's centre line count as straight ahead (right-handed).</summary>
        public const float SideDeadZone = .15f;

        public static ReachHeight ClassifyReach(float heightAboveFeet) =>
            heightAboveFeet < KneeHeight ? ReachHeight.Ground
            : heightAboveFeet < ChestHeight ? ReachHeight.Knee
            : heightAboveFeet < HeadHeight ? ReachHeight.Chest
            : ReachHeight.Head;

        public static PlayerAnimationTrigger Build(ReachHeight reach, bool leftHanded = false)
        {
            var trigger = (PlayerAnimationTrigger)((byte)PlayerAnimationTrigger.BuildGround + (byte)reach);
            return leftHanded ? PlayerAnimationTriggers.Mirrored(trigger) : trigger;
        }

        public static PlayerAnimationTrigger Gather(ReachHeight reach, bool leftHanded = false)
        {
            var trigger = (PlayerAnimationTrigger)((byte)PlayerAnimationTrigger.GatherGround + (byte)reach);
            return leftHanded ? PlayerAnimationTriggers.Mirrored(trigger) : trigger;
        }

        /// <summary>Pickaxe swing for a rock node: two-handed at the ground and overhead, one-handed in between.</summary>
        public static PlayerAnimationTrigger Mine(ReachHeight reach, bool leftHanded = false)
        {
            var trigger = (PlayerAnimationTrigger)((byte)PlayerAnimationTrigger.MineGround + (byte)reach);
            return leftHanded ? PlayerAnimationTriggers.Mirrored(trigger) : trigger;
        }

        /// <summary>Rock is mined with the pickaxe; everything else is picked by hand.</summary>
        public static bool IsRock(Resources.ResourceType type) =>
            type is Resources.ResourceType.Stone or Resources.ResourceType.IronStone;

        public static PlayerAnimationTrigger Process(ProcessorMachineAnimation.ProcessKind kind) =>
            (PlayerAnimationTrigger)((byte)PlayerAnimationTrigger.ProcessCrush + (byte)kind);

        /// <summary>Build animation for a construction target whose top is at <paramref name="target"/>.</summary>
        public static PlayerAnimationTrigger BuildFor(Transform actor, Vector3 feet, Vector3 target) =>
            Build(ClassifyReach(target.y - feet.y), IsOnLeft(actor, target));

        /// <summary>Gather animation for a resource node at <paramref name="target"/>.</summary>
        public static PlayerAnimationTrigger GatherFor(Transform actor, Vector3 feet, Vector3 target) =>
            Gather(ClassifyReach(target.y - feet.y), IsOnLeft(actor, target));

        /// <summary>Pickaxe swing for a rock node at <paramref name="target"/>.</summary>
        public static PlayerAnimationTrigger MineFor(Transform actor, Vector3 feet, Vector3 target) =>
            Mine(ClassifyReach(target.y - feet.y), IsOnLeft(actor, target));

        /// <summary>True when <paramref name="target"/> is clearly to the left of where <paramref name="actor"/> faces.</summary>
        public static bool IsOnLeft(Transform actor, Vector3 target)
        {
            if (actor == null) return false;
            Vector3 local = actor.InverseTransformPoint(target);
            return local.x < -SideDeadZone;
        }

        /// <summary>
        /// Feet height of the player owning <paramref name="actor"/>: the avatar root (which stands on the floor), or the
        /// bottom of its character controller.
        /// </summary>
        public static Vector3 FeetOf(Transform actor)
        {
            if (actor == null) return Vector3.zero;
            var visuals = actor.GetComponentInChildren<PlayerVisuals>(true);
            if (visuals != null) return visuals.transform.position;
            var controller = actor.GetComponent<CharacterController>();
            return controller != null ? new Vector3(actor.position.x, controller.bounds.min.y, actor.position.z) : actor.position;
        }
    }

    /// <summary>The emote wheel's dances, in wheel order.</summary>
    public static class PlayerDances
    {
        public readonly struct Dance
        {
            public readonly PlayerAnimationTrigger Trigger;
            public readonly string Name;
            public Dance(PlayerAnimationTrigger trigger, string name) { Trigger = trigger; Name = name; }
        }

        public static readonly IReadOnlyList<Dance> All = new[]
        {
            new Dance(PlayerAnimationTrigger.DanceGrooveBounce, "Groove Bounce"),
            new Dance(PlayerAnimationTrigger.DanceKneePop, "Knee Pop"),
            new Dance(PlayerAnimationTrigger.DanceDiscoPoint, "Disco Point"),
            new Dance(PlayerAnimationTrigger.DanceIslandSway, "Island Sway"),
            new Dance(PlayerAnimationTrigger.DanceSkyWave, "Sky Wave"),
            new Dance(PlayerAnimationTrigger.DanceSprinkler, "Sprinkler"),
            new Dance(PlayerAnimationTrigger.DanceSpinStep, "Spin Step"),
            new Dance(PlayerAnimationTrigger.DanceWhirlwind, "Whirlwind"),
            new Dance(PlayerAnimationTrigger.DanceHighKick, "High Kick"),
            new Dance(PlayerAnimationTrigger.DanceAirplaneGlide, "Airplane Glide")
        };
    }
}

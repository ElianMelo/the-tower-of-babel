using TMPro;
using UnityEngine;

namespace TowerOfBabel.Fishing
{
    /// <summary>
    /// The fishing kit's models and materials, loaded from <c>Resources/FishingAssets</c>. Written by
    /// <c>FishingAuthoring</c> (Tower of Babel/Fishing/Install fishing). Models come from
    /// Tools/BuildingAero/build_fishing.py and carry legacy <see cref="Animation"/> clips named after their actions.
    /// </summary>
    [CreateAssetMenu(fileName = "FishingAssets", menuName = "Tower of Babel/Fishing/Assets")]
    public sealed class FishingAssets : ScriptableObject
    {
        /// <summary>
        /// Render queue for everything fishing draws over the lake (line, splashes, the catch label). The lake's
        /// Stylized Water is transparent yet writes depth at queue 3001, so transparent things queued before it were
        /// painted over wherever water lay behind them; after it they depth-test against the waves instead.
        /// </summary>
        public const int OverWaterQueue = 3010;

        public const string ResourcePath = "FishingAssets";

        [Tooltip("Rod model: origin at the grip, +Y up the blank, +Z the reel side. Clips: Idle, Cast, Wait, Fight, Reel, Release.")]
        public GameObject Rod;
        [Tooltip("Bobber and lure: origin at the waterline. Clips: Fly, Float, Nibble, Bite.")]
        public GameObject Bait;
        [Tooltip("One fish per FishSpecies, in enum order. Origin at the body centre, nose +Z. Clips: Swim, Flap, Fight.")]
        public GameObject[] Fish = new GameObject[5];
        [Tooltip("The line from the rod tip to the bobber (an unlit, slightly glowing material).")]
        public Material Line;
        [Tooltip("Dark translucent silhouette for the fish circling the bobber before it bites.")]
        public Material Shadow;
        [Tooltip("Soft additive particle material; its texture is generated at runtime.")]
        public Material Fx;
        [Tooltip("Fonts for the skill-check wheel, the catch card and the label over a held fish (the Aero UI fonts).")]
        public TMP_FontAsset Font, BoldFont;
        [Tooltip("The shared Aero UI glass (FrostedGlass) for the hint pill, the catch card and the skill-check plate.")]
        public Material Glass;
        [Tooltip("The shared pearl glass (PearlGlass) for round icon wells and the key orb.")]
        public Material PearlGlass;
        [Tooltip("The shared floating-caption text material (ExperienceCaption) for the verdict over the world.")]
        public Material Caption;
        [Tooltip("The small Fishing icon from the Aero icon family (FishSmall).")]
        public Sprite Icon;

        private static FishingAssets loaded;

        public static FishingAssets Load()
        {
            if (loaded == null) loaded = UnityEngine.Resources.Load<FishingAssets>(ResourcePath);
            return loaded;
        }

        public GameObject FishModel(FishSpecies species)
        {
            int index = (int)species;
            return Fish != null && index >= 0 && index < Fish.Length ? Fish[index] : null;
        }
    }

    /// <summary>Plays the legacy clips the fishing models were imported with.</summary>
    public static class FishingClips
    {
        public const string RodIdle = "Idle", RodCast = "Cast", RodWait = "Wait", RodFight = "Fight", RodReel = "Reel", RodRelease = "Release";
        public const string BaitFly = "Fly", BaitFloat = "Float", BaitNibble = "Nibble", BaitBite = "Bite";
        public const string FishSwim = "Swim", FishFlap = "Flap", FishFight = "Fight";

        /// <summary>Cross-fades to <paramref name="clip"/> unless it is already playing (or <paramref name="restart"/>).</summary>
        public static bool Play(Animation animation, string clip, float fade = .15f, float speed = 1f, bool restart = false)
        {
            if (animation == null) return false;
            AnimationState state = animation[clip];
            if (state == null) return false;
            state.speed = speed;
            if (!restart && animation.IsPlaying(clip)) return true;
            if (restart) state.time = 0f;
            if (fade <= 0f) animation.Play(clip);
            else animation.CrossFade(clip, fade);
            return true;
        }

        public static string Current(Animation animation)
        {
            if (animation == null) return null;
            string best = null;
            float weight = 0f;
            foreach (AnimationState state in animation)
                if (animation.IsPlaying(state.name) && state.weight >= weight) { best = state.name; weight = state.weight; }
            return best;
        }
    }
}

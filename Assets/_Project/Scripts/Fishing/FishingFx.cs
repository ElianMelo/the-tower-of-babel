using UnityEngine;

namespace TowerOfBabel.Fishing
{
    /// <summary>
    /// Shared, bounded particle bursts for fishing: splashes, ripple rings, droplets, rarity sparkles and bubbles. One
    /// pool of five particle systems serves every line in view. Textures are generated at runtime; the material comes
    /// from <see cref="FishingAssets.Fx"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FishingFx : MonoBehaviour
    {
        private const int MaxParticles = 160;
        private static FishingFx instance;
        private ParticleSystem splash, ring, sparkle, bubble, mist;

        public static FishingFx Instance
        {
            get
            {
                if (instance != null || !Application.isPlaying) return instance;
                var go = new GameObject("FishingFx");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<FishingFx>();
                instance.Build();
                return instance;
            }
        }

        public static bool Available => Application.isPlaying && Instance != null && instance.splash != null;

        private void Build()
        {
            FishingAssets assets = FishingAssets.Load();
            if (assets == null || assets.Fx == null) return;
            Material dot = new(assets.Fx) { name = "FishingFx Dot", mainTexture = Bake("FishingFx dot", (r, a) => Mathf.Pow(Mathf.Clamp01(1 - r / .5f), 1.6f)) };
            Material ringMat = new(assets.Fx) { name = "FishingFx Ring", mainTexture = Bake("FishingFx ring", (r, a) => Mathf.Exp(-Mathf.Pow((r - .42f) / .035f, 2)) + .25f * Mathf.Exp(-Mathf.Pow((r - .36f) / .05f, 2))) };
            Material star = new(assets.Fx) { name = "FishingFx Star", mainTexture = Bake("FishingFx star", (r, a) =>
            {
                float spikes = Mathf.Pow(Mathf.Abs(Mathf.Cos(a * 2f)), 24f);
                return Mathf.Clamp01(Mathf.Exp(-r * 18f) * 1.4f + spikes * Mathf.Exp(-r * 6f));
            }) };
            Material bubbleMat = new(assets.Fx) { name = "FishingFx Bubble", mainTexture = Bake("FishingFx bubble", (r, a) =>
                Mathf.Clamp01(Mathf.Exp(-Mathf.Pow((r - .4f) / .06f, 2)) + .9f * Mathf.Exp(-Mathf.Pow((new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r - new Vector2(-.15f, .17f)).magnitude / .06f, 2)))) };

            splash = Make("Splash", dot, 1.1f, gravity: 1.6f, velocityStretch: true);
            ring = Make("Ring", ringMat, 1.3f, gravity: 0f, flat: true);
            sparkle = Make("Sparkle", star, 1.2f, gravity: -.15f);
            bubble = Make("Bubble", bubbleMat, 1.6f, gravity: -.25f);
            mist = Make("Mist", dot, .9f, gravity: .3f);
        }

        private ParticleSystem Make(string name, Material material, float lifetime, float gravity, bool flat = false, bool velocityStretch = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false; main.playOnAwake = false;
            main.maxParticles = MaxParticles;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * .6f, lifetime);
            main.startSpeed = 0f;
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var emission = ps.emission; emission.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            var col = ps.colorOverLifetime; col.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .08f), new GradientAlphaKey(.8f, .6f), new GradientAlphaKey(0, 1) });
            col.color = gradient;
            var size = ps.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, flat ? AnimationCurve.EaseInOut(0, .25f, 1, 1.6f) : AnimationCurve.EaseInOut(0, 1, 1, .35f));
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (flat)
            {
                renderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            }
            else if (velocityStretch)
            {
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = .06f; renderer.lengthScale = 1.2f;
            }
            ps.Play();
            return ps;
        }

        private static void Emit(ParticleSystem ps, Vector3 position, Vector3 velocity, float size, Color color, float lifetime)
        {
            if (ps == null) return;
            var p = new ParticleSystem.EmitParams
            {
                position = position, velocity = velocity, startSize = size, startColor = color, startLifetime = lifetime,
                applyShapeToPosition = false, rotation = Random.Range(0f, 360f)
            };
            ps.Emit(p, 1);
        }

        private static readonly Color Water = new(.78f, .95f, 1f, .9f);

        /// <summary>A crown of droplets thrown up from the water, a ripple ring and a puff of mist.</summary>
        public static void Splash(Vector3 at, float strength)
        {
            if (!Available) return;
            float s = Mathf.Clamp(strength, .2f, 4f);
            int drops = Mathf.RoundToInt(Mathf.Lerp(6, 26, s / 4f));
            for (int i = 0; i < drops; i++)
            {
                Vector2 d = Random.insideUnitCircle.normalized * Random.Range(.3f, 1f);
                Emit(instance.splash, at + new Vector3(d.x, 0, d.y) * .06f * s,
                    new Vector3(d.x * 1.2f, Random.Range(2f, 3.8f), d.y * 1.2f) * Mathf.Sqrt(s), Random.Range(.03f, .07f) * Mathf.Sqrt(s), Water, Random.Range(.5f, .9f));
            }
            for (int i = 0; i < 3; i++)
                Emit(instance.mist, at + Random.insideUnitSphere * .1f * s, Vector3.up * Random.Range(.2f, .5f), Random.Range(.25f, .4f) * s, new Color(1, 1, 1, .35f), .6f);
            Ring(at, s);
        }

        /// <summary>A ripple ring spreading on the water.</summary>
        public static void Ring(Vector3 at, float strength)
        {
            if (!Available) return;
            Emit(instance.ring, at + Vector3.up * .02f, Vector3.zero, Mathf.Lerp(.5f, 1.4f, Mathf.Clamp01(strength / 3f)), new Color(.85f, .98f, 1f, .7f), Random.Range(1.1f, 1.5f));
        }

        /// <summary>A burst of rarity-coloured stars around a catch.</summary>
        public static void Sparkle(Vector3 at, Color color, int count, float radius)
        {
            if (!Available) return;
            for (int i = 0; i < count; i++)
            {
                Vector3 d = Random.onUnitSphere;
                Emit(instance.sparkle, at + d * radius * .4f, d * Random.Range(.6f, 1.8f) * Mathf.Max(.5f, radius), Random.Range(.08f, .2f) * Mathf.Max(.6f, radius),
                    Color.Lerp(color, Color.white, Random.Range(0f, .45f)), Random.Range(.6f, 1.1f));
            }
        }

        /// <summary>Glass bubbles drifting up from a point (a fish leaving, a catch put away).</summary>
        public static void Bubbles(Vector3 at, int count, float radius)
        {
            if (!Available) return;
            for (int i = 0; i < count; i++)
                Emit(instance.bubble, at + Random.insideUnitSphere * radius, new Vector3(Random.Range(-.15f, .15f), Random.Range(.4f, 1f), Random.Range(-.15f, .15f)),
                    Random.Range(.05f, .14f) * Mathf.Max(.5f, radius * 2f), new Color(.8f, .97f, 1f, .9f), Random.Range(.8f, 1.5f));
        }

        /// <summary>Droplets falling off a fish lifted out of the water.</summary>
        public static void Drip(Vector3 at, float radius)
        {
            if (!Available) return;
            Emit(instance.splash, at + Random.insideUnitSphere * radius, new Vector3(0, -.5f, 0), Random.Range(.02f, .045f), Water, .6f);
        }

        private static Texture2D Bake(string name, System.Func<float, float, float> alpha)
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + .5f) / size - .5f, v = (y + .5f) / size - .5f;
                pixels[y * size + x] = new Color(1, 1, 1, Mathf.Clamp01(alpha(Mathf.Sqrt(u * u + v * v), Mathf.Atan2(v, u))));
            }
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}

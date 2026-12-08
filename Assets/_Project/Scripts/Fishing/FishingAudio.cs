using UnityEngine;

namespace TowerOfBabel.Fishing
{
    public enum FishingSound { Whoosh, Plunk, Nibble, Bite, Reel, Tick, Perfect, Good, Miss, Catch, Legendary, PutAway }

    /// <summary>
    /// Synthesized fishing cues (glassy, watery, quiet), generated once like <c>AeroUIAudio</c>, so the kit needs no
    /// audio assets. World cues play from a line's own spatial source; UI cues are 2D.
    /// </summary>
    public static class FishingAudio
    {
        private const int Rate = 22050;
        private static AudioClip[] clips;

        private static float[][] synthesized;
        private static System.Threading.Tasks.Task warming;
        private static int uploaded;

        public static AudioClip Clip(FishingSound sound)
        {
            clips ??= new AudioClip[Count];
            AudioClip clip = clips[(int)sound];
            if (clip != null) return clip;
            // Use the prewarmed samples when the worker has them; otherwise synthesise this one cue now.
            float[] data = warming != null && warming.IsCompleted && synthesized != null ? synthesized[(int)sound] : null;
            return clips[(int)sound] = Upload(sound, data ?? Synthesize(sound));
        }

        private static int Count => System.Enum.GetValues(typeof(FishingSound)).Length;

        /// <summary>Starts synthesising every cue on a worker thread (pure maths, no Unity API).</summary>
        public static void BeginPrewarm()
        {
            if (warming != null) return;
            var all = (FishingSound[])System.Enum.GetValues(typeof(FishingSound));
            var results = new float[all.Length][];
            warming = System.Threading.Tasks.Task.Run(() =>
            {
                foreach (FishingSound sound in all) results[(int)sound] = Synthesize(sound);
                synthesized = results;
            });
        }

        /// <summary>Uploads one prewarmed cue per call (cheap, main thread); true once every cue is ready.</summary>
        public static bool PrewarmStep()
        {
            BeginPrewarm();
            if (!warming.IsCompleted) return false;
            int count = Count;
            while (uploaded < count && clips != null && clips[uploaded] != null) uploaded++;
            if (uploaded >= count) return true;
            Clip((FishingSound)uploaded++);
            return uploaded >= count;
        }

        private static AudioClip Upload(FishingSound sound, float[] data)
        {
            var clip = AudioClip.Create("Fishing" + sound, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        public static void Play(AudioSource source, FishingSound sound, float volume = 1f, float pitch = 1f)
        {
            if (source == null || !Application.isPlaying) return;
            source.pitch = pitch * Random.Range(.96f, 1.04f);
            source.PlayOneShot(Clip(sound), volume * TowerOfBabel.Rendering.AeroAudio.Vfx);
        }

        /// <summary>The cue's samples. Thread-safe: only System maths and Mathf.</summary>
        public static float[] Synthesize(FishingSound sound)
        {
            float duration = sound switch
            {
                FishingSound.Whoosh => .5f, FishingSound.Plunk => .35f, FishingSound.Nibble => .12f, FishingSound.Bite => .5f,
                FishingSound.Reel => .32f, FishingSound.Tick => .04f, FishingSound.Perfect => .6f, FishingSound.Good => .35f,
                FishingSound.Miss => .45f, FishingSound.Catch => .7f, FishingSound.Legendary => 1.3f, _ => .45f
            };
            var data = new float[Mathf.CeilToInt(duration * Rate)];
            var random = new System.Random((int)sound * 7919 + 13);
            float noise = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / Rate, u = t / duration;
                float white = (float)random.NextDouble() * 2f - 1f;
                float v;
                switch (sound)
                {
                    case FishingSound.Whoosh: // line zipping off the reel: filtered noise rising then falling
                        noise = Mathf.Lerp(noise, white, Mathf.Lerp(.05f, .35f, Mathf.Sin(Mathf.PI * u)));
                        v = noise * Mathf.Sin(Mathf.PI * u) * .9f + Tone(t, 1400 + 900 * u) * .05f * Mathf.Sin(Mathf.PI * u);
                        break;
                    case FishingSound.Plunk: // bobber landing: a falling water "bloop" and a little noise
                        noise = Mathf.Lerp(noise, white, .25f);
                        v = Tone(t, Mathf.Lerp(520, 180, Mathf.Sqrt(u))) * Mathf.Exp(-u * 6) * .8f + noise * Mathf.Exp(-u * 14) * .5f;
                        break;
                    case FishingSound.Nibble:
                        v = Tone(t, Mathf.Lerp(700, 420, u)) * Mathf.Exp(-u * 8) * .5f;
                        break;
                    case FishingSound.Bite: // a deep plunge and a bright alert chime on top
                        noise = Mathf.Lerp(noise, white, .2f);
                        v = Tone(t, Mathf.Lerp(300, 90, u)) * Mathf.Exp(-u * 4) * .7f + noise * Mathf.Exp(-u * 9) * .4f
                            + (Tone(t, 1320) + Tone(t, 1980) * .5f) * Mathf.Exp(-u * 5) * .25f;
                        break;
                    case FishingSound.Reel: // ratchet clicks
                        float click = Mathf.Repeat(t * 36f, 1f);
                        v = (click < .08f ? white * (1 - click / .08f) : 0f) * .6f + Tone(t, 2600) * (click < .05f ? .15f : 0f);
                        break;
                    case FishingSound.Tick:
                        v = Tone(t, 1900) * Mathf.Exp(-u * 10) * .35f;
                        break;
                    case FishingSound.Perfect: // sparkling major arpeggio
                        v = Arpeggio(t, u, new[] { 1046.5f, 1318.5f, 1568f, 2093f }, .09f) * .45f;
                        break;
                    case FishingSound.Good:
                        v = Arpeggio(t, u, new[] { 880f, 1108.7f }, .1f) * .4f;
                        break;
                    case FishingSound.Miss: // a sagging, muffled thud
                        noise = Mathf.Lerp(noise, white, .1f);
                        v = Tone(t, Mathf.Lerp(330, 150, u)) * Mathf.Exp(-u * 5) * .45f + noise * Mathf.Exp(-u * 12) * .3f;
                        break;
                    case FishingSound.Catch: // splash out of the water then a glassy chime
                        noise = Mathf.Lerp(noise, white, .3f);
                        v = noise * Mathf.Exp(-u * 10) * .55f + Arpeggio(t, u, new[] { 783.99f, 1174.66f, 1567.98f }, .12f) * .35f * Mathf.Clamp01(u * 6);
                        break;
                    case FishingSound.Legendary: // a long shimmering fanfare
                        v = Arpeggio(t, u, new[] { 523.25f, 659.25f, 783.99f, 1046.5f, 1318.5f, 1568f, 2093f }, .11f) * .38f
                            + Tone(t, 2093f + 6 * Mathf.Sin(t * 40)) * .08f * Mathf.Sin(Mathf.PI * u);
                        break;
                    default: // put away: a bubble pop
                        v = Tone(t, Mathf.Lerp(380, 1200, u)) * Mathf.Sin(Mathf.PI * u) * .3f;
                        break;
                }
                data[i] = Mathf.Clamp(v, -1f, 1f);
            }
            return data;
        }

        private static float Tone(float t, float frequency) => Mathf.Sin(2f * Mathf.PI * frequency * t);

        private static float Arpeggio(float t, float u, float[] notes, float step)
        {
            float v = 0f;
            for (int n = 0; n < notes.Length; n++)
            {
                float start = n * step;
                if (t < start) break;
                float local = t - start;
                v += (Tone(local, notes[n]) + .3f * Tone(local, notes[n] * 2f)) * Mathf.Exp(-local * 5f);
            }
            return v / Mathf.Sqrt(notes.Length) * Mathf.Clamp01((1 - u) * 6);
        }
    }
}

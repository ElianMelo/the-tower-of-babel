using System;
using UnityEngine;

namespace TowerOfBabel.Buildings
{
    /// <summary>
    /// An interior aquarium's presentation over its ten build steps. The building's stage meshes are what the far
    /// tower draws: from step 5 they keep only the frame and the sand bed, and a <see cref="FarRenderLayer"/> draws
    /// the glass and water over them as a see-through stand-in with swaying kelp shadows. Up close this swaps in the
    /// detailed near meshes (plinth, frame, aquascape, gaskets and fittings, steps 1-5), plants the animated kelp
    /// with the aquascape at step 3, shows the glass from step 4, fills the water and starts the bubbles at step 5,
    /// and releases one school of fish per step from 6 to 10. Fish swim slow loops inside the water and only animate
    /// while the tank is on screen; the kelp sways in its shader.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FishTank : MonoBehaviour
    {
        public const byte KelpStage = 3;
        public const byte GlassStage = 4;
        public const byte WaterStage = 5;
        public const byte FirstFishStage = 6;

        [Serializable]
        public struct Fish
        {
            [Tooltip("The fish root; its mesh faces +Z.")] public Transform body;
            [Tooltip("The tail fin, pivoted where it meets the body.")] public Transform tail;
            [Tooltip("Build step that releases this fish (6-10).")] public byte stage;
            [Tooltip("Centre of the swim loop, in tank space.")] public Vector3 center;
            [Tooltip("Half extents of the loop: X along the tank, Y the bob, Z across it.")] public Vector3 radii;
            [Tooltip("Loop speed in radians per second; negative swims the other way.")] public float speed;
            public float phase;
            [Tooltip("Tail beats per second.")] public float tailRate;
            [Tooltip("Curves the loop with a curved tank: Z is offset by bend * X squared, in tank space.")] public float bend;
        }

        [SerializeField] private MeshFilter meshFilter;
        [Tooltip("Detailed meshes shown up close, one per build stage (0-10); the Building's stage meshes are the far ones.")]
        [SerializeField] private Mesh[] nearStageMeshes = Array.Empty<Mesh>();
        [SerializeField] private Renderer glass;
        [SerializeField] private Renderer water;
        [SerializeField] private Renderer kelp;
        [SerializeField] private ParticleSystem bubbles;
        [SerializeField] private Fish[] fish = Array.Empty<Fish>();
        [SerializeField, Range(0f, 60f)] private float tailSwing = 24f;

        private byte stage;
        private float clockOffset;

        public byte Stage => stage;
        public Renderer Glass => glass;
        public Renderer Water => water;
        public Renderer Kelp => kelp;
        public ParticleSystem Bubbles => bubbles;
        public int FishCount => fish?.Length ?? 0;
        public Fish GetFish(int index) => fish[index];
        public Mesh GetNearStageMesh(byte buildStage) =>
            nearStageMeshes != null && buildStage < nearStageMeshes.Length ? nearStageMeshes[buildStage] : null;

        /// <summary>Number of fish released at <paramref name="buildStage"/>.</summary>
        public int VisibleFishCount(byte buildStage)
        {
            int count = 0;
            if (fish == null) return 0;
            foreach (var f in fish) if (f.body != null && buildStage >= f.stage) count++;
            return count;
        }

        public void Configure(MeshFilter filter, Mesh[] nearMeshes, Renderer glassRenderer, Renderer waterRenderer,
            Renderer kelpRenderer, ParticleSystem bubbleSystem, Fish[] stock)
        {
            meshFilter = filter; nearStageMeshes = nearMeshes ?? Array.Empty<Mesh>();
            glass = glassRenderer; water = waterRenderer; kelp = kelpRenderer; bubbles = bubbleSystem; fish = stock ?? Array.Empty<Fish>();
            ApplyStage(stage);
        }

        private void Awake()
        {
            // Pooled tanks share one clock; a per-instance offset keeps neighbouring tanks out of step.
            Vector3 p = transform.position;
            clockOffset = Mathf.Repeat(p.x * 12.9898f + p.z * 78.233f, 100f);
        }

        /// <summary>Shows the glass, water, bubbles and fish that belong to the build step.</summary>
        public void ApplyStage(byte buildStage)
        {
            stage = buildStage;
            Mesh near = GetNearStageMesh(buildStage);
            if (meshFilter != null && near != null) meshFilter.sharedMesh = near;
            if (glass != null) glass.enabled = buildStage >= GlassStage;
            if (water != null) water.enabled = buildStage >= WaterStage;
            if (kelp != null) kelp.enabled = buildStage >= KelpStage;
            if (bubbles != null)
            {
                bool bubbling = buildStage >= WaterStage;
                if (bubbling && !bubbles.isPlaying && Application.isPlaying) bubbles.Play(true);
                else if (!bubbling && bubbles.isPlaying) bubbles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                bubbles.gameObject.SetActive(bubbling);
            }
            if (fish == null) return;
            for (int i = 0; i < fish.Length; i++)
            {
                if (fish[i].body == null) continue;
                bool released = buildStage >= fish[i].stage;
                if (fish[i].body.gameObject.activeSelf != released) fish[i].body.gameObject.SetActive(released);
                if (released) Pose(i, Time.time + clockOffset);
            }
        }

        private void Update()
        {
            if (stage < FirstFishStage || fish == null || water == null || !water.isVisible) return;
            float time = Time.time + clockOffset;
            for (int i = 0; i < fish.Length; i++)
                if (fish[i].body != null && stage >= fish[i].stage) Pose(i, time);
        }

        /// <summary>Position, heading and tail of one fish at a time, in tank space.</summary>
        public static void SwimPose(in Fish f, float time, out Vector3 position, out Vector3 heading, out float tailAngle, float swing)
        {
            float angle = f.phase + f.speed * time;
            float s = Mathf.Sin(angle), c = Mathf.Cos(angle);
            // A loop around the tank with a gentle figure-of-eight drift across it and a slow bob.
            position = f.center + new Vector3(f.radii.x * c, f.radii.y * Mathf.Sin(angle * 1.7f + f.phase), f.radii.z * s);
            position.z += f.bend * position.x * position.x;
            heading = new Vector3(-f.radii.x * s, f.radii.y * 1.7f * Mathf.Cos(angle * 1.7f + f.phase) * .35f,
                          f.radii.z * c - 2f * f.bend * position.x * f.radii.x * s) *
                      Mathf.Sign(f.speed == 0 ? 1 : f.speed);
            tailAngle = Mathf.Sin(time * f.tailRate * Mathf.PI * 2f + f.phase * 3f) * swing;
        }

        private void Pose(int index, float time)
        {
            ref Fish f = ref fish[index];
            SwimPose(f, time, out Vector3 position, out Vector3 heading, out float tailAngle, tailSwing);
            f.body.localPosition = position;
            if (heading.sqrMagnitude > 1e-6f) f.body.localRotation = Quaternion.LookRotation(heading, Vector3.up);
            if (f.tail != null) f.tail.localRotation = Quaternion.Euler(0f, tailAngle, 0f);
        }
    }
}

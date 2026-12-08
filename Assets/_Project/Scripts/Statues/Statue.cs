using System;
using System.Collections.Generic;
using TowerOfBabel.Buildings;
using TowerOfBabel.Networking.Statues;
using TowerOfBabel.Networking.Upgrades;
using TowerOfBabel.Resources.Interaction;
using TowerOfBabel.Upgrades;
using TowerOfBabel.World.Chunks;
using UnityEngine;

namespace TowerOfBabel.Statues
{
    /// <summary>
    /// A second-floor statue: a concrete block that players chisel, chunk by chunk, down to the finished figure. The
    /// <see cref="Building"/> on the same object gives it a place in the tower (its interior phase, its stage and the
    /// far tower's ten carving LOD meshes); this component replaces the build prompt with the chisel and, while the
    /// statue is loaded near the player, draws the exact carving every nearby player shares (see
    /// <see cref="NetworkStatueService"/>). Until the first snapshot arrives it shows the stage mesh.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Statue : MonoBehaviour, IInteractable, IServerAuthoritativeInteractable, IInteractionPresentation,
        IInteractionAnimation
    {
        public const float BaseChiselDuration = 1.1f, MinChiselDuration = .25f;
        /// <summary>Chunk radius (voxels) of one strike before any Chunk Size upgrade.</summary>
        public const float BaseChunkRadius = 1.6f, MaxChunkRadius = 6f;

        [SerializeField] private StatueDesign design;
        [SerializeField] private Building building;
        [SerializeField] private MeshFilter meshFilter;
        [Tooltip("Reach of the chisel ray through the block, metres.")]
        [SerializeField, Min(.5f)] private float aimReach = 7f;

        private StatueCarving carving;
        private Mesh carvedMesh;
        private bool carvingKnown, dirty, focused, observing;
        private ChunkKey boundKey;
        private int boundIndex = -1;

        public StatueDesign Design => design;
        public StatueCarving Carving => carving;
        public bool CarvingKnown => carvingKnown;
        public Building Building => building != null ? building : building = GetComponent<Building>();
        public ChunkKey ChunkKey => Building != null ? Building.ChunkKey : default;
        public int LocalIndex => Building != null ? Building.LocalIndex : -1;
        public Mesh CarvedMesh => carvedMesh;

        public event Action ServerRejected;
        public event Action InteractionPresentationChanged;

        public void Configure(StatueDesign statueDesign, Building owner, MeshFilter filter)
        {
            design = statueDesign; building = owner; meshFilter = filter;
        }

        // ------------------------------------------------------------------ IInteractable

        public string ObjectName => StatueGrid.DisplayName(design);
        public string DetailText => IsFinished
            ? "Carving complete"
            : $"Carved {Mathf.FloorToInt(Progress * 100f)}% - chisel away the concrete";
        public Color DetailColor => IsFinished ? new Color(.2f, .62f, .3f) : new Color(.14f, .37f, .47f, 1f);
        public string PromptText => IsFinished ? "Complete" : "Press 'E' to chisel";
        public float Duration => ChiselDuration(NetworkUpgradeService.Instance != null
            ? NetworkUpgradeService.Instance.GetLocalEffect(UpgradeJob.Sculpt, UpgradeEffectType.ChiselSpeed) : 0f,
            NetworkUpgradeService.Instance != null ? NetworkUpgradeService.Instance.GetLocalCheatStat(NetworkUpgradeService.SpeedStatFor(UpgradeJob.Sculpt)) : 1f);
        public bool CanInteract => !IsFinished && Building != null && Building.IsConstructionAvailable && NetworkStatueService.Instance != null;
        public bool ShouldShowInteraction => Building != null && Building.IsConstructionAvailable;

        public bool IsFinished => Building != null && Building.IsComplete || carvingKnown && carving.IsFinished;
        public float Progress => carvingKnown ? carving.Progress : Building != null ? Building.CurrentStage / 10f : 0f;

        /// <summary>Seconds one strike takes with the Sculpting tree's speed bonus and the speed cheat.</summary>
        public static float ChiselDuration(float speedBonus, float speedMultiplier = 1f) =>
            Mathf.Max(.02f, Mathf.Max(MinChiselDuration, BaseChiselDuration - Mathf.Max(0f, speedBonus)) / Mathf.Max(.01f, speedMultiplier));

        /// <summary>Chunk radius (voxels) of one strike with the Sculpting tree's chunk size bonus.</summary>
        public static float ChunkRadius(float chunkBonus) => Mathf.Clamp(BaseChunkRadius + Mathf.Max(0f, chunkBonus), .5f, MaxChunkRadius);

        public void BeginInteraction(GameObject interactor) { }
        public void UpdateInteraction(float normalizedProgress) { }
        public void CancelInteraction() { }
        public void CompleteInteraction(GameObject interactor) => NetworkStatueService.Instance?.NotifyLocalChiselFinished(this);

        public PlayerAnimationTrigger SelectInteractionAnimation(Transform actor, Vector3 feet) =>
            PlayerWorkAnimations.BuildFor(actor, feet, lastAimPoint);

        private Vector3 lastAimPoint;

        public bool RequestServerStart(GameObject interactor)
        {
            int aim = AimedVoxel(interactor);
            lastAimPoint = aim >= 0 ? transform.TransformPoint(StatueGrid.Center(aim)) : transform.position + Vector3.up * 1.5f;
            return NetworkStatueService.Instance != null && NetworkStatueService.Instance.RequestChisel(this, aim, interactor.transform.position);
        }

        public void RequestServerCancel() => NetworkStatueService.Instance?.RequestChiselCancel(this);

        public void RejectByServer() => ServerRejected?.Invoke();

        /// <summary>The voxel under the crosshair, walking the carving (not just the block's box) from the camera.</summary>
        public int AimedVoxel(GameObject interactor)
        {
            Camera view = Camera.main;
            if (view == null) return -1;
            Ray ray = view.ViewportPointToRay(new Vector3(.5f, .5f, 0f));
            Vector3 origin = transform.InverseTransformPoint(ray.origin);
            Vector3 direction = transform.InverseTransformDirection(ray.direction);
            float reach = aimReach + Vector3.Distance(ray.origin, interactor != null ? interactor.transform.position : ray.origin);
            return EnsureCarving().Raycast(origin, direction, reach);
        }

        public void SetInteractionFocused(bool value)
        {
            focused = value;
            Building?.SetInteractionFocused(value);
        }

        // ------------------------------------------------------------------ binding and state

        private StatueCarving EnsureCarving()
        {
            if (carving == null || carving.Design != design)
                carving = StatueCarving.FromStage(design, Building != null ? Building.CurrentStage : (byte)0);
            return carving;
        }

        /// <summary>Called by the Building whenever its stage changes (far LOD, cheats, completion).</summary>
        public void ApplyStage(byte stage)
        {
            EnsureObserving();
            if (!carvingKnown)
            {
                // No snapshot yet: the building's stage mesh stands in.
                EnsureCarving().ResetToStage(stage);
                InteractionPresentationChanged?.Invoke();
                return;
            }
            // The stage and the strike's voxels travel separately (and cheats move the stage alone): when they
            // disagree, ask for the server's carving rather than guess.
            if (StatueCarving.StageFor(carving.RemovedCount, carving.RemovableCount) != stage && observing)
                NetworkStatueService.Instance?.Resync(this);
            // The building just put its stage mesh up; the exact carving goes back over it.
            if (meshFilter == null) meshFilter = GetComponent<MeshFilter>();
            if (carvedMesh != null && meshFilter != null) meshFilter.sharedMesh = carvedMesh;
            InteractionPresentationChanged?.Invoke();
        }

        /// <summary>The server's full carving, received when the statue came near.</summary>
        public void ApplySnapshot(byte[] bits)
        {
            EnsureCarving().FromBits(bits);
            carvingKnown = true;
            MarkDirty();
        }

        /// <summary>Voxels another (or this) player's strike removed.</summary>
        public void ApplyRemoved(IReadOnlyList<int> voxels)
        {
            if (!carvingKnown) return;
            if (carving.Apply(voxels) > 0) MarkDirty();
        }

        private void MarkDirty()
        {
            dirty = true;
            InteractionPresentationChanged?.Invoke();
        }

        private void LateUpdate()
        {
            EnsureObserving();
            if (!dirty || !carvingKnown) return;
            dirty = false;
            if (meshFilter == null) meshFilter = GetComponent<MeshFilter>();
            carvedMesh = StatueMesher.Build(carving, carvedMesh);
            if (meshFilter != null) meshFilter.sharedMesh = carvedMesh;
        }

        /// <summary>Asks the server for the carving (and its strikes) while the statue is bound near the player.</summary>
        private void EnsureObserving()
        {
            Building owner = Building;
            bool bound = owner != null && owner.IsBound && isActiveAndEnabled && Application.isPlaying;
            if (bound && observing && (owner.ChunkKey != boundKey || owner.LocalIndex != boundIndex)) StopObserving();
            if (bound && !observing && NetworkStatueService.Instance != null && NetworkStatueService.Instance.Observe(this))
            {
                observing = true;
                boundKey = owner.ChunkKey;
                boundIndex = owner.LocalIndex;
            }
            else if (!bound && observing) StopObserving();
        }

        private void StopObserving()
        {
            NetworkStatueService.Instance?.StopObserving(this, boundKey, boundIndex);
            observing = false;
            carvingKnown = false;
            boundIndex = -1;
        }

        private void OnDisable()
        {
            if (observing) StopObserving();
        }

        private void OnDestroy()
        {
            if (carvedMesh != null) Destroy(carvedMesh);
        }
    }
}

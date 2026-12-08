using System;
using TowerOfBabel.World;
using UnityEngine;

namespace TowerOfBabel.Fishing
{
    /// <summary>
    /// Where the water is: the ocean surface the lakes reveal (<see cref="AeroTowerTerrain.WaterElevation"/>) and the
    /// terrain under it. The client uses it to find where a cast lands; the server uses it to validate the cast.
    /// </summary>
    public static class FishingWater
    {
        private static AeroTowerTerrain terrain;
        private static float? elevationOverride;
        private static Func<Vector3, float> groundOverride;
        private static readonly RaycastHit[] Hits = new RaycastHit[16];

        /// <summary>Replaces the scene's water for tests; pass null to restore it.</summary>
        public static void Override(float? elevation, Func<Vector3, float> ground)
        {
            elevationOverride = elevation;
            groundOverride = ground;
        }

        public static bool TryGetElevation(out float elevation)
        {
            if (elevationOverride.HasValue) { elevation = elevationOverride.Value; return true; }
            if (terrain == null) terrain = UnityEngine.Object.FindFirstObjectByType<AeroTowerTerrain>(FindObjectsInactive.Include);
            elevation = terrain != null ? terrain.WaterElevation : 0f;
            return terrain != null;
        }

        /// <summary>Height of the ground under <paramref name="point"/>; open ocean beyond the terrain counts as deep.</summary>
        public static float GroundHeight(Vector3 point)
        {
            if (groundOverride != null) return groundOverride(point);
            Terrain land = terrain != null ? terrain.GetComponent<Terrain>() : Terrain.activeTerrain;
            if (land == null || land.terrainData == null) return float.NegativeInfinity;
            Vector3 origin = land.transform.position, size = land.terrainData.size;
            if (point.x < origin.x || point.z < origin.z || point.x > origin.x + size.x || point.z > origin.z + size.z)
                return float.NegativeInfinity;
            return origin.y + land.SampleHeight(point);
        }

        public static bool IsFishable(Vector3 feet, Vector3 point) =>
            TryGetElevation(out float elevation) && FishingRules.IsFishable(feet, point, elevation, GroundHeight(point));

        /// <summary>
        /// Where a cast along <paramref name="aim"/> lands: the first place the ray meets the water with nothing solid
        /// in the way, pulled back to <see cref="FishingRules.MaxCastDistance"/> when aiming further out.
        /// <paramref name="ignore"/> (the player) never blocks the ray.
        /// </summary>
        public static bool TryFindCastPoint(Ray aim, Vector3 feet, Transform ignore, out Vector3 point)
        {
            point = default;
            if (!TryGetElevation(out float elevation) || aim.direction.y >= -1e-4f) return false;
            float along = (elevation - aim.origin.y) / aim.direction.y;
            if (along <= 0f) return false;
            Vector3 water = aim.origin + aim.direction * along;
            Vector3 flat = new(water.x - feet.x, 0f, water.z - feet.z);
            if (flat.magnitude > FishingRules.MaxCastDistance)
            {
                water = new Vector3(feet.x, elevation, feet.z) + flat.normalized * FishingRules.MaxCastDistance;
                along = Vector3.Distance(aim.origin, water);
            }
            // Banks, walls or players between the eye and the water block the cast.
            Vector3 toWater = water - aim.origin;
            int count = Physics.RaycastNonAlloc(aim.origin, toWater.normalized, Hits, Mathf.Max(0f, toWater.magnitude - .05f),
                ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider hit = Hits[i].collider;
                if (hit == null || (ignore != null && hit.transform.IsChildOf(ignore))) continue;
                if (Hits[i].point.y < elevation - .05f) continue; // ground under the surface
                return false;
            }
            point = water;
            return FishingRules.IsFishable(feet, point, elevation, GroundHeight(point));
        }
    }
}

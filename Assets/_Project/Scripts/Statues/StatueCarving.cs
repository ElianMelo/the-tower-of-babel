using System;
using System.Collections.Generic;
using UnityEngine;

namespace TowerOfBabel.Statues
{
    /// <summary>The four statues of the second floor. Byte values follow TowerAssetType.Statue0..Statue3.</summary>
    public enum StatueDesign : byte { Muse = 0, Amphora = 1, Spiral = 2, Orrery = 3 }

    /// <summary>
    /// The voxel grid every statue is carved in: a concrete block <see cref="SizeX"/> x <see cref="SizeY"/> x
    /// <see cref="SizeZ"/> voxels of <see cref="VoxelSize"/> metres, standing on its base centre. Each design is a set
    /// of signed-distance shapes; the voxels inside it are the finished statue, the rest is concrete to chisel away.
    /// </summary>
    public static class StatueGrid
    {
        public const int SizeX = 16, SizeY = 28, SizeZ = 16;
        public const int Count = SizeX * SizeY * SizeZ;
        public const float VoxelSize = .125f;
        public const int DesignCount = 4;
        /// <summary>Block extents in metres (x and z centred on the origin, y from the floor up).</summary>
        public static readonly Vector3 BlockSize = new(SizeX * VoxelSize, SizeY * VoxelSize, SizeZ * VoxelSize);

        public static int Index(int x, int y, int z) => x + SizeX * (z + SizeZ * y);

        public static Vector3Int Coordinates(int index)
        {
            int x = index % SizeX, rest = index / SizeX;
            return new Vector3Int(x, rest / SizeZ, rest % SizeZ);
        }

        public static bool InRange(int x, int y, int z) =>
            x >= 0 && y >= 0 && z >= 0 && x < SizeX && y < SizeY && z < SizeZ;

        /// <summary>Centre of a voxel in the statue's local space (metres).</summary>
        public static Vector3 Center(int x, int y, int z) =>
            new((x + .5f) * VoxelSize - BlockSize.x * .5f, (y + .5f) * VoxelSize, (z + .5f) * VoxelSize - BlockSize.z * .5f);

        public static Vector3 Center(int index)
        {
            Vector3Int c = Coordinates(index);
            return Center(c.x, c.y, c.z);
        }

        /// <summary>The voxel containing a local-space point, or -1 outside the block.</summary>
        public static int IndexAt(Vector3 local)
        {
            int x = Mathf.FloorToInt((local.x + BlockSize.x * .5f) / VoxelSize);
            int y = Mathf.FloorToInt(local.y / VoxelSize);
            int z = Mathf.FloorToInt((local.z + BlockSize.z * .5f) / VoxelSize);
            return InRange(x, y, z) ? Index(x, y, z) : -1;
        }

        private static readonly bool[][] targets = new bool[DesignCount][];
        private static readonly int[][] orders = new int[DesignCount][];

        /// <summary>True for the voxels of the finished statue (never carved away).</summary>
        public static bool[] Target(StatueDesign design)
        {
            int d = Mathf.Clamp((int)design, 0, DesignCount - 1);
            if (targets[d] != null) return targets[d];
            var mask = new bool[Count];
            for (int y = 0; y < SizeY; y++)
            for (int z = 0; z < SizeZ; z++)
            for (int x = 0; x < SizeX; x++)
                mask[Index(x, y, z)] = Distance((StatueDesign)d, Center(x, y, z)) <= 0f;
            return targets[d] = mask;
        }

        /// <summary>
        /// The order the far tower's carving stages remove the concrete in: the voxels farthest from the finished
        /// statue first, so each tenth reads as the block being roughed out toward its shape.
        /// </summary>
        public static int[] CarveOrder(StatueDesign design)
        {
            int d = Mathf.Clamp((int)design, 0, DesignCount - 1);
            if (orders[d] != null) return orders[d];
            bool[] target = Target(design);
            var removable = new List<int>();
            var distance = new Dictionary<int, float>();
            for (int i = 0; i < Count; i++)
            {
                if (target[i]) continue;
                removable.Add(i);
                // Ties broken by height (top first) and index, so the order never changes between runs.
                distance[i] = Distance(design, Center(i));
            }
            removable.Sort((a, b) =>
            {
                int byDistance = distance[b].CompareTo(distance[a]);
                if (byDistance != 0) return byDistance;
                int byHeight = Coordinates(b).y.CompareTo(Coordinates(a).y);
                return byHeight != 0 ? byHeight : a.CompareTo(b);
            });
            return orders[d] = removable.ToArray();
        }

        public static int RemovableCount(StatueDesign design) => CarveOrder(design).Length;

        public static string DisplayName(StatueDesign design) => design switch
        {
            StatueDesign.Amphora => "Amphora Statue",
            StatueDesign.Spiral => "Spiral Statue",
            StatueDesign.Orrery => "Orrery Statue",
            _ => "Muse Statue"
        };

        // ------------------------------------------------------------------ the designs (signed distances, metres)

        /// <summary>Signed distance from a local point to the finished statue: negative inside.</summary>
        public static float Distance(StatueDesign design, Vector3 p)
        {
            // Every statue stands on the same rounded plinth.
            float plinth = RoundBox(p - new Vector3(0f, .3f, 0f), new Vector3(.78f, .3f, .78f), .08f);
            float figure = design switch
            {
                StatueDesign.Amphora => Amphora(p),
                StatueDesign.Spiral => Spiral(p),
                StatueDesign.Orrery => Orrery(p),
                _ => Muse(p)
            };
            return Mathf.Min(plinth, figure);
        }

        /// <summary>A bust: chest and shoulders, neck, head and a bun of hair.</summary>
        private static float Muse(Vector3 p)
        {
            float socle = Cylinder(p - new Vector3(0f, .85f, 0f), .42f, .28f);
            float chest = Ellipsoid(p - new Vector3(0f, 1.62f, 0f), new Vector3(.74f, .58f, .42f));
            float neck = Cylinder(p - new Vector3(0f, 2.2f, .02f), .17f, .22f);
            float head = Ellipsoid(p - new Vector3(0f, 2.66f, .04f), new Vector3(.34f, .42f, .37f));
            float bun = Sphere(p - new Vector3(0f, 2.86f, -.3f), .2f);
            float nose = Ellipsoid(p - new Vector3(0f, 2.62f, .38f), new Vector3(.06f, .1f, .08f));
            return SmoothMin(SmoothMin(SmoothMin(socle, chest, .12f), SmoothMin(neck, head, .1f), .1f), Mathf.Min(bun, nose), .06f);
        }

        /// <summary>A tall vase with a flared lip and two looping handles.</summary>
        private static float Amphora(Vector3 p)
        {
            float h = p.y - .6f;
            if (h < 0f || h > 2.75f) return Mathf.Max(-h, h - 2.75f) + .01f;
            float t = h / 2.75f;
            // Narrow foot, round belly, slim neck, flared lip.
            float radius = .2f + .55f * Mathf.Sin(Mathf.Clamp01(t / .72f) * Mathf.PI) * (t < .72f ? 1f : 0f)
                           + (t >= .72f ? .17f + .2f * Mathf.Pow((t - .72f) / .28f, 2.4f) : 0f);
            radius = Mathf.Max(radius, .17f);
            float body = new Vector2(p.x, p.z).magnitude - radius;
            float left = Torus(new Vector3(p.x - .42f, p.y - 2.62f, p.z), .22f, .055f, true);
            float right = Torus(new Vector3(p.x + .42f, p.y - 2.62f, p.z), .22f, .055f, true);
            return Mathf.Min(body, Mathf.Min(left, right));
        }

        /// <summary>Three ribbons twisting round a slim core, crowned by a sphere.</summary>
        private static float Spiral(Vector3 p)
        {
            float core = Cylinder(p - new Vector3(0f, 1.8f, 0f), .14f, 1.2f);
            float ribbons = float.MaxValue;
            for (int k = 0; k < 3; k++)
            {
                float angle = p.y * 2.4f + k * Mathf.PI * 2f / 3f;
                var axis = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * .42f;
                float d = new Vector2(p.x - axis.x, p.z - axis.y).magnitude - .15f;
                d = Mathf.Max(d, Mathf.Max(.62f - p.y, p.y - 2.95f));
                ribbons = Mathf.Min(ribbons, d);
            }
            float crown = Sphere(p - new Vector3(0f, 3.12f, 0f), .3f);
            return SmoothMin(SmoothMin(core, ribbons, .08f), crown, .1f);
        }

        /// <summary>A column holding a globe circled by a tilted ring.</summary>
        private static float Orrery(Vector3 p)
        {
            float column = Cylinder(p - new Vector3(0f, 1.25f, 0f), .2f, .65f);
            float cup = Ellipsoid(p - new Vector3(0f, 1.98f, 0f), new Vector3(.42f, .16f, .42f));
            float globe = Sphere(p - new Vector3(0f, 2.62f, 0f), .52f);
            Vector3 q = Quaternion.Euler(0f, 0f, 24f) * (p - new Vector3(0f, 2.62f, 0f));
            float ring = Torus(q, .82f, .07f, false);
            return Mathf.Min(SmoothMin(SmoothMin(column, cup, .1f), globe, .06f), ring);
        }

        private static float Sphere(Vector3 p, float r) => p.magnitude - r;

        private static float Ellipsoid(Vector3 p, Vector3 r)
        {
            float k0 = new Vector3(p.x / r.x, p.y / r.y, p.z / r.z).magnitude;
            float k1 = new Vector3(p.x / (r.x * r.x), p.y / (r.y * r.y), p.z / (r.z * r.z)).magnitude;
            return k1 > 1e-6f ? k0 * (k0 - 1f) / k1 : -Mathf.Min(r.x, Mathf.Min(r.y, r.z));
        }

        private static float Cylinder(Vector3 p, float r, float halfHeight)
        {
            var d = new Vector2(new Vector2(p.x, p.z).magnitude - r, Mathf.Abs(p.y) - halfHeight);
            return Mathf.Min(Mathf.Max(d.x, d.y), 0f) + Vector2.Max(d, Vector2.zero).magnitude;
        }

        private static float RoundBox(Vector3 p, Vector3 b, float r)
        {
            Vector3 q = new Vector3(Mathf.Abs(p.x), Mathf.Abs(p.y), Mathf.Abs(p.z)) - b + Vector3.one * r;
            return Vector3.Max(q, Vector3.zero).magnitude + Mathf.Min(Mathf.Max(q.x, Mathf.Max(q.y, q.z)), 0f) - r;
        }

        /// <summary>A torus around Y (or, with <paramref name="upright"/>, standing in the XY plane).</summary>
        private static float Torus(Vector3 p, float major, float minor, bool upright)
        {
            var flat = upright ? new Vector2(new Vector2(p.x, p.y).magnitude - major, p.z) : new Vector2(new Vector2(p.x, p.z).magnitude - major, p.y);
            return flat.magnitude - minor;
        }

        private static float SmoothMin(float a, float b, float k)
        {
            float h = Mathf.Clamp01(.5f + .5f * (b - a) / k);
            return Mathf.Lerp(b, a, h) - k * h * (1f - h);
        }
    }

    /// <summary>
    /// One statue's carving: which concrete voxels have been chiselled away. The finished statue's voxels are never
    /// removed. Pure and deterministic, so the server (which owns it) and every nearby client (which mirror it) agree.
    /// </summary>
    public sealed class StatueCarving
    {
        private readonly bool[] target;
        private readonly bool[] removed = new bool[StatueGrid.Count];

        public StatueDesign Design { get; }
        public int RemovableCount { get; }
        public int RemovedCount { get; private set; }
        public bool IsFinished => RemovedCount >= RemovableCount;
        public float Progress => RemovableCount > 0 ? (float)RemovedCount / RemovableCount : 1f;

        /// <summary>
        /// The build stage the far tower shows: tenths of the concrete carved away, 10 only once every last voxel is
        /// gone (so the floor's interior phase completes only with finished statues).
        /// </summary>
        public byte Stage => StageFor(RemovedCount, RemovableCount);

        public static byte StageFor(int removedCount, int removableCount)
        {
            if (removableCount <= 0 || removedCount >= removableCount) return 10;
            return (byte)Mathf.Clamp(removedCount * 10 / removableCount, 0, 9);
        }

        public StatueCarving(StatueDesign design)
        {
            Design = design;
            target = StatueGrid.Target(design);
            RemovableCount = StatueGrid.RemovableCount(design);
        }

        /// <summary>A carving as far along as a far-tower stage shows it (the carve order's first stage tenths removed).</summary>
        public static StatueCarving FromStage(StatueDesign design, byte stage)
        {
            var carving = new StatueCarving(design);
            carving.ResetToStage(stage);
            return carving;
        }

        public void ResetToStage(byte stage)
        {
            Array.Clear(removed, 0, removed.Length);
            RemovedCount = 0;
            int[] order = StatueGrid.CarveOrder(Design);
            // Rounded up, so the rebuilt carving reports the same stage back.
            int count = stage >= 10 ? order.Length : (order.Length * Mathf.Clamp(stage, 0, 10) + 9) / 10;
            for (int i = 0; i < count; i++) removed[order[i]] = true;
            RemovedCount = count;
        }

        public bool IsTarget(int index) => (uint)index < (uint)StatueGrid.Count && target[index];
        public bool IsRemoved(int index) => (uint)index < (uint)StatueGrid.Count && removed[index];
        public bool IsSolid(int index) => (uint)index < (uint)StatueGrid.Count && !removed[index];

        public bool IsSolid(int x, int y, int z) => StatueGrid.InRange(x, y, z) && !removed[StatueGrid.Index(x, y, z)];

        /// <summary>
        /// One chisel strike at voxel <paramref name="aim"/>: every concrete voxel still standing within
        /// <paramref name="radius"/> voxels of it comes away. Striking the finished stone (or empty air) chips the
        /// nearest concrete instead, so every strike makes progress. Returns the voxels removed.
        /// </summary>
        public List<int> Chisel(int aim, float radius, List<int> result = null)
        {
            result ??= new List<int>();
            result.Clear();
            if (IsFinished) return result;
            radius = Mathf.Clamp(radius, .5f, 12f);
            Vector3Int center = (uint)aim < (uint)StatueGrid.Count ? StatueGrid.Coordinates(aim) : new Vector3Int(StatueGrid.SizeX / 2, StatueGrid.SizeY - 1, StatueGrid.SizeZ / 2);
            RemoveAround(center, radius, result);
            if (result.Count > 0) return result;
            int nearest = NearestConcrete(center);
            if (nearest >= 0) RemoveAround(StatueGrid.Coordinates(nearest), radius, result);
            return result;
        }

        private void RemoveAround(Vector3Int c, float radius, List<int> result)
        {
            int r = Mathf.CeilToInt(radius);
            float r2 = radius * radius;
            for (int y = Mathf.Max(0, c.y - r); y <= Mathf.Min(StatueGrid.SizeY - 1, c.y + r); y++)
            for (int z = Mathf.Max(0, c.z - r); z <= Mathf.Min(StatueGrid.SizeZ - 1, c.z + r); z++)
            for (int x = Mathf.Max(0, c.x - r); x <= Mathf.Min(StatueGrid.SizeX - 1, c.x + r); x++)
            {
                int dx = x - c.x, dy = y - c.y, dz = z - c.z;
                if (dx * dx + dy * dy + dz * dz > r2) continue;
                int i = StatueGrid.Index(x, y, z);
                if (target[i] || removed[i]) continue;
                removed[i] = true;
                RemovedCount++;
                result.Add(i);
            }
        }

        /// <summary>The concrete voxel still standing nearest to <paramref name="c"/> (lowest index on ties), or -1.</summary>
        public int NearestConcrete(Vector3Int c)
        {
            int best = -1, bestDistance = int.MaxValue;
            for (int i = 0; i < StatueGrid.Count; i++)
            {
                if (target[i] || removed[i]) continue;
                Vector3Int p = StatueGrid.Coordinates(i);
                int d = (p - c).sqrMagnitude;
                if (d < bestDistance) { bestDistance = d; best = i; }
            }
            return best;
        }

        /// <summary>Removes the listed voxels (a strike heard from the server); ignores finished-stone and repeated ones.</summary>
        public int Apply(IReadOnlyList<int> indices)
        {
            int applied = 0;
            if (indices == null) return 0;
            foreach (int i in indices)
            {
                if ((uint)i >= (uint)StatueGrid.Count || target[i] || removed[i]) continue;
                removed[i] = true;
                RemovedCount++;
                applied++;
            }
            return applied;
        }

        /// <summary>The removed voxels as a bit field (the snapshot a newly arrived player receives).</summary>
        public byte[] ToBits()
        {
            var bits = new byte[(StatueGrid.Count + 7) / 8];
            for (int i = 0; i < StatueGrid.Count; i++)
                if (removed[i]) bits[i >> 3] |= (byte)(1 << (i & 7));
            return bits;
        }

        public void FromBits(byte[] bits)
        {
            Array.Clear(removed, 0, removed.Length);
            RemovedCount = 0;
            if (bits == null) return;
            for (int i = 0; i < StatueGrid.Count; i++)
            {
                if ((i >> 3) >= bits.Length || (bits[i >> 3] & (1 << (i & 7))) == 0 || target[i]) continue;
                removed[i] = true;
                RemovedCount++;
            }
        }

        /// <summary>
        /// The first solid voxel along a local-space ray (a voxel walk through the block), or -1. Used to aim the
        /// chisel at the stone actually under the crosshair rather than the block's original faces.
        /// </summary>
        public int Raycast(Vector3 origin, Vector3 direction, float maxDistance)
        {
            if (direction.sqrMagnitude < 1e-8f) return -1;
            direction.Normalize();
            var bounds = new Bounds(new Vector3(0f, StatueGrid.BlockSize.y * .5f, 0f), StatueGrid.BlockSize);
            float start = 0f;
            if (!bounds.Contains(origin))
            {
                if (!bounds.IntersectRay(new Ray(origin, direction), out start) || start > maxDistance) return -1;
                start += 1e-4f;
            }
            float step = StatueGrid.VoxelSize * .25f;
            int last = -2;
            for (float t = start; t <= maxDistance; t += step)
            {
                int i = StatueGrid.IndexAt(origin + direction * t);
                if (i == last) continue;
                if (i < 0) { if (t > start + step) break; continue; }
                last = i;
                if (!removed[i]) return i;
            }
            return -1;
        }
    }
}

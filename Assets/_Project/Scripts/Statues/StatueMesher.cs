using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TowerOfBabel.Statues
{
    /// <summary>
    /// Turns a statue's voxels into a mesh with naive surface nets: one vertex per grid cell the surface crosses,
    /// placed at the average of its edge crossings, so the chiselled stone reads as faceted rock rather than cubes.
    /// Vertex colour carries the material: rough concrete grey where the block still stands, polished pearl where the
    /// finished statue shows (uv0.x is 0 for concrete, 1 for finished stone, for the statue shader).
    /// </summary>
    public static class StatueMesher
    {
        public static readonly Color Concrete = new(.62f, .63f, .64f, 1f);
        public static readonly Color Marble = new(.95f, .97f, 1f, 1f);

        // Padded grid: one empty voxel around the block so the surface closes.
        private const int PX = StatueGrid.SizeX + 2, PY = StatueGrid.SizeY + 2, PZ = StatueGrid.SizeZ + 2;

        [ThreadStatic] private static int[] cellVertex;
        [ThreadStatic] private static List<Vector3> vertices;
        [ThreadStatic] private static List<Color> colors;
        [ThreadStatic] private static List<Vector2> uvs;
        [ThreadStatic] private static List<int> triangles;

        /// <summary>Builds (or rebuilds into <paramref name="mesh"/>) the surface of the voxels <paramref name="solid"/> reports.</summary>
        public static Mesh Build(Func<int, int, int, bool> solid, Func<int, int, int, bool> finished, Mesh mesh = null)
        {
            cellVertex ??= new int[(PX - 1) * (PY - 1) * (PZ - 1)];
            vertices ??= new List<Vector3>(8192);
            colors ??= new List<Color>(8192);
            uvs ??= new List<Vector2>(8192);
            triangles ??= new List<int>(16384);
            vertices.Clear(); colors.Clear(); uvs.Clear(); triangles.Clear();

            bool Solid(int px, int py, int pz) => solid(px - 1, py - 1, pz - 1);
            bool Finished(int px, int py, int pz) => finished(px - 1, py - 1, pz - 1);
            int Cell(int x, int y, int z) => x + (PX - 1) * (z + (PZ - 1) * y);
            float size = StatueGrid.VoxelSize;
            Vector3 origin = new(-StatueGrid.BlockSize.x * .5f - size * .5f, -size * .5f, -StatueGrid.BlockSize.z * .5f - size * .5f);

            // A vertex for every cell (its corners are padded voxel centres) the surface passes through.
            for (int y = 0; y < PY - 1; y++)
            for (int z = 0; z < PZ - 1; z++)
            for (int x = 0; x < PX - 1; x++)
            {
                int inside = 0, rough = 0;
                Vector3 sum = Vector3.zero;
                int crossings = 0;
                for (int corner = 0; corner < 8; corner++)
                {
                    int cx = x + (corner & 1), cy = y + ((corner >> 1) & 1), cz = z + ((corner >> 2) & 1);
                    if (!Solid(cx, cy, cz)) continue;
                    inside++;
                    if (!Finished(cx, cy, cz)) rough++;
                }
                if (inside == 0 || inside == 8) { cellVertex[Cell(x, y, z)] = -1; continue; }
                // Edge midpoints where solidity flips.
                for (int axis = 0; axis < 3; axis++)
                for (int a = 0; a < 2; a++)
                for (int b = 0; b < 2; b++)
                {
                    Vector3Int p0 = axis switch { 0 => new Vector3Int(0, a, b), 1 => new Vector3Int(a, 0, b), _ => new Vector3Int(a, b, 0) };
                    Vector3Int p1 = p0 + (axis == 0 ? Vector3Int.right : axis == 1 ? Vector3Int.up : new Vector3Int(0, 0, 1));
                    if (Solid(x + p0.x, y + p0.y, z + p0.z) == Solid(x + p1.x, y + p1.y, z + p1.z)) continue;
                    sum += ((Vector3)p0 + (Vector3)p1) * .5f;
                    crossings++;
                }
                Vector3 local = crossings > 0 ? sum / crossings : new Vector3(.5f, .5f, .5f);
                cellVertex[Cell(x, y, z)] = vertices.Count;
                vertices.Add(origin + (new Vector3(x, y, z) + local) * size);
                bool isRough = rough > 0;
                colors.Add(isRough ? Concrete : Marble);
                uvs.Add(new Vector2(isRough ? 0f : 1f, 0f));
            }

            // A quad across every voxel edge between a solid and an empty voxel, joining the four cells around it.
            for (int y = 0; y < PY; y++)
            for (int z = 0; z < PZ; z++)
            for (int x = 0; x < PX; x++)
            {
                bool here = Solid(x, y, z);
                if (x + 1 < PX && here != Solid(x + 1, y, z) && y > 0 && z > 0 && y < PY - 1 && z < PZ - 1)
                    Quad(Cell(x, y - 1, z - 1), Cell(x, y, z - 1), Cell(x, y, z), Cell(x, y - 1, z), here);
                if (y + 1 < PY && here != Solid(x, y + 1, z) && x > 0 && z > 0 && x < PX - 1 && z < PZ - 1)
                    Quad(Cell(x - 1, y, z - 1), Cell(x - 1, y, z), Cell(x, y, z), Cell(x, y, z - 1), here);
                if (z + 1 < PZ && here != Solid(x, y, z + 1) && x > 0 && y > 0 && x < PX - 1 && y < PY - 1)
                    Quad(Cell(x - 1, y - 1, z), Cell(x, y - 1, z), Cell(x, y, z), Cell(x - 1, y, z), here);
            }

            if (mesh == null) mesh = new Mesh { name = "StatueCarving" };
            mesh.Clear();
            mesh.indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.bounds = new Bounds(new Vector3(0f, StatueGrid.BlockSize.y * .5f, 0f), StatueGrid.BlockSize + Vector3.one * size);
            return mesh;
        }

        private static void Quad(int a, int b, int c, int d, bool flip)
        {
            int va = cellVertex[a], vb = cellVertex[b], vc = cellVertex[c], vd = cellVertex[d];
            if (va < 0 || vb < 0 || vc < 0 || vd < 0) return;
            if (flip)
            {
                triangles.Add(va); triangles.Add(vb); triangles.Add(vc);
                triangles.Add(va); triangles.Add(vc); triangles.Add(vd);
            }
            else
            {
                triangles.Add(va); triangles.Add(vc); triangles.Add(vb);
                triangles.Add(va); triangles.Add(vd); triangles.Add(vc);
            }
        }

        /// <summary>The mesh of a carving as it stands.</summary>
        public static Mesh Build(StatueCarving carving, Mesh mesh = null) =>
            Build((x, y, z) => carving.IsSolid(x, y, z), (x, y, z) => carving.IsTarget(StatueGrid.Index(x, y, z)), mesh);

        /// <summary>The far tower's mesh for one carving stage (0 the whole block, 10 the finished statue).</summary>
        public static Mesh BuildStage(StatueDesign design, byte stage)
        {
            Mesh mesh = Build(StatueCarving.FromStage(design, stage));
            mesh.name = $"Statue_{design}_Stage{stage:00}";
            return mesh;
        }
    }
}

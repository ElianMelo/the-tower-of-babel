using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Grows the aquaria's giant kelp from the plant markers build_fish_tank.py leaves in each tank (KelpAnchors): a
/// tapered, twisting stipe on a root holdfast, a gas float at every blade's root, broad lanceolate blades with a
/// cupped midrib, blistered surface and crinkled, ruffled edges that stream up and arch over in the current, and a
/// young apical tuft at the top. Every vertex carries what FishTankKelp.shader needs to light and move it: blade
/// coordinates (UV0), the plant's phase, the blade's flex and seed and the plant's height (UV1), the part, tone, age
/// and height on the stipe (colour), and the blade's long axis (tangent) for the flutter's normal tilt.
/// </summary>
public static class FishTankKelp
{
    /// <summary>Colour R: what a vertex belongs to.</summary>
    public const byte KindBlade = 0, KindStipe = 128, KindFloat = 255;
    /// <summary>Blades stay this far (m) from the glass at rest, more than the shader ever sways them.</summary>
    public const float WallMargin = .14f;
    /// <summary>No blade reaches closer than this (m) to the water line, even swaying.</summary>
    public const float SurfaceClearance = .12f;
    /// <summary>Room the upper stipe keeps from the glass so its crown and top blades fit.</summary>
    public const float CrownRoom = WallMargin + .08f;

    public struct Plant
    {
        public Vector3 Foot, Crown;
        public float Height => Crown.y - Foot.y;
    }

    /// <summary>The plants marked in a tank's KelpAnchors part: foot (lowest corner), crown (highest) per triangle.</summary>
    public static List<Plant> ReadAnchors(FishTankAuthoring.Part anchors)
    {
        var plants = new List<Plant>();
        if (anchors == null) return plants;
        for (int t = 0; t + 2 < anchors.Triangles.Length; t += 3)
        {
            var corners = new[] { anchors.Vertices[anchors.Triangles[t]], anchors.Vertices[anchors.Triangles[t + 1]], anchors.Vertices[anchors.Triangles[t + 2]] }
                .OrderBy(v => v.y).ToArray();
            plants.Add(new Plant { Foot = corners[0], Crown = corners[2] });
        }
        // Stable order whatever the importer did to the triangles.
        return plants.OrderBy(p => p.Foot.x).ThenBy(p => p.Foot.z).ToList();
    }

    /// <summary>Horizontal clearance to the glass, read from the water's surface (its walls lie on the glass).</summary>
    public sealed class Walls
    {
        private readonly Vector3[] points;
        // The water's cap is ear-clipped from its rim, so every vertex of the water lies on the glass.
        public Walls(FishTankAuthoring.Part water)
        {
            points = water.Vertices;
            var sum = Vector3.zero; foreach (var v in points) sum += v;
            Centre = sum / Mathf.Max(1, points.Length);
        }

        public Vector3 Centre { get; }

        /// <summary>The horizontal heading (radians, as cos/sin on X/Z) from a point toward the middle of the tank.</summary>
        public float AngleInward(Vector3 p) => Mathf.Atan2(Centre.z - p.z, Centre.x - p.x);

        public float Clearance(Vector3 p)
        {
            float best = float.MaxValue; int near = 0;
            foreach (var v in points)
            {
                if (Mathf.Abs(v.y - p.y) > .15f) continue;
                near++;
                best = Mathf.Min(best, new Vector2(v.x - p.x, v.z - p.z).sqrMagnitude);
            }
            // Straight prisms only have rings at the bottom and top: every wall vertex counts there.
            if (near < 12)
                foreach (var v in points) best = Mathf.Min(best, new Vector2(v.x - p.x, v.z - p.z).sqrMagnitude);
            return Mathf.Sqrt(best);
        }
    }

    private sealed class Builder
    {
        public readonly List<Vector3> Positions = new(), Normals = new();
        public readonly List<Vector4> Tangents = new(), Uv1 = new();
        public readonly List<Vector2> Uv0 = new();
        public readonly List<Color32> Colors = new();
        public readonly List<int> Triangles = new();

        public int Add(Vector3 p, Vector3 n, Vector3 axis, Vector2 uv, byte kind, float tone, float age, float sway, Vector4 motion)
        {
            Positions.Add(p); Normals.Add(n.normalized); Tangents.Add(new Vector4(axis.x, axis.y, axis.z, 1));
            Uv0.Add(uv); Uv1.Add(motion);
            Colors.Add(new Color32(kind, (byte)Mathf.RoundToInt(Mathf.Clamp01(tone) * 255), (byte)Mathf.RoundToInt(Mathf.Clamp01(age) * 255),
                (byte)Mathf.RoundToInt(Mathf.Clamp01(sway) * 255)));
            return Positions.Count - 1;
        }

        /// <summary>A grid of rows x columns (row major) as quads.</summary>
        public void Grid(int start, int rows, int columns, bool wrap)
        {
            int across = wrap ? columns : columns - 1;
            for (int r = 0; r < rows - 1; r++)
                for (int c = 0; c < across; c++)
                {
                    int c1 = (c + 1) % columns;
                    int a = start + r * columns + c, b = start + r * columns + c1, d = start + (r + 1) * columns + c, e = start + (r + 1) * columns + c1;
                    Triangles.AddRange(new[] { a, d, b, b, d, e });
                }
        }
    }

    /// <summary>A frame that turns smoothly along a path (parallel transport), for tubes and twisting blades.</summary>
    private static Vector3[] Transport(IReadOnlyList<Vector3> path, Vector3 start)
    {
        var frames = new Vector3[path.Count];
        Vector3 Tangent(int i) => (path[Mathf.Min(i + 1, path.Count - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
        Vector3 n = Vector3.ProjectOnPlane(start, Tangent(0)).normalized;
        if (n.sqrMagnitude < 1e-6f) n = Vector3.Cross(Tangent(0), Vector3.right).normalized;
        for (int i = 0; i < path.Count; i++)
        {
            if (i > 0) n = Quaternion.FromToRotation(Tangent(i - 1), Tangent(i)) * n;
            n = Vector3.ProjectOnPlane(n, Tangent(i)).normalized;
            frames[i] = n;
        }
        return frames;
    }

    private static void Tube(Builder b, IReadOnlyList<Vector3> path, Func<float, float> radius, int sides, byte kind, float tone,
        Func<float, float> sway, Vector4 motion, float twist = 0)
    {
        var frames = Transport(path, Vector3.forward);
        int start = b.Positions.Count;
        for (int i = 0; i < path.Count; i++)
        {
            float t = i / (float)(path.Count - 1);
            Vector3 tangent = (path[Mathf.Min(i + 1, path.Count - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
            Vector3 x = frames[i], y = Vector3.Cross(tangent, x);
            for (int s = 0; s < sides; s++)
            {
                float a = s * Mathf.PI * 2 / sides + twist * t;
                Vector3 n = x * Mathf.Cos(a) + y * Mathf.Sin(a);
                b.Add(path[i] + n * radius(t), n, tangent, new Vector2(s / (float)sides, t), kind, tone, 0, sway(t), motion);
            }
        }
        b.Grid(start, path.Count, sides, true);
        // A rounded cap at the tip keeps the stipe from showing a hole from above.
        int tip = b.Add(path[^1] + (path[^1] - path[^2]).normalized * radius(1) * .6f, (path[^1] - path[^2]).normalized, Vector3.up,
            new Vector2(0, 1), kind, tone, 0, sway(1), motion);
        int last = start + (path.Count - 1) * sides;
        for (int s = 0; s < sides; s++) b.Triangles.AddRange(new[] { last + s, tip, last + (s + 1) % sides });
    }

    /// <summary>A gas float: a smooth olive-gold capsule, its long axis along the blade it carries.</summary>
    private static void Float(Builder b, Vector3 center, Vector3 axis, float radius, float length, float tone, float sway, Vector4 motion)
    {
        const int rings = 6, sides = 7;
        Vector3 x = Vector3.Cross(axis, Vector3.up).normalized; if (x.sqrMagnitude < 1e-4f) x = Vector3.right;
        Vector3 y = Vector3.Cross(axis, x);
        int start = b.Positions.Count;
        for (int r = 0; r < rings; r++)
        {
            float phi = Mathf.Lerp(-Mathf.PI / 2, Mathf.PI / 2, r / (float)(rings - 1));
            // Pear-shaped: fuller toward the blade, pinched toward the stipe.
            float bulge = Mathf.Cos(phi) * (1 + .18f * Mathf.Sin(phi));
            for (int s = 0; s < sides; s++)
            {
                float a = s * Mathf.PI * 2 / sides;
                Vector3 radial = x * Mathf.Cos(a) + y * Mathf.Sin(a);
                Vector3 p = center + radial * radius * bulge + axis * Mathf.Sin(phi) * length;
                Vector3 n = (radial * Mathf.Cos(phi) / radius + axis * Mathf.Sin(phi) / length).normalized;
                b.Add(p, n, axis, new Vector2(s / (float)sides, r / (float)(rings - 1)), KindFloat, tone, 0, sway, motion);
            }
        }
        b.Grid(start, rings, sides, true);
    }

    /// <summary>One blade: its centre line and frame come from <paramref name="spine"/>; u runs across (-1 to 1).</summary>
    private static void Blade(Builder b, IReadOnlyList<Vector3> spine, IReadOnlyList<Vector3> across, float length, float width,
        float ruffle, float seed, float tone, float age, float swayRoot, float swayTip, Vector4 motion)
    {
        const int columns = 7;
        int rows = spine.Count, start = b.Positions.Count;
        var grid = new Vector3[rows, columns];
        var uvs = new Vector2[rows, columns];
        for (int i = 0; i < rows; i++)
        {
            float v = i / (float)(rows - 1);
            Vector3 dir = (spine[Mathf.Min(i + 1, rows - 1)] - spine[Mathf.Max(i - 1, 0)]).normalized;
            Vector3 side = across[i];
            Vector3 normal = Vector3.Cross(side, dir).normalized;
            // Lanceolate outline: a short stalk, widest a third of the way up, then a long taper to a soft point.
            float w = v < .05f ? Mathf.Lerp(.006f, .012f, v / .05f)
                : width * Mathf.Pow(Mathf.Max(0, Mathf.Sin(Mathf.PI * Mathf.Pow(Mathf.InverseLerp(.05f, 1f, v), .62f))), .85f) + .004f * (1 - v);
            for (int c = 0; c < columns; c++)
            {
                float u = Mathf.Lerp(-1, 1, c / (float)(columns - 1));
                float edge = Mathf.Abs(u);
                // Cupped about a raised midrib; crinkled, ruffled edges; a blistered (bullate) surface between.
                float cup = .22f * w * u * u - .035f * w * (1 - Mathf.Min(1, edge * 6));
                float frill = ruffle * w * Mathf.Pow(edge, 2.3f) *
                              Mathf.Sin(v * length * 46f + seed * 6.283f + Mathf.Sign(u) * 1.7f + edge * 1.1f);
                float blister = .0035f * Mathf.Sin(v * length * 95f + seed * 11f) * Mathf.Cos(u * 4.4f + seed * 3f) * (1 - edge);
                grid[i, c] = spine[i] + side * (u * w) + normal * (cup + frill + blister);
                uvs[i, c] = new Vector2(u, v);
            }
        }
        for (int i = 0; i < rows; i++)
        {
            float v = i / (float)(rows - 1);
            Vector3 axis = (grid[Mathf.Min(i + 1, rows - 1), columns / 2] - grid[Mathf.Max(i - 1, 0), columns / 2]).normalized;
            for (int c = 0; c < columns; c++)
            {
                Vector3 dv = grid[Mathf.Min(i + 1, rows - 1), c] - grid[Mathf.Max(i - 1, 0), c];
                Vector3 du = grid[i, Mathf.Min(c + 1, columns - 1)] - grid[i, Mathf.Max(c - 1, 0)];
                Vector3 n = Vector3.Cross(du, dv);
                if (n.sqrMagnitude < 1e-12f) n = Vector3.Cross(across[i], axis);
                var m = motion; m.y = Mathf.Pow(v, 1.15f);
                b.Add(grid[i, c], n, axis, uvs[i, c], KindBlade, tone, age, Mathf.Lerp(swayRoot, swayTip, v), m);
            }
        }
        b.Grid(start, rows, columns, false);
    }

    /// <summary>
    /// Grows every plant. The current runs along tank +X, so blades stream a little that way; the shader moves them
    /// the same way. <paramref name="seed"/> varies the shapes between tank shapes.
    /// </summary>
    public static Mesh Grow(IReadOnlyList<Plant> plants, Walls walls, float waterLine, int seed)
    {
        float ceiling = waterLine - SurfaceClearance;
        var b = new Builder();
        var current = new Vector3(1, 0, .25f).normalized;
        for (int k = 0; k < plants.Count; k++)
        {
            var random = new System.Random(seed * 7919 + k * 104729);
            float R(float lo, float hi) => Mathf.Lerp(lo, hi, (float)random.NextDouble());
            var plant = plants[k];
            float height = plant.Height;
            if (height < .3f) continue;
            float phase = R(0, Mathf.PI * 2), tone = R(0, 1);
            var motion = new Vector4(phase, 0, 0, height);
            Vector3 lean = new(plant.Crown.x - plant.Foot.x, 0, plant.Crown.z - plant.Foot.z);
            Vector3 wobbleAxis = Vector3.Cross(lean.sqrMagnitude > 1e-4f ? lean.normalized : Vector3.right, Vector3.up);

            // The stipe: rises from the holdfast, leaning into its crown with a lazy S-bend.
            int steps = Mathf.Clamp(Mathf.CeilToInt(height / .075f), 14, 64);
            var stipe = new List<Vector3>(steps + 1);
            void Rise()
            {
                stipe.Clear();
                for (int i = 0; i <= steps; i++)
                {
                    float t = i / (float)steps;
                    stipe.Add(plant.Foot + Vector3.up * height * t + lean * (t * t) + wobbleAxis * (Mathf.Sin(t * Mathf.PI * 1.6f + phase) * .035f * t));
                }
            }
            Rise();
            // A stipe that leans into the glass leaves its upper blades no room and ends as a bare stalk:
            // bend its crown in toward the middle of the tank until the upper stipe keeps room for blades.
            Vector3 inward = new(walls.Centre.x - plant.Foot.x, 0, walls.Centre.z - plant.Foot.z);
            inward = inward.sqrMagnitude > 1e-6f ? inward.normalized : Vector3.zero;
            for (int bend = 0; bend < 12 && UpperClearance(walls, stipe) < CrownRoom; bend++)
            {
                lean = lean * .75f + inward * .06f;
                Rise();
            }
            Vector3 Stipe(float t)
            {
                float f = Mathf.Clamp01(t) * steps; int i = Mathf.Min((int)f, steps - 1);
                return Vector3.Lerp(stipe[i], stipe[i + 1], f - i);
            }
            Tube(b, stipe, t => .013f * (1 - .45f * t) + .008f * Mathf.Pow(1 - t, 8), 6, KindStipe, tone, t => t, motion, R(-2f, 2f));

            // The holdfast: a few branching roots gripping the sand round the foot.
            int roots = 5;
            for (int r = 0; r < roots; r++)
            {
                float a = phase + r * Mathf.PI * 2 / roots + R(-.3f, .3f);
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                float reach = R(.05f, .085f);
                var root = new List<Vector3>();
                for (int i = 0; i <= 4; i++)
                {
                    float t = i / 4f;
                    root.Add(plant.Foot + Vector3.up * (.045f * (1 - t * t) - .012f * t) + d * reach * t);
                }
                root.Reverse();
                Tube(b, root, t => Mathf.Lerp(.0035f, .0075f, t), 5, KindStipe, tone * .7f, _ => 0, motion);
            }

            // Blades on gas floats, in a spiral up the stipe; lower blades are older, longer and browner at the tip.
            float first = .16f, last = height - .32f;
            int index = 0;
            for (float h = first; h < last; h += R(.15f, .21f), index++)
            {
                float t = h / height;
                Vector3 at = Stipe(t);
                float a = phase + index * 2.4f;
                float age = 1 - t;
                float length = R(.36f, .56f) * Mathf.Lerp(1.1f, .8f, t) * Mathf.Clamp(height / 2.6f, .55f, 1f);
                float width = R(.075f, .105f) * Mathf.Lerp(1.05f, .85f, t);
                if (!PlaceBlade(walls, ceiling, at, ref a, ref length, width, current, out var spine, out var acrossDirs, random)) continue;
                Vector3 d = new(Mathf.Cos(a), 0, Mathf.Sin(a));
                Vector3 floatAxis = (spine[1] - spine[0]).normalized;
                float bladeSeed = R(0, 1);
                var bladeMotion = new Vector4(phase, 0, bladeSeed, height);
                Float(b, at + d * .02f + floatAxis * .012f, floatAxis, .0135f, .02f, tone, t, motion);
                Blade(b, spine, acrossDirs, length, width, R(.32f, .45f), bladeSeed, tone, age, t, Mathf.Min(1, t + length * .5f / height), bladeMotion);
            }

            // The growing tip: one long apical blade carried on by the stipe and a tuft of young blades splitting off.
            Vector3 crownDir = (stipe[^1] - stipe[^3]).normalized;
            for (int y = 0; y < 3; y++)
            {
                float a = phase + y * 2.1f;
                float length = y == 0 ? R(.5f, .7f) : R(.14f, .24f);
                float width = y == 0 ? R(.06f, .075f) : R(.035f, .05f);
                Vector3 at = Stipe(1 - y * .02f);
                if (!PlaceApical(walls, ceiling, at, crownDir, a, ref length, current, y == 0, out var spine, out var acrossDirs)) continue;
                float bladeSeed = R(0, 1);
                Blade(b, spine, acrossDirs, length, width, y == 0 ? .5f : .3f, bladeSeed, tone, 0, 1, 1, new Vector4(phase, 0, bladeSeed, height));
            }
        }

        var mesh = new Mesh { name = "Kelp", indexFormat = b.Positions.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.SetVertices(b.Positions); mesh.SetNormals(b.Normals); mesh.SetTangents(b.Tangents);
        mesh.SetColors(b.Colors); mesh.SetUVs(0, b.Uv0); mesh.SetUVs(1, b.Uv1);
        mesh.SetTriangles(b.Triangles, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>The least room between the glass and the upper half of a stipe, where its blades and crown grow.</summary>
    private static float UpperClearance(Walls walls, List<Vector3> stipe)
    {
        float least = float.MaxValue;
        for (int i = stipe.Count / 2; i < stipe.Count; i++) least = Mathf.Min(least, walls.Clearance(stipe[i]));
        return least;
    }

    private static bool Clear(Walls walls, IEnumerable<Vector3> points, float margin) => points.All(p => walls.Clearance(p) >= margin);

    /// <summary>
    /// Lays out a blade from <paramref name="at"/>: out along the float's heading, rising, streaming with the current
    /// and arching over at the tip. Turns the heading (then shortens the blade) until it keeps clear of the glass.
    /// </summary>
    private static bool PlaceBlade(Walls walls, float ceiling, Vector3 at, ref float angle, ref float length, float width, Vector3 current,
        out List<Vector3> spine, out List<Vector3> across, System.Random random)
    {
        const int rows = 13;
        // Around the stipe at full length, then shorter; last, short blades turned in toward the middle of the tank,
        // so a plant close to the glass still carries blades all the way up.
        for (int attempt = 0; attempt < 20; attempt++)
        {
            float a = attempt < 14 ? angle + (attempt % 7) * .9f : walls.AngleInward(at) + (attempt - 17) * .35f;
            float L = length * (attempt < 7 ? 1 : attempt < 14 ? .7f : .45f);
            Vector3 d = new(Mathf.Cos(a), 0, Mathf.Sin(a));
            float rise = .78f + .1f * (float)random.NextDouble();
            float twist = ((float)random.NextDouble() - .5f) * 1.6f;
            spine = new List<Vector3>(rows);
            Vector3 p = at + d * .035f + Vector3.up * .012f;
            for (int i = 0; i < rows; i++)
            {
                float v = i / (float)(rows - 1);
                spine.Add(p);
                // Out and up first, then the current takes the blade and its tip arches over.
                Vector3 dir = (d * Mathf.Lerp(.62f, .3f, v) + Vector3.up * Mathf.Lerp(rise, rise * .55f, v * v) + current * (.25f * v * v)).normalized;
                p += dir * (L / (rows - 1));
            }
            across = new List<Vector3>(rows);
            Vector3 side0 = Vector3.Cross(Vector3.up, d).normalized;
            for (int i = 0; i < rows; i++)
            {
                float v = i / (float)(rows - 1);
                Vector3 dir = (spine[Mathf.Min(i + 1, rows - 1)] - spine[Mathf.Max(i - 1, 0)]).normalized;
                Vector3 side = Quaternion.AngleAxis(twist * v * Mathf.Rad2Deg, dir) * Vector3.ProjectOnPlane(side0, dir).normalized;
                across.Add(side.normalized);
            }
            var sides = across;
            var edges = spine.SelectMany((q, i) => new[] { q, q + sides[i] * width, q - sides[i] * width });
            if (spine.All(q => q.y < ceiling) && Clear(walls, edges, WallMargin)) { angle = a; length = L; return true; }
        }
        spine = null; across = null;
        return false;
    }

    private static bool PlaceApical(Walls walls, float ceiling, Vector3 at, Vector3 crownDir, float angle, ref float length, Vector3 current, bool main,
        out List<Vector3> spine, out List<Vector3> across)
    {
        const int rows = 11;
        for (int attempt = 0; attempt < 12; attempt++)
        {
            float a = attempt < 6 ? angle + attempt * 1.05f : walls.AngleInward(at) + (attempt - 9) * .3f;
            Vector3 d = new(Mathf.Cos(a), 0, Mathf.Sin(a));
            spine = new List<Vector3>(rows);
            Vector3 p = at;
            for (int i = 0; i < rows; i++)
            {
                float v = i / (float)(rows - 1);
                spine.Add(p);
                // The apical blade carries the stipe on and bows over into the current; young blades fan out.
                Vector3 dir = main
                    ? (crownDir * (1 - .55f * v) + current * (.55f * v) + d * .15f).normalized
                    : (crownDir * .6f + d * (.5f + .3f * v) + current * (.2f * v)).normalized;
                p += dir * (length / (rows - 1));
            }
            across = new List<Vector3>(rows);
            for (int i = 0; i < rows; i++)
            {
                Vector3 dir = (spine[Mathf.Min(i + 1, rows - 1)] - spine[Mathf.Max(i - 1, 0)]).normalized;
                Vector3 side = Vector3.Cross(dir, Vector3.ProjectOnPlane(d, dir)).normalized;
                if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(dir, Vector3.right).normalized;
                across.Add(Quaternion.AngleAxis(i * 4f, dir) * side);
            }
            if (spine.All(q => q.y < ceiling) && Clear(walls, spine, WallMargin)) return true;
            length *= .82f;
        }
        spine = null; across = null;
        return false;
    }
}

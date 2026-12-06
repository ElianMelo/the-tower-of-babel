using System;
using System.Collections.Generic;
using System.Linq;
using TowerOfBabel;
using UnityEngine;

/// <summary>
/// Hair for <see cref="FrutigirGirlBuilder"/>. The supplied hair is NURBS strand meshes styled on a T-pose, with
/// the curls draped over the raised right arm and no hair over the back of the skull. This class:
/// <list type="bullet">
/// <item>skins every long strand to its own chain of joints under the head (short bangs and the side cap stay rigid),
/// with joints laid along the strand by surface distance from its root so curls bend along their own path;</item>
/// <item>builds a scalp cap from the body's head skin behind the hairline, so the back of the head is not bare;</item>
/// <item>fits <see cref="HairPhysics"/> colliders to the body mesh (head, neck, torso, clavicles, upper arms).</item>
/// </list>
/// All positions are in the bind pose, with the avatar root at the origin and scale 1.
/// </summary>
public static class FrutigirGirlHair
{
    public const string HeadBone = "Bip001 Head";
    public const string JointPrefix = HairPhysics.JointPrefix;
    public const string ScalpName = "HairScalp";
    /// <summary>Strands reaching below this height (bind pose, metres) hang and swing; the rest are rigid on the head.</summary>
    public const float DynamicBelow = 1.40f;
    public const int Segments = 6;

    public static bool IsHair(string rendererName) => rendererName.StartsWith("NurbsPath", StringComparison.Ordinal);

    public sealed class HairMesh
    {
        public string name;
        public Mesh mesh;
        /// <summary>Bind-pose avatar space.</summary>
        public Vector3[] vertices;
        // Results.
        public Transform[] bones;
        public BoneWeight[] weights;
        public Transform[] chain = Array.Empty<Transform>();
        /// <summary>The hair mesh this strand hangs from, or null when it grows from the scalp (or is rigid).</summary>
        public HairMesh parent;
    }

    /// <summary>
    /// Skins every hair mesh. Short pieces stay rigid on the head. Each long strand gets a joint chain rooted where it
    /// actually attaches: on the scalp (under the head bone) or, for curls that hang off the end of another strand,
    /// under that strand's nearest joint. Strands are linked outward from the scalp, nearest first, so every parent
    /// chain exists before its children. Returns the dynamic strands parent-first, the order <see cref="HairPhysics"/>
    /// must simulate them in.
    /// </summary>
    public static List<HairMesh> SkinAll(IList<HairMesh> hair, Transform[] bodyBones, Vector3[] headSkin)
    {
        int head = Array.FindIndex(bodyBones, b => b.name == HeadBone);
        var dynamic = new List<HairMesh>();
        foreach (var piece in hair)
        {
            piece.bones = bodyBones; piece.chain = Array.Empty<Transform>(); piece.parent = null;
            piece.weights = Enumerable.Repeat(new BoneWeight { boneIndex0 = head, weight0 = 1 }, piece.vertices.Length).ToArray();
            if (piece.vertices.Min(v => v.y) < DynamicBelow) dynamic.Add(piece);
        }

        // Thinned point sets are plenty to find where two pieces meet.
        Vector3[] Thin(Vector3[] points) => points.Where((_, i) => i % 3 == 0).ToArray();
        var thinned = dynamic.ToDictionary(d => d, d => Thin(d.vertices));
        var scalp = Thin(headSkin);
        (float distance, int vertex) Nearest(HairMesh piece, Vector3[] targets)
        {
            float best = float.MaxValue; int bestVertex = 0;
            for (int i = 0; i < piece.vertices.Length; i++)
                foreach (var t in targets)
                {
                    float d = (piece.vertices[i] - t).sqrMagnitude;
                    if (d < best) { best = d; bestVertex = i; }
                }
            return (Mathf.Sqrt(best), bestVertex);
        }

        var ordered = new List<HairMesh>();
        var pending = new List<HairMesh>(dynamic);
        var toScalp = pending.ToDictionary(p => p, p => Nearest(p, scalp));
        var toPiece = new Dictionary<(HairMesh, HairMesh), (float distance, int vertex)>();
        while (pending.Count > 0)
        {
            HairMesh next = null, parent = null; (float distance, int vertex) best = (float.MaxValue, 0);
            foreach (var piece in pending)
            {
                if (toScalp[piece].distance < best.distance) { best = toScalp[piece]; next = piece; parent = null; }
                foreach (var built in ordered)
                {
                    if (!toPiece.TryGetValue((piece, built), out var link)) toPiece[(piece, built)] = link = Nearest(piece, thinned[built]);
                    // A strand that also reaches the scalp grows from it; only a clearly closer strand takes it over.
                    if (link.distance + .01f < best.distance) { best = link; next = piece; parent = built; }
                }
            }
            pending.Remove(next);
            next.parent = parent;
            // Root at the strand's end nearer what it attaches to: the nearest point itself can lie mid-strand where
            // a long strand rests along the head.
            Vector3[] attachment = parent == null ? scalp : thinned[parent];
            var (a, b) = Ends(next);
            int root = Nearest(Single(next, a), attachment).distance <= Nearest(Single(next, b), attachment).distance ? a : b;
            Transform anchor = parent == null ? bodyBones[head]
                : parent.chain.OrderBy(j => (j.position - next.vertices[root]).sqrMagnitude).First();
            Chain(next, root, anchor, bodyBones);
            ordered.Add(next);
        }
        return ordered;
    }

    private static HairMesh Single(HairMesh piece, int vertex) => new() { vertices = new[] { piece.vertices[vertex] } };

    /// <summary>The strand's two ends: the farthest vertex over the surface from any vertex, then the farthest from that.</summary>
    public static (int, int) Ends(HairMesh piece)
    {
        int[] triangles = piece.mesh.triangles;
        float[] fromAny = SurfaceDistanceFromRoot(triangles, piece.vertices, 0);
        int a = Array.IndexOf(fromAny, fromAny.Max());
        float[] fromA = SurfaceDistanceFromRoot(triangles, piece.vertices, a);
        return (a, Array.IndexOf(fromA, fromA.Max()));
    }

    private static void Chain(HairMesh piece, int root, Transform anchor, Transform[] bodyBones)
    {
        Vector3[] vertices = piece.vertices;
        float[] along = SurfaceDistanceFromRoot(piece.mesh.triangles, vertices, root);
        float length = along.Max();
        var joints = new Transform[Segments + 1];
        Transform parent = anchor;
        for (int k = 0; k <= Segments; k++)
        {
            float centre = length * k / Segments, band = length / (Segments * 2f);
            var ring = Enumerable.Range(0, vertices.Length).Where(i => Mathf.Abs(along[i] - centre) <= band).ToList();
            Vector3 position = ring.Count > 0 ? ring.Aggregate(Vector3.zero, (sum, i) => sum + vertices[i]) / ring.Count : vertices[root];
            var joint = new GameObject(JointPrefix + piece.name + "_" + k).transform;
            joint.SetParent(parent, false);
            joint.SetPositionAndRotation(position, Quaternion.identity);
            joints[k] = parent = joint;
        }

        // Bones: the body's, the chain's skinned joints, then the anchor when it is another strand's joint.
        int anchorIndex = Array.IndexOf(bodyBones, anchor);
        var bones = bodyBones.Concat(joints.Take(Segments)).ToList();
        if (anchorIndex < 0) { anchorIndex = bones.Count; bones.Add(anchor); }
        int first = bodyBones.Length;
        var weights = new BoneWeight[vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            float t = length > 0 ? along[i] / length * Segments : 0;
            if (t < .5f) weights[i] = Pair(anchorIndex, first, t / .5f);
            else if (t >= Segments - .5f) weights[i] = new BoneWeight { boneIndex0 = first + Segments - 1, weight0 = 1 };
            else
            {
                int k = Mathf.FloorToInt(t - .5f);
                weights[i] = Pair(first + k, first + k + 1, t - .5f - k);
            }
        }
        piece.bones = bones.ToArray(); piece.weights = weights; piece.chain = joints;
    }

    private static BoneWeight Pair(int a, int b, float towardB)
    {
        towardB = Mathf.Clamp01(towardB);
        return towardB >= .5f
            ? new BoneWeight { boneIndex0 = b, weight0 = towardB, boneIndex1 = a, weight1 = 1 - towardB }
            : new BoneWeight { boneIndex0 = a, weight0 = 1 - towardB, boneIndex1 = b, weight1 = towardB };
    }

    // The skull's centre: the head bone sits at the base of the skull; the centre of the head skin is 12.5 cm above it.
    private static Vector3 HeadCentre(Transform head) => head.position + new Vector3(0, .125f, .01f);

    /// <summary>Distance over the strand's surface from its root vertex.</summary>
    public static float[] SurfaceDistanceFromRoot(int[] triangles, Vector3[] vertices, int root)
    {
        int count = vertices.Length;
        var neighbours = new List<int>[count];
        for (int i = 0; i < count; i++) neighbours[i] = new List<int>();
        void Link(int a, int b) { neighbours[a].Add(b); neighbours[b].Add(a); }
        for (int t = 0; t < triangles.Length; t += 3)
        { Link(triangles[t], triangles[t + 1]); Link(triangles[t + 1], triangles[t + 2]); Link(triangles[t + 2], triangles[t]); }
        // Split normals and UV seams duplicate vertices: join the copies.
        var welded = new Dictionary<Vector3Int, int>();
        for (int i = 0; i < count; i++)
        {
            var key = Vector3Int.RoundToInt(vertices[i] * 10000);
            if (welded.TryGetValue(key, out int other)) Link(i, other); else welded[key] = i;
        }

        var distance = Enumerable.Repeat(float.MaxValue, count).ToArray();
        distance[root] = 0;
        var open = new SortedSet<(float, int)> { (0, root) };
        while (open.Count > 0)
        {
            var (d, i) = open.Min; open.Remove(open.Min);
            if (d > distance[i]) continue;
            foreach (int j in neighbours[i])
            {
                float next = d + Vector3.Distance(vertices[i], vertices[j]);
                if (next >= distance[j]) continue;
                if (distance[j] < float.MaxValue) open.Remove((distance[j], j));
                distance[j] = next; open.Add((next, j));
            }
        }
        for (int i = 0; i < count; i++) if (distance[i] == float.MaxValue) distance[i] = 0;
        return distance;
    }

    /// <summary>
    /// A shell over the body's head skin behind the hairline (vertices in bind-pose avatar space), pushed out along the
    /// normals so it sits on the scalp. Returns null when the body has no such skin.
    /// </summary>
    public static Mesh BuildScalp(Mesh body, Vector3[] bodyVertices, Vector3[] bodyNormals, int headBone)
    {
        var weights = body.boneWeights;
        bool Scalp(int i)
        {
            if (weights[i].boneIndex0 != headBone || weights[i].weight0 < .5f) return false;
            Vector3 p = bodyVertices[i];
            // Hairline: high on the forehead, sloping down to the nape behind the ears.
            float hairline = Mathf.Lerp(1.36f, 1.575f, Mathf.InverseLerp(-.08f, .05f, p.z));
            return p.y >= hairline;
        }
        var keep = new bool[bodyVertices.Length];
        for (int i = 0; i < keep.Length; i++) keep[i] = Scalp(i);

        var remap = new Dictionary<int, int>();
        var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var uvs = new List<Vector2>(); var triangles = new List<int>();
        Vector2[] bodyUv = body.uv;
        int[] source = body.triangles;
        for (int t = 0; t < source.Length; t += 3)
        {
            if (!keep[source[t]] || !keep[source[t + 1]] || !keep[source[t + 2]]) continue;
            for (int c = 0; c < 3; c++)
            {
                int i = source[t + c];
                if (!remap.TryGetValue(i, out int index))
                {
                    index = remap[i] = vertices.Count;
                    vertices.Add(bodyVertices[i] + bodyNormals[i] * .004f); normals.Add(bodyNormals[i]);
                    uvs.Add(bodyUv.Length > i ? bodyUv[i] : Vector2.zero);
                }
                triangles.Add(index);
            }
        }
        if (triangles.Count == 0) return null;
        var mesh = new Mesh { name = "FrutigirGirl_" + ScalpName };
        mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0, uvs); mesh.SetTriangles(triangles, 0);
        mesh.boneWeights = Enumerable.Repeat(new BoneWeight { boneIndex0 = headBone, weight0 = 1 }, vertices.Count).ToArray();
        mesh.RecalculateTangents();
        return mesh;
    }

    /// <summary>Capsules fitted inside the body skin around the bones the hair can fall onto.</summary>
    public static HairPhysics.Capsule[] FitColliders(Transform[] bones, Vector3[] bodyVertices, BoneWeight[] weights)
    {
        Transform Bone(string name) => bones.First(b => b.name == name);
        var list = new List<HairPhysics.Capsule>();
        void Add(string bone, string to, float shorten = 0, float spread = .3f)
        {
            Transform a = Bone(bone), b = Bone(to);
            int index = Array.IndexOf(bones, a);
            Vector3 start = a.position, end = Vector3.Lerp(a.position, b.position, 1 - shorten);
            var distances = Enumerable.Range(0, bodyVertices.Length)
                .Where(i => weights[i].boneIndex0 == index && weights[i].weight0 >= .5f)
                .Select(i => (bodyVertices[i] - HairPhysics.ClosestOnSegment(start, end, bodyVertices[i])).magnitude)
                .OrderBy(d => d).ToList();
            if (distances.Count == 0) return;
            float radius = distances[Mathf.Clamp((int)(distances.Count * spread), 0, distances.Count - 1)];
            list.Add(new HairPhysics.Capsule { bone = a, start = a.InverseTransformPoint(start), end = a.InverseTransformPoint(end), radius = radius });
        }

        // The skull: a short vertical capsule through its centre, inside the skin so the scalp-hugging roots stay put.
        Transform headBone = Bone(HeadBone);
        Vector3 centre = HeadCentre(headBone);
        int headIndex = Array.IndexOf(bones, headBone);
        var skull = Enumerable.Range(0, bodyVertices.Length).Where(i => weights[i].boneIndex0 == headIndex && weights[i].weight0 >= .9f)
            .Select(i => (bodyVertices[i] - centre).magnitude).OrderBy(d => d).ToList();
        list.Add(new HairPhysics.Capsule
        {
            bone = headBone, start = headBone.InverseTransformPoint(centre + Vector3.down * .03f),
            end = headBone.InverseTransformPoint(centre + Vector3.up * .02f), radius = skull[skull.Count / 4] * .85f
        });
        // Radii at about the skin: a capsule is round and the body is not, so a little skin stays outside the front
        // and back while the sides sit a little proud. Strands rest on the skin instead of sinking into it.
        Add("Bip001 Neck", HeadBone, 0, .6f);
        Add("Bip001 Spine2", "Bip001 Neck", 0, .65f);
        Add("Bip001 Spine1", "Bip001 Spine2", 0, .65f);
        Add("Bip001 Spine", "Bip001 Spine1", 0, .65f);
        Add("Bip001 Pelvis", "Bip001 Spine", 0, .65f);
        Add("Bip001 L Clavicle", "Bip001 L UpperArm", 0, .6f);
        Add("Bip001 R Clavicle", "Bip001 R UpperArm", 0, .6f);
        Add("Bip001 L UpperArm", "Bip001 L Forearm", 0, .6f);
        Add("Bip001 R UpperArm", "Bip001 R Forearm", 0, .6f);
        Add("Bip001 L Forearm", "Bip001 L Hand", 0, .6f);
        Add("Bip001 R Forearm", "Bip001 R Hand", 0, .6f);
        // The long hair reaches the legs.
        Add("Bip001 L Thigh", "Bip001 L Calf", 0, .6f);
        Add("Bip001 R Thigh", "Bip001 R Calf", 0, .6f);
        Add("Bip001 L Calf", "Bip001 L Foot", 0, .6f);
        Add("Bip001 R Calf", "Bip001 R Foot", 0, .6f);
        return list.ToArray();
    }

    /// <summary>
    /// A ring of capsules along the tube of a torus-shaped accessory (the float ring), so hanging hair rests on it.
    /// The tube's centre line is the centroid of the vertices in each of <paramref name="segments"/> slices around it.
    /// </summary>
    public static HairPhysics.Capsule[] FitRing(Vector3[] vertices, Transform bone, int segments = 12)
    {
        Vector3 centre = vertices.Aggregate(Vector3.zero, (sum, v) => sum + v) / vertices.Length;
        var covariance = new float[3, 3];
        foreach (var v in vertices)
        {
            Vector3 d = v - centre;
            for (int r = 0; r < 3; r++) for (int c = 0; c < 3; c++) covariance[r, c] += d[r] * d[c];
        }
        Vector3 Multiply(Vector3 x) => new(
            covariance[0, 0] * x.x + covariance[0, 1] * x.y + covariance[0, 2] * x.z,
            covariance[1, 0] * x.x + covariance[1, 1] * x.y + covariance[1, 2] * x.z,
            covariance[2, 0] * x.x + covariance[2, 1] * x.y + covariance[2, 2] * x.z);
        // The ring's plane holds its two widest directions (power iteration, the second kept apart from the first).
        Vector3 u = new Vector3(1, .1f, .2f).normalized, w = new Vector3(.1f, .2f, 1).normalized;
        for (int i = 0; i < 64; i++)
        {
            u = Multiply(u).normalized;
            w = Vector3.ProjectOnPlane(Multiply(w), u).normalized;
        }
        var slices = Enumerable.Range(0, segments).Select(_ => new List<Vector3>()).ToArray();
        foreach (var v in vertices)
        {
            Vector3 d = v - centre;
            float angle = Mathf.Atan2(Vector3.Dot(d, w), Vector3.Dot(d, u)) / (2 * Mathf.PI) + .5f;
            slices[Mathf.Clamp((int)(angle * segments), 0, segments - 1)].Add(v);
        }
        var line = slices.Where(s => s.Count > 0).Select(s => s.Aggregate(Vector3.zero, (sum, v) => sum + v) / s.Count).ToArray();
        float tube = slices.Where(s => s.Count > 0)
            .Select((s, k) => s.Average(v => (v - line[k]).magnitude)).Average();
        return Enumerable.Range(0, line.Length).Select(k => new HairPhysics.Capsule
        {
            bone = bone, start = bone.InverseTransformPoint(line[k]), end = bone.InverseTransformPoint(line[(k + 1) % line.Length]), radius = tube * .9f
        }).ToArray();
    }
}

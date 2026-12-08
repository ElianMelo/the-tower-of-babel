using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;

namespace TowerOfBabel.Resources.Tests
{
    /// <summary>
    /// FrutigirGirl's hair (FrutigirGirlHair, FrutigirGirlBuilder): a real dark material, a scalp cap over the back of
    /// the head, long strands skinned to spring chains, and <see cref="HairPhysics"/> letting them hang under gravity
    /// without passing into the body or the float ring.
    /// </summary>
    public sealed class HairPhysicsEditModeTests
    {
        private const string AvatarPrefabPath = "Assets/_Project/Prefabs/Player/FrutigirGirl.prefab";
        private const string HairMaterialPath = "Assets/_Project/Models/FrutigirGirl/Generated/Materials/Hair.mat";

        private readonly List<Object> made = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) if (o != null) Object.DestroyImmediate(o);
            made.Clear();
        }

        private GameObject Avatar()
        {
            var avatar = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(AvatarPrefabPath));
            made.Add(avatar);
            avatar.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            return avatar;
        }

        private static Transform Head(GameObject avatar) => avatar.GetComponentsInChildren<Transform>().First(t => t.name == "Bip001 Head");

        [Test]
        public void HairMaterial_IsDarkNotTheGreyDefaultLit()
        {
            var hair = AssetDatabase.LoadAssetAtPath<Material>(HairMaterialPath);
            Assert.That(hair, Is.Not.Null);
            Color color = hair.GetColor("_BaseColor");
            Assert.That(color.grayscale, Is.LessThan(.12f), "The supplied hair had no material and rendered URP's 50% grey.");
            Assert.That(color.b, Is.GreaterThanOrEqualTo(color.r), "A cool navy-black, not brown.");
            Assert.That(hair.GetFloat("_Smoothness"), Is.InRange(.4f, .7f), "A soft sheen.");
        }

        [Test]
        public void Avatar_HasAScalpCapOverTheBackOfTheHead()
        {
            var avatar = Avatar();
            var scalp = avatar.transform.Find("HairScalp")?.GetComponent<SkinnedMeshRenderer>();
            Assert.That(scalp, Is.Not.Null);
            Assert.That(AssetDatabase.GetAssetPath(scalp.sharedMaterial), Is.EqualTo(HairMaterialPath));
            Assert.That(scalp.sharedMesh.triangles.Length / 3, Is.GreaterThan(100));

            var baked = new Mesh(); made.Add(baked);
            scalp.BakeMesh(baked, true);
            Transform head = Head(avatar);
            Vector3[] local = baked.vertices.Select(v => avatar.transform.InverseTransformPoint(scalp.transform.TransformPoint(v))).ToArray();
            Vector3 headLocal = avatar.transform.InverseTransformPoint(head.position);
            // The supplied side cap stops ~7 cm behind the face line; the back of the skull reaches ~15 cm.
            Assert.That(local.Min(v => v.z), Is.LessThan(headLocal.z - .09f), "Covers the back of the skull.");
            Assert.That(local.Max(v => v.y), Is.GreaterThan(headLocal.y + .2f), "Reaches the crown.");
        }

        [Test]
        public void LongStrands_AreSkinnedToChainsRootedOnTheHeadOrAnotherStrand()
        {
            var avatar = Avatar();
            var hair = avatar.GetComponent<HairPhysics>();
            Assert.That(hair, Is.Not.Null);
            Assert.That(hair.StrandCount, Is.InRange(8, 14), "Every long strand and curl swings; the bangs and side cap stay rigid.");
            Transform head = Head(avatar);
            var joints = new HashSet<Transform>();
            for (int s = 0; s < hair.StrandCount; s++)
            {
                Transform[] chain = hair.Joints(s);
                Assert.That(chain.Length, Is.GreaterThanOrEqualTo(3), $"Strand {s}");
                Transform parent = chain[0].parent;
                Assert.That(parent == head || joints.Contains(parent), Is.True,
                    $"{chain[0].name} hangs from {parent.name}: strands are listed parent-first and grow from the head or a listed strand.");
                for (int i = 1; i < chain.Length; i++) Assert.That(chain[i].parent, Is.EqualTo(chain[i - 1]));
                foreach (var joint in chain) joints.Add(joint);
            }

            var dynamic = avatar.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r => r.name.StartsWith("NurbsPath") && r.bones.Any(joints.Contains)).ToList();
            Assert.That(dynamic.Count, Is.EqualTo(hair.StrandCount));
            foreach (var renderer in dynamic)
            {
                // Regression: rewriting an existing mesh asset kept its old weights, leaving every strand rigid on the head.
                var onJoints = renderer.sharedMesh.boneWeights.Count(w => joints.Contains(renderer.bones[w.boneIndex0]));
                Assert.That(onJoints, Is.GreaterThan(renderer.sharedMesh.vertexCount * .8f), renderer.name);
            }
            var rigid = avatar.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r => r.name.StartsWith("NurbsPath")).Except(dynamic).ToList();
            Assert.That(rigid, Is.Not.Empty, "Bangs and the side cap stay on the head.");
            foreach (var renderer in rigid)
                Assert.That(renderer.sharedMesh.boneWeights.All(w => renderer.bones[w.boneIndex0] == head), Is.True, renderer.name);
        }

        [Test]
        public void SettledHair_HangsBelowItsTPoseStylingAndStaysOutOfTheBody()
        {
            var avatar = Avatar();
            var hair = avatar.GetComponent<HairPhysics>();
            Assert.That(hair.ColliderCount, Is.GreaterThanOrEqualTo(25), "Head, neck, torso, hips, clavicles, arms, legs and the float ring.");
            hair.Settle();
            float drop = 0;
            for (int s = 0; s < hair.StrandCount; s++)
            {
                int tip = hair.Joints(s).Length - 1;
                drop += hair.StyledPosition(s, tip).y - hair.JointPosition(s, tip).y;
                for (int j = 1; j <= tip; j++)
                {
                    Vector3 p = hair.JointPosition(s, j);
                    Assert.That(float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z), Is.False);
                    Assert.That(hair.InsideCollider(p, .01f), Is.False, $"{hair.Joints(s)[j].name} is inside the body.");
                }
            }
            Assert.That(drop / hair.StrandCount, Is.GreaterThan(.05f), "The T-pose curls fall instead of standing out in mid-air.");
        }

        [Test]
        public void TeleportedAvatar_BringsItsHairAlong()
        {
            var avatar = Avatar();
            var hair = avatar.GetComponent<HairPhysics>();
            hair.Settle();
            avatar.transform.position = new Vector3(40, 0, 0);
            hair.Simulate(1);
            Vector3 head = Head(avatar).position;
            for (int s = 0; s < hair.StrandCount; s++)
                Assert.That(Vector3.Distance(hair.JointPosition(s, hair.Joints(s).Length - 1), head), Is.LessThan(2f), "No hair left behind.");
        }

        // A synthetic rope: a horizontal three-joint chain over a capsule, away from the avatar.
        [Test]
        public void Chain_SwingsDownUnderGravityAndRestsOnACollider()
        {
            var root = new GameObject("HairRig"); made.Add(root);
            var anchor = new GameObject("Anchor").transform; anchor.SetParent(root.transform, false);
            var joints = new Transform[4];
            Transform parent = anchor;
            for (int i = 0; i < joints.Length; i++)
            {
                joints[i] = new GameObject("J" + i).transform;
                joints[i].SetParent(parent, false);
                joints[i].localPosition = i == 0 ? Vector3.zero : new Vector3(.1f, 0, 0);
                parent = joints[i];
            }
            var shelf = new GameObject("Shelf").transform; shelf.SetParent(root.transform, false);
            var hair = root.AddComponent<HairPhysics>();
            // A bar under the middle of the rope, across it.
            hair.Configure(new[] { new HairPhysics.Strand { joints = joints } },
                new[] { new HairPhysics.Capsule { bone = shelf, start = new Vector3(.15f, -.08f, -1), end = new Vector3(.15f, -.08f, 1), radius = .03f } });
            hair.ResetPose();
            Assert.That(hair.JointPosition(0, 3).y, Is.EqualTo(0).Within(1e-4f));

            hair.Simulate(600);
            for (int i = 1; i < joints.Length; i++)
            {
                Assert.That(Vector3.Distance(hair.JointPosition(0, i), hair.JointPosition(0, i - 1)), Is.EqualTo(.1f).Within(.002f), "Segments keep their length.");
                Assert.That(hair.InsideCollider(hair.JointPosition(0, i), .005f), Is.False);
            }
            Assert.That(hair.JointPosition(0, 3).y, Is.LessThan(-.1f), "The free end hangs.");
            Assert.That(hair.JointPosition(0, 0), Is.EqualTo(Vector3.zero), "The root stays on its anchor.");
            Vector3 tip = joints[3].position;
            Assert.That(Vector3.Distance(tip, hair.JointPosition(0, 3)), Is.LessThan(1e-3f), "The joint transforms follow the simulation.");

            // Settled: another second changes little.
            Vector3 before = hair.JointPosition(0, 3);
            hair.Simulate(60);
            Assert.That(Vector3.Distance(before, hair.JointPosition(0, 3)), Is.LessThan(.01f));
        }

        // Regression: switching from first to third person ran a full Settle (90 steps, ~180 ms) in one frame, a hitch
        // while running. The hair now remembers how it hung and is put back that way.
        [Test]
        public void ShowingTheHeadAgain_RehangsTheHairWithoutAFullSettle()
        {
            var avatar = Avatar();
            var hair = avatar.GetComponent<HairPhysics>();
            Transform head = Head(avatar);
            var settle = System.Diagnostics.Stopwatch.StartNew();
            hair.Settle();
            double settleMs = settle.Elapsed.TotalMilliseconds;
            for (int i = 0; i < 60; i++) hair.Tick(HairPhysics.StepSeconds);
            var before = new List<Vector3>();
            for (int s = 0; s < hair.StrandCount; s++) before.Add(hair.JointPosition(s, hair.Joints(s).Length - 1) - head.position);

            head.localScale = Vector3.zero; // First person.
            hair.Tick(HairPhysics.StepSeconds);
            Assert.That(hair.Hidden, Is.True);
            avatar.transform.position += new Vector3(3f, 0f, 1f); // Ran on meanwhile.
            hair.Tick(HairPhysics.StepSeconds);

            head.localScale = Vector3.one; // Back to third person.
            var tick = System.Diagnostics.Stopwatch.StartNew();
            hair.Tick(HairPhysics.StepSeconds);
            double tickMs = tick.Elapsed.TotalMilliseconds;
            Assert.That(hair.Hidden, Is.False);
            Assert.That(tickMs, Is.LessThan(settleMs / 4), $"Showing the head costs a frame ({tickMs:0.0} ms), not a settle ({settleMs:0.0} ms).");
            for (int s = 0; s < hair.StrandCount; s++)
            {
                Vector3 tip = hair.JointPosition(s, hair.Joints(s).Length - 1);
                Assert.That(float.IsNaN(tip.x + tip.y + tip.z), Is.False);
                Assert.That(Vector3.Distance(tip - head.position, before[s]), Is.LessThan(.01f), "It hangs as it did, curls included, where the head is now.");
            }
        }

        // Regression: an avatar spawned in first person had no hang to remember, so its first switch to third person
        // (scrolling out while running) still ran the full Settle in one frame. It now settles out of sight in slices.
        [Test]
        public void HairSpawnedUnderAHiddenHead_SettlesInSlicesAndTheFirstShowIsCheap()
        {
            var reference = Avatar();
            var settle = System.Diagnostics.Stopwatch.StartNew();
            reference.GetComponent<HairPhysics>().Settle();
            double settleMs = settle.Elapsed.TotalMilliseconds;

            var avatar = Avatar();
            var hair = avatar.GetComponent<HairPhysics>();
            Transform head = Head(avatar);
            head.localScale = Vector3.zero; // Spawned in first person.
            int frames = Mathf.CeilToInt(HairPhysics.SettleSteps / (float)HairPhysics.HiddenSettleStepsPerFrame);
            double slowestHiddenMs = 0;
            for (int i = 0; i < frames; i++)
            {
                Assert.That(hair.HasRememberedHang, Is.False, $"Frame {i}: still settling.");
                avatar.transform.position += new Vector3(0, 0, 5f / 60); // Running.
                var frame = System.Diagnostics.Stopwatch.StartNew();
                hair.Tick(1f / 60);
                slowestHiddenMs = System.Math.Max(slowestHiddenMs, frame.Elapsed.TotalMilliseconds);
                Assert.That(head.localScale, Is.EqualTo(Vector3.zero), "The head stays hidden for the first-person camera.");
                Assert.That(hair.Hidden, Is.True);
            }
            Assert.That(hair.HasRememberedHang, Is.True, "Settled out of sight.");
            Assert.That(slowestHiddenMs, Is.LessThan(settleMs / 3), $"A hidden frame ({slowestHiddenMs:0.0} ms) is a slice, not a settle ({settleMs:0.0} ms).");

            // Further hidden frames cost nothing.
            hair.Tick(1f / 60);
            Assert.That(hair.HasRememberedHang, Is.True);

            avatar.transform.position += new Vector3(0, 0, 1f); // Ran on.
            head.localScale = Vector3.one; // Scrolled out to third person.
            var show = System.Diagnostics.Stopwatch.StartNew();
            hair.Tick(1f / 60);
            double showMs = show.Elapsed.TotalMilliseconds;
            Assert.That(hair.Hidden, Is.False);
            Assert.That(showMs, Is.LessThan(settleMs / 4), $"The first show costs a frame ({showMs:0.0} ms), not a settle ({settleMs:0.0} ms).");

            float scale = avatar.transform.lossyScale.y, drop = 0;
            for (int s = 0; s < hair.StrandCount; s++)
            {
                Transform[] joints = hair.Joints(s);
                for (int j = 1; j < joints.Length; j++)
                {
                    Vector3 p = hair.JointPosition(s, j);
                    Assert.That(float.IsNaN(p.x + p.y + p.z), Is.False);
                    float authored = joints[j].localPosition.magnitude * scale;
                    Assert.That(Vector3.Distance(joints[j].position, joints[j - 1].position), Is.EqualTo(authored).Within(authored * .05f), joints[j].name);
                }
                drop += hair.StyledPosition(s, joints.Length - 1).y - hair.JointPosition(s, joints.Length - 1).y;
            }
            Assert.That(drop / hair.StrandCount, Is.GreaterThan(.05f), "The hair hangs under the head, where the head is now.");
        }

        // Shown again before the hidden settle finished: only the remaining steps run, and the hair still hangs.
        [Test]
        public void HeadShownMidwayThroughTheHiddenSettle_FinishesItAndHangs()
        {
            var avatar = Avatar();
            var hair = avatar.GetComponent<HairPhysics>();
            Transform head = Head(avatar);
            head.localScale = Vector3.zero;
            hair.Tick(1f / 60);
            hair.Tick(1f / 60);
            Assert.That(hair.HasRememberedHang, Is.False);
            head.localScale = Vector3.one;
            hair.Tick(1f / 60);
            float drop = 0;
            for (int s = 0; s < hair.StrandCount; s++)
            {
                int tip = hair.Joints(s).Length - 1;
                for (int j = 1; j <= tip; j++) Assert.That(hair.InsideCollider(hair.JointPosition(s, j), .01f), Is.False, hair.Joints(s)[j].name);
                drop += hair.StyledPosition(s, tip).y - hair.JointPosition(s, tip).y;
            }
            Assert.That(drop / hair.StrandCount, Is.GreaterThan(.05f));
        }

        // Regression: the local avatar's head is scaled to 0 for first person. Hair first built then measured every
        // segment as 0 long, pinning each joint onto its parent with noise for a direction: broken, flickering hair.
        [Test]
        public void HairFirstSeenUnderAHiddenHead_KeepsItsLengthAndHangsOnceShown()
        {
            var avatar = Avatar();
            var hair = avatar.GetComponent<HairPhysics>();
            Transform head = Head(avatar);
            head.localScale = Vector3.zero;
            Assert.That(hair.Collapsed(), Is.True);
            hair.ResetPose();
            hair.Simulate(10);

            head.localScale = Vector3.one;
            Assert.That(hair.Collapsed(), Is.False);
            hair.Settle();
            float scale = avatar.transform.lossyScale.y;
            float drop = 0;
            for (int s = 0; s < hair.StrandCount; s++)
            {
                Transform[] joints = hair.Joints(s);
                for (int j = 1; j < joints.Length; j++)
                {
                    float authored = joints[j].localPosition.magnitude * scale;
                    Assert.That(authored, Is.GreaterThan(.005f));
                    Assert.That(Vector3.Distance(hair.JointPosition(s, j), hair.JointPosition(s, j - 1)), Is.EqualTo(authored).Within(authored * .05f),
                        $"{joints[j].name} keeps its segment length.");
                    Assert.That(Vector3.Distance(joints[j].position, hair.JointPosition(s, j)), Is.LessThan(.01f), $"{joints[j].name} is posed where it was simulated.");
                }
                drop += hair.StyledPosition(s, joints.Length - 1).y - hair.JointPosition(s, joints.Length - 1).y;
            }
            Assert.That(drop / hair.StrandCount, Is.GreaterThan(.05f), "The hair hangs.");
        }

        private static (HairPhysics hair, Transform anchor, Transform[] joints) Rope(List<Object> made)
        {
            var root = new GameObject("HairRig"); made.Add(root);
            var anchor = new GameObject("Anchor").transform; anchor.SetParent(root.transform, false);
            var joints = new Transform[5];
            Transform parent = anchor;
            for (int i = 0; i < joints.Length; i++)
            {
                joints[i] = new GameObject("J" + i).transform;
                joints[i].SetParent(parent, false);
                joints[i].localPosition = i == 0 ? Vector3.zero : new Vector3(.08f, 0, 0);
                parent = joints[i];
            }
            var hair = root.AddComponent<HairPhysics>();
            hair.Configure(new[] { new HairPhysics.Strand { joints = joints } }, System.Array.Empty<HairPhysics.Capsule>());
            hair.ResetPose();
            return (hair, anchor, joints);
        }

        // Regression: above 60 fps, frames with no physics step re-aimed the joints at stale positions under a head
        // that had moved (jitter). Every frame now steps, and the motion matches across frame rates.
        [TestCase(30)]
        [TestCase(144)]
        [TestCase(240)]
        public void SwingingRope_MovesTheSameAndSmoothlyAtAnyFrameRate(int fps)
        {
            // A rope dropped from level: the first half second of its fall (before a swinging chain turns chaotic).
            Vector3 Drop(int rate)
            {
                var (hair, _, joints) = Rope(made);
                for (int frame = 0; frame < rate / 2; frame++) hair.Advance(1f / rate);
                return joints[4].position;
            }
            // Before the fix 144 fps ended 15 cm (and 240 fps 24 cm) from 60 fps; what remains is 60 Hz's own step error.
            Assert.That(Vector3.Distance(Drop(60), Drop(fps)), Is.LessThan(.06f), "The same fall at 60 fps and at " + fps + " fps.");

            // Carried side to side: the tip's speed never spikes from one frame to the next.
            var speeds = new List<float>();
            {
                var (hair, anchor, joints) = Rope(made);
                float dt = 1f / fps;
                Vector3 last = joints[4].position;
                for (float t = 0; t < 1.5f - 1e-5f; t += dt)
                {
                    anchor.localPosition = new Vector3(Mathf.Sin(t * 6) * .3f, 0, 0);
                    hair.Advance(dt);
                    speeds.Add(Vector3.Distance(joints[4].position, last) / dt);
                    last = joints[4].position;
                }
            }
            for (int i = 2; i < speeds.Count; i++)
                Assert.That(Mathf.Abs(speeds[i] - speeds[i - 1]), Is.LessThan(1.5f + speeds[i - 1] * .5f), $"Frame {i} at {fps} fps.");
        }

        // Regression: the prefab kept the first install's tuning (stiffness .06, damping .1) whatever the code said.
        [TestCase("Assets/_Project/Prefabs/Player/FrutigirGirl.prefab")]
        [TestCase("Assets/_Project/Prefabs/Player/Player.prefab")]
        [TestCase("Assets/_Project/Prefabs/Player/RemotePlayer.prefab")]
        public void Prefab_UsesTheTunedDefaults(string path)
        {
            var hair = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentInChildren<HairPhysics>(true);
            var data = new SerializedObject(hair);
            Assert.That(data.FindProperty("stiffness").floatValue, Is.EqualTo(HairPhysics.DefaultStiffness));
            Assert.That(data.FindProperty("tipStiffness").floatValue, Is.EqualTo(HairPhysics.DefaultTipStiffness));
            Assert.That(data.FindProperty("damping").floatValue, Is.EqualTo(HairPhysics.DefaultDamping));
            Assert.That(data.FindProperty("followMotion").floatValue, Is.EqualTo(HairPhysics.DefaultFollowMotion));
            Assert.That(data.FindProperty("strandRadius").floatValue, Is.EqualTo(HairPhysics.DefaultStrandRadius));
        }

        // Regression: world-space drag streamed the hair up to 2 m behind a running avatar and it bounced for seconds
        // after a stop; the next tuning was too stiff. Now it trails a little, swings, and calms within a second.
        [Test]
        public void RunningThenStopping_HairTrailsALittleAndCalms()
        {
            var avatar = Avatar();
            var hair = avatar.GetComponent<HairPhysics>();
            hair.Settle();
            Vector3 Tip(int s) => hair.JointPosition(s, hair.Joints(s).Length - 1) - avatar.transform.position;
            var rest = Enumerable.Range(0, hair.StrandCount).Select(Tip).ToArray();
            var previous = (Vector3[])rest.Clone();
            float lag = 0, late = 0;
            for (int frame = 0; frame < 90; frame++)
            {
                if (frame < 30) avatar.transform.position += new Vector3(0, 0, 5f / 60); // Half a second at 5 m/s.
                hair.Advance(1f / 60);
                float speed = 0;
                for (int s = 0; s < hair.StrandCount; s++)
                {
                    Vector3 tip = Tip(s);
                    if (frame < 30) lag = Mathf.Max(lag, (tip - rest[s]).magnitude);
                    speed = Mathf.Max(speed, (tip - previous[s]).magnitude * 60);
                    previous[s] = tip;
                }
                if (frame >= 60) late = Mathf.Max(late, speed);
            }
            Assert.That(lag, Is.InRange(.15f, .6f), "Running moves the hair (not rigid) without streaming it behind.");
            Assert.That(late, Is.LessThan(.6f), "From half a second after stopping, the tips have nearly stopped (m/s).");
        }

        // Hair vertices behind the body skin, measured against the baked body over idle, walk and run poses. The
        // supplied hair already dips ~1.4 cm into the skull as modelled (hidden by the scalp), so the head is judged
        // against its own styled shape and the rest of the body against a hard limit.
        [Test]
        public void SettledHair_DoesNotClipIntoTheBody()
        {
            var avatar = Avatar();
            var hair = avatar.GetComponent<HairPhysics>();
            var animator = avatar.GetComponent<Animator>();
            animator.runtimeAnimatorController = null; animator.applyRootMotion = false; animator.Rebind();
            var body = avatar.GetComponentsInChildren<SkinnedMeshRenderer>().First(r => r.name == "Female Basemesh");
            var strands = avatar.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r => r.name.StartsWith("NurbsPath") && r.bones.Length > body.bones.Length).ToArray();
            int headBone = System.Array.FindIndex(body.bones, b => b.name == "Bip001 Head");
            BoneWeight[] bodyWeights = body.sharedMesh.boneWeights;
            var graph = UnityEngine.Playables.PlayableGraph.Create("HairClip");
            graph.SetTimeUpdateMode(UnityEngine.Playables.DirectorUpdateMode.Manual);
            var output = UnityEngine.Animations.AnimationPlayableOutput.Create(graph, "Pose", animator);
            var baked = new Mesh(); made.Add(baked);
            int checkedVertices = 0, bodyClips = 0, headClips = 0, styledHeadClips = 0;
            void Count(bool styled)
            {
                body.BakeMesh(baked, true);
                Vector3[] skin = baked.vertices.Select(body.transform.TransformPoint).ToArray();
                Vector3[] normals = baked.normals.Select(n => body.transform.TransformDirection(n).normalized).ToArray();
                foreach (var strand in strands)
                {
                    strand.BakeMesh(baked, true);
                    Vector3[] vertices = baked.vertices;
                    for (int v = 0; v < vertices.Length; v += 4)
                    {
                        Vector3 p = strand.transform.TransformPoint(vertices[v]);
                        int nearest = 0; float best = float.MaxValue;
                        for (int i = 0; i < skin.Length; i++) { float d = (skin[i] - p).sqrMagnitude; if (d < best) { best = d; nearest = i; } }
                        bool inside = best < .15f * .15f && Vector3.Dot(skin[nearest] - p, normals[nearest]) > .004f;
                        bool head = bodyWeights[nearest].boneIndex0 == headBone;
                        if (styled) { if (inside && head) styledHeadClips++; continue; }
                        checkedVertices++;
                        if (inside && head) headClips++; else if (inside) bodyClips++;
                    }
                }
            }
            try
            {
                const string pack = "Assets/Kevin Iglesias/Human Animations/Animations/Female/";
                foreach (string path in new[] { "Idles/HumanF@Idle01.fbx", "Movement/Walk/HumanF@Walk01_Forward.fbx", "Movement/Run/HumanF@Run01_Forward.fbx" })
                {
                    var clip = AssetDatabase.LoadAllAssetsAtPath(pack + path).OfType<AnimationClip>().First(c => !c.name.StartsWith("__preview"));
                    for (int k = 0; k < 3; k++)
                    {
                        var playable = UnityEngine.Animations.AnimationClipPlayable.Create(graph, clip);
                        playable.SetTime(clip.length * k / 3f); playable.SetTime(clip.length * k / 3f);
                        output.SetSourcePlayable(playable);
                        animator.enabled = true; graph.Evaluate(); animator.enabled = false;
                        avatar.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                        hair.ResetPose(); Count(true);
                        hair.Settle(); Count(false);
                        playable.Destroy();
                    }
                }
            }
            finally { graph.Destroy(); }
            Assert.That(checkedVertices, Is.GreaterThan(1000));
            Assert.That(bodyClips / (float)checkedVertices, Is.LessThan(.025f), $"{bodyClips} of {checkedVertices} hair vertices inside the body (was ~7.5%).");
            Assert.That(headClips, Is.LessThanOrEqualTo(styledHeadClips * 1.1f + 20), "No deeper into the head than the styled hair is modelled.");
        }

        [Test]
        public void ClosestOnSegment_ClampsToTheEnds()
        {
            Vector3 a = Vector3.zero, b = new(1, 0, 0);
            Assert.That(HairPhysics.ClosestOnSegment(a, b, new Vector3(.4f, 1, 0)), Is.EqualTo(new Vector3(.4f, 0, 0)));
            Assert.That(HairPhysics.ClosestOnSegment(a, b, new Vector3(-2, 1, 0)), Is.EqualTo(a));
            Assert.That(HairPhysics.ClosestOnSegment(a, b, new Vector3(3, 0, 1)), Is.EqualTo(b));
            Assert.That(HairPhysics.ClosestOnSegment(a, a, Vector3.one), Is.EqualTo(a));
        }
    }
}

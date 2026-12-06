using System;
using System.Collections.Generic;
using System.Linq;
using TowerOfBabel;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using L = PlayerAnimationLibrary;

/// <summary>
/// Generates the player's humanoid animator (<see cref="FrutigirGirlBuilder.ControllerPath"/>) from
/// <see cref="PlayerAnimationLibrary"/> and calibrates <see cref="PlayerVisuals"/> on the avatar prefab from measured
/// clip data (locomotion speeds, seated hip placement). Run <b>Tower of Babel/Player/Animations/Build player animator</b>.
/// <para>Base layer (IK pass on, for the work-reach hand lift):</para>
/// <list type="bullet">
/// <item>Idle and a FreeformDirectional2D Locomotion tree on MoveX/MoveZ (m/s) with walk, run and sprint rings placed
/// at each clip's real speed; MoveSpeedScale speeds the tree up beyond the sprint ring.</item>
/// <item>Idle moves (IdleBreak + IdleVariant) and relaxing (Relax 1 sits on the ground, 2 lies down).</item>
/// <item>Jump trigger: take-off, fall loop until Grounded, landing. Walking off a ledge falls too.</item>
/// <item>One state chain per action (Action trigger + ActionId = trigger byte): optional lead-in, then a held loop.
/// Build and gather states mirror on the Mirror bool.</item>
/// <item>Bench sitting (SitDown trigger while Sitting) and CancelAnimation back to Idle.</item>
/// </list>
/// </summary>
public static class PlayerAnimatorBuilder
{
    private const float Blend = .2f;

    public readonly struct Calibration
    {
        public readonly float WalkSpeed, RunSpeed, SprintSpeed;
        public readonly Vector3 SeatedOffset;
        public readonly int SeatVariant;
        public Calibration(float walk, float run, float sprint, Vector3 seated, int seatVariant)
        { WalkSpeed = walk; RunSpeed = run; SprintSpeed = sprint; SeatedOffset = seated; SeatVariant = seatVariant; }
        public override string ToString() =>
            $"walk {WalkSpeed:0.00} m/s, run {RunSpeed:0.00} m/s, sprint {SprintSpeed:0.00} m/s, seat variant {SeatVariant}, seated offset {SeatedOffset:F3}";
    }

    [MenuItem("Tower of Babel/Player/Animations/Build player animator")]
    public static string BuildFromMenu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || Application.dataPath.Replace('\\', '/') != "D:/PersonalProjects/the-tower-of-babel/Assets")
            throw new InvalidOperationException("Use this project's Editor in Edit Mode.");
        var calibration = BuildAll();
        return calibration.ToString();
    }

    /// <summary>Rebuilds the avatar, the controller and the prefab calibration.</summary>
    public static Calibration BuildAll()
    {
        var prefabRoot = PrefabUtility.LoadPrefabContents(FrutigirGirlBuilder.PrefabPath);
        try
        {
            var bindPose = UnityEngine.Object.Instantiate(prefabRoot);
            Avatar avatar;
            try
            {
                FrutigirGirlBuilder.RestoreBindPose(bindPose.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(s => s.name == "Female Basemesh"));
                avatar = FrutigirGirlHumanoid.BuildAvatar(bindPose);
            }
            finally { UnityEngine.Object.DestroyImmediate(bindPose); }

            var animator = prefabRoot.GetComponent<Animator>();
            animator.avatar = avatar;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            var calibration = Measure(prefabRoot);
            var controller = BuildController(calibration);
            animator.runtimeAnimatorController = controller;
            animator.Rebind();

            var visuals = prefabRoot.GetComponent<PlayerVisuals>();
            var data = new SerializedObject(visuals);
            data.FindProperty("animator").objectReferenceValue = animator;
            data.FindProperty("fastestBlendSpeed").floatValue = calibration.SprintSpeed;
            data.FindProperty("seatedOffset").vector3Value = calibration.SeatedOffset;
            data.ApplyModifiedPropertiesWithoutUndo();

            HumanoidPose.Sample(animator, L.Load(L.Idle), 0f);
            PrefabUtility.SaveAsPrefabAsset(prefabRoot, FrutigirGirlBuilder.PrefabPath);
            ApplyMovementSpeeds(calibration);
            AssetDatabase.SaveAssets();
            return calibration;
        }
        finally { PrefabUtility.UnloadPrefabContents(prefabRoot); }
    }

    public const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player/Player.prefab";

    /// <summary>
    /// Regular movement goes at the run clips' natural speed and toggled running at the sprint clips', so no clip is
    /// played faster than it was animated and the feet match the ground.
    /// </summary>
    public static void ApplyMovementSpeeds(Calibration calibration)
    {
        var root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        try
        {
            var data = new SerializedObject(root.GetComponent<PlayerController>());
            data.FindProperty("walkSpeed").floatValue = Mathf.Round(calibration.RunSpeed * 100f) / 100f;
            data.FindProperty("sprintSpeed").floatValue = Mathf.Round(calibration.SprintSpeed * 100f) / 100f;
            data.FindProperty("crouchSpeed").floatValue = Mathf.Min(data.FindProperty("crouchSpeed").floatValue, calibration.WalkSpeed * .55f);
            data.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    /// <summary>
    /// World speeds of the locomotion rings on this avatar (root-motion twin speed x human scale x avatar scale), and
    /// the seat clip and offset that put the hips where the bench expects them.
    /// </summary>
    public static Calibration Measure(GameObject avatarSource)
    {
        var avatar = UnityEngine.Object.Instantiate(avatarSource);
        try
        {
            avatar.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var animator = HumanoidPose.Prepare(avatar);
            float scale = animator.humanScale * avatar.transform.lossyScale.y;
            float Speed(L.DirectionalClip[] ring) => L.Load(ring[0].RootMotionId).averageSpeed.magnitude * scale;

            // Bench: the seat whose hips land closest to the cushion, moved so the hips sit where the standing pelvis would.
            float bestError = float.MaxValue; int bestVariant = 1; Vector3 bestHips = default;
            for (int i = 0; i < L.SeatSits.Length; i++)
            {
                HumanoidPose.Sample(animator, L.Load(L.SeatSits[i].loop), 0f);
                Vector3 hips = (animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg).position +
                                animator.GetBoneTransform(HumanBodyBones.RightUpperLeg).position) / 2f;
                float error = Mathf.Abs(hips.y - BenchAuthoring.SitHipHeight);
                if (error < bestError) { bestError = error; bestVariant = i; bestHips = hips; }
            }
            var seated = new Vector3(0f, BenchAuthoring.SitHipHeight - bestHips.y, -BenchAuthoring.RootAheadOfHips - bestHips.z);
            return new Calibration(Speed(L.WalkRing), Speed(L.RunRing), Speed(L.SprintRing), seated, bestVariant);
        }
        finally { UnityEngine.Object.DestroyImmediate(avatar); }
    }

    public static AnimatorController BuildController(Calibration calibration)
    {
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(FrutigirGirlBuilder.ControllerPath)
                         ?? AnimatorController.CreateAnimatorControllerAtPath(FrutigirGirlBuilder.ControllerPath);
        while (controller.layers.Length > 0) controller.RemoveLayer(0);
        foreach (var leftover in AssetDatabase.LoadAllAssetsAtPath(FrutigirGirlBuilder.ControllerPath)
                     .Where(a => a != null && a != controller && !AssetDatabase.IsMainAsset(a)).ToArray())
            UnityEngine.Object.DestroyImmediate(leftover, true);
        controller.AddLayer("Base Layer");
        var layers = controller.layers;
        layers[0].iKPass = true;
        controller.layers = layers;
        controller.parameters = Array.Empty<AnimatorControllerParameter>();
        AddParameters(controller);

        var machine = controller.layers[0].stateMachine;
        machine.anyStatePosition = new Vector3(-300, 0); machine.entryPosition = new Vector3(-300, 100); machine.exitPosition = new Vector3(-300, 200);

        var idle = State(machine, "Idle", L.Load(L.Idle), new Vector2(0, 0));
        machine.defaultState = idle;
        var locomotion = BuildLocomotion(controller, machine, calibration);

        foreach (string flag in new[] { PlayerVisuals.WalkingParameter, PlayerVisuals.RunningParameter })
            To(idle, locomotion, Blend).AddCondition(AnimatorConditionMode.If, 0, flag);
        var stop = To(locomotion, idle, .25f);
        stop.AddCondition(AnimatorConditionMode.IfNot, 0, PlayerVisuals.WalkingParameter);
        stop.AddCondition(AnimatorConditionMode.IfNot, 0, PlayerVisuals.RunningParameter);

        BuildIdleBreaks(machine, idle, locomotion);
        BuildRelax(machine, idle, locomotion);
        BuildJump(machine, idle, locomotion);
        BuildSeat(machine, idle, calibration.SeatVariant);
        BuildActions(machine, idle, locomotion);

        var cancel = machine.AddAnyStateTransition(idle);
        cancel.AddCondition(AnimatorConditionMode.If, 0, PlayerVisuals.CancelParameter);
        // A seated player keeps the pose; standing up is driven by Sitting alone.
        cancel.AddCondition(AnimatorConditionMode.IfNot, 0, PlayerVisuals.SittingParameter);
        Configure(cancel, Blend); cancel.canTransitionToSelf = true;

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        return controller;
    }

    private static void AddParameters(AnimatorController controller)
    {
        foreach (var name in new[] { PlayerVisuals.WalkingParameter, PlayerVisuals.RunningParameter, PlayerVisuals.SittingParameter,
                     PlayerVisuals.MirrorParameter })
            controller.AddParameter(name, AnimatorControllerParameterType.Bool);
        controller.AddParameter(new AnimatorControllerParameter { name = PlayerVisuals.GroundedParameter, type = AnimatorControllerParameterType.Bool, defaultBool = true });
        foreach (var name in new[] { PlayerVisuals.MoveXParameter, PlayerVisuals.MoveZParameter })
            controller.AddParameter(name, AnimatorControllerParameterType.Float);
        controller.AddParameter(new AnimatorControllerParameter { name = PlayerVisuals.MoveSpeedScaleParameter, type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
        foreach (var name in new[] { PlayerVisuals.ActionIdParameter, PlayerVisuals.IdleVariantParameter, PlayerVisuals.RelaxParameter })
            controller.AddParameter(name, AnimatorControllerParameterType.Int);
        foreach (var name in new[] { PlayerVisuals.ActionParameter, PlayerVisuals.CancelParameter, PlayerVisuals.JumpParameter,
                     PlayerVisuals.IdleBreakParameter, PlayerVisuals.SitDownParameter })
            controller.AddParameter(name, AnimatorControllerParameterType.Trigger);
    }

    private static AnimatorState BuildLocomotion(AnimatorController controller, AnimatorStateMachine machine, Calibration calibration)
    {
        var state = controller.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
        machine.states = machine.states.Select(s => s.state == state ? new ChildAnimatorState { state = s.state, position = new Vector3(0, 250) } : s).ToArray();
        tree.blendType = BlendTreeType.FreeformDirectional2D;
        tree.blendParameter = PlayerVisuals.MoveXParameter;
        tree.blendParameterY = PlayerVisuals.MoveZParameter;
        tree.useAutomaticThresholds = false;
        tree.AddChild(L.Load(L.Idle), Vector2.zero);
        foreach (var (ring, speed) in new[] { (L.WalkRing, calibration.WalkSpeed), (L.RunRing, calibration.RunSpeed), (L.SprintRing, calibration.SprintSpeed) })
            foreach (var clip in ring)
            {
                // Each clip sits at its own measured speed so the feet match the ground.
                var load = L.Load(clip.Id);
                float own = L.Load(clip.RootMotionId).averageSpeed.magnitude / Math.Max(1e-4f, L.Load(ring[0].RootMotionId).averageSpeed.magnitude);
                tree.AddChild(load, clip.Direction * speed * own);
            }
        state.speedParameterActive = true;
        state.speedParameter = PlayerVisuals.MoveSpeedScaleParameter;
        state.writeDefaultValues = true;
        return state;
    }

    private static void BuildIdleBreaks(AnimatorStateMachine machine, AnimatorState idle, AnimatorState locomotion)
    {
        int row = 0;
        foreach (var pair in L.IdleBreaks)
        {
            float y = -200 - row++ * 90;
            AnimatorState first = null, previous = null;
            var chain = new List<AnimatorState>();
            foreach (var (id, column) in new[] { (pair.Value.into, 0), (pair.Value.hold, 1), (pair.Value.back, 2) })
            {
                if (id == null) continue;
                var state = State(machine, $"IdleMove{pair.Key}_{column}", L.Load(id), new Vector2(250 + column * 230, y));
                chain.Add(state);
                if (previous != null) ToAfter(previous, state, 1f, .15f);
                first ??= state; previous = state;
            }
            // Hold stances twice through before shifting back; a single look-around plays once.
            if (chain.Count == 3) chain[1].transitions[0].exitTime = 2f;
            ToAfter(previous, idle, 1f, .25f);
            var enter = To(idle, first, .25f);
            enter.AddCondition(AnimatorConditionMode.If, 0, PlayerVisuals.IdleBreakParameter);
            enter.AddCondition(AnimatorConditionMode.Equals, pair.Key, PlayerVisuals.IdleVariantParameter);
            foreach (var state in chain) AddMoveExit(state, locomotion, Blend);
        }
    }

    private static void BuildRelax(AnimatorStateMachine machine, AnimatorState idle, AnimatorState locomotion)
    {
        var sitDown = State(machine, "RelaxSitDown", L.Load(L.RelaxSit.begin), new Vector2(-250, 450));
        var sitting = State(machine, "RelaxSitting", L.Load(L.RelaxSit.loop), new Vector2(0, 450));
        var standUp = State(machine, "RelaxStandUp", L.Load(L.RelaxSit.stop), new Vector2(250, 450));
        var lieDown = State(machine, "RelaxLieDown", L.Load(L.RelaxSleep.begin), new Vector2(-250, 550));
        var napping = State(machine, "RelaxNapping", L.Load(L.RelaxSleep.loop), new Vector2(0, 550));
        var getUp = State(machine, "RelaxGetUp", L.Load(L.RelaxSleep.stop), new Vector2(250, 550));

        To(idle, sitDown, .35f).AddCondition(AnimatorConditionMode.Equals, 1, PlayerVisuals.RelaxParameter);
        To(idle, lieDown, .35f).AddCondition(AnimatorConditionMode.Equals, 2, PlayerVisuals.RelaxParameter);
        ToAfter(sitDown, sitting, 1f, .2f);
        To(sitting, lieDown, .4f).AddCondition(AnimatorConditionMode.Equals, 2, PlayerVisuals.RelaxParameter);
        To(sitting, standUp, .2f).AddCondition(AnimatorConditionMode.Equals, 0, PlayerVisuals.RelaxParameter);
        ToAfter(standUp, idle, 1f, .25f);
        ToAfter(lieDown, napping, 1f, .2f);
        To(napping, getUp, .2f).AddCondition(AnimatorConditionMode.Less, 2, PlayerVisuals.RelaxParameter);
        ToAfter(getUp, idle, 1f, .25f);
        foreach (var state in new[] { sitDown, sitting, standUp, lieDown, napping, getUp }) AddMoveExit(state, locomotion, .3f);
    }

    private static void BuildJump(AnimatorStateMachine machine, AnimatorState idle, AnimatorState locomotion)
    {
        var takeOff = State(machine, "JumpTakeOff", L.Load(L.Jump.begin), new Vector2(500, 0));
        var fall = State(machine, "Fall", L.Load(L.Jump.fall), new Vector2(750, 0));
        var land = State(machine, "Land", L.Load(L.Jump.land), new Vector2(1000, 0));

        var jump = machine.AddAnyStateTransition(takeOff);
        jump.AddCondition(AnimatorConditionMode.If, 0, PlayerVisuals.JumpParameter);
        Configure(jump, .1f); jump.canTransitionToSelf = true;
        ToAfter(takeOff, fall, .9f, .15f);
        var early = To(takeOff, land, .1f);
        early.hasExitTime = true; early.exitTime = .5f;
        early.AddCondition(AnimatorConditionMode.If, 0, PlayerVisuals.GroundedParameter);
        To(fall, land, .1f).AddCondition(AnimatorConditionMode.If, 0, PlayerVisuals.GroundedParameter);
        ToAfter(land, idle, .7f, .2f);
        AddMoveExit(land, locomotion, .15f);
        foreach (var ground in new[] { idle, locomotion })
            To(ground, fall, .2f).AddCondition(AnimatorConditionMode.IfNot, 0, PlayerVisuals.GroundedParameter);
    }

    private static void BuildSeat(AnimatorStateMachine machine, AnimatorState idle, int variant)
    {
        var clips = L.SeatSits[variant];
        var sitDown = State(machine, "SitDown", L.Load(clips.begin), new Vector2(500, 300));
        var sit = State(machine, "Sit", L.Load(clips.loop), new Vector2(750, 300));
        var enter = machine.AddAnyStateTransition(sitDown);
        enter.AddCondition(AnimatorConditionMode.If, 0, PlayerVisuals.SitDownParameter);
        enter.AddCondition(AnimatorConditionMode.If, 0, PlayerVisuals.SittingParameter);
        Configure(enter, .25f); enter.canTransitionToSelf = false;
        ToAfter(sitDown, sit, 1f, .2f);
        foreach (var state in new[] { sitDown, sit })
            To(state, idle, .25f).AddCondition(AnimatorConditionMode.IfNot, 0, PlayerVisuals.SittingParameter);
    }

    private static void BuildActions(AnimatorStateMachine machine, AnimatorState idle, AnimatorState locomotion)
    {
        int index = 0;
        foreach (var pair in L.Actions)
        {
            var trigger = pair.Key;
            var category = PlayerAnimationTriggers.Category(trigger);
            bool mirror = category is PlayerAnimationCategory.Build or PlayerAnimationCategory.Gather;
            float x = 1300 + (index % 4) * 480, y = -300 + (index / 4) * 90;
            index++;

            var loopClip = L.Load(pair.Value.Loop);
            var loop = State(machine, trigger.ToString(), loopClip, new Vector2(x + 230, y));
            AnimatorState entry = loop;
            if (pair.Value.Begin != null)
            {
                entry = State(machine, trigger + "_Begin", L.Load(pair.Value.Begin), new Vector2(x, y));
                ToAfter(entry, loop, 1f, .15f);
            }
            AnimatorState then = null;
            if (pair.Value.Then != null)
            {
                // A two-clip cycle (lift, then heave) alternates until the action is cancelled.
                then = State(machine, trigger + "_Then", L.Load(pair.Value.Then), new Vector2(x + 460, y));
                ToAfter(loop, then, 1f, .15f);
                ToAfter(then, loop, 1f, .15f);
            }
            // One-shot clips repeat until the action is cancelled.
            else if (!loopClip.isLooping) ToAfter(loop, loop, 1f, .15f);
            foreach (var state in new[] { entry, loop, then }.Where(s => s != null).Distinct())
            {
                if (!mirror) continue;
                state.mirrorParameterActive = true;
                state.mirrorParameter = PlayerVisuals.MirrorParameter;
            }

            var start = machine.AddAnyStateTransition(entry);
            start.AddCondition(AnimatorConditionMode.If, 0, PlayerVisuals.ActionParameter);
            start.AddCondition(AnimatorConditionMode.Equals, (byte)trigger, PlayerVisuals.ActionIdParameter);
            Configure(start, .25f); start.canTransitionToSelf = false;
        }
    }

    private static AnimatorState State(AnimatorStateMachine machine, string name, Motion motion, Vector2 position)
    {
        var state = machine.AddState(name, new Vector3(position.x, position.y));
        state.motion = motion;
        state.writeDefaultValues = true;
        return state;
    }

    private static void AddMoveExit(AnimatorState state, AnimatorState locomotion, float duration)
    {
        foreach (string flag in new[] { PlayerVisuals.WalkingParameter, PlayerVisuals.RunningParameter })
            To(state, locomotion, duration).AddCondition(AnimatorConditionMode.If, 0, flag);
    }

    private static AnimatorStateTransition To(AnimatorState from, AnimatorState to, float duration)
    {
        var transition = from.AddTransition(to);
        Configure(transition, duration);
        return transition;
    }

    private static AnimatorStateTransition ToAfter(AnimatorState from, AnimatorState to, float exitTime, float duration)
    {
        var transition = To(from, to, duration);
        transition.hasExitTime = true;
        transition.exitTime = exitTime;
        return transition;
    }

    private static void Configure(AnimatorStateTransition transition, float duration)
    {
        transition.hasExitTime = false;
        transition.hasFixedDuration = true;
        transition.duration = duration;
        transition.interruptionSource = TransitionInterruptionSource.None;
    }
}

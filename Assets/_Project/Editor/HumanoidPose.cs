using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

/// <summary>
/// Edit Mode posing for humanoid clips. <see cref="AnimationClip.SampleAnimation"/> ignores muscle curves, so
/// humanoid clips are evaluated through a one-shot PlayableGraph on the avatar's Animator instead.
/// </summary>
public static class HumanoidPose
{
    public static AnimationClip Load(string path) =>
        AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));

    /// <summary>Poses <paramref name="animator"/>'s bones at <paramref name="time"/> seconds into <paramref name="clip"/>.</summary>
    public static void Sample(Animator animator, AnimationClip clip, float time)
    {
        if (animator == null || clip == null) return;
        var graph = PlayableGraph.Create("HumanoidPose");
        try
        {
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output = AnimationPlayableOutput.Create(graph, "Pose", animator);
            var playable = AnimationClipPlayable.Create(graph, clip);
            playable.SetApplyFootIK(true);
            playable.SetTime(time); playable.SetTime(time);
            output.SetSourcePlayable(playable);
            bool enabled = animator.enabled;
            animator.enabled = true;
            graph.Evaluate();
            animator.enabled = enabled;
        }
        finally { graph.Destroy(); }
    }

    /// <summary>Prepares an instantiated avatar for <see cref="Sample"/>: no controller, no root motion, rebound.</summary>
    public static Animator Prepare(GameObject avatar)
    {
        var animator = avatar.GetComponent<Animator>();
        animator.runtimeAnimatorController = null;
        animator.applyRootMotion = false;
        animator.Rebind();
        foreach (var skin in avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            skin.forceMatrixRecalculationPerRender = true;
        return animator;
    }
}

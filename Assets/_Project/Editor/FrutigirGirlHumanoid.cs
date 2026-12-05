using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Builds a Humanoid avatar for the FrutigirGirl 3ds Max Biped rig (Bip001) so humanoid animation packs, such as
/// the Kevin Iglesias Human Animations, retarget onto her. The bone map is explicit, and the reference pose is the
/// skinned bind pose straightened into a T-pose (arms out along X, legs straight down) because Mecanim measures
/// muscle ranges from that pose.
/// </summary>
public static class FrutigirGirlHumanoid
{
    public const string AvatarPath = FrutigirGirlBuilder.Generated + "/FrutigirGirlAvatar.asset";

    /// <summary>Mecanim human bone name to Biped transform name.</summary>
    public static readonly IReadOnlyDictionary<string, string> BoneMap = new Dictionary<string, string>
    {
        { "Hips", "Bip001 Pelvis" },
        { "Spine", "Bip001 Spine" }, { "Chest", "Bip001 Spine1" }, { "UpperChest", "Bip001 Spine2" },
        { "Neck", "Bip001 Neck" }, { "Head", "Bip001 Head" },
        { "LeftUpperLeg", "Bip001 L Thigh" }, { "LeftLowerLeg", "Bip001 L Calf" },
        { "LeftFoot", "Bip001 L Foot" }, { "LeftToes", "Bip001 L Toe0" },
        { "RightUpperLeg", "Bip001 R Thigh" }, { "RightLowerLeg", "Bip001 R Calf" },
        { "RightFoot", "Bip001 R Foot" }, { "RightToes", "Bip001 R Toe0" },
        { "LeftShoulder", "Bip001 L Clavicle" }, { "LeftUpperArm", "Bip001 L UpperArm" },
        { "LeftLowerArm", "Bip001 L Forearm" }, { "LeftHand", "Bip001 L Hand" },
        { "RightShoulder", "Bip001 R Clavicle" }, { "RightUpperArm", "Bip001 R UpperArm" },
        { "RightLowerArm", "Bip001 R Forearm" }, { "RightHand", "Bip001 R Hand" },
        { "Left Thumb Proximal", "Bip001 L Finger0" }, { "Left Thumb Intermediate", "Bip001 L Finger01" }, { "Left Thumb Distal", "Bip001 L Finger02" },
        { "Left Index Proximal", "Bip001 L Finger1" }, { "Left Index Intermediate", "Bip001 L Finger11" }, { "Left Index Distal", "Bip001 L Finger12" },
        { "Left Middle Proximal", "Bip001 L Finger2" }, { "Left Middle Intermediate", "Bip001 L Finger21" }, { "Left Middle Distal", "Bip001 L Finger22" },
        { "Left Ring Proximal", "Bip001 L Finger3" }, { "Left Ring Intermediate", "Bip001 L Finger31" }, { "Left Ring Distal", "Bip001 L Finger32" },
        { "Left Little Proximal", "Bip001 L Finger4" }, { "Left Little Intermediate", "Bip001 L Finger41" }, { "Left Little Distal", "Bip001 L Finger42" },
        { "Right Thumb Proximal", "Bip001 R Finger0" }, { "Right Thumb Intermediate", "Bip001 R Finger01" }, { "Right Thumb Distal", "Bip001 R Finger02" },
        { "Right Index Proximal", "Bip001 R Finger1" }, { "Right Index Intermediate", "Bip001 R Finger11" }, { "Right Index Distal", "Bip001 R Finger12" },
        { "Right Middle Proximal", "Bip001 R Finger2" }, { "Right Middle Intermediate", "Bip001 R Finger21" }, { "Right Middle Distal", "Bip001 R Finger22" },
        { "Right Ring Proximal", "Bip001 R Finger3" }, { "Right Ring Intermediate", "Bip001 R Finger31" }, { "Right Ring Distal", "Bip001 R Finger32" },
        { "Right Little Proximal", "Bip001 R Finger4" }, { "Right Little Intermediate", "Bip001 R Finger41" }, { "Right Little Distal", "Bip001 R Finger42" },
    };

    /// <summary>
    /// Builds (or refreshes in place) the humanoid avatar from <paramref name="root"/>, whose bones must already be
    /// in the skinned bind pose. The hierarchy is posed on a temporary copy, so <paramref name="root"/> is unchanged.
    /// </summary>
    public static Avatar BuildAvatar(GameObject root)
    {
        var copy = UnityEngine.Object.Instantiate(root);
        try
        {
            copy.name = root.name;
            copy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            copy.transform.localScale = Vector3.one;
            StraightenToTPose(copy.transform);

            var transforms = copy.GetComponentsInChildren<Transform>(true);
            var description = new HumanDescription
            {
                human = BoneMap.Select(pair => new HumanBone
                {
                    humanName = pair.Key,
                    boneName = pair.Value,
                    limit = new HumanLimit { useDefaultValues = true }
                }).ToArray(),
                skeleton = transforms.Select(t => new SkeletonBone
                {
                    name = t.name,
                    position = t.localPosition,
                    rotation = t.localRotation,
                    scale = t.localScale
                }).ToArray(),
                upperArmTwist = .5f, lowerArmTwist = .5f, upperLegTwist = .5f, lowerLegTwist = .5f,
                armStretch = .05f, legStretch = .05f, feetSpacing = 0f,
                hasTranslationDoF = false
            };

            var avatar = AvatarBuilder.BuildHumanAvatar(copy, description);
            avatar.name = "FrutigirGirlAvatar";
            if (!avatar.isValid || !avatar.isHuman)
                throw new InvalidOperationException("FrutigirGirl humanoid avatar is invalid.");

            var existing = AssetDatabase.LoadAssetAtPath<Avatar>(AvatarPath);
            if (existing == null) { AssetDatabase.CreateAsset(avatar, AvatarPath); return avatar; }
            EditorUtility.CopySerialized(avatar, existing);
            UnityEngine.Object.DestroyImmediate(avatar);
            EditorUtility.SetDirty(existing);
            return existing;
        }
        finally { UnityEngine.Object.DestroyImmediate(copy); }
    }

    /// <summary>
    /// Turns arms straight out to the sides (palms down), legs straight down and the spine upright, keeping each
    /// bone's length. The character faces +Z, so its left side is -X.
    /// </summary>
    public static void StraightenToTPose(Transform root)
    {
        Transform Find(string bone) => root.GetComponentsInChildren<Transform>(true).First(t => t.name == bone);

        foreach (var (side, sign) in new[] { ("L", -1f), ("R", 1f) })
        {
            Vector3 outward = new(sign, 0f, 0f);
            Aim(Find($"Bip001 {side} UpperArm"), Find($"Bip001 {side} Forearm"), outward);
            Aim(Find($"Bip001 {side} Forearm"), Find($"Bip001 {side} Hand"), outward);
            Aim(Find($"Bip001 {side} Hand"), Find($"Bip001 {side} Finger2"), outward);
            for (int finger = 1; finger <= 4; finger++)
            {
                Aim(Find($"Bip001 {side} Finger{finger}"), Find($"Bip001 {side} Finger{finger}1"), outward);
                Aim(Find($"Bip001 {side} Finger{finger}1"), Find($"Bip001 {side} Finger{finger}2"), outward);
            }
            Aim(Find($"Bip001 {side} Thigh"), Find($"Bip001 {side} Calf"), Vector3.down);
            Aim(Find($"Bip001 {side} Calf"), Find($"Bip001 {side} Foot"), Vector3.down);
        }
        Aim(Find("Bip001 Spine"), Find("Bip001 Spine1"), Vector3.up);
        Aim(Find("Bip001 Spine1"), Find("Bip001 Spine2"), Vector3.up);
        Aim(Find("Bip001 Spine2"), Find("Bip001 Neck"), Vector3.up);
        Aim(Find("Bip001 Neck"), Find("Bip001 Head"), Vector3.up);
    }

    private static void Aim(Transform bone, Transform child, Vector3 direction)
    {
        Vector3 current = child.position - bone.position;
        if (current.sqrMagnitude < 1e-10f) return;
        bone.rotation = Quaternion.FromToRotation(current, direction) * bone.rotation;
    }
}

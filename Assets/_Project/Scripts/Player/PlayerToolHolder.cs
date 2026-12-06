using UnityEngine;

namespace TowerOfBabel
{
    /// <summary>
    /// Puts the hammer in the avatar's hand for every build step and the pickaxe for mining rock, and hides both
    /// otherwise. Runs from <see cref="PlayerVisuals.CurrentAction"/>, so remote avatars show the same tool.
    /// <para>The tool is posed from the hand's bones after animation each frame rather than parented to a bone, so one
    /// grip works for both hands (mirrored actions swing with the left): the handle runs along the knuckle line from
    /// the little finger to the index finger, the striking end faces the way the fingers point from the wrist, and the
    /// grip sits just inside the fist.</para>
    /// <para>Tool models share one space (see Tools/BuildingAero/build_tools.py): origin at the grip, +Y up the handle,
    /// +Z the striking direction.</para>
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerVisuals))]
    public sealed class PlayerToolHolder : MonoBehaviour
    {
        [SerializeField] private PlayerVisuals visuals;
        [SerializeField] private Animator animator;
        [SerializeField] private Transform hammer;
        [SerializeField] private Transform pickaxe;
        [Tooltip("Metres (at avatar scale 1) from the knuckle line into the palm where the handle's axis passes.")]
        [SerializeField] private float palmDepth = .022f;
        [Tooltip("Metres (at avatar scale 1) from the knuckle line back toward the wrist.")]
        [SerializeField] private float wristShift = .008f;

        public HeldTool Current { get; private set; }
        public bool InLeftHand { get; private set; }
        public Transform Hammer => hammer;
        public Transform Pickaxe => pickaxe;

        private void Awake()
        {
            if (visuals == null) visuals = GetComponent<PlayerVisuals>();
            if (animator == null) animator = GetComponent<Animator>();
            Hold(HeldTool.None, false);
        }

        // After the animator and IK pass, so the tool follows the final hand pose.
        private void LateUpdate()
        {
            if (visuals == null) return;
            PlayerAnimationTrigger action = visuals.CurrentAction;
            Hold(PlayerAnimationTriggers.ToolFor(action), PlayerAnimationTriggers.IsMirrored(action));
        }

        public void Configure(PlayerVisuals visualsSource, Animator animatorSource, Transform hammerTool, Transform pickaxeTool)
        {
            visuals = visualsSource; animator = animatorSource; hammer = hammerTool; pickaxe = pickaxeTool;
        }

        /// <summary>Shows <paramref name="tool"/> (hiding the other) and poses it in the chosen hand. Public for review tools and tests.</summary>
        public void Hold(HeldTool tool, bool leftHand)
        {
            Current = tool; InLeftHand = leftHand;
            SetShown(hammer, tool == HeldTool.Hammer);
            SetShown(pickaxe, tool == HeldTool.Pickaxe);
            Transform held = tool == HeldTool.Hammer ? hammer : tool == HeldTool.Pickaxe ? pickaxe : null;
            if (held != null && TryGetGrip(animator, leftHand, palmDepth, wristShift, out Vector3 position, out Quaternion rotation))
                held.SetPositionAndRotation(position, rotation);
        }

        /// <summary>
        /// World grip of a humanoid hand: where a handle held in that fist passes, with +Y along the handle toward the
        /// thumb (the tool's head) and +Z the way the knuckles point (the striking face).
        /// </summary>
        public static bool TryGetGrip(Animator animator, bool leftHand, float palmDepth, float wristShift, out Vector3 position, out Quaternion rotation)
        {
            position = default; rotation = Quaternion.identity;
            if (animator == null || !animator.isHuman) return false;
            Transform hand = animator.GetBoneTransform(leftHand ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            Transform index = animator.GetBoneTransform(leftHand ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
            Transform middle = animator.GetBoneTransform(leftHand ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            Transform little = animator.GetBoneTransform(leftHand ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
            if (hand == null || index == null || middle == null || little == null) return false;

            Vector3 handle = index.position - little.position;
            if (handle.sqrMagnitude < 1e-10f) return false;
            handle.Normalize();
            Vector3 strike = Vector3.ProjectOnPlane(middle.position - hand.position, handle);
            if (strike.sqrMagnitude < 1e-10f) return false;
            strike.Normalize();
            // A right palm faces away from handle x strike; a left palm faces along it.
            Vector3 palm = Vector3.Cross(handle, strike) * (leftHand ? 1f : -1f);
            float scale = animator.transform.lossyScale.y;
            Vector3 knuckles = (index.position + little.position) * .5f;
            position = knuckles + palm * (palmDepth * scale) - strike * (wristShift * scale);
            rotation = Quaternion.LookRotation(strike, handle);
            return true;
        }

        private static void SetShown(Transform tool, bool shown)
        {
            if (tool != null && tool.gameObject.activeSelf != shown) tool.gameObject.SetActive(shown);
        }
    }
}

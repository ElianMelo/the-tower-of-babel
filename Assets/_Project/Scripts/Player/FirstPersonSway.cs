using System;
using UnityEngine;

namespace TowerOfBabel
{
    /// <summary>
    /// Procedural first-person camera motion, layered on top of the eyes (see Documentation/Animation/FIRST_PERSON_CAMERA.md):
    /// <list type="bullet">
    /// <item>A footstep bob synced to the locomotion clips' stride: two dips per stride, a side sway and a roll once per
    /// stride. Separate amplitudes at run and at sprint speed, since a bob that suits running is too much sprinting.</item>
    /// <item>A roll into strafes, a short spring dip on landing, and a small field-of-view widening at sprint.</item>
    /// </list>
    /// Everything scales with a 0–1 weight: the player's "Camera motion" setting (down to off, as accessibility
    /// guidelines ask) times how far the camera is in first person. Pure state, ticked once a frame; testable without a scene.
    /// </summary>
    [Serializable]
    public sealed class FirstPersonSway
    {
        /// <summary>Blend-tree speeds of the walk, run and sprint clips (m/s).</summary>
        public const float WalkSpeed = 2.16f, RunSpeed = 4.32f, SprintSpeed = 6.47f;

        [Tooltip("Vertical bob amplitude in metres: x at run speed, y at sprint speed.")]
        public Vector2 bobHeight = new(.011f, .02f);
        [Tooltip("Side sway amplitude in metres: x at run speed, y at sprint speed.")]
        public Vector2 bobSide = new(.009f, .015f);
        [Tooltip("Roll amplitude in degrees: x at run speed, y at sprint speed.")]
        public Vector2 bobRoll = new(.4f, .7f);
        [Tooltip("Nod amplitude in degrees: x at run speed, y at sprint speed.")]
        public Vector2 bobPitch = new(.25f, .45f);
        [Tooltip("Degrees the view rolls into a strafe at run speed.")]
        public float strafeTilt = 1.2f;
        [Tooltip("Degrees the vertical field of view widens at full sprint.")]
        public float sprintFovKick = 4f;
        [Tooltip("Downward speed (m/s) given to the landing dip per second spent airborne.")]
        public float landingKick = 1.6f;
        [Tooltip("Deepest landing dip in metres.")]
        public float maxLandingDip = .07f;
        [Tooltip("Degrees the view nods down at the deepest landing dip.")]
        public float landingNod = 1.5f;
        [Tooltip("Angular frequency of the landing spring (rad/s); it is critically damped.")]
        public float landingFrequency = 11f;
        [Tooltip("How quickly the motion fades in and out as the player starts and stops (1/s).")]
        public float response = 8f;

        private float phase, gait, strafe, fovSpeed, dip, dipVelocity, airTime;
        private bool wasGrounded = true;

        /// <summary>Camera-space offset in metres (x right, y up, z forward).</summary>
        public Vector3 Offset { get; private set; }
        /// <summary>Pitch, yaw and roll offsets in degrees (positive pitch looks down).</summary>
        public Vector3 Euler { get; private set; }
        /// <summary>Degrees added to the vertical field of view.</summary>
        public float FieldOfView { get; private set; }
        /// <summary>Stride cycle position, 0–1: one cycle is two footsteps.</summary>
        public float Phase => phase;
        /// <summary>The landing dip in metres (negative is down), before the weight.</summary>
        public float LandingDip => dip;

        /// <summary>Metres covered by one cycle of the locomotion clips (two steps) at <paramref name="speed"/> m/s.</summary>
        public static float StrideLength(float speed) => .86f + .4f * Mathf.Max(0f, speed);

        public void Reset()
        {
            phase = gait = strafe = fovSpeed = dip = dipVelocity = airTime = 0f;
            wasGrounded = true;
            Offset = Euler = Vector3.zero;
            FieldOfView = 0f;
        }

        /// <param name="velocity">Planar velocity in the avatar's space: x right, y forward (m/s).</param>
        /// <param name="weight">0–1: the setting times the first-person share.</param>
        public void Tick(float deltaTime, Vector2 velocity, bool grounded, float weight)
        {
            if (deltaTime <= 0f || float.IsNaN(deltaTime)) return;
            deltaTime = Mathf.Min(deltaTime, .1f); // A hitch must not throw the springs.
            if (float.IsNaN(velocity.x + velocity.y) || float.IsInfinity(velocity.x + velocity.y)) velocity = Vector2.zero;
            float planar = Mathf.Min(velocity.magnitude, SprintSpeed * 1.5f);
            float steps = grounded ? planar : 0f; // No footsteps in the air.
            float blend = 1f - Mathf.Exp(-response * deltaTime);

            if (steps > .05f) phase = Mathf.Repeat(phase + steps / StrideLength(steps) * deltaTime, 1f);
            gait = Mathf.Lerp(gait, steps, blend);
            fovSpeed = Mathf.Lerp(fovSpeed, planar, blend);
            strafe = Mathf.Lerp(strafe, grounded ? Mathf.Clamp(velocity.x / RunSpeed, -1f, 1f) : 0f, blend);

            // Landing: a critically damped spring kicked downward by the time spent airborne.
            if (!grounded) airTime += deltaTime;
            else
            {
                if (!wasGrounded && airTime > .12f) dipVelocity -= Mathf.Min(airTime, 1f) * landingKick;
                airTime = 0f;
            }
            wasGrounded = grounded;
            float w = landingFrequency;
            dipVelocity += (-w * w * dip - 2f * w * dipVelocity) * deltaTime;
            dip += dipVelocity * deltaTime;
            if (dip < -maxLandingDip) { dip = -maxLandingDip; dipVelocity = Mathf.Max(0f, dipVelocity); }

            // Up to run speed the run amplitudes grow with speed; from run to sprint they blend to the sprint ones.
            float running = Mathf.Clamp01(gait / RunSpeed);
            float sprinting = Mathf.InverseLerp(RunSpeed, SprintSpeed, gait);
            float angle = phase * 2f * Mathf.PI;
            float footfall = Mathf.Cos(2f * angle); // -1 at each footstep: two per cycle.
            float side = Mathf.Sin(angle);
            float height = Mathf.Lerp(bobHeight.x, bobHeight.y, sprinting) * running;
            float sway = Mathf.Lerp(bobSide.x, bobSide.y, sprinting) * running;
            float roll = Mathf.Lerp(bobRoll.x, bobRoll.y, sprinting) * running;
            float nod = Mathf.Lerp(bobPitch.x, bobPitch.y, sprinting) * running;

            weight = Mathf.Clamp01(float.IsNaN(weight) ? 0f : weight);
            Offset = new Vector3(side * sway, footfall * height + dip, 0f) * weight;
            float landingPitch = maxLandingDip > 0f ? -dip / maxLandingDip * landingNod : 0f;
            Euler = new Vector3(-footfall * nod + landingPitch, 0f, -side * roll - strafe * strafeTilt) * weight;
            FieldOfView = Mathf.InverseLerp(RunSpeed, SprintSpeed, fovSpeed) * sprintFovKick * weight;
        }
    }
}

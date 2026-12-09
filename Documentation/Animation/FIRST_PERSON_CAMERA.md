# First-person camera

How the local player's first-person view is placed and moved. Code: `PlayerFollower` (eyes),
`PlayerCameraZoom.FollowEyes`, `FirstPersonSway` (motion model) and `FirstPersonCameraSway` (a `CinemachineExtension`
on the Tower scene's `CinemachineCamera`). Tests: `FirstPersonCameraEditModeTests`.

The procedural motion below is **off by default**: turn it on in **Settings → Gameplay → Movement camera**.

## Eyes ride the animated head

The local avatar's head bone is scaled to 0 in first person (`PlayerVisuals`), which leaves the neck. The camera used to
stay at the standing eye height, but the locomotion clips lean the head forward and down:

| Clip | Head bone vs standing (avatar space) | Neck distance from the old camera |
| --- | --- | --- |
| Idle | ±4 cm | ~0.13 m (inside the 0.3 m near plane) |
| Run (4.32 m/s) | 0.16–0.19 m forward, 0.09–0.13 m down | ~0.3 m |
| Sprint (6.47 m/s) | ~0.30 m forward, ~0.21 m down | ~0.42 m: drawn, the "neck in view" bug |

In first person the eyes now follow the animated head bone, 6 cm above and 10 cm in front of it along the player's
heading, so the neck is always behind and below them, out of view at any pitch the mouse allows. They're capped at
6 cm behind the head (`firstPersonMaxLag`), so starting a sprint can't leave the camera behind the neck. The
third-person orbit keeps the steadier standing eyes; the two blend as the zoom eases.

- **Default (Movement camera off): steady eyes.** They keep the standing side position (the stride's side-to-side
  head sway is left out) and follow the lean slowly (`steadyEyeSharpness` 4), which smooths the stride's bob to a
  few millimetres. The only visible change is the gentle lowering and leaning when sprinting.
- **Movement camera on:** the eyes follow the whole head (`headFollowSharpness` 8) and the sway below is added.

## Near plane

Gathering and hammering bring the arms within 0.19–0.26 m of the eyes (bone centrelines), and the two-handed mining
swing within ~6 cm. The default 0.3 m near plane sliced the forearms open. In first person, `PlayerFollower` caps the
near plane at 0.05 m (`firstPersonNearClip`, the lowest value the settings allow); `GameSettingsApplier` applies the
smaller of that and the player's setting. Third person keeps the player's value.

## Motion ("juice")

Research summary (December 2026). Sources: [Xbox Accessibility Guideline 117](https://learn.microsoft.com/en-us/xbox/accessibility/xbox-accessibility-guidelines/117),
[FPS kit guide](https://unrealfpskit.com/blog/how-to-make-fps-game-unreal-engine-5/), [fp motion asset](https://unfinishedstudios.itch.io/fp-motion),
[GameDev.net true-first-person threads](https://gamedev.net/forums/topic/669278-ways-to-setup-true-first-person-viewpoint/5235338/),
[bodycam head-bob thread](https://gamedev.net/forums/topic/719653-bodycam-style-realistic-head-bobbing-motion-for-first-person-controllers/5473084/), and
comfort guides on [Avowed](https://dizzout.com/motion-sickness/gaming/avowed), [STALKER 2](https://dizzout.com/motion-sickness/gaming/stalker-2) and Minecraft.

- **Stabilize, then add controlled motion.** True-first-person games usually don't render the raw head bone. They
  chase it with damping or an offset and layer procedural motion they control.
- **Tune bob per speed.** A bob that suits running is nauseating at sprint, so use separate amplitudes. Horizontal
  sway reads strongest, then vertical, then roll.
- **Separate layers.** Bob, strafe roll, landing and sprint FOV are distinct effects; players and games treat them
  separately (STALKER 2 was criticised for a bob with no option).
- **Always offer an off switch.** Xbox guideline 117: avoid bobbing or let players turn it off; Avowed, Cyberpunk 2077
  and ESO have strength sliders, Minecraft a View Bobbing toggle.
- **FOV kicks stay small** and on top of the player's chosen FOV.

What `FirstPersonSway` does with that (tuning on the `FirstPersonCameraSway` component):

| Layer | Behaviour | Default |
| --- | --- | --- |
| Footstep bob | Two dips per stride; stride = `0.86 + 0.4 × speed` m, matching the walk (1.73 m), run (2.59 m) and sprint (3.45 m) clips | 1.1 cm at run, 2 cm at sprint |
| Side sway / roll | Once per stride | 0.9–1.5 cm, 0.4–0.7° |
| Nod | With the footfalls | 0.25–0.45° |
| Strafe roll | Into the strafe direction | 1.2° at run speed |
| Landing | Critically damped spring kicked by the airborne time; nods the view down | up to 7 cm, back in ~0.5 s |
| Sprint FOV | Widens from run to sprint speed, added to the player's FOV by `GameSettingsApplier` | +4° |

No footstep bob in the air. Everything fades in and out with speed (`response`), applies only with **Movement camera**
on, and is multiplied by the first-person share of the zoom, so third person never sways. It's off by default because
in play it drew too much attention; the Xbox guideline also favours letting players opt out.
The sway is applied after Cinemachine places the camera, not on the follow target, because `MouseRotator` integrates
the target's rotation each frame and would take the sway in as mouse look.

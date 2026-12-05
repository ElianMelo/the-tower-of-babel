# Frutiger Aero UI — accepted initial version and future direction

Accepted by the user on 2026-10-21 as the initial version. Use this document as the current design brief for future UI work. The README contains implementation details and iteration history; earlier screenshots may show superseded experiments.

Primary visual reference: [accepted initial UI](Previews/Fixed-Border-Review.png). Consult the [reference index](../../Frutiger%20Reference/INDEX.md) and its relevant UI, Asset, or Character images before making visual changes.

The 2026-10-24 [inner glass river blueprint](../../Frutiger%20Reference/Asset/Inner-Glass-Water-Blueprint-User.png) adds two concentric channels, four cardinal spokes and a central pool inside each circular deck. These glass-consuming composite tiles contain flowing water beneath reflective glass and retain ordinary tile dimensions, construction stages and walking support. This is a specific new floor variant; the rest of the architectural kit keeps its white core. [Island, light and cycle notes](Lighting/ISLAND_GLASS_AND_DAY_NIGHT.md) describe the surrounding ocean, local Stylized Water 3 caustic sampling, circumference side beams, exit volume, tiny green/blue fireflies and configurable day/night cycle. They supersede the older caustic pattern and mainland perimeter.

For projected river caustics, preserve the accepted larger 90-degree footprint, density 2.5, sparse bright points and faint flowing detail at 0.95/0.06 contributions, 1024 px detail (2048 px until the 2026-11-03 performance pass), and 96/64 day/night peaks. The approved natural-timing refinement staggers 6–9-second appearances, allows at most two active water sources, and introduces occasional complete quiet moments with gentle fades. Cutouts follow a meandering current without projector rotation. Faint detail swells over 6–10 seconds while bright points form, travel and dissolve independently over 2–4 seconds. Keep water excluded, opaque-wall blocking and persistent motion clocks while walking or turning. Compact/dense patterns, synchronized flashes and rotational motion remain superseded. The implementation and 36-second motion reviews are recorded in [river glass lighting](Lighting/RIVER_GLASS.md).

**Experimental, 2026-10-29 — awaiting user review.** A Frutiger Aero shading pass draws on all 116 images in `Assets/_Project/References/`. It is not yet the accepted direction:

- **Glass river.** The river is now traced as [water inside glass](Lighting/RIVER_GLASS.md) (presentation 12). It has a glass lid, a rippled surface, real absorption depth, inner walls with a silver meniscus, caustics on the bed, Snell's window from below and cyan-green glass edges. The projected caustics above are unchanged.
- **Shading library.** The [Aero shading library](Lighting/AERO_SHADING_LIBRARY.md) adds brushed-steel anisotropy, pearlescent thin film, clear "jelly" Y2K plastic, refractive glass, subsurface and back-lit leaves, and soap-film bubbles.
- **Wetness.** A [global dew/rain wetness](Lighting/WETNESS.md) driver is ported from DYNAMIC Rain/Wetness. [Falling rain](Lighting/RAIN.md) (2026-10-31, awaiting review) adds URP drops, splashes, rain audio and an overcast sky, by day or night, with weather and time of day synced to every player.
- **Volumetric clouds.** [Ray-marched clouds](Lighting/VOLUMETRIC_CLOUDS.md) (2026-11-05, awaiting review) replace the skybox's painted clouds with a clean procedural sky plus a cloud layer that follows the sun and moon, rolls randomized clear-day skies (style × small/medium/large amount × soft/medium/dense density) and darkens into a low, heavy deck while it rains. Every look is a ScriptableObject preset (14 shipped).
- **Post looks.** [Restrained](Lighting/POST_PROFILES.md) is the base grade. Bright Aero and Y2K were rejected on 2026-11-07.
- **Atmosphere presets.** [Time of day × weather × season presets](Lighting/ATMOSPHERE_PRESETS.md) (2026-11-07, awaiting review) layer 60 Restrained-centred permutations over it. Each one grades the global volume, fog, sun, ambient and shadows, and adds seasonal floating particles. Review them in the F4 graphics window.
- **Soft golden sun.** [Soft sun glow](Lighting/SUN_GLOW.md) (2026-11-14, awaiting review) replaces the point sun with a bright inner circle that smooths out into a warm glow and a wide halo, following the user's golden-hour reference. At low sun, distant ground and clouds toward the sun melt into the glow and bloom spreads a little wider. Midday stays clean and crisp. A second pass widened and softened the sun, spread its colour across the whole skybox, and added outdoor god rays. A third pass made the sun smaller and less attention-grabbing, made the glow strongest when the view is centred near the sun, and turned the rays into a few world-space light shafts in the air. A fourth pass blends the full second-pass sun (looked at straight on) into the calm third-pass sun (at the screen's edge), and made the light shafts bigger and more visible.
- **Feedback round, 2026-10-29.**
  - **Accepted:** the glass river.
  - **Floors:** walkable decks now stay clean under dew and rain (no beads).
  - **Caustics:** every caustic now uses the Crest net (MIT) with Crest-style sampling.
  - **Timing:** the white projected light appears more often (presentation 13 timing, which supersedes the 6–9 s / 2–4 s natural-timing gaps above).
  - **Fireflies:** they spawn about 2.4× as often by day (AeroTowerAtmosphere.FireflyRate).
- **What stays.** Keep the white marble core and controlled bloom while the remaining looks are reviewed.

## Visual identity to preserve

The [dynamic side-entry rays](Lighting/DYNAMIC_SIDE_RAYS.md) were accepted by the user on 2026-10-24 as the current tower interior lighting baseline and supersede the fixed crossed beam sheets. Sunlight and two restrained arch-anchored fills use bounded construction-aware shadows and world-space drifting interior density. Preserve covered roofs, pillar-separated shafts, white construction readability, the independent fireflies and local aquatic projections. Use the accepted [lighting capture](Lighting/DynamicRays/Floor0-Side3-After.png), [standing motion](Lighting/DynamicRays/Motion.gif) and [walking preview](Lighting/DynamicRays/Walk.gif) when reviewing future changes. Tune quality and appearance through `TowerInteriorRays.asset`.

The user's [crystal-water close-up](../../Frutiger%20Reference/Asset/Crystal-Water-Iridescence-User.png) adds a material reference for future water, glazing and bubble refinement: clear aqua depth, broad liquid distortions, subtle cyan/lilac iridescence and sparse brilliant white glints. Keep the flowing forms legible, highlights selective and bloom controlled. Apply this to aquatic surfaces and effects while preserving the accepted opaque white architectural core and nearby-effect performance budgets.

The [nearby aquatic lighting](Lighting/AQUATIC_LIGHT.md) is restricted to actual water and projection-light sources. Lake caustics use the three lake footprints, four metres of shore fade and a three-metre upward limit; artificial lamps use native spotlight cookies within ten metres. Camera proximity is only a performance limit, never permission to illuminate dry areas or other tower floors. The earlier camera-wide water wash is superseded. Preserve white stone, aquatic glazing, lake reflections and lightweight terrain/grass budgets.

The [sun rays and aqua projection lamps](Lighting/SUN_RAYS_AND_PROJECTION_LAMPS.md) add low, warm sunlight entering the tower's open sides beneath covered floors. Side arches and pillars shape the beams; roof holes are not required. Use controlled HDR bloom on aquatic inlays/construction edges and local pearl/blue projection lamps. The faulty depth-reconstructed ambient-occlusion overlay is disabled; baked shading and directional shadows remain. Two exterior workshop lamps are grounded against the terrain; construction-floor visibility remains independent.

The [stone and processor models](Resources/RESOURCE_WORKSHOP.md) use a silvery faceted rock cluster and a rounded pearl-white/azure machine with visible steel rollers and cyan status lights. Generated textures supply the surface detail. The hopper and tray are empty at idle: raw stone enters during use, and processed stone appears only after confirmation. Keep the housing, interaction collider and resource rules fixed.

The [sand and glass workshop](Resources/SAND_GLASS.md) adds a granular sand mound and a distinct round pearl/azure kiln with an amber chamber, chimney, flywheel and bellows. Gathering uses capped mesh fragments, dust, stroke accents and spatial sound. Sand shrinks in its render-only presentation; destroyed stone leaves four small bricks until respawn. Kiln output appears only after a confirmed exchange. Preserve fixed gameplay colliders and bounded particle costs. The terrain now uses the lightweight resolutions and separate editor/runtime grass budgets documented in [landscape performance](TERRAIN_LANDSCAPE.md).

The [essence workshop](Resources/ESSENCE_WORKSHOP.md) and [processor family](Resources/PROCESSOR_FAMILY.md) were requested on 2026-10-31. Essence nodes were reworked the same day to follow stone and sand, and the processors to look like different machines.

- **Materials:** each building consumes its own processed material. Steps use glass, the water floor uses River Blocks, pillars use Water Blocks, floor tiles use processed stone and arches use Sky Blocks.
- **Resource nodes:** natural and grounded, like the stone cluster and sand mound. The river essence is a pebble-ringed spring pool, the water essence a clump of water bubbles on moss, and the sky essence a fallen cloud on glowing crystals. Gathering shrinks the essence onto the ground like the sand pile; the base stays during cooldown. Pedestals and floating machine-like nodes are superseded.
- **Processors:** each base is built from its material and presents its output its own way (quarry block and chute, brick hearth and cooling rack, riverbed and flume, hydraulic platform and catch basin, and for the sky a petal-scalloped, hand-painted plinth with a glass sky channel and a wind-swirl medallion under a clear glass cloud orb, with a dish tray). The input visibly travels from the player's side into the machine. Each base carries a distinct machine: a gantry hammer and rollers (crush), a dome kiln with bellows and a chimney (melt), a water-wheel mill (mill), a tall hydraulic press (press) and the Silk Turbine (spin). The Silk Turbine is a hand-painted wind turbine fed the Silk Clock's seeds; at the user's request it has no green base (2026-11-15, see [sky workshop](Resources/SKY_WORKSHOP.md#wind-condenser-silk-turbine-windcondenserprefab)). Identical glass-chamber condensers and a shared plinth/tray base are superseded.
- **Constraints:** colliders stay fixed, and effects stay capped and idle-silent. The finished material appears only after the server confirms the exchange.

The [Bubble Tube pillar](Buildings/BUBBLE_TUBE_PILLAR.md) was accepted by the user on 2026-10-30 as the initial version of the new pillar. It replaces the white continuous support.

- **Look:** a pearl base and cap, blue enamel and chrome collars, and a glass water tube with a pearl spine.
- **Bubbles:** subtle bubbles with iridescent rims, varied shape and size, and rare large wobbling bubbles. The amount varies per pillar and over time, in streams and calm spells.
- **Glass:** each pillar has hand-blown glass waviness that bends everything behind it.
- **Constraints:** it remains opaque, single-submesh and instanced, inside the original ±0.41 m × 4 m footprint.
- **Changes:** tune it through `Aero_BubbleTube_Pillar.mat` and the authoring script. The pillar doc lists the iteration history, tuning values, contracts and open items.

The [glass stair steps](Buildings/GLASS_STEP.md) were requested on 2026-10-31 and replace the white marble tread.

- **Look:** clear, thick glass, white with a slight blue. The edges look like real glass: a deep aqua band with crisp dark and bright lines, streaky polished sides and refraction. The first, frosted version was rejected the same day.
- **See-through:** floors, lower steps and objects below show through, refracted. Fresnel reflections and a sun glint add gloss.
- **Constraints:** the step mesh, construction stages, scale and walking collider are unchanged. Steps cast lighter shadows.
- **Changes:** tune it through `Aero_Glass_Step_Tile.mat`. The step doc lists the contracts and open items.

The [Aurora Arch](Buildings/AURORA_ARCH.md) was picked by the user on 2026-10-31 (Round05 design 10) and replaces the white marble arch.

- **Look:** glossy bright white with a low, round opening that rises straight from the pillar tops, a soft rounded rim and no line along the opening edge.
- **Aurora:** an animated curtain with a soft, swaying lower edge, drifting and flickering rays inside soft veils, folds, travelling surges and calm or active spells. Its colours blend from green through teal and blue to violet-pink, following the user's aurora reference, and it runs around each floor through every arch. Green is an aurora-only exception to the white-and-blue building palette.
- **Fit:** each arch spans exactly pillar axis to pillar axis, and the generator closes every ring with a whole number of bays.
- **Changes:** tune it through `Aero_AuroraArch.mat`. The arch doc lists the shader controls, contracts and open items.

**Awaiting review, 2026-12-05.** The [aquaria](Interior/FISH_TANKS.md) are the first floor's interior, the build phase after structure and detail. The first single 2 m tank was rejected as too small, too uniform and too crudely modelled. It was replaced by six floor-to-ceiling shapes (fluted column, hex, bubble stack, two arcs that follow the river rings, and a stadium), built to the [hand-made art direction guide](../../Assets/_Project/handmade-art-direction-guide.md): swept profiles, bolted chrome collars, a pearl crown bolted to the deck above, a valved feed pipe, a service hatch and a kelp forest. Each is built in five steps, then stocked with five fish schools over five more. After a second review (too much empty floor), the arcs became long, 3 m deep walls of water (14 m and 20 m) that fill the bands between the river rings, 92 tanks in all. **Awaiting review, 2026-12-05:** 80 pearl-and-chrome [viewing benches](Interior/BENCHES.md) furnish the walkways, facing the walls of water, and players can sit on them.

The [pillar](Buildings/PILLAR_CONSTRUCTION.md), [arch](Buildings/ARCH_CONSTRUCTION.md), and [floor/step construction sequences](Buildings/DECK_CONSTRUCTION.md) fill irregular chunks across each shape in a fixed random order. Incoming chunks form outside the asset through a cyan dissolve, then fly and turn into their correct positions. Existing pieces remain solid. Preserve sparse blueprints, original completed meshes, the open arch passage, full walking colliders, curved floor layout and step scale. Horizontal slices and staggered column patterns are superseded.

The [tower landscape](TERRAIN_LANDSCAPE.md) keeps the actual tower foundation level, with grass-free ground inside the boundary and rolling meadows starting just outside it. The 2026-10-23 requested revision replaces the broad 108-metre flat clearing and four crater-like ponds with a tighter 98-metre footprint, curving outer terrain, three more visible lakes with low approaches, and staggered undulating mountain ridges. Grass is populated across the dry outer terrain instead of inheriting empty source patches. Preserve gradual transitions, existing turquoise water and matte green meadow surfaces.

[Small, medium and large bushes](Foliage/BUSHES.md) add irregular green clusters to exterior tower terraces. Keep their canopies and wind motion outside the walls, on supported ledges and clear of stair routes. Plants have no colliders and remain separate from the repeating white/blue architecture.

The [floor-support repair](Buildings/TOWER_SUPPORTS.md) connects shrinking-floor pillar supports inward into the existing deck. The previous isolated pads and unnecessary outer cap row across the stairs are superseded. Preserve the incoming stair route and same-radius floor headroom. [Continuous ocean coverage](Buildings/OCEAN_AND_SETBACK_REPAIR.md) keeps water visible to the horizon from the tower and during flight, using one lightweight camera-following mesh with coarse distant rings. Foliage checks real deck sectors and embeds its roots. F3 retains God mode, instant-build toggles, next-unfinished-floor completion and ALL profession actions; see [developer controls](../CHEAT_MENU.md).

Task completion has a reusable [bubble-to-XP-bar feedback sequence](ACTION_EXPERIENCE.md): real 3D pearlescent spheres emerge from the asset, float and collect into the bottom-left glass bar. Regular gains use 35; leveling gains use 350 with wider spread. Vary sizes by 0.8–1.2 and randomize motion. Preserve the cyan ghost fill, counting XP, floating captions and level-up ripples. Align the popup's backing and glass bounds, and keep the 560 × 140 interaction card above it. Reward presentation stays local to the player and progression remains server-authoritative.

- Frutiger Aero: optimistic nature-and-technology imagery, glossy rounded glass, white highlights, blue surfaces, and green accents.
- Transparent backgrounds should let the world remain visible while preserving readable text and clear controls. Give each menu proportions and behavior appropriate to its purpose.
- Use the supplied Frutiger regular and bold faces throughout the interface, including runtime-generated labels and popups.
- Build repeated visual components from shared prefabs. Update their sources so buttons, labels, panels, resource slots, and icons remain consistent across screens.
- Keep the generated small Inventory, Upgrades, Gather, Process, and Build icon family: bold cyan outlines, broad blue/green shapes, and simple white gloss. Review at the actual 36–68 unit display size. Current imports are uncompressed 64 × 64 sprites; generated source canvases are larger.

## Color and motion decisions

World gathering uses a [slow buoyant weave](INTERACTION_WEAVE.md) instead of fast positional shaking. All four building assets use the incoming-chunk assembly described above. Animate only the presentation: keep source transforms, colliders and construction placement stable. This is separate from the fixed silhouettes of UI panels.

| Element | Accepted direction |
| --- | --- |
| Profession buttons | Preserve the original bright blue glass for Gather, Processor, and Builder. Selection uses a pale green outline. Image tint, normal, selected, and highlighted button color multipliers stay white so they do not darken the material. |
| Interactive hover | Pointer-following glass light, a soft rim, and the brighter button hover response. Disabled controls should not keep an active hover effect. |
| Background hover | Subtle light at the border. Passing over inventory, upgrade, or other background areas must not increase the interior opacity or wash out the panel. |
| Border animation | A soft cyan-white light travels around a stationary rounded outline. Keep edge positions, shape, and alpha coverage fixed. |
| Background motion | Gentle flowing refraction behind the content. Keep text, node positions, hit targets, and masks stable. |
| Interaction popup | A gentle whole-popup float plus the traveling border light. Refreshing the target must not restart the float or accumulate positional drift. |
| Click feedback | A soft press/release ripple with a buoyant icon. Button rectangles, labels and silhouettes stay fixed; only the icon compresses and rises. This supersedes the earlier whole-button shake/scale. |
| Animation timing | UI feedback continues with unscaled time when gameplay time is paused. |

Current popup float is up to 4 UI units vertically and 1.1 horizontally. Treat these values as initial tuning references; evaluate future changes at gameplay scale before increasing motion.

The [overall UI feedback pass](UI_FEEDBACK.md) adds reversible window reveals, staggered row/option fades, keyboard focus light, inventory number and delta animation, confirmed purchase pulses and quiet glass sounds. Brief window opening/dismissal is separate from hover: steady panels still keep their fixed outlines. Emotes and prompts fade without competing with their existing positioning or float.

## Screen behavior to preserve

| Screen | Layout and behavior |
| --- | --- |
| Inventory | Compact, shorter panel on the right. Resource amounts sit close to their icons. Reuse the small backpack icon and scrolling resource-row prefab. |
| Upgrades | Large masked viewport containing a draggable tree. Current tree canvas is 2600 × 2200 with 200 × 96 nodes and 260 × 158 spacing. Hide unrevealed nodes and their connections; give available upgrades a clear highlight. Hover details show the full effect, point cost, and actual unlock condition. |
| Upgrade navigation | Larger, prominent Gather, Processor, and Builder tabs. Header says “Upgrades” and uses the small growth-arrow icon. |
| Emotes | Small, quick radial submenu centered on the player’s screen center. Solid button backgrounds, no titlebar, and a center button that closes it. |
| Interaction | Action icon on the left; resource information on the right. Gather shows output, Process shows source and target, and Build shows consumed material. Quantities come from the actual gameplay and upgrade data. |
| Menus launcher | Lower-right “Menus” button. M toggles its expanding list; entries show highlighted shortcuts. Tab opens upgrades, I inventory, and R emotes. |
| Window lifecycle | Switching menus closes the previous window. Close buttons, Escape, and the same shortcut restore cursor and player control correctly. |

Stone and processed-stone icons identify the actual resources, including construction costs. Keep purchase, gathering, processing, construction, and networking rules as the source of UI information.

The supplied FrutigirGirl remains the local and remote player visual. Preserve its textures, rig, idle/walk setup, and the current use of the supplied jump clip for jump and all dance/emote choices unless a later character request changes that direction.

## Superseded experiments

Do not carry these earlier experiments forward as the default style:

- Waving, deforming, or displaced panel edges. The accepted effect is light moving along fixed borders.
- Dark teal/green selected-tab fills caused by multiplying the blue material with a green or cyan selection tint.
- Background hover that raises opacity or brightens the whole panel.
- Detailed large illustrations reduced to noisy menu icons, tiny sparkles, and intricate micro-reflections.
- Oversized upgrade nodes or trees extending outside their visible viewport.
- A uniform square-window layout for every menu, the full bottom menu bar, or the top-left “The Tower of Babel” button.
- The generated landscape artwork inside the upgrade menu.

Historical images and prompts remain in the repository for context. Prefer the accepted fixed-border review and the current small-icon family when references disagree.

## Proposed priorities for later versions

1. **Readability in the world.** Review panels over bright sky, grass, dark interiors, and busy geometry. Tune the existing glass and text contrast without sacrificing the accepted transparency or blue button colors.
2. **Layout and tree navigation.** Review compact, widescreen, and ultrawide views, tooltip placement at viewport edges, and the balance between visible tree area and readable nodes. Keep drag behavior and hidden-node progression clear.
3. **Feedback polish.** Iterate on the border light’s speed, width, and intensity; hover transitions; popup float; and click response in small, reviewable passes. Keep outlines fixed and motion restrained.
4. **State consistency.** Review selected, available, purchased, locked, disabled, loading, and empty states for clear meaning and consistent prefab usage. Extend the simple icon family as new actions or resources are introduced.
5. **Accessibility and performance.** Consider reduced-motion options, stronger focus cues, and UI scaling. Profile transparent overdraw and scene refraction before adding more shader layers or post-processing.

These are planning priorities for future work. The initial version is accepted; subsequent visual changes should be guided by feedback on a concrete preview.

## Implementation and review workflow

- Start with this brief and the reference index. Keep new references categorized and indexed inside this project.
- Work through the existing uGUI prefabs, shared glass material/shader, and authoring helpers. Preserve Frutiger fonts, serialized callbacks, gameplay data bindings, and scene dependencies.
- Use Unity CLI/MCP where available and verify the connected Editor belongs to this project. Apply prefab and scene changes through Unity.
- Compare screenshots at actual display size and inspect animation over time. A still image alone cannot validate a traveling light or a floating popup.
- Follow the repository’s current AGENTS.md for implementation, compilation, automated tests, and permitted Play Mode verification. Restore the clean Tower scene and remove temporary preview objects afterward.
- Save current review images and generation prompts in the existing documentation/reference folders. Update this brief when the user accepts a new direction; label superseded images clearly.

Initial-version validation record: [Validation.json](Validation.json), with 73 Edit Mode and 33 PlayMode checks passing, no shader errors, and the Editor restored to clean Edit Mode. This is a historical baseline, not validation of future changes.

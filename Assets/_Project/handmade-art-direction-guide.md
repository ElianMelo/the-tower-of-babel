# Handmade Art Direction Guide for AI-assisted game development

A guide for an AI model (or a human) making 3D assets and environments for **any** game and **any** style: fantasy, sci-fi, cartoon, realistic, low-poly. It exists because AI-made and kit-made assets tend to look generic, "AI slop" or asset-flipped. The fix is not more polygons. It is **method, meaning and craft**.

Give this file to your AI at the start of any art work and tell it to follow it, adapted to your game's own style and world.

---

## 0. Core rules

1. **Every piece has a meaning.** Every small prop, ornament, decal and texture must answer: what is it, who made it, why is it here, what happened to it? If nothing answers, cut it or redesign it.
2. **Small details give an asset its charm. Keep them.** What's wrong is a *lone, senseless part* (a random stick, box or pipe that nobody can explain). The same parts repeated in a pattern and placed with intention tell a story.
3. **Everything is a balance.** Art and gameplay weigh the same. Detail can't hurt readability, movement, collision or performance, and gameplay is no excuse for plain, boxy art.
4. **Study before you build.** Never go straight from "make an X" to a mesh. Follow the method in section 1.
5. **Show before and after.** Every art change comes with a side-by-side image: old left, new right, same camera and light.
6. **Rebuild as a copy.** Big remakes go next to the original, so you can compare and switch back.

---

## 1. The method (every time, in this order)

1. **References first.** Start with the project's mood board, then real-world and genre references. Note what each image is *for*: shapes, materials, how things wear or break, mood, composition. References teach layout and craft, not style: never copy another game's colours, fonts or look.
2. **Overview study (big shapes).** How the real thing is built and why: structure, what holds what, rhythm and repetition, silhouette, scale, composition.
3. **Detail study (small things).** Name every small element the references have: edge treatments, panels, seams, fasteners, carvings or decals, openings, tops and ends, joints, surface texture, wear. Record where each sits and how it repeats. The big-shape study alone is never enough.
4. **Study professional 3D work.** Look at ArtStation, Sketchfab, Polycount and 80.lv making-ofs for your genre. Learn *how* pros build it (modular kits, trim sheets, bakes, layered wear, detail budgets), then replicate that craft.
5. **Know the AI-slop and asset-flip tells** (section 4), and check every piece against them.
6. **Build**, check one screenshot per milestone, and test that gameplay still works.

---

## 2. Big-shape principles (true for any style)

1. **Function and structure are visible.** Things are held up, attached, powered or used in a way you can read:
   - a shelf has brackets;
   - a machine has bolts, hinges and cables that go somewhere;
   - a building has supports that reach the ground.
   
   A part that does nothing reads as fake.
2. **Repetition makes rhythm.** Repeat a unit (a wall section, a panel, a fence post, a window bay) so a space reads instantly. Break the repetition only with damage or story.
3. **Depth on every edge.** Real edges have a profile: bevels, lips, rims, grooves, layered trims. Flat faces with sharp 90° edges read as placeholder geometry.
4. **Three sizes of detail, always:**
   - Large: silhouette and main forms (about 70%).
   - Medium: bands, panels, trims, braces, caps (about 20%).
   - Small: fasteners, carvings, decals, chips, seams (about 10%).
5. **Calm areas between busy ones.** Detail clusters at joints, ends and focal points. Plain areas let the eye rest. Uniform detail everywhere reads as machine-made.
6. **Silhouette first.** Every asset must read as a solid black shape at thumbnail size. Boxes fail because every box has the same silhouette.
7. **No pure right angles** unless the style demands it. Taper, lean, swell, bevel, splay, overhang.
8. **Visible construction.** Joins, straps, rivets, welds, pins, stitches and sockets show how it was made and how it holds together. That's the difference between "a crate" and "a cube textured like a crate".
9. **Asymmetry with intent.** Keep symmetry where makers would (architecture, machines). Break it on purpose where life happened (damage, repairs, organic forms). Decided, not random.
10. **Frame the focal point.** Openings, contrast and silhouettes against bright backgrounds guide the eye.
11. **Design for the player's view.** Detail what the camera actually sees, at the distance it sees it.

---

## 3. Building a detail vocabulary for YOUR style

Every style has a vocabulary of small elements. Before building, write yours down as a list.

| Category | Ask | Examples by style |
|---|---|---|
| **Edges** | How are edges finished? | Stone: mouldings and chamfers. Sci-fi: panel bevels, rubber seals. Wood: rounded worn edges, iron corner caps. Cartoon: thick soft bevels. |
| **Openings** | How are holes and windows shaped and framed? | Pointed or round arches with stone frames; vents with grilles; portholes with bolted rims; carved shutters. |
| **Tops and ends** | How does every top or tip finish? | Finials and caps; antenna clusters; carved post tops; pipe end flanges. Every end resolves into something, unless it's broken. |
| **Joints** | What happens where parts meet? | Brackets, capitals and keystones; welds and bolts; dovetails and pegs; stitched seams. Joints are where detail belongs. |
| **Surface** | What is the material's texture at close range? | Coursed stone blocks with mortar; panel lines and decals; wood grain and planks; fabric weave. |
| **Repeating motifs** | Which 3–6 shapes or symbols repeat across the whole game? | A faction emblem, a leaf shape, a rune set, a hazard stripe, a creature motif. They make unknown assets "belong". |
| **Wear** | Where would use, weather and time leave marks? | Handles worn smooth; dirt in crevices; rust streaks under bolts; scuffs at foot height; moss on tops; sun-faded upper faces. |

**Self-similarity:** many great styles repeat their big shapes small. A gothic cathedral's ornaments are tiny cathedrals; a sci-fi ship's greebles echo its hull shapes. Use it.

**Rhythm rules:** odd counts within a unit (3, 5, 7), with the centre emphasised. Repeat the unit. Put dense areas next to plain ones.

**Example (gothic):**
- Edges are stacked mouldings (rolls, hollows, fillets).
- Openings carry "tracery", stone lacework with cusped lobes.
- Tops bristle with crockets and finials.
- Joints get carved bosses and capitals.
- Walls are coursed blocks.
- Weathering streaks run down from every ledge.

Build the equivalent list for your style.

---

## 4. AI-slop and asset-flip tells (what NOT to do)

**Generic average.** The most obvious version of the object: no maker, no culture, no history.

**Clean and blank.** Flat faces, sharp 90° edges, one colour per part, no wear.

**Boxy.** Primitives scaled into shapes: every top flat, every edge a cube edge.

**Parts that don't connect.** Supports next to a load instead of under it, a beam touching nothing, pipes that start and end in mid-air, objects floating for no reason.

**Damage by cutting shapes.** Clean rectangles or wedges subtracted from a wall.

**Floaty, weightless objects.** Thin slabs hovering with no base or footing.

**Filler detail.** Random greebles, scattered rocks, noise at the same density everywhere.

**Lone props without meaning.** Nobody can explain why the thing is there.

**Mixed kits.** Different styles, scales, bevel sizes or texel densities side by side.

**Perfect symmetry everywhere, or randomness everywhere.** Handmade means a rule with deliberate exceptions.

**Melted or mushy detail** (typical of generated meshes):
- ornaments that don't resolve into readable forms
- soft corners where a maker would put a hard edge
- uniform dense triangles
- a back that doesn't match the front

**Baked lighting in textures.** Shading painted into the colour map, which fights the game's lights.

**Noise-as-detail.** The same procedural noise frequency on wood, skin, metal and stone.

**Wear without intent.** Chips and cracks spread evenly instead of where hands, weather or gravity put them.

**Product-shot look.** Glossy, oversaturated, rim-lit everything, and style drift between assets.

**Audio tells:**
- pure synthetic tones and mathematically perfect decays
- no room sound or noise floor
- identical attacks on every variant
- recognisable stock sounds
- generated voices

**Text tells:**
- poetic taglines and triplets
- "whispers / echoes / tapestry / forged"
- lore names for menu items

Keep UI text plain and functional.

---

## 5. Damage, ruin and wear that look real

**Design the intact object first, then damage it.** Decide what happened (impact, fire, age, a fight), from which direction, and where the debris went.

**Weak parts fail first; strong parts survive.** Thin panels, infill, glass and roofs go before frames, beams and arches.

**Breaks follow the construction.** They run along joints, seams, plank lines, panel edges and block courses, leaving jagged stepped edges, never clean cuts.

**Layers show.** A painted surface chips to reveal primer and metal; a plastered wall reveals brick; a veneer reveals the core.

**Every broken piece shows its stub** on the part that held it, so the eye can complete the missing shape.

**Debris lies under and outward from what broke,** in the shapes of what broke.

**Wear follows use and weather:** contact points polished, crevices dirty, tops weathered, drips and streaks under ledges and fasteners.

**Damage references show HOW things break only.** The style stays your game's.

**Heavy things look heavy.** Wide bases, footings and supports, and objects that sit *in* the ground, not on it.

**Structures follow your level's layout,** for example walls curve with a curved space, so they read as one built thing.

---

## 6. How professionals build it (pipeline)

**Blockout first, kit second.** Settle sizes with plain shapes in-engine and test gameplay. Then list the modules and build one at a time on a strict grid (origins at 0, transforms applied, consistent scale).

**Unique / trim / hybrid:**
- Hero pieces are unique bakes.
- Long pieces (trims, rails, pipes, mouldings, frames) use a **trim sheet**.
- Hybrids keep their own UVs and add trim detail on top.

**Trim sheets** hold your edge profiles, panels, ornament strips and seams at a fixed texel density. Sculpt or model them once, bake to normal + masks, and map them onto long thin geometry. A shared **profile library** (a few 2D edge profiles swept along paths) keeps one consistent style everywhere.

**Real geometry near the camera, normal maps further away.** Bevels and silhouette details close to the player get real mesh.

**Overlap on purpose.** Caps, covers and trims hide seams, and details sit across several parent pieces.

**Layered weathering:**
1. A base material with edge highlights and cavity dirt from masks.
2. World-space effects: moss or dust on top faces, wet streaks.
3. Vertex paint for story and to break up tiling.
4. Decals for unique marks (stains, cracks, symbols).
5. World-position variation, so every copy differs.

**Against repetition:** in-between pieces, rotated or flipped placements, mask variation. Keep the repetition of the *module*; hide the repetition of the *texture*.

**Damage:** make broken variants of the same kit pieces, and reuse kit pieces as debris, so damaged areas still look like the same world.

**Detail budget by camera distance:**
- Geometry: silhouette and main edges.
- Normal map: seams, fasteners, small carving.
- Colour or vertex paint: stains, tint, grime.
- Anything smaller than about 3 cm at 10 m isn't worth geometry.

**No time for bakes?** Generate procedural meshes in-engine:
- swept edge profiles along paths
- built-up parts (planks, blocks, panels) with jittered sizes and per-piece tint
- weathering in vertex colour driven by geometry: dark under overhangs and in crevices, pale on tops, fresh colour on breaks

**Collision stays simple and clean** even when the visuals are intricate. Nothing snags the player, and walkable surfaces stay readable.

---

## 7. Checklists

**Every asset:**
- [ ] One-line story: who made it, from what, for what, what happened to it.
- [ ] Every part has a job (holds, joins, protects, grips, powers) or is part of a motif. Small parts come in patterned sets. Nothing lone and senseless.
- [ ] Moving parts show their pivot, lock and release.
- [ ] Uses 2–3 of the game's repeating motifs; one lead material plus one accent.
- [ ] Silhouette reads as a black shape at 128 px.
- [ ] Edges have profiles or bevels; ends and tops resolve into something.
- [ ] Visible construction (joins, fasteners, seams).
- [ ] Detail rhythm about 70/20/10, clustered at the focal or use point, with rest areas.
- [ ] One intentional asymmetry (damage, repair, wear), where the style allows it.
- [ ] Darkest dark and lightest light near the gameplay point.
- [ ] Parts meet with designed contacts (sits on, slots into, straps around); zero accidental clipping.
- [ ] Triangle budget and LODs met; gameplay colliders unchanged.

**Every environment piece:**
- [ ] It's supported by something that could carry it.
- [ ] No bare box: edges profiled, tops finished or visibly broken.
- [ ] Built from believable parts (blocks, planks, panels) rather than one smooth slab.
- [ ] Damage follows construction (section 5).
- [ ] Three scales of detail in every view.
- [ ] One kit, one bevel size, one profile library, one texel density.
- [ ] Wear follows geometry, not uniform noise.
- [ ] Gameplay surfaces and sightlines intact; performance holds.

**Every asset (style):**
- [ ] Uses the game's locked palette and lighting look.
- [ ] Has a focal point; calm shapes elsewhere.
- [ ] No baked light in colour maps.
- [ ] Checked in-game next to 3 existing assets: does it look like the same hand made it?
- [ ] A before/after side-by-side was made.

---

## 8. Living worlds (bonus)

Levels feel alive with **subtle** ambience: a quiet sound bed plus sparse spot sounds, and 2–4 background motion elements at different depths so they parallax as the camera moves (distant creatures or vehicles, drifting shapes, particles, slow light shifts, water).

Rules:
- Every element fits your world.
- Keep it far from the play area.
- Nothing reads as a hazard or pickup.
- Cheap on performance.
- Noticed mostly when the player stops.

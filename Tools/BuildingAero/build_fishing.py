"""Fishing kit for the tower's lakes: the pearl fishing rod, the bubble bobber bait and five fish, rigged and animated.

Story: the water-keepers fish the lakes with the same pearl ceramic, chrome and aqua glass as their tools. The rod has
an azure foam grip, a chrome spinning reel with an aqua glass spool, a pearl blank wrapped in azure thread with chrome
guides and a glowing tip bead. The bait is a glass bubble bobber with a glowing antenna, trailing a short leader to a
chrome hook dressed with a string of glass beads. The fish, one per rarity:

  Common     Bubble Minnow   9 cm   slim silver-aqua minnow with a pearl belly and bubble spots
  Uncommon   Glass Perch     26 cm  deep aqua-glass perch with azure bars and a spiny crown
  Rare       Pearl Puffer    22 cm  round lilac puffer studded with pearl spines
  Epic       Aurora Koi      62 cm  koi with silk fins banded green to violet like the aurora arches
  Legendary  Halo Moonfish   95 cm  pearl-gold disc of an opah with a glowing halo above its crown

Every model is real size in metres. Spaces (Blender Z up; exported +Z -> Unity +Y and +Y -> Unity +Z, as the tools):
  Rod   origin where the fist closes on the grip, +Z up the blank to the tip, +Y the side the reel and guides hang on
        (the side the rod bends toward under load). Bones: Root, Blank1-5, RodTip (line attachment), ReelHandle.
  Bait  origin at the waterline centre of the bobber. Bones: Root, Bobber, Leader1, Leader2, Lure.
  Fish  origin at the body centre, nose +Y, back +Z. Bones: Root, Head, Spine1-3, Tail, FinL, FinR.

Animations (30 fps, exported as FBX takes named <Model>|<Action>; FishingAuthoring.cs keeps the ones for each model):
  Rod   Idle, Cast (throw), Wait, Fight (pulling a fish), Reel (pulling line in), Release (letting line out)
  Bait  Fly, Float, Nibble, Bite
  Fish  Swim, Flap (flopping in the hand), Fight (fighting the bait)

Runs through the Blender MCP socket: python blender_socket_client.py build_fishing.py --timeout 900
Exports Assets/_Project/Models/Fishing/*.fbx, saves ArtSource/Fishing/Fishing.blend and renders review images to
_Screenshots-and-previews-to-delete/Fishing/<ROUND>/.
"""
import bpy, bmesh, math, os
from mathutils import Vector, Matrix, Euler

ROUND = 'R2'
RENDER = True
ROOT = 'D:/PersonalProjects/the-tower-of-babel'
OUT = ROOT + '/Assets/_Project/Models/Fishing'
PREVIEW = f'{ROOT}/_Screenshots-and-previews-to-delete/Fishing/{ROUND}'
for d in (OUT, ROOT + '/ArtSource/Fishing', PREVIEW):
    os.makedirs(d, exist_ok=True)
FPS = 30

if bpy.context.window is not None:
    old = bpy.data.scenes.get('Aero_Fishing')
    if old:
        for o in list(old.objects): bpy.data.objects.remove(o, do_unlink=True)
        bpy.data.scenes.remove(old)
    scene = bpy.data.scenes.new('Aero_Fishing')
    previous_scene = bpy.context.window.scene
    bpy.context.window.scene = scene
else:
    scene = bpy.context.scene
    previous_scene = None
    for o in list(scene.objects): bpy.data.objects.remove(o, do_unlink=True)
    scene.name = 'Aero_Fishing'
scene.render.fps = FPS
# Old actions from earlier runs would be exported as extra takes; drop every fishing action first.
for a in list(bpy.data.actions):
    if a.name.split('_')[0] in ('Rod', 'Bait', 'Fish'): bpy.data.actions.remove(a)

# name: (colour, metallic, roughness, emission strength, transmission, coat). Mirrored by FishingAuthoring.Materials.
PALETTE = {
    'Fish_Pearl': ((.92, .95, .99, 1), .05, .16, 0, 0, 1),
    'Fish_Chrome': ((.86, .9, .95, 1), 1, .06, 0, 0, 0),
    'Fish_Azure': ((.02, .3, .74, 1), .3, .14, 0, 0, 1),
    'Fish_Grip': ((.1, .46, .9, 1), 0, .45, 0, 0, .3),
    'Fish_AquaGlass': ((.45, .9, 1, 1), 0, .03, 0, 1, 1),
    'Fish_Glow': ((.55, .95, 1, 1), 0, .2, 3, 0, 0),
    'Fish_Line': ((.75, .97, 1, 1), 0, .3, .6, 0, 0),
    'Fish_Eye': ((.01, .02, .04, 1), 0, .02, 0, 0, 1),
    'Fish_Silver': ((.74, .86, .9, 1), .85, .12, 0, 0, .5),
    'Fish_Aqua': ((.18, .74, .84, 1), .2, .12, 0, 0, 1),
    'Fish_Belly': ((.97, .97, .94, 1), .05, .2, 0, 0, .8),
    'Fish_FinGlass': ((.6, .92, 1, 1), 0, .05, 0, .8, 1),
    'Fish_Lilac': ((.72, .6, .94, 1), .15, .18, 0, 0, 1),
    'Fish_AuroraGreen': ((.2, .9, .55, 1), .2, .14, .15, 0, 1),
    'Fish_AuroraTeal': ((.1, .78, .8, 1), .2, .14, .15, 0, 1),
    'Fish_AuroraBlue': ((.18, .42, .96, 1), .2, .14, .15, 0, 1),
    'Fish_AuroraViolet': ((.66, .36, .96, 1), .2, .14, .15, 0, 1),
    'Fish_Gold': ((1, .82, .44, 1), .7, .2, 0, 0, .6),
    'Fish_Coral': ((1, .44, .4, 1), .1, .2, 0, 0, 1),
    'Fish_HaloGlow': ((1, .86, .45, 1), 0, .2, 6, 0, 0),
}
M = {}
for name, (color, metal, rough, emit, trans, coat) in PALETTE.items():
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name); m.use_nodes = True
    n = next(x for x in m.node_tree.nodes if x.type == 'BSDF_PRINCIPLED')
    n.inputs['Base Color'].default_value = color; n.inputs['Metallic'].default_value = metal
    n.inputs['Roughness'].default_value = rough
    n.inputs['Transmission Weight'].default_value = trans
    n.inputs['Coat Weight'].default_value = coat
    n.inputs['Emission Color'].default_value = color if emit else (0, 0, 0, 1)
    n.inputs['Emission Strength'].default_value = emit
    m.diffuse_color = color
    M[name] = m

X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))
TAU = 2 * math.pi


# ---------------------------------------------------------------- mesh building (shared with build_tools.py)
class Part:
    """A bmesh under construction. Vertices may be pinned to one bone (rigid parts such as fins or the reel)."""
    def __init__(self, name):
        self.name, self.bm, self.mats, self.pins = name, bmesh.new(), [], {}
        self.pin = None

    def mat(self, m):
        if m not in self.mats: self.mats.append(m)
        return self.mats.index(m)

    def vert(self, co):
        v = self.bm.verts.new(co)
        if self.pin: self.pins[v] = self.pin
        return v

    def face(self, verts, m):
        f = self.bm.faces.new(verts); f.material_index = self.mat(m); return f

    def tag(self, verts, m):
        i = self.mat(m)
        for v in verts:
            if self.pin: self.pins[v] = self.pin
        for f in {f for v in verts for f in v.link_faces}: f.material_index = i
        return verts


def superellipse(a, e):
    c, s = math.cos(a), math.sin(a)
    return (math.copysign(abs(c) ** (2 / e), c), math.copysign(abs(s) ** (2 / e), s))


class Section:
    def __init__(self, c, t, ax, rx, ry, e=2.0, m='Fish_Pearl', shift=None):
        self.c, self.t = Vector(c), Vector(t).normalized()
        ax = Vector(ax); ax = (ax - self.t * ax.dot(self.t)).normalized()
        self.ax, self.ay = ax, self.t.cross(ax).normalized()
        self.rx, self.ry, self.e, self.m = rx, ry, e, m


def loft(p, sections, segs=24, caps=True, paint=None):
    """Skins sections into a tube. paint(point, section_index, k) may override a band's material per face."""
    rows = []
    for s in sections:
        rows.append([p.vert(s.c + s.ax * (u * s.rx) + s.ay * (v * s.ry))
                     for u, v in (superellipse(2 * math.pi * k / segs, s.e) for k in range(segs))])
    for i in range(len(rows) - 1):
        for k in range(segs):
            kk = (k + 1) % segs
            quad = (rows[i][k], rows[i][kk], rows[i + 1][kk], rows[i + 1][k])
            m = sections[i].m
            if paint:
                centre = sum((v.co for v in quad), Vector()) / 4
                m = paint(centre, i, k) or m
            p.face(quad, m)
    if caps:
        for row, s, flip in ((rows[0], sections[0], True), (rows[-1], sections[-1], False)):
            centre = p.vert(s.c)
            for k in range(segs):
                a, b = row[k], row[(k + 1) % segs]
                p.face((a, b, centre) if not flip else (b, a, centre), s.m)
    return rows


def profile(axis_point, tangent, ax, table, e_default=2.0):
    out = []
    for row in table:
        d, rx, ry, m = row[:4]; e = row[4] if len(row) > 4 else e_default
        out.append(Section(Vector(axis_point) + Vector(tangent).normalized() * d, tangent, ax, rx, ry, e, m))
    return out


def frame_at(origin, direction):
    q = Vector(direction).normalized().to_track_quat('Z', 'Y')
    return Matrix.Translation(Vector(origin)) @ q.to_matrix().to_4x4()


def sphere(p, center, r, m, scale=(1, 1, 1), u=20, v=12, rot=None):
    mat = Matrix.Translation(Vector(center)) @ (rot or Matrix.Identity(4)) @ Matrix.Diagonal((*scale, 1))
    verts = bmesh.ops.create_uvsphere(p.bm, u_segments=u, v_segments=v, radius=r, matrix=mat)['verts']
    return p.tag(verts, m)


def torus(p, center, axis, R, r, m, major=28, minor=8, arc=1.0):
    """A ring around `axis`; arc < 1 draws an open arc of that fraction of a turn."""
    f = frame_at(center, axis)
    closed = arc >= 1
    count = major if closed else major + 1
    rows = []
    for i in range(count):
        a = 2 * math.pi * arc * i / major
        c, s = math.cos(a), math.sin(a)
        rows.append([p.vert(f @ Vector(((R + r * math.cos(b)) * c, (R + r * math.cos(b)) * s, r * math.sin(b))))
                     for b in (2 * math.pi * j / minor for j in range(minor))])
    for i in range(major if closed else count - 1):
        i2 = (i + 1) % count
        for j in range(minor):
            p.face((rows[i][j], rows[i2][j], rows[i2][(j + 1) % minor], rows[i][(j + 1) % minor]), m)


def tube(p, points, radius, m, segs=8, caps=True):
    """A round tube through points (radius may be a list)."""
    secs = []
    for i, q in enumerate(points):
        t = points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]
        r = radius[i] if isinstance(radius, (list, tuple)) else radius
        side = X if abs(t.normalized().dot(X)) < .9 else Y
        secs.append(Section(q, t, side, r, r, 2, m))
    return loft(p, secs, segs=segs, caps=caps)


def cone(p, base, tip, r, m, segs=8):
    base, tip = Vector(base), Vector(tip)
    t = tip - base
    side = X if abs(t.normalized().dot(X)) < .9 else Y
    loft(p, [Section(base, t, side, r, r, 2, m), Section(base + t * .55, t, side, r * .55, r * .55, 2, m),
             Section(tip, t, side, r * .06, r * .06, 2, m)], segs=segs)


def fin(p, root, span_dir, chord_dir, span, chord, m, thickness=.0015, n=9, sweep=0.0, curl=0.0, shape=None):
    """A thin membrane: sections along span_dir, each an ellipse `chord(u)` long along chord_dir and `thickness`
    across. sweep(u) shifts sections along chord_dir (raked fins), curl bends the span toward chord_dir."""
    span_dir, chord_dir = Vector(span_dir).normalized(), Vector(chord_dir).normalized()
    normal = span_dir.cross(chord_dir).normalized()
    secs = []
    for i in range(n + 1):
        u = i / n
        c = chord(u) if callable(chord) else chord * (1 - .85 * u)
        sw = sweep(u) if callable(sweep) else sweep * u
        centre = Vector(root) + span_dir * (span * u) + chord_dir * (sw + curl * u * u)
        secs.append(Section(centre, span_dir, normal, thickness * (1 - .6 * u) + .0003, max(c * .5, .0006), 2.0, m))
    return loft(p, secs, segs=10)


def eye(p, centre, normal, r):
    n = Vector(normal).normalized()
    rot = n.to_track_quat('Z', 'Y').to_matrix().to_4x4()
    sphere(p, Vector(centre) - n * r * .35, r, 'Fish_Eye', scale=(1, 1, .7), u=16, v=10, rot=rot)
    torus(p, Vector(centre) - n * r * .05, n, r * 1.02, r * .16, 'Fish_Chrome', major=18, minor=6)
    sphere(p, Vector(centre) + n * r * .2 + Vector((0, r * .3, r * .3)), r * .28, 'Fish_Pearl', u=8, v=6)


def finish(p, sharp_deg=60):
    bm = p.bm
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces: f.smooth = True
    thr = math.radians(sharp_deg)
    for e in bm.edges:
        if len(e.link_faces) == 2 and e.calc_face_angle(0) > thr: e.smooth = False
    bm.verts.index_update()
    pins = {v.index: bone for v, bone in p.pins.items() if v.is_valid}
    me = bpy.data.meshes.new(p.name); bm.to_mesh(me); bm.free()
    for name in p.mats: me.materials.append(M[name])
    o = bpy.data.objects.new(p.name + '_Mesh', me); scene.collection.objects.link(o)
    return o, pins


# ---------------------------------------------------------------- rigging
def make_armature(name, bones):
    """bones: list of (name, head, tail, parent, roll). Returns the armature object (rest pose)."""
    arm = bpy.data.armatures.new(name + '_Rig')
    ob = bpy.data.objects.new(name, arm); scene.collection.objects.link(ob)
    bpy.context.view_layer.objects.active = ob
    for o in bpy.context.view_layer.objects: o.select_set(False)
    ob.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    for bn, head, tail, parent, roll in bones:
        b = arm.edit_bones.new(bn); b.head, b.tail, b.roll = Vector(head), Vector(tail), roll
        if parent: b.parent = arm.edit_bones[parent]; b.use_connect = False
    bpy.ops.object.mode_set(mode='OBJECT')
    for pb in ob.pose.bones: pb.rotation_mode = 'XYZ'
    return ob


def skin(mesh_obj, rig, pins, chain, axis, smooth=1.0):
    """Weights every unpinned vertex along a bone chain by its coordinate on `axis`: chain is [(bone, centre)] in
    order along the axis; each vertex blends linearly between the two nearest bone centres."""
    mesh_obj.parent = rig
    mod = mesh_obj.modifiers.new('Armature', 'ARMATURE'); mod.object = rig
    groups = {b.name: mesh_obj.vertex_groups.new(name=b.name) for b in rig.data.bones}
    axis = Vector(axis)
    cs = [c for _, c in chain]
    for v in mesh_obj.data.vertices:
        if v.index in pins:
            groups[pins[v.index]].add([v.index], 1.0, 'REPLACE'); continue
        t = v.co.dot(axis)
        if t <= cs[0]: groups[chain[0][0]].add([v.index], 1.0, 'REPLACE'); continue
        if t >= cs[-1]: groups[chain[-1][0]].add([v.index], 1.0, 'REPLACE'); continue
        for i in range(len(cs) - 1):
            if cs[i] <= t <= cs[i + 1]:
                w = (t - cs[i]) / max(1e-6, cs[i + 1] - cs[i])
                w = w * w * (3 - 2 * w) if smooth else w
                groups[chain[i][0]].add([v.index], 1 - w, 'REPLACE')
                groups[chain[i + 1][0]].add([v.index], w, 'REPLACE')
                break


def animate(rig, action_name, frames, keys, loop=True):
    """keys(frame) -> {bone: (rx, ry, rz) radians or ('loc', (x, y, z)) / both as dict}. Keys every 2 frames."""
    act = bpy.data.actions.new(action_name); act.use_fake_user = True
    rig.animation_data_create(); rig.animation_data.action = act
    for f in range(0, frames + 1):
        pose = keys(f / frames if loop else f / frames)
        for bone, value in pose.items():
            pb = rig.pose.bones[bone]
            rot = value.get('rot') if isinstance(value, dict) else value
            loc = value.get('loc') if isinstance(value, dict) else None
            scl = value.get('scale') if isinstance(value, dict) else None
            if rot is not None:
                pb.rotation_euler = Euler(rot, 'XYZ'); pb.keyframe_insert('rotation_euler', frame=f + 1)
            if loc is not None:
                pb.location = Vector(loc); pb.keyframe_insert('location', frame=f + 1)
            if scl is not None:
                pb.scale = Vector(scl); pb.keyframe_insert('scale', frame=f + 1)
    for b in rig.pose.bones:
        b.rotation_euler = (0, 0, 0); b.location = (0, 0, 0); b.scale = (1, 1, 1)
    rig.animation_data.action = None
    return act


def ease(t): return t * t * (3 - 2 * t)


def damp(t, freq, decay): return math.exp(-decay * t) * math.cos(2 * math.pi * freq * t)



# ---------------------------------------------------------------- the rod
BUTT, FORE_END, TIP = -.30, .24, 1.78
BLANK_BONES = 5


def build_rod():
    p = Part('FishingRod')
    # Butt cap with a glass bubble (as the hammer and pickaxe), azure foam rear grip, chrome reel seat, fore grip.
    p.pin = 'Root'
    loft(p, profile((0, 0, 0), Z, X, [
        (BUTT - .004, .006, .006, 'Fish_Chrome'), (BUTT, .0145, .0145, 'Fish_Chrome'), (BUTT + .012, .0165, .0165, 'Fish_Chrome'),
        (BUTT + .022, .0158, .0158, 'Fish_Grip'), (-.24, .0150, .0150, 'Fish_Grip'), (-.18, .0142, .0142, 'Fish_Grip'),
        (-.12, .0136, .0136, 'Fish_Grip'), (-.07, .0130, .0130, 'Fish_Grip'), (-.045, .0133, .0133, 'Fish_Chrome'),
        (-.035, .0118, .0118, 'Fish_Pearl'), (-.025, .0112, .0112, 'Fish_Azure'), (.045, .0112, .0112, 'Fish_Azure'),
        (.055, .0122, .0122, 'Fish_Chrome'), (.066, .0128, .0128, 'Fish_Chrome'), (.074, .0124, .0124, 'Fish_Grip'),
        (.14, .0112, .0112, 'Fish_Grip'), (.20, .0100, .0100, 'Fish_Grip'), (.225, .0094, .0094, 'Fish_Chrome'),
        (FORE_END, .0084, .0084, 'Fish_Chrome'),
    ]))
    sphere(p, (0, 0, BUTT - .010), .0125, 'Fish_AquaGlass', u=20, v=12)
    sphere(p, (.001, .002, BUTT - .012), .0048, 'Fish_Pearl', u=10, v=8)
    # Spinning reel hanging on the +Y side from a stem at the reel seat: body, aqua glass spool, chrome rotor and bail.
    tube(p, [Vector((0, .010, .010)), Vector((0, .035, .006)), Vector((0, .055, .0))], [.0055, .0048, .0045], 'Fish_Chrome', segs=10)
    loft(p, profile((0, .072, -.005), Z, X, [
        (-.030, .004, .004, 'Fish_Azure'), (-.026, .016, .018, 'Fish_Azure'), (-.010, .022, .024, 'Fish_Azure'),
        (.008, .021, .022, 'Fish_Azure'), (.014, .016, .017, 'Fish_Chrome'), (.020, .015, .015, 'Fish_Chrome'),
    ]))
    loft(p, profile((0, .072, -.005), Z, X, [
        (.020, .006, .006, 'Fish_Chrome'), (.024, .021, .021, 'Fish_Chrome'), (.029, .019, .019, 'Fish_AquaGlass'),
        (.050, .019, .019, 'Fish_AquaGlass'), (.054, .022, .022, 'Fish_Chrome'), (.059, .012, .012, 'Fish_Chrome'),
        (.064, .004, .004, 'Fish_Chrome'),
    ]))
    # Wound line on the spool (a pale band) and the bail wire arching over it.
    loft(p, profile((0, .072, -.005), Z, X, [(.030, .0205, .0205, 'Fish_Line'), (.049, .0205, .0205, 'Fish_Line')]), segs=24)
    torus(p, (0, .072, .052), Z, .026, .0016, 'Fish_Chrome', major=24, minor=6, arc=.55)
    # Crank: axle out of the reel body on -X, an arm and a pearl knob, on its own bone so it can spin.
    p.pin = 'ReelHandle'
    tube(p, [Vector((-.020, .072, -.012)), Vector((-.034, .072, -.012))], .0035, 'Fish_Chrome')
    tube(p, [Vector((-.034, .072, -.012)), Vector((-.036, .072, -.040)), Vector((-.036, .072, -.052))], .0028, 'Fish_Chrome')
    tube(p, [Vector((-.036, .072, -.052)), Vector((-.052, .072, -.052))], .0022, 'Fish_Chrome')
    loft(p, profile((-.052, .072, -.052), -X, Z, [(0, .004, .004, 'Fish_Pearl'), (.004, .0075, .0075, 'Fish_Pearl'),
                                                     (.020, .0068, .0068, 'Fish_Pearl'), (.024, .003, .003, 'Fish_Pearl')]))
    sphere(p, (-.020, .072, -.012), .0062, 'Fish_AquaGlass', u=12, v=8)
    p.pin = None
    # The blank: a pearl taper wrapped in azure thread every few centimetres, chrome guides on +Y.
    table = [(FORE_END, .0080, .0080, 'Fish_Pearl')]
    z = FORE_END
    while z < TIP - .02:
        u = (z - FORE_END) / (TIP - FORE_END)
        r = .0080 * (1 - u) + .0020 * u
        table.append((z, r, r, 'Fish_Pearl'))
        z += .045
    table.append((TIP - .012, .0021, .0021, 'Fish_Chrome'))
    table.append((TIP, .0028, .0028, 'Fish_Chrome'))
    loft(p, profile((0, 0, 0), Z, X, table), segs=12,
         paint=lambda c, i, k: 'Fish_Azure' if (c.z - FORE_END) % .20 < .012 and c.z > .3 else None)
    guides = [.36, .62, .86, 1.07, 1.26, 1.43, 1.57, 1.68]
    for i, gz in enumerate(guides):
        u = (gz - FORE_END) / (TIP - FORE_END)
        r = .0080 * (1 - u) + .0020 * u
        ring = .016 * (1 - u) + .0045 * u
        height = .030 * (1 - u) + .009 * u
        tube(p, [Vector((0, r * .6, gz - .006)), Vector((0, height - ring, gz)), Vector((0, r * .6, gz + .006))], .0011, 'Fish_Chrome', segs=6)
        torus(p, (0, height, gz), Z, ring, .0011 + .0008 * (1 - u), 'Fish_Chrome', major=16, minor=6)
        torus(p, (0, height, gz), Z, ring * .72, .0006, 'Fish_AquaGlass', major=16, minor=4)
    # The glowing tip bead where the line leaves the rod.
    sphere(p, (0, 0, TIP + .006), .0065, 'Fish_Glow', u=14, v=10)
    # Line from the spool through the guides to the tip (skinned with the blank, so it bends with it).
    pts = [Vector((0, .072 + .020, .040))] + [Vector((0, .030 * (1 - (gz - FORE_END) / (TIP - FORE_END)) + .009 * (gz - FORE_END) / (TIP - FORE_END), gz)) for gz in guides] + [Vector((0, .002, TIP))]
    tube(p, pts, .0005, 'Fish_Line', segs=4, caps=False)
    return p


def rod_rig():
    seg = (TIP - FORE_END) / BLANK_BONES
    bones = [('Root', (0, 0, BUTT), (0, 0, FORE_END), None, 0)]
    prev = 'Root'
    for i in range(BLANK_BONES):
        name = f'Blank{i + 1}'
        bones.append((name, (0, 0, FORE_END + seg * i), (0, 0, FORE_END + seg * (i + 1)), prev, 0)); prev = name
    bones.append(('RodTip', (0, 0, TIP), (0, 0, TIP + .05), prev, 0))
    bones.append(('ReelHandle', (-.020, .072, -.012), (-.050, .072, -.012), 'Root', 0))
    return bones


def rod_actions(rig):
    blanks = [f'Blank{i + 1}' for i in range(BLANK_BONES)]

    def bend(total, shape=1.0):
        # Spread a bend over the blank, more toward the tip (a progressive action). Negative X bends toward +Y.
        weights = [(i + 1) ** shape for i in range(BLANK_BONES)]
        s = sum(weights)
        return {b: (-total * w / s, 0, 0) for b, w in zip(blanks, weights)}

    def crank(turns):
        return {'ReelHandle': (0, turns * TAU, 0)}

    animate(rig, 'Rod_Idle', 60, lambda t: {**bend(.05 + .03 * math.sin(TAU * t), 1.6), **crank(0)})
    # Throw: load the rod back over the shoulder, whip it forward, let the tip shiver to rest.
    def cast(t):
        if t < .35: b = -.55 * ease(t / .35)
        elif t < .55: b = -.55 + 1.5 * ease((t - .35) / .2)
        else: b = .95 * damp((t - .55) / .45, 2.2, 4.5)
        return {**bend(b, 2.2), **crank(0)}
    animate(rig, 'Rod_Cast', 36, cast, loop=False)
    animate(rig, 'Rod_Wait', 90, lambda t: {**bend(.10 + .035 * math.sin(TAU * t) + .02 * math.sin(TAU * 3 * t), 1.8), **crank(0)})
    # Pulling a fish: deep bend toward the fish with jerks as it runs, the crank turning in fits.
    def fight(t):
        jerk = .18 * max(0, math.sin(TAU * 2 * t)) ** 3 + .06 * math.sin(TAU * 5 * t)
        return {**bend(.95 + jerk, 1.5), **crank(t + .12 * math.sin(TAU * 2 * t))}
    animate(rig, 'Rod_Fight', 30, fight)
    # Pulling line in: a steady working bend while the crank turns twice per loop.
    animate(rig, 'Rod_Reel', 20, lambda t: {**bend(.42 + .05 * math.sin(TAU * 2 * t), 1.6), **crank(2 * t)})
    # Releasing line: the crank spins backwards as line pays out and the bent rod springs straight.
    def release(t):
        return {**bend(.6 * damp(t, 1.6, 3.2) + .04, 1.7), **crank(-2 * (1 - (1 - t) ** 2))}
    animate(rig, 'Rod_Release', 24, release, loop=False)


# ---------------------------------------------------------------- the bait
def build_bait():
    p = Part('FishingBait')
    p.pin = 'Bobber'
    # Bobber: aqua glass upper dome with a pearl core, azure lower half, chrome equator band, glowing antenna.
    sphere(p, (0, 0, .004), .030, 'Fish_AquaGlass', scale=(1, 1, 1.05), u=24, v=16)
    sphere(p, (0, 0, .006), .017, 'Fish_Pearl', u=16, v=10)
    loft(p, profile((0, 0, 0), Z, X, [(-.034, .002, .002, 'Fish_Azure'), (-.030, .012, .012, 'Fish_Azure'),
                                        (-.020, .024, .024, 'Fish_Azure'), (-.006, .0305, .0305, 'Fish_Azure'),
                                        (-.002, .0315, .0315, 'Fish_Chrome'), (.003, .0315, .0315, 'Fish_Chrome'),
                                        (.006, .028, .028, 'Fish_Chrome')]), segs=24)
    tube(p, [Vector((0, 0, .028)), Vector((0, 0, .075))], [.0032, .0022], 'Fish_Pearl', segs=8)
    sphere(p, (0, 0, .080), .0068, 'Fish_Glow', u=12, v=8)
    torus(p, (0, 0, .040), Z, .0042, .0010, 'Fish_Azure', major=12, minor=4)
    # Eyelet under the bobber.
    torus(p, (0, 0, -.038), X, .0035, .0008, 'Fish_Chrome', major=12, minor=4)
    # Leader (two bones) down to the lure.
    p.pin = None
    tube(p, [Vector((0, 0, -.040 - .014 * i)) for i in range(11)], .0005, 'Fish_Line', segs=4, caps=False)
    p.pin = 'Lure'
    # Lure: three glass beads (aqua, lilac, pearl) on a chrome shank ending in a hook.
    for i, (m, r) in enumerate((('Fish_AquaGlass', .0055), ('Fish_Lilac', .0048), ('Fish_Pearl', .0042))):
        sphere(p, (0, 0, -.184 - .010 * i), r, m, u=12, v=8)
    sphere(p, (0, 0, -.184), .0022, 'Fish_Glow', u=8, v=6)
    hook = [Vector((0, 0, -.178)), Vector((0, 0, -.212)), Vector((0, .004, -.222)), Vector((0, .011, -.222)),
            Vector((0, .014, -.214)), Vector((0, .013, -.206))]
    tube(p, hook, [.0011, .0011, .0011, .0011, .0009, .0004], 'Fish_Chrome', segs=6)
    p.pin = None
    return p


def bait_rig():
    return [('Root', (0, 0, -.01), (0, 0, .03), None, 0),
            ('Bobber', (0, 0, -.03), (0, 0, .07), 'Root', 0),
            ('Leader1', (0, 0, -.040), (0, 0, -.110), 'Bobber', 0),
            ('Leader2', (0, 0, -.110), (0, 0, -.178), 'Leader1', 0),
            ('Lure', (0, 0, -.178), (0, 0, -.225), 'Leader2', 0)]


def bait_actions(rig):
    animate(rig, 'Bait_Fly', 20, lambda t: {
        'Bobber': (0, TAU * t, .3 * math.sin(TAU * t)),
        'Leader1': (.5 + .2 * math.sin(TAU * t), 0, 0), 'Leader2': (.3, 0, 0), 'Lure': (.2 * math.sin(TAU * 2 * t), 0, 0)})
    animate(rig, 'Bait_Float', 60, lambda t: {
        'Bobber': {'loc': (0, .006 * math.sin(TAU * t), 0), 'rot': (.06 * math.sin(TAU * t + .7), .05 * math.sin(TAU * t), 0)},
        'Leader1': (.08 * math.sin(TAU * t + 1), 0, 0), 'Leader2': (.12 * math.sin(TAU * t + 1.6), 0, 0),
        'Lure': (.25 * math.sin(TAU * t + 2.2), .2 * math.sin(TAU * t), 0)})
    # Nibbles: two quick tugs per loop, the bobber dipping and rocking back.
    def nibble(t):
        tug = max(0, math.sin(TAU * 2 * t)) ** 6
        return {'Bobber': {'loc': (0, -.018 * tug, 0), 'rot': (.25 * tug, .08 * math.sin(TAU * 4 * t), 0)},
                'Leader1': (-.3 * tug, 0, 0), 'Leader2': (-.2 * tug, 0, 0), 'Lure': (.4 * math.sin(TAU * 4 * t), 0, 0)}
    animate(rig, 'Bait_Nibble', 30, nibble)
    # Bite: dragged under and held, jittering as the fish shakes its head.
    def bite(t):
        under = -.055 - .01 * math.sin(TAU * 3 * t)
        return {'Bobber': {'loc': (.004 * math.sin(TAU * 7 * t), under, 0), 'rot': (.55 + .15 * math.sin(TAU * 5 * t), .2 * math.sin(TAU * 3 * t), 0)},
                'Leader1': (.4, 0, 0), 'Leader2': (.5, 0, 0), 'Lure': (.6 * math.sin(TAU * 6 * t), 0, 0)}
    animate(rig, 'Bait_Bite', 20, bite)


# ---------------------------------------------------------------- the fish
FISH = {}  # species -> (length, builder)


def fish_chain(L):
    """Head (nose to gills) is the chain root, then Spine1-3 and Tail toward -Y."""
    ys = [.5, .17, -.06, -.24, -.38, -.62]
    names = ['Head', 'Spine1', 'Spine2', 'Spine3', 'Tail']
    bones = [('Root', (0, 0, 0), (0, 0, .1 * L), None, 0)]
    prev = 'Root'
    for i, n in enumerate(names):
        bones.append((n, (0, ys[i] * L, 0), (0, ys[i + 1] * L, 0), prev, 0)); prev = n
    bones.append(('FinL', (.10 * L, .12 * L, -.08 * L), (.22 * L, .02 * L, -.10 * L), 'Head', 0))
    bones.append(('FinR', (-.10 * L, .12 * L, -.08 * L), (-.22 * L, .02 * L, -.10 * L), 'Head', 0))
    centres = [(names[i], (ys[i] + ys[i + 1]) * .5 * L) for i in range(len(names))]
    return bones, list(reversed(centres))  # ascending along +Y for skin()


def fish_actions(rig, prefix, stiffness=1.0, flap_amp=1.0):
    spine = ['Head', 'Spine1', 'Spine2', 'Spine3', 'Tail']
    amp = [.05, .10, .17, .27, .42]

    def wave(t, a_scale, freq, phase=.22):
        return {b: (0, 0, a_scale * a * stiffness * math.sin(TAU * (freq * t - i * phase))) for i, (b, a) in enumerate(zip(spine, amp))}

    def fins(t, a, freq):
        return {'FinL': (a * math.sin(TAU * freq * t), 0, 0), 'FinR': (a * math.sin(TAU * freq * t), 0, 0)}

    animate(rig, f'Fish_{prefix}_Swim', 30, lambda t: {**wave(t, 1, 1), **fins(t, .35, 2),
                                                        'Root': {'loc': (0, .002 * math.sin(TAU * t), 0)}})
    # Out of the water, held up: whole-body C-bends flipping side to side, fins splayed, the body rolling.
    def flap(t):
        s = math.sin(TAU * t)
        c = {b: (0, 0, flap_amp * stiffness * (.32 if i in (0, 4) else .22) * s * (1 if i > 0 else -1)) for i, b in enumerate(spine)}
        c['Root'] = {'rot': (0, 0, .35 * math.sin(TAU * 2 * t)), 'loc': (0, .01 * abs(s), 0)}
        c.update(fins(t, .7, 2))
        return c
    animate(rig, f'Fish_{prefix}_Flap', 18, flap)
    # On the line: fast tail beats, head shaking against the hook, rolling and twisting.
    def fight(t):
        c = wave(t, 1.6, 3, .3)
        c['Head'] = (0, .25 * math.sin(TAU * 4 * t), .22 * stiffness * math.sin(TAU * 4 * t + .5))
        c['Root'] = {'rot': (.15 * math.sin(TAU * 2 * t), 0, .45 * math.sin(TAU * t))}
        c.update(fins(t, .8, 4))
        return c
    animate(rig, f'Fish_{prefix}_Fight', 20, fight)


def body(p, L, prof, paint=None, segs=28, n=26, e=2.0, nose=.5, tail=-.40):
    """Lofts a body from the nose (+Y) to the tail peduncle: prof(u) -> (half width, half height, z offset), u = 1 at
    the nose and 0 at the peduncle."""
    secs = []
    for i in range(n + 1):
        u = 1 - i / n
        y = (tail + (nose - tail) * u) * L
        w, h, zo = prof(u)
        secs.append(Section((0, y, zo * L), -Y, X, max(w * L, .0004), max(h * L, .0004), e, 'Fish_Pearl'))
    return loft(p, secs, segs=segs, paint=paint)


def caudal(p, L, y0, spread, length, m, fork=.35, thickness=.0012):
    """A forked tail fin: two lobes raked back from the peduncle at +-spread, a V notch between them."""
    for sgn in (1, -1):
        d = Vector((0, -1, sgn * spread)).normalized()
        chord = d.cross(X).normalized()
        fin(p, (0, y0 * L, 0), d, chord, length * L, lambda u: length * L * (.6 - (.45 - .2 * fork) * u), m,
            thickness=thickness, sweep=lambda u, k=sgn: -k * fork * length * L * .25 * u * u)


def surface(L, prof, y, a, nose=.5, tail=-.40):
    """Point and outward normal on a body() surface at length fraction y (of L) and angle a around the body
    (0 = +X flank, pi/2 = back)."""
    u = (y - tail) / (nose - tail)
    w, h, zo = prof(min(1, max(0, u)))
    c, s = math.cos(a), math.sin(a)
    point = Vector((w * L * c, y * L, zo * L + h * L * s))
    normal = Vector((c / max(w, 1e-4), 0, s / max(h, 1e-4))).normalized()
    return point, normal


def spot(p, point, normal, r, m, flat=.32):
    """A soft round decal: a flattened sphere half sunk into the surface."""
    rot = Vector(normal).to_track_quat('Z', 'Y').to_matrix().to_4x4()
    sphere(p, Vector(point) - Vector(normal) * r * flat * .35, r, m, scale=(1, 1, flat), u=14, v=8, rot=rot)


def build_minnow(L):
    p = Part('Fish_BubbleMinnow')
    def prof(u):
        s = math.sin(math.pi * min(1, u * .95 + .05)) ** .8
        return .085 * s + .012, .11 * s + .014, 0
    def paint(c, i, k):
        return 'Fish_Belly' if c.z < -.25 * .11 * L else ('Fish_Aqua' if c.z > .5 * .11 * L else 'Fish_Silver')
    body(p, L, prof, paint)
    caudal(p, L, -.39, .75, .26, 'Fish_FinGlass', thickness=.0006)
    fin(p, (0, -.02 * L, .10 * L), Vector((0, -.25, 1)), -Y, .13 * L, .16 * L, 'Fish_FinGlass', thickness=.0005)
    fin(p, (0, -.22 * L, -.07 * L), Vector((0, -.3, -1)), -Y, .08 * L, .11 * L, 'Fish_FinGlass', thickness=.0004)
    p.pin = 'FinL'; fin(p, (.07 * L, .17 * L, -.06 * L), Vector((1, -.6, -.3)), -Y, .15 * L, .08 * L, 'Fish_FinGlass', thickness=.0004)
    p.pin = 'FinR'; fin(p, (-.07 * L, .17 * L, -.06 * L), Vector((-1, -.6, -.3)), -Y, .15 * L, .08 * L, 'Fish_FinGlass', thickness=.0004)
    p.pin = None
    for s in (1, -1):
        eye(p, (s * .062 * L, .36 * L, .025 * L), (s, .25, .1), .028 * L)
        for j, (y, z) in enumerate(((.12, .03), (.0, .045), (-.12, .03), (-.22, .02))):
            w = .085 * math.sin(math.pi * min(1, ((y - -.40) / .9) * .95 + .05)) ** .8 + .012
            sphere(p, (s * (w * L * .93), y * L, z * L), (.018 - .003 * j) * L, 'Fish_Pearl', scale=(.5, 1, 1), u=10, v=6)
    return p


def build_perch(L):
    p = Part('Fish_GlassPerch')
    def prof(u):
        s = math.sin(math.pi * min(1, u * .92 + .08))
        return .075 * s ** .8 + .012, .17 * s ** .9 + .018, .015 * s
    def paint(c, i, k):
        if c.z < -.4 * .17 * L: return 'Fish_Belly'
        bar = ((c.y / L + .40) / .9 * 6) % 1
        return 'Fish_Azure' if bar < .22 and c.z > -.25 * .17 * L and -.33 * L < c.y < .28 * L else 'Fish_Aqua'
    body(p, L, prof, paint)
    caudal(p, L, -.39, .7, .24, 'Fish_FinGlass', thickness=.0012)
    # The spiny crown: chrome-tipped spines with a glass membrane, then a soft rear dorsal.
    for i in range(7):
        y = (.16 - .05 * i) * L
        h = (.11 + .05 * math.sin(math.pi * (i + 1) / 8)) * L
        cone(p, (0, y, .16 * L), (0, y - .03 * L, .16 * L + h), .006 * L, 'Fish_Chrome', segs=6)
    fin(p, (0, .14 * L, .15 * L), Vector((0, -.1, 1)), -Y, .14 * L, lambda u: .34 * L * (1 - .3 * u), 'Fish_FinGlass', thickness=.0008)
    fin(p, (0, -.22 * L, .13 * L), Vector((0, -.4, 1)), -Y, .1 * L, .16 * L, 'Fish_FinGlass', thickness=.0008)
    fin(p, (0, -.2 * L, -.15 * L), Vector((0, -.3, -1)), -Y, .1 * L, .14 * L, 'Fish_FinGlass', thickness=.0008)
    p.pin = 'FinL'; fin(p, (.06 * L, .16 * L, -.05 * L), Vector((1, -.7, -.2)), -Y, .14 * L, .09 * L, 'Fish_Coral', thickness=.0008)
    p.pin = 'FinR'; fin(p, (-.06 * L, .16 * L, -.05 * L), Vector((-1, -.7, -.2)), -Y, .14 * L, .09 * L, 'Fish_Coral', thickness=.0008)
    p.pin = None
    for s in (1, -1):
        eye(p, (s * .055 * L, .35 * L, .06 * L), (s, .25, .1), .03 * L)
        # Chrome gill cover arc.
        tube(p, [Vector((s * .07 * L, .27 * L - .02 * L * math.sin(a), .1 * L * math.cos(a))) for a in [x * .25 for x in range(-4, 5)]], .004 * L, 'Fish_Chrome', segs=6)
    return p


def build_puffer(L):
    p = Part('Fish_PearlPuffer')
    def prof(u):
        s = math.sin(math.pi * min(1, u * .9 + .1)) ** .55
        return .33 * s + .02, .30 * s + .02, .02 * s
    def paint(c, i, k):
        return 'Fish_Belly' if c.z < -.12 * L else 'Fish_Lilac'
    rows = body(p, L, prof, paint, segs=32, n=24, nose=.42, tail=-.36)
    # Soft pearl spines over the back and flanks (avoiding the belly and the face).
    for i in range(3, 22, 2):
        row = rows[i]
        for k in range(0, 32, 3):
            v = row[k].co
            if v.z < -.10 * L or v.y > .3 * L: continue
            n = Vector((v.x, 0, v.z - .02 * L)).normalized() * .6 + Vector((0, -.2, 0)) + Vector((v.x, v.y * .3, v.z)).normalized() * .4
            cone(p, v - n * .004 * L, v + n.normalized() * .07 * L, .012 * L, 'Fish_Pearl', segs=6)
    caudal(p, L, -.35, .5, .2, 'Fish_FinGlass', fork=.1, thickness=.0012)
    fin(p, (0, -.2 * L, .28 * L), Vector((0, -.6, 1)), -Y, .12 * L, .14 * L, 'Fish_FinGlass', thickness=.001)
    fin(p, (0, -.22 * L, -.24 * L), Vector((0, -.6, -1)), -Y, .1 * L, .12 * L, 'Fish_FinGlass', thickness=.001)
    p.pin = 'FinL'; fin(p, (.26 * L, .12 * L, 0), Vector((1, -.5, .1)), -Y, .12 * L, .14 * L, 'Fish_FinGlass', thickness=.001)
    p.pin = 'FinR'; fin(p, (-.26 * L, .12 * L, 0), Vector((-1, -.5, .1)), -Y, .12 * L, .14 * L, 'Fish_FinGlass', thickness=.001)
    p.pin = None
    for s in (1, -1):
        eye(p, (s * .2 * L, .3 * L, .12 * L), (s, .45, .25), .07 * L)
    # The little beak.
    loft(p, profile((0, .41 * L, -.02 * L), Y, X, [(0, .05 * L, .04 * L, 'Fish_Pearl'), (.03 * L, .035 * L, .028 * L, 'Fish_Pearl'),
                                                     (.045 * L, .01 * L, .01 * L, 'Fish_Pearl')]), segs=16)
    return p


def build_koi(L):
    p = Part('Fish_AuroraKoi')
    def prof(u):
        s = math.sin(math.pi * min(1, u * .94 + .06))
        return .085 * s ** .7 + .01, .11 * s ** .8 + .012, 0
    bands = ['Fish_AuroraGreen', 'Fish_AuroraTeal', 'Fish_AuroraBlue', 'Fish_AuroraViolet']
    def paint(c, i, k):
        if c.z < -.45 * .11 * L: return 'Fish_Belly'
        u = (c.y / L + .40) / .9
        # The aurora gradient from head (green) to tail (violet).
        return bands[min(3, max(0, int((1 - u) * 4)))]
    body(p, L, prof, paint, segs=28, n=30)
    # Pearl koi patches: soft overlapping blobs over the back and flanks.
    for y, a, r in ((.28, 1.2, .05), (.22, 1.5, .045), (.05, 1.75, .055), (-.02, 1.4, .05), (-.18, 1.1, .04),
                    (.12, .55, .04), (-.1, 2.3, .042), (.3, 2.4, .035), (-.26, 1.7, .03)):
        pt, n = surface(L, prof, y, a); spot(p, pt, n, r * L, 'Fish_Pearl')
        pt, n = surface(L, prof, y - .03, math.pi - a); spot(p, pt, n, r * L * .9, 'Fish_Pearl')
    # Long flowing tail: two rounded silk lobes that curl apart, a dorsal ridge along half the back, long pectorals.
    for sgn in (1, -1):
        d = Vector((0, -1, .5 * sgn)).normalized()
        fin(p, (0, -.385 * L, 0), d, d.cross(X).normalized(), .36 * L,
            lambda u: .30 * L * math.sin(math.pi * (.22 + .7 * u)) ** .7, 'Fish_AuroraViolet', thickness=.0016,
            sweep=lambda u, k=sgn: -k * .05 * L * u, curl=0, n=12)
    fin(p, (0, .1 * L, .105 * L), Vector((0, -.25, 1)), -Y, .085 * L, lambda u: .36 * L * (1 - .35 * u), 'Fish_AuroraTeal', thickness=.0014, sweep=lambda u: -.12 * L * u)
    fin(p, (0, -.24 * L, -.09 * L), Vector((0, -.5, -1)), -Y, .07 * L, .1 * L, 'Fish_FinGlass', thickness=.0012)
    p.pin = 'FinL'; fin(p, (.06 * L, .2 * L, -.07 * L), Vector((1, -.9, -.35)), -Y, .2 * L, lambda u: .12 * L * math.sin(math.pi * (.25 + .7 * u)), 'Fish_AuroraGreen', thickness=.0012)
    p.pin = 'FinR'; fin(p, (-.06 * L, .2 * L, -.07 * L), Vector((-1, -.9, -.35)), -Y, .2 * L, lambda u: .12 * L * math.sin(math.pi * (.25 + .7 * u)), 'Fish_AuroraGreen', thickness=.0012)
    p.pin = None
    for s in (1, -1):
        eye(p, (s * .055 * L, .38 * L, .03 * L), (s, .3, .1), .022 * L)
        tube(p, [Vector((s * .03 * L, .47 * L, -.03 * L)), Vector((s * .05 * L, .50 * L, -.06 * L)), Vector((s * .07 * L, .5 * L, -.1 * L))],
             [.0035 * L, .0025 * L, .001 * L], 'Fish_Gold', segs=6)
    return p


def build_moonfish(L):
    p = Part('Fish_HaloMoonfish')
    def prof(u):
        s = math.sin(math.pi * min(1, u * .9 + .1))
        return .075 * s ** .7 + .01, .34 * s ** .65 + .02, .02 * s
    def paint(c, i, k):
        if c.z < -.5 * .34 * L: return 'Fish_Belly'
        return 'Fish_Gold'
    body(p, L, prof, paint, segs=32, n=28, nose=.46, tail=-.36)
    # Pearl spots scattered over the gold, as an opah's.
    import random
    rng = random.Random(7)
    for i in range(46):
        y, a = rng.uniform(-.3, .32), rng.uniform(-.5, 2.0)
        for side in (a, math.pi - a):
            pt, n = surface(L, prof, y, side, nose=.46, tail=-.36)
            spot(p, pt, n, rng.uniform(.012, .022) * L, 'Fish_Pearl', flat=.25)
    caudal(p, L, -.355, .65, .22, 'Fish_Coral', fork=.5, thickness=.002)
    # Sickle dorsal, long anal fin, scarlet-coral sickle pectorals, the halo hovering over the crown.
    fin(p, (0, .02 * L, .33 * L), Vector((0, -.2, 1)), -Y, .26 * L, lambda u: .34 * L * (1 - .9 * u), 'Fish_Coral', thickness=.002, sweep=lambda u: -.22 * L * u * u)
    fin(p, (0, -.05 * L, -.30 * L), Vector((0, -.4, -1)), -Y, .1 * L, .4 * L, 'Fish_Coral', thickness=.002)
    p.pin = 'FinL'; fin(p, (.07 * L, .1 * L, .02 * L), Vector((1, -1.4, .15)), -Y, .26 * L, lambda u: .12 * L * (1 - .8 * u), 'Fish_Coral', thickness=.0018)
    p.pin = 'FinR'; fin(p, (-.07 * L, .1 * L, .02 * L), Vector((-1, -1.4, .15)), -Y, .26 * L, lambda u: .12 * L * (1 - .8 * u), 'Fish_Coral', thickness=.0018)
    p.pin = 'Head'
    # The halo floats over the crown, tilted back, with glass beads strung around it.
    centre, axis = Vector((0, .24 * L, .5 * L)), Vector((0, -.35, 1)).normalized()
    torus(p, centre, axis, .11 * L, .011 * L, 'Fish_HaloGlow', major=36, minor=8)
    f = frame_at(centre, axis)
    for i in range(8):
        a = TAU * (i + .5) / 8
        sphere(p, f @ Vector((math.cos(a) * .11 * L, math.sin(a) * .11 * L, 0)), .017 * L, 'Fish_AquaGlass', u=10, v=6)
    p.pin = None
    for s in (1, -1):
        eye(p, (s * .055 * L, .33 * L, .1 * L), (s, .3, .15), .045 * L)
        tube(p, [Vector((s * .065 * L, .22 * L - .03 * L * math.sin(a), .22 * L * math.cos(a))) for a in [x * .22 for x in range(-5, 6)]], .006 * L, 'Fish_Gold', segs=6)
    return p


SPECIES = [
    ('BubbleMinnow', .09, build_minnow, 1.0, 1.0),
    ('GlassPerch', .26, build_perch, .9, 1.0),
    ('PearlPuffer', .22, build_puffer, .45, .7),
    ('AuroraKoi', .62, build_koi, 1.0, 1.0),
    ('HaloMoonfish', .95, build_moonfish, .6, .8),
]


# ---------------------------------------------------------------- assemble and export
def assemble(part, bones, chain_axis, chain):
    mesh_obj, pins = finish(part)
    rig = make_armature(part.name, bones)
    skin(mesh_obj, rig, pins, chain, chain_axis)
    mesh_obj.name = part.name + '_Mesh'
    return rig, mesh_obj


def export(rig, mesh_obj, path, prefix):
    for o in bpy.context.view_layer.objects: o.select_set(False)
    rig.select_set(True); mesh_obj.select_set(True)
    bpy.context.view_layer.objects.active = rig
    # Every action whose bones resolve on this rig becomes a take; FishingAuthoring keeps the ones named for it.
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH'},
                             bake_space_transform=True, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                             axis_forward='-Z', axis_up='Y', add_leaf_bones=False, mesh_smooth_type='FACE',
                             bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
                             bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0, armature_nodetype='NULL')

models = []
rod_part = build_rod()
seg = (TIP - FORE_END) / BLANK_BONES
rod_chain = [('Root', FORE_END - .02)] + [(f'Blank{i + 1}', FORE_END + seg * (i + .5)) for i in range(BLANK_BONES)]
rod, rod_mesh = assemble(rod_part, rod_rig(), Z, rod_chain)
rod_actions(rod)
models.append((rod, rod_mesh, 'Rod_', f'{OUT}/FishingRod.fbx'))

bait_part = build_bait()
bait, bait_mesh = assemble(bait_part, bait_rig(), Z, [('Leader2', -.15), ('Leader1', -.07), ('Bobber', -.035)])
bait_actions(bait)
models.append((bait, bait_mesh, 'Bait_', f'{OUT}/FishingBait.fbx'))

for name, L, builder, stiff, flap in SPECIES:
    part = builder(L)
    bones, chain = fish_chain(L)
    rig, mesh = assemble(part, bones, Y, chain)
    fish_actions(rig, name, stiff, flap)
    models.append((rig, mesh, f'Fish_{name}_', f'{OUT}/Fish_{name}.fbx'))

for rig, mesh, prefix, path in models:
    export(rig, mesh, path, prefix)
bpy.ops.wm.save_as_mainfile(filepath=ROOT + '/ArtSource/Fishing/Fishing.blend', copy=True)


# ---------------------------------------------------------------- review renders
def setup_render():
    scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x, scene.render.resolution_y = 720, 720
    world = bpy.data.worlds.get('Fishing_Sky') or bpy.data.worlds.new('Fishing_Sky'); world.use_nodes = True
    nt = world.node_tree
    for n in [n for n in nt.nodes if n.type != 'OUTPUT_WORLD']: nt.nodes.remove(n)
    coord = nt.nodes.new('ShaderNodeTexCoord'); sep = nt.nodes.new('ShaderNodeSeparateXYZ')
    remap = nt.nodes.new('ShaderNodeMapRange'); ramp = nt.nodes.new('ShaderNodeValToRGB'); bg = nt.nodes.new('ShaderNodeBackground')
    remap.inputs['From Min'].default_value = -1; remap.inputs['From Max'].default_value = 1
    stops = [(0, (.08, .32, .3, 1)), (.47, (.55, .8, .75, 1)), (.5, (1, 1, 1, 1)), (.62, (.6, .85, 1, 1)), (1, (.1, .4, .9, 1))]
    els = ramp.color_ramp.elements
    while len(els) < len(stops): els.new(0)
    for el, (pos, col) in zip(els, stops): el.position = pos; el.color = col
    nt.links.new(coord.outputs['Generated'], sep.inputs[0]); nt.links.new(sep.outputs['Z'], remap.inputs['Value'])
    nt.links.new(remap.outputs['Result'], ramp.inputs['Fac']); nt.links.new(ramp.outputs['Color'], bg.inputs['Color'])
    nt.links.new(bg.outputs[0], next(n for n in nt.nodes if n.type == 'OUTPUT_WORLD').inputs['Surface'])
    scene.world = world
    try:
        scene.view_settings.view_transform = 'AgX'; scene.view_settings.look = 'AgX - Punchy'
    except TypeError:
        pass
    for name, rot, energy in (('Key', (50, 10, 35), 4.0), ('Rim', (60, 0, 200), 3.0), ('Fill', (75, 0, -80), 1.5)):
        light = bpy.data.lights.new(name, 'SUN'); light.energy = energy
        lo = bpy.data.objects.new(name, light); lo.rotation_euler = [math.radians(a) for a in rot]
        scene.collection.objects.link(lo)
    cam = bpy.data.objects.new('Cam', bpy.data.cameras.new('Cam')); scene.collection.objects.link(cam); scene.camera = cam
    cam.data.lens = 60
    return cam


def shoot(cam, target, size, direction, path):
    d = Vector(direction).normalized()
    cam.location = Vector(target) + d * size * 2.6
    cam.rotation_euler = (Vector(target) - cam.location).to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    return path


shots = []
if RENDER:
    cam = setup_render()
    for rig, mesh, prefix, path in models:
        for r2, m2, _, _ in models:
            m2.hide_render = m2 is not mesh
        name = os.path.splitext(os.path.basename(path))[0]
        bb = [mesh.matrix_world @ Vector(c) for c in mesh.bound_box]
        lo = Vector((min(v.x for v in bb), min(v.y for v in bb), min(v.z for v in bb)))
        hi = Vector((max(v.x for v in bb), max(v.y for v in bb), max(v.z for v in bb)))
        centre, size = (lo + hi) / 2, max((hi - lo).length * .5, .02)
        rig.animation_data_create(); rig.animation_data.action = None
        for view, direction in (('side', (1, .05, .12)), ('three_quarter', (.75, .55, .4))):
            shots.append(shoot(cam, centre, size, direction, f'{PREVIEW}/{name}_{view}.png'))
        if 'Rod' in prefix:
            shots.append(shoot(cam, Vector((0, .04, -.02)), .12, (.8, .5, .25), f'{PREVIEW}/{name}_reel_closeup.png'))
            shots.append(shoot(cam, Vector((0, 0, TIP - .1)), .12, (.8, .5, .25), f'{PREVIEW}/{name}_tip_closeup.png'))
        # One frame from the middle of each action, to check the rig deforms the right way.
        for act in [a for a in bpy.data.actions if a.name.startswith(prefix)]:
            rig.animation_data.action = act
            frame = int(act.frame_range[0] + (act.frame_range[1] - act.frame_range[0]) * .3)
            scene.frame_set(frame)
            shots.append(shoot(cam, centre, size * 1.2, (1, .05, .15) if 'Rod' not in prefix else (1, .05, .1),
                               f'{PREVIEW}/{name}_{act.name[len(prefix):]}.png'))
        rig.animation_data.action = None
        scene.frame_set(1)
    for _, m2, _, _ in models: m2.hide_render = False

summary = {os.path.basename(path): (len(mesh.data.vertices), len(mesh.data.polygons), [a.name for a in bpy.data.actions if a.name.startswith(prefix)])
           for rig, mesh, prefix, path in models}
if previous_scene is not None:
    bpy.context.window.scene = previous_scene
print(summary)
print(len(shots), 'renders in', PREVIEW)

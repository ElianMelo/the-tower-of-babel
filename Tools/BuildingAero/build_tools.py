"""Hand tools of the tower's builders: the pearl claw hammer (building) and the pearl pickaxe (mining rock).

Story: the water-keepers' tools are cast in the same pearl ceramic and chrome as their benches and tanks. The hammer
has a soft azure grip, a chrome head with a domed striking face, a curved split claw and an aqua glass cabochon set in
each cheek; the pickaxe has an arched pearl head that ends in a chrome point on one side and a flared chrome chisel on
the other, aqua cabochons in its eye and two azure grips for one- or two-handed swings. Both end in a glass bubble.

Real proportions (researched): a 16 oz claw hammer is about 33 cm long with a 13 cm head; a pickaxe head arches over
40 cm with a point twice as long as the flat end, on a long hickory handle. The game's pickaxe is a shortened
66 cm version so one-handed and two-handed mining clips both read.

Every shape is lofted from rounded cross-sections (superellipses) along straight or curved paths, so nothing reads as
a block: faces are domed, edges rolled, the claw and the pick taper to rounded tips.

Tool space (metres, Blender Z up): the origin is where the fist closes on the grip, +Z runs up the handle to the head,
+Y is the striking direction (hammer face, pick point). Exported with Blender +Z -> Unity +Y and +Y -> Unity +Z, the
axes PlayerToolHolder poses from the hand. Shared with PlayerToolHolder.cs / ToolAuthoring.cs: keep them in step.

Runs through the Blender MCP socket: python blender_socket_client.py build_tools.py
Exports Assets/_Project/Models/Tools/Hammer.fbx and Pickaxe.fbx, saves ArtSource/Tools/Tools.blend and renders
review images to _Screenshots-and-previews-to-delete/Tools/<ROUND>/.
"""
import bpy, bmesh, math, os
from mathutils import Vector, Matrix

ROUND = 'R4'
ROOT = 'D:/PersonalProjects/the-tower-of-babel'
OUT = ROOT + '/Assets/_Project/Models/Tools'
PREVIEW = f'{ROOT}/_Screenshots-and-previews-to-delete/Tools/{ROUND}'
for d in (OUT, ROOT + '/ArtSource/Tools', PREVIEW):
    os.makedirs(d, exist_ok=True)

if bpy.context.window is not None:
    old = bpy.data.scenes.get('Aero_Tools')
    if old:
        for o in list(old.objects): bpy.data.objects.remove(o, do_unlink=True)
        bpy.data.scenes.remove(old)
    scene = bpy.data.scenes.new('Aero_Tools')
    previous_scene = bpy.context.window.scene
    bpy.context.window.scene = scene
else:
    scene = bpy.context.scene
    previous_scene = None
    for o in list(scene.objects): bpy.data.objects.remove(o, do_unlink=True)
    scene.name = 'Aero_Tools'

# name: (colour, metallic, roughness, emission, transmission, coat)
PALETTE = {
    'Tool_Pearl': ((.9, .95, .99, 1), .05, .14, 0, 0, 1),
    'Tool_Chrome': ((.86, .9, .95, 1), 1, .06, 0, 0, 0),
    'Tool_Azure': ((.02, .3, .74, 1), .3, .12, 0, 0, 1),
    'Tool_Grip': ((.1, .46, .9, 1), 0, .42, 0, 0, .3),
    'Tool_AquaGlass': ((.45, .9, 1, 1), 0, .02, 0, 1, 1),
    'Tool_Glow': ((.55, .95, 1, 1), 0, .2, 3, 0, 0),
}
M = {}
for name, (color, metal, rough, emit, trans, coat) in PALETTE.items():
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name); m.use_nodes = True
    n = next(x for x in m.node_tree.nodes if x.type == 'BSDF_PRINCIPLED')
    n.inputs['Base Color'].default_value = color; n.inputs['Metallic'].default_value = metal
    n.inputs['Roughness'].default_value = rough
    n.inputs['Transmission Weight'].default_value = trans
    n.inputs['Coat Weight'].default_value = coat
    if emit: n.inputs['Emission Color'].default_value = color; n.inputs['Emission Strength'].default_value = emit
    m.diffuse_color = color
    M[name] = m
P, C, A, G, Q, W = 'Tool_Pearl', 'Tool_Chrome', 'Tool_Azure', 'Tool_Grip', 'Tool_AquaGlass', 'Tool_Glow'


# ---------------------------------------------------------------- mesh building
class Part:
    def __init__(self, name):
        self.name, self.bm, self.mats = name, bmesh.new(), []

    def mat(self, m):
        if m not in self.mats: self.mats.append(m)
        return self.mats.index(m)

    def face(self, verts, m):
        f = self.bm.faces.new(verts); f.material_index = self.mat(m); return f

    def tag(self, verts, m):
        i = self.mat(m)
        for f in {f for v in verts for f in v.link_faces}: f.material_index = i
        return verts


def superellipse(a, e):
    """Unit point on a superellipse |x|^e + |y|^e = 1: e = 2 is a circle, larger e a squarer, rounded section."""
    c, s = math.cos(a), math.sin(a)
    return (math.copysign(abs(c) ** (2 / e), c), math.copysign(abs(s) ** (2 / e), s))


class Section:
    """A cross-section: centre, tangent, the axis rx is measured along, radii, squareness and the band's material."""
    def __init__(self, c, t, ax, rx, ry, e=2.0, m=P):
        self.c, self.t = Vector(c), Vector(t).normalized()
        ax = Vector(ax); ax = (ax - self.t * ax.dot(self.t)).normalized()
        self.ax, self.ay = ax, self.t.cross(ax).normalized()
        self.rx, self.ry, self.e, self.m = rx, ry, e, m


def loft(p, sections, segs=24, caps=True):
    """Skins the sections into one smooth tube; each band takes the material of the section it starts at. The ends
    close on a centre point, so a section list that tapers to a small radius ends in a rounded dome."""
    rows = []
    for s in sections:
        rows.append([p.bm.verts.new(s.c + s.ax * (u * s.rx) + s.ay * (v * s.ry))
                     for u, v in (superellipse(2 * math.pi * k / segs, s.e) for k in range(segs))])
    for i in range(len(rows) - 1):
        for k in range(segs):
            kk = (k + 1) % segs
            p.face((rows[i][k], rows[i][kk], rows[i + 1][kk], rows[i + 1][k]), sections[i].m)
    if caps:
        for row, s, flip in ((rows[0], sections[0], True), (rows[-1], sections[-1], False)):
            centre = p.bm.verts.new(s.c)
            for k in range(segs):
                a, b = row[k], row[(k + 1) % segs]
                p.face((a, b, centre) if not flip else (b, a, centre), s.m)
    return rows


def profile(axis_point, tangent, ax, table, e_default=2.0):
    """Sections along a straight axis from a table of (distance, rx, ry, material[, squareness])."""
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
    return p.tag(bmesh.ops.create_uvsphere(p.bm, u_segments=u, v_segments=v, radius=r, matrix=mat)['verts'], m)


def torus(p, center, axis, R, r, m, major=28, minor=8):
    f = frame_at(center, axis); rows = []
    for i in range(major):
        a = 2 * math.pi * i / major; c, s = math.cos(a), math.sin(a)
        rows.append([p.bm.verts.new(f @ Vector(((R + r * math.cos(b)) * c, (R + r * math.cos(b)) * s, r * math.sin(b))))
                     for b in (2 * math.pi * j / minor for j in range(minor))])
    for i in range(major):
        for j in range(minor):
            p.face((rows[i][j], rows[(i + 1) % major][j], rows[(i + 1) % major][(j + 1) % minor], rows[i][(j + 1) % minor]), m)


def cabochon(p, center, normal, r, ring=C):
    """An aqua glass dome set in a chrome bezel, flush on a surface facing `normal`."""
    n = Vector(normal).normalized()
    rot = n.to_track_quat('Z', 'Y').to_matrix().to_4x4()
    sphere(p, Vector(center) - n * r * .25, r, Q, scale=(1, 1, .55), rot=rot)
    torus(p, Vector(center) + n * r * .02, n, r * 1.02, r * .16, ring, major=24, minor=6)


def inlay(p, y_surface, z0, z1, width=.0042, depth=.0026, bubbles=3):
    """An aqua glass lens set lengthwise into a shaft face (at y_surface, sign = which face) with pearl bubbles
    trapped inside it, as if water were running up the handle."""
    sy = math.copysign(1, y_surface); n = 14; secs = []
    for i in range(n + 1):
        u = i / n; z = z0 + (z1 - z0) * u
        k = math.sin(math.pi * u) ** .5
        secs.append(Section((0, y_surface - sy * depth * .35, z), Z, X, width * k + .0003, depth * k + .0003, 2.2, Q))
    loft(p, secs, segs=16)
    for j in range(bubbles):
        u = (j + .7) / (bubbles + .4)
        sphere(p, ((j % 2 - .5) * width * .45, y_surface + sy * depth * .15, z0 + (z1 - z0) * u), width * (.58 - .1 * j), P, u=12, v=8)


def finish(p, sharp_deg=55):
    bm = p.bm
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces: f.smooth = True
    thr = math.radians(sharp_deg)
    for e in bm.edges:
        if len(e.link_faces) == 2 and e.calc_face_angle(0) > thr: e.smooth = False
    me = bpy.data.meshes.new(p.name); bm.to_mesh(me); bm.free()
    for name in p.mats: me.materials.append(M[name])
    o = bpy.data.objects.new(p.name, me); scene.collection.objects.link(o)
    return o


Z, Y, X = Vector((0, 0, 1)), Vector((0, 1, 0)), Vector((1, 0, 0))


# ---------------------------------------------------------------- hammer
HAMMER_EYE_Z = .225


def hammer():
    p = Part('Hammer')
    # Handle, butt to head: chrome butt cap, azure soft grip with finger ridges, pearl shaft, chrome ferrule.
    # The butt is a chrome cup that holds the glass bubble; the grip swells into the palm and has finger ridges.
    loft(p, profile((0, 0, 0), Z, X, [
        (-.1125, .0090, .0100, C), (-.1135, .0118, .0128, C), (-.1120, .0150, .0172, C), (-.1080, .0168, .0200, C),
        (-.1020, .0170, .0208, C), (-.0985, .0163, .0201, C),
        (-.0975, .0158, .0198, G), (-.0880, .0156, .0198, G), (-.0800, .0145, .0186, G), (-.0730, .0153, .0195, G),
        (-.0640, .0141, .0182, G), (-.0560, .0153, .0196, G), (-.0470, .0141, .0182, G), (-.0390, .0155, .0198, G),
        (-.0300, .0142, .0183, G), (-.0220, .0152, .0194, G), (-.0080, .0144, .0184, G), (.0100, .0136, .0174, G),
        (.0240, .0130, .0166, G), (.0285, .0131, .0167, C), (.0300, .0142, .0178, C), (.0330, .0142, .0178, C),
        (.0345, .0126, .0160, P),
        (.060, .0114, .0146, P), (.110, .0105, .0136, P), (.150, .0101, .0131, P),
        # A tulip ferrule that flares into the head instead of a stepped collar.
        (.162, .0102, .0132, C), (.174, .0108, .0139, C), (.184, .0118, .0151, C), (.193, .0125, .0159, C),
        (.200, .0122, .0155, C), (.208, .0110, .0140, C), (.240, .0104, .0132, C),
        (.246, .0062, .0080, C), (.248, .001, .001, C),
    ], 2.3))
    # The glass bubble seated in the butt cup, a pearl drifting inside it.
    sphere(p, (0, 0, -.1215), .0118, Q, u=24, v=14)
    sphere(p, (.001, .002, -.1235), .0046, P, u=12, v=8)
    torus(p, (0, 0, -.1135), Z, .0112, .0018, C, major=24, minor=6)
    for sy in (-1, 1):
        inlay(p, sy * .0137, .062, .145)
    # Head, face (+Y) to the back of the eye: domed face, rolled rim, a waisted neck with an azure band, the eye block.
    zc = HAMMER_EYE_Z
    loft(p, profile((0, 0, zc), Y, X, [
        (.0765, .002, .002, C), (.0758, .008, .008, C), (.0742, .0135, .0135, C), (.0718, .0172, .0172, C),
        (.0690, .0187, .0187, C), (.0640, .0186, .0186, C), (.0600, .0176, .0176, C), (.0540, .0150, .0150, C),
        (.0490, .0136, .0142, A), (.0400, .0138, .0152, A), (.0330, .0148, .0172, C, 2.3),
        (.0250, .0158, .0198, C, 2.5), (.0120, .0166, .0214, C, 2.6), (.0000, .0168, .0218, C, 2.6),
        (-.0120, .0164, .0210, C, 2.6), (-.0220, .0154, .0192, C, 2.4), (-.0280, .0128, .0154, C, 2.2),
        (-.0300, .006, .007, C, 2.0),
    ]))
    # The split claw: two prongs that curve down and back to rounded tips, with a V-notch between them.
    for sx in (-1, 1):
        pts = [Vector((sx * .0060, -.018, zc + .002)), Vector((sx * .0066, -.040, zc - .001)),
               Vector((sx * .0070, -.058, zc - .010)), Vector((sx * .0070, -.071, zc - .024)),
               Vector((sx * .0066, -.078, zc - .038)), Vector((sx * .0062, -.080, zc - .047))]
        radii = [(.0058, .0150), (.0052, .0126), (.0046, .0104), (.0040, .0082), (.0032, .0058), (.0020, .0030)]
        secs = []
        for i, (q, (rx, ry)) in enumerate(zip(pts, radii)):
            t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)])
            secs.append(Section(q, t, X, rx, ry, 2.6, C))
        tip = pts[-1] + (pts[-1] - pts[-2]).normalized() * .0025
        secs.append(Section(tip, pts[-1] - pts[-2], X, .0008, .0008, 2, C))
        loft(p, secs, segs=16)
    # Aqua cabochons in both cheeks of the eye, and a pearl wedge capping the handle on top of the head.
    for sx in (-1, 1):
        cabochon(p, (sx * .0166, 0, zc), (sx, 0, 0), .0088)
    sphere(p, (0, 0, zc + .0205), .0072, P, scale=(1, 1.3, .45), u=16, v=8)
    return p


# ---------------------------------------------------------------- pickaxe
PICK_EYE_Z = .50
PICK_ARC = 1.15  # head arch: z drops by PICK_ARC * y^2 away from the eye


def arc(y):
    return Vector((0, y, PICK_EYE_Z - PICK_ARC * y * y)), Vector((0, 1, -2 * PICK_ARC * y))


def pickaxe():
    p = Part('Pickaxe')
    # Pickaxe handles are stouter than hammer handles: every radius below is scaled up.
    loft(p, profile((0, 0, 0), Z, X, [(d, rx * 1.14, ry * 1.14, m) for d, rx, ry, m in [
        (-.118, .004, .005, C), (-.116, .011, .013, C), (-.112, .0158, .0196, C), (-.106, .0172, .0215, C),
        (-.102, .0174, .0218, G),
        (-.092, .0165, .0206, G), (-.080, .0152, .0192, G), (-.070, .0158, .0199, G), (-.056, .0150, .0189, G),
        (-.044, .0157, .0197, G), (-.030, .0149, .0187, G), (-.016, .0155, .0194, G), (.000, .0148, .0185, G),
        (.020, .0144, .0180, G), (.040, .0141, .0176, G), (.048, .0146, .0181, G), (.052, .0132, .0165, P),
        (.120, .0125, .0156, P), (.200, .0120, .0150, P),
        (.214, .0127, .0157, G), (.222, .0133, .0164, G), (.240, .0128, .0158, G), (.258, .0133, .0164, G),
        (.276, .0128, .0158, G), (.294, .0133, .0164, G), (.302, .0127, .0157, G), (.310, .0118, .0147, P),
        (.400, .0112, .0140, P), (.448, .0110, .0137, P), (.458, .0118, .0146, C), (.466, .0140, .0172, C),
        (.474, .0141, .0174, C), (.480, .0128, .0158, C), (.535, .0114, .0142, C), (.541, .0070, .0086, C),
        (.543, .001, .001, C),
    ]], 2.3))
    sphere(p, (0, 0, -.131), .0145, Q, u=24, v=14)
    sphere(p, (.001, .002, -.133), .0055, P, u=12, v=8)
    torus(p, (0, 0, -.1195), Z, .0135, .0021, C, major=24, minor=6)
    for sy in (-1, 1):
        inlay(p, sy * .0168, .075, .185, width=.0048, depth=.003)
        inlay(p, sy * .0157, .330, .435, width=.0046, depth=.003)

    # The arched head, adze (-Y) to point (+Y). rx is across the head (X), ry its height.
    def head(y0, y1, n, size, mat):
        secs = []
        for i in range(n + 1):
            y = y0 + (y1 - y0) * i / n
            c, t = arc(y)
            rx, ry, e = size(y)
            secs.append(Section(c, t, X, rx, ry, e, mat(y)))
        return secs

    HUB = .044  # half-length of the eye hub along the head

    def hub(y):
        # The eye is a smooth pebble: fullest over the handle, easing into both arms with no step or corner.
        w = math.cos(min(1, abs(y) / HUB) * math.pi / 2)
        return .0200 + .0055 * w, .0262 + .0075 * w, 2.4

    def pick_size(y):
        # A long taper to the point; the last stretch rounds off rather than ending in a needle.
        if y < HUB: return hub(y)
        u = (y - HUB) / (.236 - HUB)
        tip = max(0, (u - .9) / .1)
        rx = .0188 * (1 - u) ** .85 + .0012
        ry = .0250 * (1 - u) ** .8 + .0012
        return rx * (1 - .5 * tip), ry * (1 - .5 * tip), 2.4 + .2 * u

    def pick_mat(y):
        return C if y < HUB - .012 or y > .175 else (A if .064 < y < .080 else P)

    def adze_size(y):
        # The chisel flares sideways and flattens toward a rounded edge.
        if y > -HUB: return hub(y)
        u = (-HUB - y) / (.196 - HUB)
        rx = .0188 + .0120 * u ** 1.5
        ry = .0250 * (1 - u) ** .9 + .0030
        # The cutting edge is rounded in plan: the last stretch narrows along a quarter circle.
        edge = max(0, (u - .86) / .14)
        round_off = 1 - math.sqrt(max(0, 1 - edge * edge))
        return rx * (1 - .55 * round_off), ry * (1 - .4 * edge), 2.4 + 1.2 * u

    def adze_mat(y):
        return C if y > -HUB + .012 or y < -.150 else (A if -.080 < y < -.064 else P)

    pick = head(0, .236, 34, pick_size, pick_mat)
    adze = head(0, -.196, 30, adze_size, adze_mat)
    c, t = arc(.2385); pick.append(Section(c, t, X, .0006, .0006, 2, C))
    c, t = arc(-.1972); adze.append(Section(c, t, X, .0100, .0010, 2.4, C))
    loft(p, pick, segs=28)
    loft(p, adze, segs=28)
    # Thin chrome rings where pearl meets chrome, aqua cabochons in the eye, and the handle's pearl cap on top.
    for y in (HUB - .012, .175, -HUB + .012, -.150):
        c, t = arc(y); rx, ry, _ = (pick_size if y > 0 else adze_size)(y)
        loft(p, [Section(c - t.normalized() * .002, t, X, rx + .0006, ry + .0006, 2.4, C),
                 Section(c, t, X, rx + .0016, ry + .0016, 2.4, C), Section(c + t.normalized() * .002, t, X, rx + .0006, ry + .0006, 2.4, C)],
             segs=28, caps=False)
    for sx in (-1, 1):
        cabochon(p, (sx * .0250, 0, PICK_EYE_Z), (sx, 0, 0), .0135)
    sphere(p, (0, 0, PICK_EYE_Z + .0325), .0112, P, scale=(1, 1.25, .42), u=16, v=8)
    return p


objs = [finish(hammer()), finish(pickaxe())]
objs[1].location.x = .0  # both at the origin; previews move them apart


# ---------------------------------------------------------------- export
for o in objs:
    bpy.ops.object.select_all(action='DESELECT')
    o.select_set(True)
    bpy.context.view_layer.objects.active = o
    bpy.ops.export_scene.fbx(filepath=f'{OUT}/{o.name}.fbx', use_selection=True, object_types={'MESH'},
                             bake_space_transform=True, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                             axis_forward='-Z', axis_up='Y', bake_anim=False, add_leaf_bones=False, mesh_smooth_type='FACE')
bpy.ops.wm.save_as_mainfile(filepath=ROOT + '/ArtSource/Tools/Tools.blend', copy=True)


# ---------------------------------------------------------------- review renders
def render_previews():
    scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x, scene.render.resolution_y = 900, 900
    scene.render.film_transparent = False
    # A Frutiger sky to reflect in the chrome: deep blue overhead, a white horizon and a teal-green ground below.
    world = bpy.data.worlds.get('Tools_Sky') or bpy.data.worlds.new('Tools_Sky'); world.use_nodes = True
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
    bg.inputs['Strength'].default_value = 1.0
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
    cam.data.lens = 85
    shots = []
    for o in objs:
        for k in objs: k.hide_render = k is not o
        top = .25 if o.name == 'Hammer' else .55
        mid = Vector((0, 0, (top - .13) / 2))
        dist = .9 if o.name == 'Hammer' else 1.6
        for view, direction in (('side', (1, .12, .1)), ('three_quarter', (.8, .6, .35)), ('front', (.05, 1, .15)), ('top', (.25, .3, 1))):
            d = Vector(direction).normalized()
            cam.location = mid + d * dist
            cam.rotation_euler = (mid - cam.location).to_track_quat('-Z', 'Y').to_euler()
            path = f'{PREVIEW}/{o.name}_{view}.png'
            scene.render.filepath = path
            bpy.ops.render.render(write_still=True)
            shots.append(path)
    for k in objs: k.hide_render = False
    return shots


shots = render_previews()
summary = {o.name: (len(o.data.vertices), len(o.data.polygons)) for o in objs}
if previous_scene is not None:
    bpy.context.window.scene = previous_scene
print(summary, shots)

"""Interior viewing benches of the first floor: the keepers' pearl benches set before the walls of water.

Story: the water-keepers who raised the aquaria also set benches in the walkways between them, so visitors can sit
and watch the fish. They are cast from the same pearl ceramic and chrome as the tanks: two fluted pedestals bolted to
the deck, a chrome rail between them, a pearl seat shell with three piped cushions (one per sitter), a reclined
backrest on four chrome posts, looped chrome armrests, and a glow strip under the seat front that lights the
floor at the sitters' feet. One pedestal carries the keepers' plaque; the pearl at the pedestals' front toes is
scuffed where heels rest.

Runs through the Blender MCP socket (or headless: blender -b --factory-startup --python build_bench.py).
Exports Assets/_Project/Models/Interior/Bench.fbx and saves ArtSource/Interior/Bench.blend.

Parts are named by the build step they appear at:
    S0_Blueprint   footprint outline, three seat rings at seat height and plumb threads at the corners
    S1_Feet        chrome foot plates with anchor bolts
    S2_Pedestals   fluted pearl pedestals with scuffed toes
    S3_Rail        chrome rail between the pedestals, its collars and the azure enamel bands
    S4_Shell       pearl seat shell with its brackets
    S5_Cushions    three pearl cushions with azure piping and chrome buttons
    S6_Posts       four chrome back posts with their flanges
    S7_Backrest    reclined pearl backrest with an azure band and the bubble-trio emblem on its back
    S8_Armrests    looped chrome armrests with pearl pads
    S9_Trim        chrome front trim, bolts and the keepers' plaque
    S10_Glow       glow strip under the seat front and lamp lenses on the pedestals
plus Collider (the bench's hull, for reference).

Every vertex is in bench space (metres, Z up, the deck at z = 0). The bench faces +Y here, which is Unity's +Z.
Seat top is SEAT_TOP; the three sitters' hips sit at y = HIP_Y. Shared with BenchAuthoring.cs: keep them in step.
"""
import bpy, bmesh, math, os
from mathutils import Vector, Matrix

ROOT = 'D:/PersonalProjects/the-tower-of-babel'
OUT = ROOT + '/Assets/_Project/Models/Interior'
os.makedirs(OUT, exist_ok=True)
os.makedirs(ROOT + '/ArtSource/Interior', exist_ok=True)

if bpy.context.window is not None:
    old = bpy.data.scenes.get('Aero_Bench')
    if old:
        for o in list(old.objects): bpy.data.objects.remove(o, do_unlink=True)
        bpy.data.scenes.remove(old)
    scene = bpy.data.scenes.new('Aero_Bench')
    previous_scene = bpy.context.window.scene
    bpy.context.window.scene = scene
else:
    scene = bpy.context.scene
    previous_scene = None
    for o in list(scene.objects): bpy.data.objects.remove(o, do_unlink=True)
    scene.name = 'Aero_Bench'

LENGTH = 2.4
SEAT_TOP = .5
SEAT_BACK, SEAT_FRONT = -.22, .26
HIP_Y = -.08
SEATS = (-.76, 0, .76)
PEDESTAL_X = .9
BACK_TOP = .93
BAND_SUNK, BAND_DEPTH = .005, .017  # the backrest's azure band: sunk into it, and its full depth

PALETTE = {
    'Tank_Pearl': ((.88, .95, .99, 1), .05, .12, 0), 'Tank_PearlScuff': ((.74, .8, .84, 1), .05, .35, 0),
    'Tank_Azure': ((.02, .33, .74, 1), .3, .1, 0), 'Tank_Chrome': ((.8, .86, .9, 1), 1, .08, 0),
    'Tank_Glow': ((.55, .92, 1, 1), 0, .2, 2.5), 'Tank_Blueprint': ((.55, .85, 1, 1), 0, .3, .6),
}
M = {}
for name, (color, metal, rough, emit) in PALETTE.items():
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name); m.use_nodes = True
    n = next(x for x in m.node_tree.nodes if x.type == 'BSDF_PRINCIPLED')
    n.inputs['Base Color'].default_value = color; n.inputs['Metallic'].default_value = metal
    n.inputs['Roughness'].default_value = rough
    if emit: n.inputs['Emission Color'].default_value = color; n.inputs['Emission Strength'].default_value = emit
    m.diffuse_color = color
    M[name] = m
P, S, A, C, G, B = 'Tank_Pearl', 'Tank_PearlScuff', 'Tank_Azure', 'Tank_Chrome', 'Tank_Glow', 'Tank_Blueprint'


# ---------------------------------------------------------------- 2D outlines
def fillet(pts, radius, segments=6):
    out = []; n = len(pts)
    for i in range(n):
        v = Vector(pts[i]); a = Vector(pts[i - 1]); b = Vector(pts[(i + 1) % n])
        u = (a - v).normalized(); w = (b - v).normalized()
        half = math.acos(max(-1, min(1, u.dot(w)))) / 2
        t = radius / math.tan(half); c = v + (u + w).normalized() * radius / math.sin(half)
        p0, p1 = v + u * t, v + w * t
        a0 = math.atan2(p0.y - c.y, p0.x - c.x); a1 = math.atan2(p1.y - c.y, p1.x - c.x)
        da = (a1 - a0 + math.pi) % (2 * math.pi) - math.pi
        for k in range(segments + 1):
            ang = a0 + da * k / segments
            out.append((c.x + radius * math.cos(ang), c.y + radius * math.sin(ang)))
    return out


def rrect(cx, cy, w, d, r, segments=6):
    """Counter-clockwise rounded rectangle centred on (cx, cy)."""
    h, e = w / 2, d / 2
    return [(cx + x, cy + y) for x, y in fillet([(h, -e), (h, e), (-h, e), (-h, -e)], r, segments)]


def normals(pts):
    n = len(pts); out = []
    for i in range(n):
        a, b, c = pts[i - 1], pts[i], pts[(i + 1) % n]
        n1 = Vector((b[1] - a[1], -(b[0] - a[0]))).normalized(); n2 = Vector((c[1] - b[1], -(c[0] - b[0]))).normalized()
        k = 1 + n1.dot(n2)
        out.append((n1 + n2) / k if k > 1e-3 else n1)
    return out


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


def sweep(p, pts, profile, paint=None, flute=None):
    """Sweeps [(offset, z, material of the band above)] around a closed CCW outline and caps both ends."""
    ns = normals(pts); n = len(pts); rows = []
    for d, z, _ in profile:
        row = []
        for i in range(n):
            dd = d
            if flute and flute[1] <= z <= flute[2]: dd += flute[0] * (.5 + .5 * math.cos(i * math.pi))
            row.append(p.bm.verts.new((pts[i][0] + ns[i][0] * dd, pts[i][1] + ns[i][1] * dd, z)))
        rows.append(row)
    for r in range(len(rows) - 1):
        for j in range(n):
            jj = (j + 1) % n; m = profile[r][2]
            if paint: m = paint(pts[j], (profile[r][1] + profile[r + 1][1]) / 2, m) or m
            p.face((rows[r][j], rows[r][jj], rows[r + 1][jj], rows[r + 1][j]), m)
    caps = [p.face(rows[-1], profile[-1][2]), p.face(list(reversed(rows[0])), profile[0][2])]
    bmesh.ops.triangulate(p.bm, faces=caps, quad_method='BEAUTY', ngon_method='EAR_CLIP')
    return rows


def frame_at(origin, direction):
    q = Vector(direction).normalized().to_track_quat('Z', 'Y')
    return Matrix.Translation(Vector(origin)) @ q.to_matrix().to_4x4()


def sphere(p, center, r, m, scale=(1, 1, 1), u=12, v=8):
    mat = Matrix.Translation(Vector(center)) @ Matrix.Diagonal((*scale, 1))
    return p.tag(bmesh.ops.create_uvsphere(p.bm, u_segments=u, v_segments=v, radius=r, matrix=mat)['verts'], m)


def cone(p, a, b, r1, r2, m, segments=12):
    a, b = Vector(a), Vector(b)
    return p.tag(bmesh.ops.create_cone(p.bm, cap_ends=True, cap_tris=False, segments=segments, radius1=r1,
                                       radius2=r2, depth=(b - a).length, matrix=frame_at((a + b) / 2, b - a))['verts'], m)


def torus(p, center, axis, R, r, m, major=24, minor=6):
    f = frame_at(center, axis); rows = []
    for i in range(major):
        a = 2 * math.pi * i / major; c, s = math.cos(a), math.sin(a)
        rows.append([p.bm.verts.new(f @ Vector(((R + r * math.cos(b)) * c, (R + r * math.cos(b)) * s, r * math.sin(b))))
                     for b in (2 * math.pi * j / minor for j in range(minor))])
    for i in range(major):
        for j in range(minor):
            p.face((rows[i][j], rows[(i + 1) % major][j], rows[(i + 1) % major][(j + 1) % minor], rows[i][(j + 1) % minor]), m)


def smooth_path(points, per=6):
    """A Catmull-Rom path through the points, so bent tubes read as hand-bent rather than kinked."""
    pts = [Vector(q) for q in points]; out = []
    for i in range(len(pts) - 1):
        p0, p1, p2, p3 = pts[max(i - 1, 0)], pts[i], pts[i + 1], pts[min(i + 2, len(pts) - 1)]
        for k in range(per):
            t = k / per; t2, t3 = t * t, t * t * t
            out.append(.5 * (2 * p1 + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t3))
    out.append(pts[-1])
    return out


def tube(p, path, r, m, segments=10):
    path = [Vector(q) for q in path]; rows = []
    tangent = (path[1] - path[0]).normalized(); normal = tangent.orthogonal().normalized()
    for i, q in enumerate(path):
        t_new = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]).normalized()
        axis = tangent.cross(t_new)
        if axis.length > 1e-6: normal.rotate(Matrix.Rotation(tangent.angle(t_new), 3, axis.normalized()))
        tangent = t_new; binormal = tangent.cross(normal)
        rows.append([p.bm.verts.new(q + (normal * math.cos(a) + binormal * math.sin(a)) * r)
                     for a in (2 * math.pi * k / segments for k in range(segments))])
    for i in range(len(rows) - 1):
        for k in range(segments):
            p.face((rows[i][k], rows[i][(k + 1) % segments], rows[i + 1][(k + 1) % segments], rows[i + 1][k]), m)
    p.face(list(reversed(rows[0])), m); p.face(rows[-1], m)


def bolt(p, pos, normal, r=.012):
    pos, normal = Vector(pos), Vector(normal).normalized()
    cone(p, pos - normal * .002, pos + normal * r * .25, r * 1.35, r * 1.35, C, segments=10)
    cone(p, pos + normal * r * .2, pos + normal * r * .8, r, r * .9, C, segments=6)


def plate(p, outline, thickness, place, m, front_m=None, bevel=.008):
    """A flat plate whose outline lies in (u, v): place(u, v, w) gives the 3D point; w runs 0 (back) to thickness.
    The front edge is bevelled so the plate never shows a raw 90-degree edge."""
    ns = normals(outline)
    def ring(w, inset):
        return [p.bm.verts.new(place(u + nu * -inset, v + nv * -inset, w)) for (u, v), (nu, nv) in zip(outline, ns)]
    back = ring(0, 0); mid = ring(thickness - bevel, 0); front = ring(thickness, bevel)
    n = len(outline)
    for a, b, mm in ((back, mid, m), (mid, front, m)):
        for i in range(n):
            j = (i + 1) % n
            p.face((a[i], a[j], b[j], b[i]), mm)
    caps = [p.face(front, front_m or m), p.face(list(reversed(back)), m)]
    bmesh.ops.triangulate(p.bm, faces=caps, quad_method='BEAUTY', ngon_method='EAR_CLIP')


def finish(p, sharp_deg=40):
    bm = p.bm
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()
    for f in bm.faces: f.smooth = True
    thr = math.radians(sharp_deg)
    for e in bm.edges:
        if len(e.link_faces) == 2 and e.calc_face_angle(0) > thr: e.smooth = False
    me = bpy.data.meshes.new(p.name); bm.to_mesh(me); bm.free()
    for name in p.mats: me.materials.append(M[name])
    o = bpy.data.objects.new(p.name, me); scene.collection.objects.link(o)
    return o


# ---------------------------------------------------------------- the bench, step by step
def back_y(z):
    """The backrest reclines 12 degrees: its front face at height z."""
    return SEAT_BACK - .02 - (z - SEAT_TOP) * math.tan(math.radians(12))


PEDESTAL = lambda sx: rrect(sx * PEDESTAL_X, -.08, .2, .36, .07)


def blueprint():
    p = Part('S0_Blueprint')
    sweep(p, rrect(0, -.03, LENGTH + .12, .7, .12), [(0, .004, B), (.04, .004, B), (.04, .018, B), (0, .018, B)])
    for x in SEATS:  # where the three sitters will be
        torus(p, (x, HIP_Y, SEAT_TOP), (0, 0, 1), .13, .008, B)
        cone(p, (x, HIP_Y, 0), (x, HIP_Y, SEAT_TOP), .005, .005, B, segments=6)
    for sx in (-1, 1):
        for y in (SEAT_FRONT, SEAT_BACK):  # plumb threads to seat and backrest height
            top = SEAT_TOP if y == SEAT_FRONT else BACK_TOP
            cone(p, (sx * LENGTH / 2, y, 0), (sx * LENGTH / 2, y, top), .005, .005, B, segments=6)
            sphere(p, (sx * LENGTH / 2, y, top), .025, B, u=8, v=6)
    return p


def feet():
    p = Part('S1_Feet')
    for sx in (-1, 1):
        sweep(p, rrect(sx * PEDESTAL_X, -.08, .3, .46, .1),
              [(-.002, 0, C), (.01, .004, C), (.012, .02, C), (.004, .034, C), (-.02, .042, C), (-.06, .046, C)])
        for bx in (-.1, .1):
            for by in (-.27, .11):
                bolt(p, (sx * PEDESTAL_X + bx, by, .044), (0, 0, 1), r=.011)
    return p


def pedestals():
    p = Part('S2_Pedestals')

    def scuff(pt, z, m):
        # Heels rest against the front toe of each pedestal.
        return S if m == P and z < .12 and pt[1] > .05 else None
    for sx in (-1, 1):
        sweep(p, PEDESTAL(sx), [(.03, .04, P), (.032, .055, P), (.022, .075, P), (.004, .1, P), (-.012, .13, P),
                                (-.018, .2, P), (-.02, .26, P), (-.012, .31, P), (.006, .34, P), (.02, .36, P),
                                (.022, .375, P)], paint=scuff, flute=(.006, .13, .31))
    return p


def rail():
    p = Part('S3_Rail')
    tube(p, [(-PEDESTAL_X + .08, -.08, .29), (PEDESTAL_X - .08, -.08, .29)], .032, C, segments=14)
    for sx in (-1, 1):
        cone(p, (sx * (PEDESTAL_X - .1), -.08, .29), (sx * (PEDESTAL_X - .13), -.08, .29), .05, .045, C, segments=14)
        # The azure enamel band, as on the tanks' plinths.
        sweep(p, PEDESTAL(sx), [(-.012, .2, A), (-.006, .207, A), (-.004, .225, A), (-.006, .243, A), (-.012, .25, A)])
    return p


def shell():
    p = Part('S4_Shell')
    outline = rrect(0, (SEAT_BACK + SEAT_FRONT) / 2, LENGTH, SEAT_FRONT - SEAT_BACK, .09, 8)
    sweep(p, outline, [(-.04, .36, P), (-.01, .366, P), (.002, .38, P), (.006, .4, P), (.004, .425, P),
                       (-.004, .44, P), (-.02, .446, P)])
    for sx in (-1, 1):  # brackets that carry the shell on the pedestals
        sweep(p, rrect(sx * PEDESTAL_X, -.06, .26, .4, .05), [(0, .37, P), (.01, .375, P), (0, .385, P)])
    return p


def cushions():
    p = Part('S5_Cushions')
    width = (LENGTH - .12) / 3
    for x in SEATS:
        outline = rrect(x, (SEAT_BACK + SEAT_FRONT) / 2 + .005, width - .02, SEAT_FRONT - SEAT_BACK - .03, .07, 6)
        sweep(p, outline, [(-.01, .44, P), (0, .45, P), (.002, .47, P), (-.008, .488, P), (-.03, .497, P),
                           (-.07, SEAT_TOP, P), (-.16, SEAT_TOP + .002, P)])
        # Azure piping round the cushion's waist and a chrome tuft button.
        ns = normals(outline)
        ring = [(q[0] + n[0] * .006, q[1] + n[1] * .006, .47) for q, n in zip(outline, ns)]
        tube(p, ring + [ring[0]], .007, A, segments=6)
        sphere(p, (x, HIP_Y + .06, SEAT_TOP - .002), .018, C, scale=(1, 1, .45), u=10, v=6)
    return p


POSTS = (-1.12, -.38, .38, 1.12)


def posts():
    p = Part('S6_Posts')
    for x in POSTS:
        path = smooth_path([(x, SEAT_BACK + .03, .38), (x, SEAT_BACK - .02, .46), (x, back_y(.6) - .04, .62),
                            (x, back_y(BACK_TOP) - .04, BACK_TOP - .02)], 5)
        tube(p, path, .02, C, segments=10)
        cone(p, (x, SEAT_BACK + .03, .362), (x, SEAT_BACK + .03, .39), .04, .028, C, segments=12)
    return p


def backrest():
    p = Part('S7_Backrest')
    outline = fillet([(LENGTH / 2 - .02, .6), (LENGTH / 2 - .02, BACK_TOP), (-LENGTH / 2 + .02, BACK_TOP), (-LENGTH / 2 + .02, .6)], .08, 8)
    place = lambda u, v, w: Vector((u, back_y(v) - .045 + w, v))
    plate(p, outline, .045, place, P)
    band = fillet([(LENGTH / 2 - .1, .82), (LENGTH / 2 - .1, .845), (-LENGTH / 2 + .1, .845), (-LENGTH / 2 + .1, .82)], .012, 3)
    # The band is sunk 5 mm into the backrest and stands 12 mm proud with a bevel shallower than its depth: a
    # thinner band, or one whose back sat flush on the backrest's face, flickered against it at walking distance.
    plate(p, band, BAND_DEPTH, lambda u, v, w: place(u, v, .045 - BAND_SUNK + w), A, bevel=.005)
    # The keepers' bubble-trio emblem on the back of the backrest, facing the walkway behind.
    for dx, dz, r in ((-.05, .74, .03), (.03, .76, .04), (0, .82, .022)):
        sphere(p, place(dx, dz, -.006), r, A if r > .03 else C, scale=(1, .35, 1))
    # A chrome roll caps the top edge, where hands pull the sitter up.
    top = [(x, back_y(BACK_TOP) - .022, BACK_TOP + .004) for x in (-LENGTH / 2 + .1, LENGTH / 2 - .1)]
    tube(p, top, .014, C, segments=10)
    return p


def armrests():
    p = Part('S8_Armrests')
    for sx in (-1, 1):
        x = sx * (LENGTH / 2 - .03)
        path = smooth_path([(x, SEAT_FRONT - .05, .44), (x, SEAT_FRONT - .03, .58), (x, SEAT_FRONT - .1, .665),
                            (x, .0, .675), (x, SEAT_BACK + .02, .675), (x, back_y(.68) - .03, .7)], 5)
        tube(p, path, .02, C, segments=10)
        sweep(p, rrect(x, -.03, .075, .34, .03), [(-.004, .683, P), (0, .69, P), (.002, .705, P), (-.004, .715, P), (-.02, .72, P)])
    return p


def trim():
    p = Part('S9_Trim')
    tube(p, [(-LENGTH / 2 + .1, SEAT_FRONT + .004, .405), (LENGTH / 2 - .1, SEAT_FRONT + .004, .405)], .011, C, segments=8)
    for sx in (-1, 1):
        for y in (-.2, .08):  # bracket bolts, two per side
            bolt(p, (sx * (PEDESTAL_X + .13), y, .38), (sx, 0, 0), r=.01)
    for x in POSTS:  # each post bolted twice through the backrest
        for z in (.66, .86):
            bolt(p, (x, back_y(z) + .002, z), (0, 1, 0), r=.009)
    # The keepers' plaque on the right pedestal only.
    plate(p, fillet([(.06, .13), (.06, .23), (-.06, .23), (-.06, .13)], .015, 3), .006,
          lambda u, v, w: Vector((PEDESTAL_X + u, .1 + .012 + w, v)), C)
    for dx in (-.045, .045):
        sphere(p, (PEDESTAL_X + dx, .119, .18), .006, C, u=6, v=4)
    return p


def glow():
    p = Part('S10_Glow')
    sweep(p, rrect(0, SEAT_FRONT - .05, LENGTH - .5, .03, .014, 4), [(0, .345, G), (.003, .35, G), (0, .357, G)])
    for sx in (-1, 1):
        sphere(p, (sx * PEDESTAL_X, .1 + .018, .3), .022, G, scale=(1, .5, 1), u=10, v=6)
        torus(p, (sx * PEDESTAL_X, .1 + .015, .3), (0, 1, 0), .026, .005, C, major=16, minor=5)
    return p


def collider():
    p = Part('Collider')
    sweep(p, rrect(0, -.06, LENGTH + .04, .62, .06), [(0, 0, P), (0, BACK_TOP + .02, P)])
    return p


parts = [blueprint(), feet(), pedestals(), rail(), shell(), cushions(), posts(), backrest(), armrests(), trim(), glow(), collider()]
objs = [finish(x) for x in parts]

bpy.ops.object.select_all(action='DESELECT')
for o in objs: o.select_set(True)
bpy.context.view_layer.objects.active = objs[0]
bpy.ops.export_scene.fbx(filepath=f'{OUT}/Bench.fbx', use_selection=True, object_types={'MESH'},
                         bake_space_transform=True, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                         axis_forward='-Z', axis_up='Y', bake_anim=False, add_leaf_bones=False, mesh_smooth_type='FACE')
bpy.ops.wm.save_as_mainfile(filepath=ROOT + '/ArtSource/Interior/Bench.blend', copy=True)
summary = {o.name: len(o.data.vertices) for o in objs}
if previous_scene is not None:
    bpy.context.window.scene = previous_scene
print(summary)

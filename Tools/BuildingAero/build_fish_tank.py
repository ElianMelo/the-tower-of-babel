"""Interior aquaria of the first floor: six floor-to-ceiling Frutiger Aero tank shapes and their fish.

Story: the tower's water-keepers raised these civic aquaria from the same pearl ceramic and chrome as the pillars.
Each one is fed from the river under the deck through a valved chrome pipe, and is lit by a crown lamp bolted to
the deck above, so every tank stands from floor to ceiling like a column of living water.

Runs through the Blender MCP socket (or headless: blender -b --factory-startup --python build_fish_tank.py).
Exports to Assets/_Project/Models/Interior and saves ArtSource/Interior/Fish_Tank.blend.

FishTank_<Shape>.fbx, one per shape (Column, Hex, BubbleStack, ArcInner, ArcOuter, Stadium). Parts are named by
the build step they appear at:
    S0_Blueprint  surveyed footprint ring, ticks and plumb threads up to the ceiling
    S1_Plinth     profiled pearl plinth: chrome toe, cove, fluted body, enamel band, service hatch, feed pipe and valve
    S2_Frame      bolted base and top collars, posts or mullions, the crown and its ceiling flange
    S3_Aquascape  sand bank, stones, kelp forest with gas floats, coral, a sunken tower ornament, the airstone
    S4_Gaskets    azure gaskets that seat the glass (the Glass appears with them)
    S5_Fittings   crown lamp lenses, the lamp ring under the crown, the limescale line, the name plaque
  plus the transparent pieces Glass and Water, which Unity shows per step.
FishTankFish.fbx: five lofted species, each a body (with fins and eyes) and a separate tail (Fish{k}_Body,
Fish{k}_Tail), built at the origin facing +X, plus the Bubble used by the bubble column. Unity stocks every tank
with them over steps 6-10.

Every vertex is in tank space (metres, Z up, the deck at z = 0, the ceiling at z = 5.74). The tank's front, which
faces away from the tower centre, is -Y here and +Z in Unity. Arc shapes are built straight and bent around the
tower centre (+Y) at the end. Material names are the palette swatches Unity remaps the UVs onto.
"""
import bpy, bmesh, math, os, random
from mathutils import Vector, Matrix, noise

ROOT = 'D:/PersonalProjects/the-tower-of-babel'
OUT = ROOT + '/Assets/_Project/Models/Interior'
os.makedirs(OUT, exist_ok=True)
os.makedirs(ROOT + '/ArtSource/Interior', exist_ok=True)

if bpy.context.window is not None:
    old = bpy.data.scenes.get('Aero_FishTank')
    if old:
        for o in list(old.objects): bpy.data.objects.remove(o, do_unlink=True)
        bpy.data.scenes.remove(old)
    scene = bpy.data.scenes.new('Aero_FishTank')
    bpy.context.window.scene = scene
else:
    scene = bpy.context.scene
    for o in list(scene.objects): bpy.data.objects.remove(o, do_unlink=True)
    scene.name = 'Aero_FishTank'
for m in list(bpy.data.meshes):
    if m.users == 0: bpy.data.meshes.remove(m)

# Heights (metres above the deck). Shared with FishTankAuthoring.cs: keep them in step.
CEILING = 5.74
PLINTH_TOP = .55
GLASS_BOTTOM, GLASS_TOP = .72, 5.0
WATER_TOP = 4.82
GLASS_T = .025

# Name -> (preview colour, metallic, roughness, emission). Unity bakes these into a palette atlas.
PALETTE = {
    'Tank_Pearl': ((.88, .95, .99, 1), .05, .12, 0), 'Tank_PearlScuff': ((.74, .8, .84, 1), .05, .35, 0),
    'Tank_Azure': ((.02, .33, .74, 1), .3, .1, 0), 'Tank_Chrome': ((.8, .86, .9, 1), 1, .08, 0),
    'Tank_Sand': ((.93, .88, .74, 1), 0, .85, 0), 'Tank_Pebble': ((.92, .97, 1, 1), 0, .3, 0),
    'Tank_AquaPebble': ((.35, .82, .86, 1), 0, .25, 0), 'Tank_Stone': ((.62, .72, .8, 1), 0, .5, 0),
    'Tank_Kelp': ((.07, .5, .36, 1), 0, .4, 0), 'Tank_KelpLight': ((.4, .82, .3, 1), 0, .4, 0),
    'Tank_Bladder': ((.86, .78, .3, 1), 0, .3, 0),
    'Tank_Coral': ((1, .45, .6, 1), 0, .5, 0), 'Tank_CoralViolet': ((.62, .42, .95, 1), 0, .45, 0),
    'Tank_Glow': ((.55, .92, 1, 1), 0, .2, 2.5), 'Tank_Blueprint': ((.55, .85, 1, 1), 0, .3, .6),
    'Tank_Limescale': ((.95, .97, .96, 1), 0, .6, 0),
    'Fish_Orange': ((1, .42, .06, 1), 0, .18, 0), 'Fish_White': ((.97, .98, 1, 1), 0, .15, 0),
    'Fish_Neon': ((.05, .35, 1, 1), .2, .12, 0), 'Fish_Cyan': ((.2, .95, 1, 1), 0, .15, .6),
    'Fish_Yellow': ((1, .83, .08, 1), 0, .18, 0), 'Fish_Lime': ((.55, .95, .2, 1), 0, .18, 0),
    'Fish_Violet': ((.55, .3, .95, 1), 0, .2, 0), 'Fish_Pink': ((1, .55, .75, 1), 0, .2, 0),
    'Fish_Eye': ((.02, .03, .05, 1), 0, .05, 0),
    'Tank_WaterCore': ((.36, .8, .94, 1), 0, .1, 0),
    'Glass': ((.9, .97, 1, .15), 0, .02, 0), 'Water': ((.3, .8, .95, .35), 0, .05, 0),
    'Bubble': ((.95, 1, 1, .4), 0, .02, 0),
}
M = {}
for name, (color, metal, rough, emit) in PALETTE.items():
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name); m.use_nodes = True
    n = next(x for x in m.node_tree.nodes if x.type == 'BSDF_PRINCIPLED')
    n.inputs['Base Color'].default_value = color; n.inputs['Metallic'].default_value = metal
    n.inputs['Roughness'].default_value = rough
    if color[3] < 1:
        n.inputs['Alpha'].default_value = color[3]
        if hasattr(m, 'surface_render_method'): m.surface_render_method = 'BLENDED'
    if emit: n.inputs['Emission Color'].default_value = color; n.inputs['Emission Strength'].default_value = emit
    m.diffuse_color = color
    M[name] = m

P, C, A = 'Tank_Pearl', 'Tank_Chrome', 'Tank_Azure'


# ---------------------------------------------------------------- 2D outlines
def edge_normal(a, b):
    dx, dy = b[0] - a[0], b[1] - a[1]; L = math.hypot(dx, dy) or 1
    return (dy / L, -dx / L)


def outline_normals(pts, closed=True):
    """Mitred outward normals of a counter-clockwise outline, so offsets keep parallel edges parallel."""
    n = len(pts); out = []
    for i in range(n):
        ns = []
        if closed or i > 0: ns.append(edge_normal(pts[i - 1], pts[i]))
        if closed or i < n - 1: ns.append(edge_normal(pts[i], pts[(i + 1) % n]))
        if len(ns) == 2:
            k = 1 + ns[0][0] * ns[1][0] + ns[0][1] * ns[1][1]
            out.append(((ns[0][0] + ns[1][0]) / k, (ns[0][1] + ns[1][1]) / k))
        else: out.append(ns[0])
    return out


def arc_lengths(pts, closed=True):
    s = [0.0]
    for i in range(1, len(pts)): s.append(s[-1] + math.dist(pts[i - 1], pts[i]))
    total = s[-1] + (math.dist(pts[-1], pts[0]) if closed else 0)
    return s, total


def densify(pts, step, closed=True):
    out = []; n = len(pts)
    for i in range(n if closed else n - 1):
        a, b = pts[i], pts[(i + 1) % n]; out.append(a)
        k = int(math.dist(a, b) / step)
        for j in range(1, k): out.append((a[0] + (b[0] - a[0]) * j / k, a[1] + (b[1] - a[1]) * j / k))
    if not closed: out.append(pts[-1])
    return out


def fillet(pts, radius, segments=8):
    """Rounds every corner of a closed polygon with a true circular arc."""
    out = []; n = len(pts)
    for i in range(n):
        v = Vector(pts[i]); a = Vector(pts[i - 1]); b = Vector(pts[(i + 1) % n])
        u = (a - v).normalized(); w = (b - v).normalized()
        cosang = max(-1, min(1, u.dot(w)))
        if cosang < -.97: out.append(pts[i]); continue
        half = math.acos(cosang) / 2
        t = radius / math.tan(half); c = v + (u + w).normalized() * radius / math.sin(half)
        p0, p1 = v + u * t, v + w * t
        a0 = math.atan2(p0.y - c.y, p0.x - c.x); a1 = math.atan2(p1.y - c.y, p1.x - c.x)
        da = (a1 - a0 + math.pi) % (2 * math.pi) - math.pi
        for k in range(segments + 1):
            ang = a0 + da * k / segments
            out.append((c.x + radius * math.cos(ang), c.y + radius * math.sin(ang)))
    return out


def circle(r, segments=64):
    return [(r * math.cos(2 * math.pi * i / segments), r * math.sin(2 * math.pi * i / segments)) for i in range(segments)]


def rounded_rect(length, depth, r, step=.12):
    h, d = length / 2, depth / 2
    return densify(fillet([(h, -d), (h, d), (-h, d), (-h, -d)], r, 10), step)


def rounded_hex(R, r, step=.12):
    return densify(fillet([(R * math.cos(math.pi * k / 3), R * math.sin(math.pi * k / 3)) for k in range(6)], r, 8), step)


def offset(pts, d):
    ns = outline_normals(pts)
    return [(p[0] + n[0] * d, p[1] + n[1] * d) for p, n in zip(pts, ns)]


def at(pts, fraction):
    """Point, outward normal and tangent at a fraction of the outline's length."""
    s, total = arc_lengths(pts); target = (fraction % 1) * total; ns = outline_normals(pts)
    for i in range(len(pts)):
        j = (i + 1) % len(pts)
        seg = (s[j] if j else total) - s[i]
        if s[i] + seg >= target:
            f = (target - s[i]) / seg if seg else 0
            p = Vector((pts[i][0] + (pts[j][0] - pts[i][0]) * f, pts[i][1] + (pts[j][1] - pts[i][1]) * f, 0))
            n = Vector((ns[i][0] * (1 - f) + ns[j][0] * f, ns[i][1] * (1 - f) + ns[j][1] * f, 0)).normalized()
            return p, n, Vector((-n.y, n.x, 0))
    return Vector((*pts[0], 0)), Vector((*ns[0], 0)), Vector((-ns[0][1], ns[0][0], 0))


def front_fraction(pts, angle_deg):
    """Fraction of the outline whose normal points closest to the given direction (degrees, -90 is the front)."""
    a = math.radians(angle_deg); target = (math.cos(a), math.sin(a)); ns = outline_normals(pts); s, total = arc_lengths(pts)
    best = max(range(len(pts)), key=lambda i: ns[i][0] * target[0] + ns[i][1] * target[1])
    return s[best] / total


def inside(pts, x, y, margin):
    wn = False
    for i in range(len(pts)):
        (x1, y1), (x2, y2) = pts[i - 1], pts[i]
        if (y1 > y) != (y2 > y) and x < (x2 - x1) * (y - y1) / (y2 - y1) + x1: wn = not wn
    if not wn: return False
    for i in range(len(pts)):
        a, b = Vector(pts[i - 1]), Vector(pts[i]); p = Vector((x, y))
        ab = b - a; t = max(0, min(1, (p - a).dot(ab) / max(ab.length_squared, 1e-9)))
        if (a + ab * t - p).length < margin: return False
    return True


# ---------------------------------------------------------------- mesh building
class Part:
    """One build-step part: a bmesh with a material slot per palette name."""

    def __init__(self, name):
        self.name, self.bm, self.mats = name, bmesh.new(), []

    def mat(self, m):
        if m not in self.mats: self.mats.append(m)
        return self.mats.index(m)

    def tag(self, verts, m):
        i = self.mat(m)
        for f in {f for v in verts for f in v.link_faces}: f.material_index = i
        return verts

    def face(self, verts, m):
        f = self.bm.faces.new(verts); f.material_index = self.mat(m); return f


def sweep(p, pts, profile, closed=True, flute=None, paint=None, cap_top=None, cap_bottom=None):
    """Sweeps a profile [(offset, z, material of the band above)] along an outline. Tracing the profile
    counter-clockwise in (offset, z) gives outward faces. flute=(period, amplitude, z0, z1) ribs the band."""
    ns = outline_normals(pts, closed); n = len(pts); s, total = arc_lengths(pts, closed)
    ribs = max(3, round(total / flute[0])) if flute else 0
    rows = []
    for d, z, _ in profile:
        row = []
        for i in range(n):
            dd = d
            if flute and flute[2] <= z <= flute[3]: dd += flute[1] * (.5 + .5 * math.cos(2 * math.pi * ribs * s[i] / total))
            row.append(p.bm.verts.new((pts[i][0] + ns[i][0] * dd, pts[i][1] + ns[i][1] * dd, z)))
        rows.append(row)
    for r in range(len(rows) - 1):
        for j in range(n if closed else n - 1):
            jj = (j + 1) % n; m = profile[r][2]
            if paint: m = paint(s[j] / total, (profile[r][1] + profile[r + 1][1]) / 2, m) or m
            p.face((rows[r][j], rows[r][jj], rows[r + 1][jj], rows[r + 1][j]), m)
    caps = []
    if cap_top: caps.append(p.face(rows[-1], cap_top))
    if cap_bottom: caps.append(p.face(list(reversed(rows[0])), cap_bottom))
    if caps: bmesh.ops.triangulate(p.bm, faces=caps, quad_method='BEAUTY', ngon_method='EAR_CLIP')
    return rows


def frame_at(origin, direction):
    q = Vector(direction).normalized().to_track_quat('Z', 'Y')
    return Matrix.Translation(Vector(origin)) @ q.to_matrix().to_4x4()


def sphere(p, center, r, m, scale=(1, 1, 1), u=16, v=10, rot=None):
    mat = Matrix.Translation(Vector(center)) @ (rot or Matrix.Identity(4)) @ Matrix.Diagonal((*scale, 1))
    return p.tag(bmesh.ops.create_uvsphere(p.bm, u_segments=u, v_segments=v, radius=r, matrix=mat)['verts'], m)


def blob(p, center, r, m, squash=.6, seed=0, subdiv=2, rough=.18):
    """A worn, rounded stone: a noisy icosphere, flattened where it rests."""
    vs = bmesh.ops.create_icosphere(p.bm, subdivisions=subdiv, radius=r, matrix=Matrix.Identity(4))['verts']
    for v in vs:
        k = 1 + rough * noise.noise(v.co * (2.2 / r) + Vector((seed * 7.1, seed * 3.3, seed)))
        v.co = Vector((v.co.x * k, v.co.y * k * .9, v.co.z * k * squash)) + Vector(center)
    return p.tag(vs, m)


def cone(p, a, b, r1, r2, m, segments=12, caps=True):
    a, b = Vector(a), Vector(b)
    mat = frame_at((a + b) / 2, b - a)
    return p.tag(bmesh.ops.create_cone(p.bm, cap_ends=caps, cap_tris=False, segments=segments, radius1=r1,
                                       radius2=r2, depth=(b - a).length, matrix=mat)['verts'], m)


def ring(p, center, axis, R, r, m, major=32, minor=8):
    """A torus around an axis."""
    f = frame_at(center, axis); rows = []
    for i in range(major):
        a = 2 * math.pi * i / major; c, s = math.cos(a), math.sin(a)
        rows.append([p.bm.verts.new(f @ Vector(((R + r * math.cos(b)) * c, (R + r * math.cos(b)) * s, r * math.sin(b))))
                     for b in (2 * math.pi * j / minor for j in range(minor))])
    for i in range(major):
        for j in range(minor):
            p.face((rows[i][j], rows[(i + 1) % major][j], rows[(i + 1) % major][(j + 1) % minor], rows[i][(j + 1) % minor]), m)


def tube(p, path, r, m, segments=12, caps=True, taper=None):
    """A tube along a polyline with parallel-transported frames; taper(t) scales the radius."""
    path = [Vector(q) for q in path]; rows = []
    tangent = (path[1] - path[0]).normalized()
    normal = tangent.orthogonal().normalized()
    for i, q in enumerate(path):
        t_new = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]).normalized()
        axis = tangent.cross(t_new)
        if axis.length > 1e-6: normal.rotate(Matrix.Rotation(tangent.angle(t_new), 3, axis.normalized()))
        tangent = t_new; binormal = tangent.cross(normal)
        rr = r * (taper(i / (len(path) - 1)) if taper else 1)
        rows.append([p.bm.verts.new(q + (normal * math.cos(a) + binormal * math.sin(a)) * rr)
                     for a in (2 * math.pi * k / segments for k in range(segments))])
    for i in range(len(rows) - 1):
        for k in range(segments):
            p.face((rows[i][k], rows[i][(k + 1) % segments], rows[i + 1][(k + 1) % segments], rows[i + 1][k]), m)
    if caps:
        p.face(list(reversed(rows[0])), m); p.face(rows[-1], m)


def bolt(p, pos, normal, r=.016, m=C):
    """A hex bolt head on a washer."""
    pos, normal = Vector(pos), Vector(normal).normalized()
    cone(p, pos, pos + normal * r * .25, r * 1.35, r * 1.35, m, segments=12)
    cone(p, pos + normal * r * .2, pos + normal * r * .8, r, r * .92, m, segments=6)


def panel(p, center, tangent, normal, w, h, r, depth, m):
    """A rounded plate standing on a surface: front face, sides."""
    pts = densify(fillet([(w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2), (-w / 2, -h / 2)], r, 5), .05)
    up = Vector((0, 0, 1))
    back = [p.bm.verts.new(center + tangent * u + up * v) for u, v in pts]
    front = [p.bm.verts.new(center + tangent * u + up * v + normal * depth) for u, v in pts]
    n = len(pts)
    for i in range(n):
        j = (i + 1) % n
        p.face((back[i], back[j], front[j], front[i]), m)
    f = p.face(list(reversed(front)) if tangent.cross(up).dot(normal) < 0 else front, m)
    bmesh.ops.triangulate(p.bm, faces=[f], quad_method='BEAUTY', ngon_method='EAR_CLIP')


def ribbon(p, spine, widths, sides, m, thickness=.004, ruffle=0.0):
    """A two-sided leaf along a spine; sides[i] is the across-leaf direction at each spine point."""
    front, back = [], []
    for i, (q, w, sd) in enumerate(zip(spine, widths, sides)):
        q = Vector(q); sd = Vector(sd).normalized()
        nrm = sd.cross((Vector(spine[min(i + 1, len(spine) - 1)]) - Vector(spine[max(i - 1, 0)])).normalized())
        nrm = nrm.normalized() if nrm.length > 1e-6 else Vector((0, 1, 0))
        wave = nrm * ruffle * math.sin(i * 2.1) * w
        l, rgt = q - sd * w / 2 + wave, q + sd * w / 2 + wave
        front.append((p.bm.verts.new(l + nrm * thickness / 2), p.bm.verts.new(q + nrm * thickness), p.bm.verts.new(rgt + nrm * thickness / 2)))
        back.append((p.bm.verts.new(l - nrm * thickness / 2), p.bm.verts.new(q - nrm * thickness), p.bm.verts.new(rgt - nrm * thickness / 2)))
    for i in range(len(spine) - 1):
        for k in range(2):
            p.face((front[i][k], front[i][k + 1], front[i + 1][k + 1], front[i + 1][k]), m)
            p.face((back[i][k + 1], back[i][k], back[i + 1][k], back[i + 1][k + 1]), m)


def finish(p, bend=None, sharp_deg=40, mirror=True, recalc=False):
    """Bends arc shapes around the tower centre, turns the tank to face Unity's +Z, marks hard edges and makes
    the object. Tanks are modelled with their front at -Y; the FBX export carries Blender's +Y to Unity's +Z, so
    tank parts are mirrored across Y to put the front (hatch, pipe, plaque) at +Y and the arc's centre at -Y."""
    bm = p.bm
    if bend:
        for v in bm.verts:
            x, y, z = v.co; rho = bend - y; th = x / bend
            v.co = Vector((rho * math.sin(th), bend - rho * math.cos(th), z))
    if mirror:
        for v in bm.verts: v.co.y = -v.co.y
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    if recalc:
        # Closed pieces (fish bodies, eyes, fin shells): point every face outward, island by island.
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


# ---------------------------------------------------------------- shared profiles
def plinth_profile():
    """Chrome toe, a bead, a cove into the fluted pearl body, the azure enamel band and a lip under the collar."""
    return [(0, 0, C), (.03, 0, C), (.04, .025, C), (.035, .06, C), (.018, .078, P), (.022, .092, P), (.016, .108, P),
            (0, .12, P), (-.02, .14, P), (-.035, .17, P), (-.04, .2, P), (-.04, .42, P), (-.034, .437, A),
            (-.024, .452, A), (-.02, .47, A), (-.024, .488, A), (-.034, .5, P), (-.03, .515, P), (-.012, .53, P),
            (.004, .54, P), (.004, PLINTH_TOP, P), (-.35, PLINTH_TOP, P)]


def base_collar_profile():
    """Relative to the glass: steps from the plinth lip up to the glass in a bolted chrome ledge."""
    return [(.17, PLINTH_TOP - .01, C), (.175, .57, C), (.175, .6, C), (.185, .615, C), (.175, .63, C), (.14, .648, C),
            (.12, .66, C), (.09, .675, C), (.06, .695, C), (.03, .712, C), (0, .722, C), (-.002, .73, C)]


def top_collar_and_crown_profile():
    """Relative to the glass: the top collar, the pearl crown hood with its neck, the azure band and the chrome
    flange bolted to the deck above."""
    return [(-.002, GLASS_TOP - .008, C), (0, GLASS_TOP, C), (.06, 5.02, C), (.12, 5.045, C), (.165, 5.075, C),
            (.175, 5.095, C), (.165, 5.115, C), (.14, 5.15, P), (.13, 5.19, P), (.1, 5.23, P), (.055, 5.27, P),
            (.03, 5.31, P), (.025, 5.36, P), (.035, 5.41, P), (.075, 5.46, P), (.13, 5.5, P), (.17, 5.535, A),
            (.19, 5.56, A), (.195, 5.585, C), (.23, 5.605, C), (.255, 5.63, C), (.26, 5.66, C), (.26, 5.715, C),
            (.245, CEILING, C), (-.3, CEILING, C)]


GASKET_BASE = [(0, .728, A), (.016, .736, A), (.02, .75, A), (.016, .764, A), (0, .772, A)]
GASKET_TOP = [(0, GLASS_TOP - .045, A), (.016, GLASS_TOP - .037, A), (.02, GLASS_TOP - .024, A),
              (.016, GLASS_TOP - .012, A), (0, GLASS_TOP - .004, A)]


# ---------------------------------------------------------------- shared step builders
def blueprint(glass_pts, plinth_pts, threads):
    p = Part('S0_Blueprint')
    sweep(p, offset(plinth_pts, .03), [(0, .004, 'Tank_Blueprint'), (.05, .004, 'Tank_Blueprint'),
                                       (.05, .02, 'Tank_Blueprint'), (0, .02, 'Tank_Blueprint'), (0, .004, 'Tank_Blueprint')])
    for k in range(5):  # surveyor's ticks, odd count
        q, n, _ = at(plinth_pts, k / 5 + .1)
        cone(p, q + n * .03, q + n * .03 + Vector((0, 0, .07)), .03, .004, 'Tank_Blueprint', segments=8)
    for k in range(threads):  # plumb threads to the ceiling: the tank will stand floor to ceiling
        q, n, _ = at(glass_pts, k / threads + .05)
        cone(p, q, q + Vector((0, 0, CEILING)), .006, .006, 'Tank_Blueprint', segments=6, caps=False)
        sphere(p, q + Vector((0, 0, CEILING - .06)), .03, 'Tank_Blueprint', u=8, v=6)
    return p


def plinth(plinth_pts, hatch_angle, pipe_angle, fluted=True):
    p = Part('S1_Plinth')
    hatch_t = front_fraction(plinth_pts, hatch_angle)

    def scuff(f, z, m):
        # Feet wear the toe and cove below the service hatch, where the keepers stand.
        d = min(abs(f - hatch_t), 1 - abs(f - hatch_t))
        return 'Tank_PearlScuff' if m == P and z < .19 and d < .035 else None

    # Long arc walls keep a plain body: flutes over 40 m of plinth would cost more than they read.
    if fluted: sweep(p, densify(plinth_pts, .025), plinth_profile(), flute=(.11, .012, .2, .42), paint=scuff)
    else: sweep(p, plinth_pts, plinth_profile(), paint=scuff)
    # Service hatch on the front: a raised pearl door in a chrome frame, hinged left, with the bubble-trio emblem.
    q, n, t = at(plinth_pts, hatch_t)
    c = q + n * -.03 + Vector((0, 0, .31))
    panel(p, c, t, n, .42, .19, .05, .022, C)
    panel(p, c + n * .006, t, n, .38, .155, .035, .03, P)
    for dz in (-.045, .045):
        cone(p, c + t * -.2 + n * .03 + Vector((0, 0, dz - .02)), c + t * -.2 + n * .03 + Vector((0, 0, dz + .02)), .011, .011, C, segments=10)
    sphere(p, c + t * .16 + n * .04, .013, C, u=10, v=6)
    for (du, dz, r) in ((-.05, -.01, .03), (.0, .025, .021), (.035, -.02, .014)):
        sphere(p, c + t * du + n * .036 + Vector((0, 0, dz)), r, A, scale=(1, 1, 1), u=14, v=8,
               rot=None)
    # Feed pipe from the river below the deck: a bolted deck flange, a valve with an odd-spoked wheel, a union and
    # an elbow into the plinth beside a wall flange.
    q, n, t = at(plinth_pts, front_fraction(plinth_pts, pipe_angle))
    base = q + n * .3
    cone(p, base, base + Vector((0, 0, .03)), .11, .1, C, segments=20)
    for k in range(5):
        a = 2 * math.pi * k / 5
        bolt(p, base + Vector((math.cos(a) * .078, math.sin(a) * .078, .03)), (0, 0, 1), r=.012)
    path = [base + Vector((0, 0, .02)), base + Vector((0, 0, .21))]
    for k in range(1, 7):
        a = math.pi / 2 * k / 6
        path.append(base + n * (-.1 + .1 * math.cos(a)) + Vector((0, 0, .21 + .1 * math.sin(a))))
    path.append(q + n * -.04 + Vector((0, 0, .31)))
    tube(p, path, .038, C, segments=14)
    for z in (.06, .19):
        cone(p, base + Vector((0, 0, z - .012)), base + Vector((0, 0, z + .012)), .05, .05, C, segments=6)
    sphere(p, base + Vector((0, 0, .125)), .062, A, scale=(1, 1, 1.15), u=16, v=10)
    hub = base + n * .085 + Vector((0, 0, .125))
    cone(p, base + Vector((0, 0, .125)), hub, .018, .015, C, segments=10)
    ring(p, hub, n, .058, .009, A, major=24, minor=6)
    for k in range(5):
        a = 2 * math.pi * k / 5 + .3; d = t * math.cos(a) + Vector((0, 0, math.sin(a)))
        cone(p, hub, hub + d * .056, .006, .006, C, segments=6, caps=False)
    sphere(p, hub + n * .01, .018, C, u=10, v=6)
    wall = q + n * -.03 + Vector((0, 0, .31))
    cone(p, wall, wall + n * .02, .075, .07, C, segments=20)
    for k in range(5):
        a = 2 * math.pi * k / 5 + .6
        bolt(p, wall + n * .02 + (t * math.cos(a) + Vector((0, 0, math.sin(a)))) * .056, n, r=.009)
    return p


def bolts_on(p, pts, d, z, spacing, outward_up=.4, r=.014, phase=0.0):
    """Bolts evenly around an outline, always an odd count."""
    count = 2 * max(1, round(arc_lengths(pts)[1] / spacing / 2)) + 1
    for k in range(count):
        q, n, _ = at(pts, (k + phase) / count)
        bolt(p, q + n * d + Vector((0, 0, z)), n + Vector((0, 0, outward_up)), r=r)


def lamp_and_fittings(glass_pts, crown_pts, plaque_angle, lens_count):
    p = Part('S5_Fittings')
    inner = offset(glass_pts, -GLASS_T - .005)
    # The lamp plate under the crown: pearl with a glowing ring that lights the water from above.
    sweep(p, inner, [(-.04, GLASS_TOP - .02, P), (0, GLASS_TOP - .006, P)], cap_bottom=P)
    sweep(p, inner, [(-.2, GLASS_TOP - .024, 'Tank_Glow'), (-.07, GLASS_TOP - .024, 'Tank_Glow')])
    # Limescale where the water meets the glass.
    sweep(p, offset(glass_pts, -GLASS_T - .0015), [(0, WATER_TOP - .018, 'Tank_Limescale'), (0, WATER_TOP + .02, 'Tank_Limescale')])
    # Lamp lenses around the crown hood, odd count.
    for k in range(lens_count):
        q, n, _ = at(crown_pts, (k + .5) / lens_count)
        sphere(p, q + n * .105 + Vector((0, 0, 5.47)), .035, 'Tank_Glow', scale=(1, 1, 1), u=12, v=8)
        ring(p, q + n * .1 + Vector((0, 0, 5.47)), n + Vector((0, 0, .7)), .036, .008, C, major=16, minor=6)
    # The name plaque on the top collar's front.
    q, n, t = at(glass_pts, front_fraction(glass_pts, plaque_angle))
    c = q + n * .17 + Vector((0, 0, 5.095))
    panel(p, c, t, n, .34, .075, .03, .012, C)
    panel(p, c + n * .004, t, n, .31, .052, .022, .014, A)
    for du in (-.11, 0, .11):
        sphere(p, c + t * du + n * .02, .009 if du else .013, P, u=10, v=6)
    return p


def aquascape(floor_pts, sand_z, kelp, stones, rng, water_top=WATER_TOP, kelp_max=None, bottom=None, bottom_scale=1.0):
    """Sand bank, stones in odd clusters, a kelp forest with gas floats, coral, the sunken tower and the airstone."""
    p = Part('S3_Aquascape')
    cx = sum(q[0] for q in floor_pts) / len(floor_pts); cy = sum(q[1] for q in floor_pts) / len(floor_pts)

    def sand_height(x, y, s):
        return sand_z + .04 + .16 * (1 - s) ** .7 + .03 * noise.noise(Vector((x * 1.7, y * 1.7, 3.1)))

    rings = [(bottom_scale, sand_z - .06 if bottom is None else bottom)] + [(s, None) for s in (1.0, .9, .74, .56, .38, .2)]
    profile_rows = []
    for k, (s, z) in enumerate(rings):
        pts = [(cx + (q[0] - cx) * s, cy + (q[1] - cy) * s) for q in floor_pts]
        profile_rows.append([p.bm.verts.new((x, y, z if z is not None else sand_height(x, y, s))) for x, y in pts])
    n = len(floor_pts)
    for r in range(len(profile_rows) - 1):
        for j in range(n):
            p.face((profile_rows[r][j], profile_rows[r][(j + 1) % n], profile_rows[r + 1][(j + 1) % n], profile_rows[r + 1][j]), 'Tank_Sand')
    cap = p.face(profile_rows[-1], 'Tank_Sand')
    bmesh.ops.triangulate(p.bm, faces=[cap], quad_method='BEAUTY', ngon_method='EAR_CLIP')

    def spot(margin):
        for _ in range(400):
            x = rng.uniform(min(q[0] for q in floor_pts), max(q[0] for q in floor_pts))
            y = rng.uniform(min(q[1] for q in floor_pts), max(q[1] for q in floor_pts))
            if inside(floor_pts, x, y, margin):
                s = max(abs(x - cx), abs(y - cy)) / max(1e-3, max(math.hypot(q[0] - cx, q[1] - cy) for q in floor_pts))
                return x, y, sand_height(x, y, min(1, s * 1.1)) - .02
        return cx, cy, sand_z

    # Stones: odd clusters, sizes graded largest to smallest.
    for c in range(stones):
        x, y, z = spot(.3)
        for k, r in enumerate((.17, .11, .07, .05, .035)[: 3 + 2 * (c % 2)]):
            a = rng.uniform(0, 6.3); d = (.0 if k == 0 else .14 + .05 * k)
            mat = 'Tank_Stone' if k % 2 == 0 else ('Tank_AquaPebble' if k == 3 else 'Tank_Pebble')
            blob(p, (x + math.cos(a) * d, y + math.sin(a) * d, z + r * .35), r, mat, seed=c * 10 + k)
    # Kelp: a stipe with gas-filled floats, each holding a ruffled blade, ending in a long top blade.
    top = (kelp_max or water_top - .3)
    for k in range(kelp):
        x, y, z = spot(.28)
        height = rng.uniform(.6, 1.0) * (top - z)
        lean = Vector((rng.uniform(-.25, .25), rng.uniform(-.2, .2), 0)); phase = rng.uniform(0, 6)
        spine = []
        steps = max(8, int(height / .12))
        for i in range(steps + 1):
            t = i / steps
            sway = Vector((math.sin(t * 3 + phase) * .06, math.cos(t * 2.3 + phase) * .05, 0))
            q = Vector((x, y, z + height * t)) + lean * t * t + sway * t
            # Keep the frond inside the glass.
            if spine and not inside(floor_pts, q.x, q.y, .12): q.x, q.y = spine[-1].x, spine[-1].y
            spine.append(q)
        tube(p, spine, .014, 'Tank_Kelp', segments=6, taper=lambda t: 1 - .55 * t)
        for i in range(2, len(spine) - 2, 2):
            q = spine[i]; side = 1 if (i // 2) % 2 else -1
            a = phase + i * 2.4
            d = Vector((math.cos(a), math.sin(a), 0))
            sphere(p, q + d * .03, .026, 'Tank_Bladder', scale=(1, 1, 1.25), u=10, v=6)
            L = rng.uniform(.38, .62); blade = []; widths = []; sides = []
            for b in range(7):
                u = b / 6
                blade.append(q + d * (.05 + L * u * .55) + Vector((0, 0, L * u * .85 + .02)))
                widths.append(.11 * math.sin(math.pi * (.15 + .85 * u)) + .012)
                sides.append(Vector((-d.y, d.x, 0)))
            ribbon(p, blade, widths, sides, 'Tank_KelpLight' if side > 0 else 'Tank_Kelp', ruffle=.25)
        q = spine[-1]; d = (spine[-1] - spine[-3]).normalized()
        blade = [q + d * .45 * (b / 7) + Vector((math.sin(b * .8 + phase) * .03, 0, 0)) for b in range(8)]
        ribbon(p, blade, [.09 * math.sin(math.pi * (.1 + .9 * b / 7)) + .01 for b in range(8)],
               [Vector((1, 0, 0))] * 8, 'Tank_KelpLight', ruffle=.3)
    # Branching coral and a brain coral.
    x, y, z = spot(.3)
    mat = rng.choice(['Tank_Coral', 'Tank_CoralViolet'])
    blob(p, (x, y, z + .03), .08, mat, squash=.6, seed=91)
    for b in range(7):
        a = b * 2.4 + rng.uniform(-.2, .2); h = rng.uniform(.18, .34)
        mid = Vector((x + math.cos(a) * h * .18, y + math.sin(a) * h * .18, z + h * .55))
        tip = Vector((x + math.cos(a) * h * .42, y + math.sin(a) * h * .42, z + h))
        tube(p, [Vector((x, y, z + .03)), mid, tip], .024, mat, segments=8, taper=lambda t: 1 - .45 * t)
        sphere(p, tip, .026, mat, u=10, v=6)
    x, y, z = spot(.3)
    vs = blob(p, (x, y, z + .05), .13, 'Tank_CoralViolet' if mat == 'Tank_Coral' else 'Tank_Coral', squash=.7, seed=33, subdiv=3, rough=.05)
    for v in vs:  # brain grooves
        g = math.sin(v.co.x * 60 + math.sin(v.co.y * 40) * 2)
        v.co.z += .006 * g
    # The sunken tower: a small stepped ziggurat, half buried and tilted, the keepers' joke about the tower above.
    x, y, z = spot(.32)
    tilt = Matrix.Rotation(.18, 4, Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), 0)).normalized())
    o = Vector((x, y, z - .05))
    for k, (w, hgt) in enumerate(((.24, .07), (.18, .07), (.12, .07), (.07, .06))):
        sq = fillet([(w / 2, -w / 2), (w / 2, w / 2), (-w / 2, w / 2), (-w / 2, -w / 2)], .02, 3)
        z0 = k * .07
        rows = []
        for zz, inset in ((z0, 0), (z0 + hgt - .012, 0), (z0 + hgt, -.012)):
            rows.append([p.bm.verts.new(o + tilt @ Vector((qq[0] + nn[0] * inset, qq[1] + nn[1] * inset, zz)))
                         for qq, nn in zip(sq, outline_normals(sq))])
        for r in range(2):
            for j in range(len(sq)):
                p.face((rows[r][j], rows[r][(j + 1) % len(sq)], rows[r + 1][(j + 1) % len(sq)], rows[r + 1][j]), 'Tank_Pebble')
        p.face(rows[-1], 'Tank_Pebble')
    # The airstone (the only azure in the aquascape: Unity starts the bubble column here).
    x, y, z = spot(.25)
    cone(p, (x, y, z - .02), (x, y, z + .035), .05, .045, A, segments=16)
    ring(p, (x, y, z + .02), (0, 0, 1), .05, .008, C, major=20, minor=6)
    return p


def glass_and_water(glass_pts, flute=None):
    g = Part('Glass')
    sweep(g, glass_pts, [(0, GLASS_BOTTOM, 'Glass'), (0, GLASS_TOP, 'Glass'), (-GLASS_T, GLASS_TOP, 'Glass'),
                         (-GLASS_T, GLASS_BOTTOM, 'Glass'), (0, GLASS_BOTTOM, 'Glass')], flute=flute)
    w = Part('Water')
    sweep(w, offset(glass_pts, -GLASS_T - .003), [(0, GLASS_BOTTOM + .02, 'Water'), (0, WATER_TOP, 'Water')], cap_top='Water')
    # Far away the tank is drawn as an opaque column of water: a light stand-in for glass, water and aquascape.
    core = Part('WaterCore')
    coarse = glass_pts[::max(1, len(glass_pts) // 40)]
    sweep(core, offset(coarse, -.004), [(0, GLASS_BOTTOM, 'Tank_WaterCore'), (0, GLASS_TOP, 'Tank_WaterCore')])
    return g, w, core


def posts(p, frames, kind='round'):
    for q, n, t in frames:
        c = q + n * .025
        if kind == 'round':
            cone(p, c + Vector((0, 0, GLASS_BOTTOM)), c + Vector((0, 0, GLASS_TOP)), .028, .028, C, segments=12, caps=False)
        else:  # mullion: a flat chrome bar with a bead
            panel_bar(p, c, t, n)
        for z in (GLASS_BOTTOM + .09, (GLASS_BOTTOM + GLASS_TOP) / 2, GLASS_TOP - .09):
            ring(p, c + Vector((0, 0, z)), (0, 0, 1), .032, .01, C, major=14, minor=6)


def panel_bar(p, c, t, n):
    prof = fillet([(.035, -.012), (.035, .03), (-.035, .03), (-.035, -.012)], .01, 3)
    rows = []
    for z in (GLASS_BOTTOM, GLASS_TOP):
        rows.append([p.bm.verts.new(c + t * u + n * v + Vector((0, 0, z))) for u, v in prof])
    k = len(prof)
    for j in range(k):
        p.face((rows[0][j], rows[0][(j + 1) % k], rows[1][(j + 1) % k], rows[1][j]), C)


# ---------------------------------------------------------------- the six shapes
def build_prism_tank(name, glass_pts, flute=None, post_frames=(), post_kind='round', hatch=-115, pipe=-20,
                     kelp=7, stones=3, lenses=7, bend=None, seed=1, fluted_plinth=True, collider=False):
    rng = random.Random(seed)
    plinth_pts = offset(glass_pts, .17)
    parts = [blueprint(glass_pts, plinth_pts, 3), plinth(plinth_pts, hatch, pipe, fluted_plinth)]
    f = Part('S2_Frame')
    sweep(f, glass_pts, base_collar_profile())
    bolts_on(f, glass_pts, .105, .668, .42, phase=.5)
    posts(f, post_frames, post_kind)
    sweep(f, glass_pts, top_collar_and_crown_profile())
    bolts_on(f, glass_pts, .255, 5.615, .5, outward_up=-1.2, r=.013, phase=.25)
    parts.append(f)
    parts.append(aquascape(offset(glass_pts, -GLASS_T - .004), GLASS_BOTTOM + .02, kelp, stones, rng))
    gk = Part('S4_Gaskets')
    sweep(gk, glass_pts, GASKET_BASE); sweep(gk, glass_pts, GASKET_TOP)
    parts.append(gk)
    parts.append(lamp_and_fittings(glass_pts, glass_pts, -90, lenses))
    g, w, core = glass_and_water(glass_pts, flute)
    extra = [g, w, core]
    if collider:
        # A curved wall needs a curved collider: the plinth's outline, floor to ceiling, closed top and bottom.
        hull = Part('Collider')
        sweep(hull, offset(plinth_pts, .03)[::2], [(0, 0, P), (0, CEILING, P)], cap_top=P, cap_bottom=P)
        extra.append(hull)
    return [finish(x, bend) for x in parts + extra]


def build_bubble_stack(name, seed=5):
    """Three glass globes stacked in collared necks, tied by three chrome rods: sealed pressure globes."""
    rng = random.Random(seed)
    R = .78; centers = (1.52, 3.0, 4.48)
    neck = [(centers[i] + centers[i + 1]) / 2 for i in range(2)]
    neck_r = math.sqrt(R * R - ((centers[1] - centers[0]) / 2) ** 2)
    bottom_z, top_z = centers[0] - R, centers[-1] + R
    plinth_pts = circle(.98, 120)
    parts = [blueprint(circle(R, 48), plinth_pts, 3), plinth(plinth_pts, -115, -25)]

    def globe_profile(r_off, mat):
        rows = []
        for i, c in enumerate(centers):
            lo = -R if i == 0 else -(c - neck[i - 1]); hi = R if i == 2 else neck[i] - c
            a0 = math.asin(max(-1, lo / R)); a1 = math.asin(min(1, hi / R))
            for k in range(25):
                a = a0 + (a1 - a0) * k / 24
                if i and k == 0: continue
                rr = max(.004, (R + r_off) * math.cos(a)); rows.append((rr, c + (R + r_off) * math.sin(a)))
        return [(rr - 1, z, mat) for rr, z in rows]

    unit = circle(1, 48)
    f = Part('S2_Frame')
    cup_r = math.sqrt(R * R - (GLASS_BOTTOM + .12 - bottom_z) ** 2)
    # Base cup: a chrome dish rising from the plinth to cradle the lowest globe.
    sweep(f, circle(cup_r, 64), [(.2, PLINTH_TOP - .01, C), (.215, .57, C), (.215, .6, C), (.17, .63, C), (.1, .68, C),
                                 (.05, .74, C), (.015, .8, C), (0, GLASS_BOTTOM + .12, C), (-.01, GLASS_BOTTOM + .13, C)])
    bolts_on(f, circle(cup_r, 64), .19, .62, .4, outward_up=1.2, r=.013, phase=.5)
    for z in neck:  # neck collars with three lugs out to the tie rods
        sweep(f, circle(neck_r, 40), [(0, z - .09, C), (.05, z - .075, C), (.08, z - .03, C), (.09, z, C), (.08, z + .03, C),
                                       (.05, z + .075, C), (0, z + .09, C)])
        bolts_on(f, circle(neck_r, 40), .085, z, .3, outward_up=0, r=.011)
    top_r = math.sqrt(R * R - (top_z - .12 - centers[-1]) ** 2)
    sweep(f, circle(top_r, 48), [(-.01, top_z - .13, C), (0, top_z - .12, C), (.1, top_z - .07, C), (.2, top_z - .02, C),
                                 (.24, top_z + .01, C), (.2, top_z + .04, P), (.12, top_z + .08, P), (.08, top_z + .14, P),
                                 (.08, 5.5, P), (.14, 5.54, A), (.18, 5.57, A), (.19, 5.59, C), (.3, 5.62, C), (.34, 5.66, C),
                                 (.34, 5.715, C), (.32, CEILING, C), (-.3, CEILING, C)])
    bolts_on(f, circle(top_r, 48), .335, 5.64, .5, outward_up=-1.2, r=.013)
    for k in range(3):  # tie rods, odd count, with lugs at each neck
        a = 2 * math.pi * k / 3 + math.pi / 6; d = Vector((math.cos(a), math.sin(a), 0))
        rod = d * .9
        cone(f, rod + Vector((0, 0, .59)), rod + Vector((0, 0, top_z + .02)), .022, .022, C, segments=10, caps=False)
        sphere(f, rod + Vector((0, 0, top_z + .03)), .03, C, u=10, v=6)
        cone(f, rod + Vector((0, 0, .58)), rod + Vector((0, 0, .66)), .045, .032, C, segments=12)
        for z, r0 in [(z, neck_r + .07) for z in neck] + [(top_z - .02, top_r + .1)]:
            cone(f, d * r0 + Vector((0, 0, z)), rod + Vector((0, 0, z)), .016, .016, C, segments=8, caps=False)
            ring(f, rod + Vector((0, 0, z)), (0, 0, 1), .028, .009, C, major=12, minor=6)
    parts.append(f)
    sand_r = math.sqrt(R * R - (GLASS_BOTTOM + .22 - centers[0]) ** 2) - .03
    parts.append(aquascape(circle(sand_r, 40), GLASS_BOTTOM + .2, 3, 1, rng, water_top=top_z, kelp_max=neck[0] - .25,
                           bottom=bottom_z + .06, bottom_scale=.55))
    gk = Part('S4_Gaskets')
    for z, r in [(GLASS_BOTTOM + .12, cup_r), (top_z - .12, top_r)] + [(z, neck_r) for z in neck]:
        ring(gk, (0, 0, z), (0, 0, 1), r + .004, .016, A, major=36, minor=8)
    parts.append(gk)
    fit = Part('S5_Fittings')
    for k in range(5):  # crown lenses
        a = 2 * math.pi * (k + .5) / 5; d = Vector((math.cos(a), math.sin(a), 0))
        sphere(fit, d * (top_r + .1) + Vector((0, 0, 5.42)), .032, 'Tank_Glow', u=12, v=8)
        ring(fit, d * (top_r + .095) + Vector((0, 0, 5.42)), d, .033, .007, C, major=14, minor=6)
    sweep(fit, circle(top_r - .03, 40), [(-.2, top_z - .1, 'Tank_Glow'), (-.05, top_z - .1, 'Tank_Glow')])
    c = Vector((0, -cup_r - .205, .585))
    panel(fit, c, Vector((1, 0, 0)), Vector((0, -1, 0)), .3, .07, .03, .012, C)
    panel(fit, c + Vector((0, -.004, 0)), Vector((1, 0, 0)), Vector((0, -1, 0)), .27, .048, .02, .014, A)
    parts.append(fit)
    g = Part('Glass')
    sweep(g, unit, globe_profile(0, 'Glass') + list(reversed(globe_profile(-GLASS_T, 'Glass'))))
    w = Part('Water')
    sweep(w, unit, globe_profile(-GLASS_T - .004, 'Water'))
    core = Part('WaterCore')
    sweep(core, circle(1, 16), globe_profile(-.002, 'Tank_WaterCore')[::4])
    return [finish(x) for x in parts + [g, w, core]]


# Arc walls: (glass length, radius of curvature). Shared with TowerGenerator: keep them in step.
ARC_INNER, ARC_OUTER, ARC_DEPTH = (14.0, 32.0), (20.0, 63.5), 3.0

SHAPES = {
    # A fluted round column, like the glowing acrylic lamp of the references.
    'Column': lambda: build_prism_tank('Column', circle(1.25, 300), flute=(.13, .022, GLASS_BOTTOM, GLASS_TOP),
                                       hatch=-110, pipe=-15, kelp=7, stones=3, lenses=7, seed=11),
    # A hexagon with chrome posts at its six seams.
    'Hex': lambda: build_prism_tank('Hex', rounded_hex(1.5, .1, step=.1),
                                    post_frames=[at(rounded_hex(1.5, .1, step=.1), front_fraction(rounded_hex(1.5, .1, step=.1), 60 * k)) for k in range(6)],
                                    hatch=-90, pipe=-30,
                                    kelp=9, stones=3, lenses=9, seed=23),
    'BubbleStack': lambda: build_bubble_stack('BubbleStack'),
    # Long, deep curved walls of water that follow the rings between the river channels, in bays between
    # chrome mullions. They do most of the work of filling the deck.
    'ArcInner': lambda: build_prism_tank('ArcInner', rounded_rect(ARC_INNER[0], ARC_DEPTH, .5, step=.2),
                                         hatch=-100, pipe=-10, kelp=21, stones=7, lenses=21, bend=ARC_INNER[1],
                                         seed=37, fluted_plinth=False, collider=True),
    'ArcOuter': lambda: build_prism_tank('ArcOuter', rounded_rect(ARC_OUTER[0], ARC_DEPTH, .5, step=.2),
                                         hatch=-100, pipe=-10, kelp=29, stones=9, lenses=29, bend=ARC_OUTER[1],
                                         seed=41, fluted_plinth=False, collider=True),
    # A tall stadium with four posts where the straight glass meets the rounded ends.
    'Stadium': lambda: build_prism_tank('Stadium', rounded_rect(4.6, 1.5, .73, step=.1), hatch=-100, pipe=-8,
                                        post_frames=[(Vector((sx * 1.57, sy * .75, 0)), Vector((0, sy, 0)), Vector((-sy, 0, 0)))
                                                     for sx in (-1, 1) for sy in (-1, 1)],
                                        kelp=11, stones=5, lenses=9, seed=53),
}


def add_mullions(name, objs, length, bend):
    """Arc tanks: flat chrome mullions front and back split the long glass into bays of about 3.4 m."""
    p = Part('S2_Mullions')
    bays = max(3, round(length / 3.4))
    for k in range(1, bays):
        x = -length / 2 + length * k / bays
        for side in (-1, 1):
            c = Vector((x, side * (ARC_DEPTH / 2 + .025), 0))
            t = Vector((1, 0, 0)); n = Vector((0, side, 0))
            panel_bar(p, c, t, n)
            for z in (GLASS_BOTTOM + .09, (GLASS_BOTTOM + GLASS_TOP) / 2, GLASS_TOP - .09):
                ring(p, c + Vector((0, 0, z)), (0, 0, 1), .045, .01, C, major=14, minor=6)
    return finish(p, bend)


# ---------------------------------------------------------------- fish
def loft_fish(p, L, H, W, paint, hump=0.0, belly=0.0, nu=36, nv=24):
    """A smooth fish body lofted from elliptical sections: x from the tail root (-L/2) to the nose (+L/2)."""
    rows = []
    for i in range(nu):
        t = i / nu; u = .1 + .9 * t ** 1.25
        env = math.sin(math.pi * u) ** .6
        row = []
        for j in range(nv):
            phi = 2 * math.pi * j / nv; c, s = math.cos(phi), math.sin(phi)
            z = H / 2 * env * s * (1 + (hump if s > 0 else belly) * math.sin(math.pi * min(1, t * 1.15)))
            row.append(p.bm.verts.new((-L / 2 + L * t, W / 2 * env * c, z + H * .03 * math.sin(math.pi * t))))
        rows.append(row)
    nose = p.bm.verts.new((L / 2, 0, 0)); root = p.bm.verts.new((-L / 2 - .005, 0, 0))
    for i in range(nu - 1):
        for j in range(nv):
            jj = (j + 1) % nv
            m = paint((i + .5) / nu, math.sin(2 * math.pi * (j + .5) / nv))
            p.face((rows[i][j], rows[i + 1][j], rows[i + 1][jj], rows[i][jj]), m)
    for j in range(nv):
        jj = (j + 1) % nv
        p.face((rows[-1][j], nose, rows[-1][jj]), paint(1, 0))
        p.face((rows[0][jj], root, rows[0][j]), paint(0, 0))

    def surface(t, phi):
        u = .1 + .9 * t ** 1.25; env = math.sin(math.pi * u) ** .6
        return Vector((-L / 2 + L * t, W / 2 * env * math.cos(phi), H / 2 * env * math.sin(phi)))
    return surface


def fin(p, root, tip_fn, m, rays=7, thickness=.003, ridge=.0016, plane_normal=(0, 1, 0)):
    """A rayed fin: rays run from the root points to the edge; alternate rays stand proud so the fin reads as made."""
    nrm = Vector(plane_normal).normalized(); front, back = [], []
    for k in range(rays):
        u = k / (rays - 1); r0 = Vector(root(u)); r1 = Vector(tip_fn(u))
        col_f, col_b = [], []
        for s in range(4):
            q = r0.lerp(r1, s / 3); lift = ridge * (1 if k % 2 else -.3) * (s / 3)
            col_f.append(p.bm.verts.new(q + nrm * (thickness / 2 + lift)))
            col_b.append(p.bm.verts.new(q - nrm * (thickness / 2 + lift)))
        front.append(col_f); back.append(col_b)
    for k in range(rays - 1):
        for s in range(3):
            p.face((front[k][s], front[k][s + 1], front[k + 1][s + 1], front[k + 1][s]), m)
            p.face((back[k][s], back[k + 1][s], back[k + 1][s + 1], back[k][s + 1]), m)
    for k in range(rays - 1):  # seal the outer edge
        p.face((front[k][3], front[k + 1][3], back[k + 1][3], back[k][3]), m)


def eyes(p, surface, t, phi, r):
    for side in (-1, 1):
        q = surface(t, phi * side if side > 0 else math.pi - phi)
        q = Vector((q.x, abs(q.y) * side, q.z)); out = Vector((0, side, 0))
        sphere(p, q, r, 'Fish_White', u=14, v=8)
        sphere(p, q + out * r * .55 + Vector((r * .2, 0, 0)), r * .62, 'Fish_Eye', u=12, v=8)
        sphere(p, q + out * r * 1.05 + Vector((r * .35, 0, r * .3)), r * .16, 'Fish_White', u=8, v=6)


def species(objs, k, L, H, W, paint, tail_mat, fins, tail_span=1.0, fork=.45, hump=0.0, belly=0.0):
    p = Part(f'Fish{k}_Body')
    surface = loft_fish(p, L, H, W, paint, hump, belly)
    eyes(p, surface, .83, .35, L * .045)
    fins(p, L, H, W)
    # Pectoral fins, angled back from behind the gills.
    for side in (-1, 1):
        base = Vector((L * .18, side * W * .42, -H * .08))
        fin(p, lambda u: base + Vector((-.02 * u * L, 0, H * .1 * u)),
            lambda u: base + Vector((-L * (.14 + .06 * math.sin(math.pi * u)), side * W * .35, H * (.1 * u - .08))),
            paint(.7, -.5), rays=5, plane_normal=(0, side * .3, 1))
    objs.append(finish(p, sharp_deg=80, mirror=False, recalc=True))
    t = Part(f'Fish{k}_Tail')
    root_x = -L / 2 + .002; ph = H * .14
    fin(t, lambda u: Vector((root_x, 0, -ph + 2 * ph * u)),
        lambda u: Vector((root_x - L * .34 * tail_span * (1 - fork * (1 - abs(2 * u - 1)) ** 1.5), 0,
                          (2 * u - 1) * H * .5 * tail_span)), tail_mat, rays=9)
    objs.append(finish(t, sharp_deg=80, mirror=False, recalc=True))


def build_fish():
    objs = []

    def dorsal(m, start, end, height, back=.12):
        def f(p, L, H, W):
            fin(p, lambda u: Vector((L * (start + (end - start) * u), 0, H * .42 * (1 - .3 * abs(u - .4)))),
                lambda u: Vector((L * (start + (end - start) * u - back), 0, H * (.42 + height * math.sin(math.pi * (.15 + .85 * u)) ** .7))),
                m, rays=8)
        return f

    def anal(m, start, end, depth, back=.1):
        def f(p, L, H, W):
            fin(p, lambda u: Vector((L * (start + (end - start) * u), 0, -H * .4)),
                lambda u: Vector((L * (start + (end - start) * u - back), 0, -H * (.4 + depth * math.sin(math.pi * (.15 + .85 * u)) ** .7))),
                m, rays=7)
        return f

    def both(*fs):
        def f(p, L, H, W):
            for g in fs: g(p, L, H, W)
        return f

    # 0: orange with three pearl saddles (step 6).
    species(objs, 0, .36, .16, .09,
            lambda t, s: 'Fish_White' if any(abs(t - b) < .035 for b in (.32, .58, .8)) else 'Fish_Orange',
            'Fish_Orange', both(dorsal('Fish_Orange', -.05, .2, .32), anal('Fish_Orange', -.25, -.08, .22)), fork=.25)
    # 1: slender neon azure with a glowing cyan lateral stripe (step 7).
    species(objs, 1, .3, .085, .06, lambda t, s: 'Fish_Cyan' if abs(s - .1) < .2 and .2 < t < .85 else ('Fish_White' if s < -.55 else 'Fish_Neon'),
            'Fish_Neon', both(dorsal('Fish_Neon', -.05, .08, .45), anal('Fish_Neon', -.25, -.1, .3)), tail_span=.85, fork=.6)
    # 2: round sunny disc fish with tall soft fins (step 8).
    species(objs, 2, .34, .3, .07, lambda t, s: 'Fish_White' if any(abs(t - b) < .022 for b in (.42, .66)) else 'Fish_Yellow',
            'Fish_Yellow', both(dorsal('Fish_Yellow', -.32, .18, .28, back=.18), anal('Fish_Yellow', -.32, .1, .26, back=.18)),
            tail_span=.75, fork=.1, hump=.15)
    # 3: lime with a violet back (step 9).
    species(objs, 3, .34, .14, .085, lambda t, s: 'Fish_Violet' if s > .35 else 'Fish_Lime',
            'Fish_Violet', both(dorsal('Fish_Violet', -.08, .18, .4), anal('Fish_Lime', -.25, -.06, .2)), fork=.4)
    # 4: the pearl angelfish with long pink sails (step 10, the centrepiece).
    species(objs, 4, .42, .3, .075, lambda t, s: 'Fish_Pink' if abs(t - .55) < .05 or abs(t - .3) < .04 else 'Fish_White',
            'Fish_Pink', both(dorsal('Fish_Pink', -.15, .2, 1.3, back=.3), anal('Fish_Pink', -.18, .14, 1.25, back=.3)),
            tail_span=1.2, fork=.55, hump=.12)
    b = Part('Bubble')
    sphere(b, (0, 0, 0), .5, 'Bubble', u=14, v=10)
    objs.append(finish(b, mirror=False))
    return objs


# ---------------------------------------------------------------- export
def export(objs, name):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=f'{OUT}/{name}.fbx', use_selection=True, object_types={'MESH'},
                             bake_space_transform=True, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                             axis_forward='-Z', axis_up='Y', bake_anim=False, add_leaf_bones=False, mesh_smooth_type='FACE')


summary = {}
for i, (shape, build) in enumerate(SHAPES.items()):
    objs = build()
    if shape.startswith('Arc'):
        length, radius = ARC_INNER if shape == 'ArcInner' else ARC_OUTER
        frame = next(o for o in objs if o.name == 'S2_Frame')
        mull = add_mullions(shape, objs, length, radius)
        bpy.ops.object.select_all(action='DESELECT'); frame.select_set(True); mull.select_set(True)
        bpy.context.view_layer.objects.active = frame; bpy.ops.object.join(); frame.name = frame.data.name = 'S2_Frame'
    export(objs, f'FishTank_{shape}')
    summary[shape] = sum(len(o.data.vertices) for o in objs)
    # Lay the shapes out side by side in the .blend for review.
    for o in objs:
        o.name = f'{shape}.{o.name}'; o.location.x += i * 9.5
fish = build_fish()
export(fish, 'FishTankFish')
for i, o in enumerate(fish): o.location = (-3 + (i // 2) * .7, -3, 2)
bpy.ops.wm.save_as_mainfile(filepath=ROOT + '/ArtSource/Interior/Fish_Tank.blend', copy=True)
summary['fish'] = sum(len(o.data.vertices) for o in fish)
print(summary)

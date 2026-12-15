"""Closed-shell primitives in Unity space and conversion to Blender mesh objects (bmesh only, no bpy.ops).

A Shape collects shells (each add_* call makes one closed shell). Every shell is checked for a positive signed
volume (outward faces) and flipped as a whole when it comes out inside-out, so callers only have to keep the winding
consistent inside a shell. Faces carry a material slot index into the object's slot list (e.g. Paint, Rubber, Accent).
"""

import math

import bmesh
import bpy

from . import coords
from .coords import add, cross, dot, mul, norm, sub

SHARP_ANGLE_DEGREES = 40.0  # edges sharper than this get the sharp_edge attribute (hard normals)


class Shape:
    def __init__(self):
        self.verts = []   # Unity-space points
        self.faces = []   # (vertex index tuple, slot)

    # ---------- generic shell ----------

    def _shell(self, points, faces):
        """Adds one closed shell: points + faces with local indices. Flips the shell when its volume is negative."""
        base = len(self.verts)
        volume = 0.0
        for idx, _ in faces:
            a = points[idx[0]]
            for k in range(1, len(idx) - 1):
                volume += dot(a, cross(points[idx[k]], points[idx[k + 1]])) / 6.0
        if abs(volume) < 1e-9:
            raise ValueError("geo: shell with no volume")
        flip = volume < 0.0
        self.verts.extend(points)
        for idx, slot in faces:
            ordered = tuple(reversed(idx)) if flip else tuple(idx)
            if len(ordered) > 4:
                for tri in _ear_clip(ordered, points):
                    self.faces.append((tuple(base + i for i in tri), slot))
            else:
                self.faces.append((tuple(base + i for i in ordered), slot))
        return abs(volume)

    # ---------- lofts ----------

    def loft(self, rings, slot_fn, start_slot, end_slot, cap_start=True, cap_end=True):
        """Closed tube through rings of equal length (ring points in a consistent order), capped at both ends.

        slot_fn(s, i) gives the slot of the quad between ring s and s+1, ring points i and i+1 (i wraps).
        """
        n = len(rings[0])
        points = [p for ring in rings for p in ring]
        faces = []
        for s in range(len(rings) - 1):
            for i in range(n):
                j = (i + 1) % n
                faces.append(((s * n + i, s * n + j, (s + 1) * n + j, (s + 1) * n + i), slot_fn(s, i)))
        last = (len(rings) - 1) * n
        if cap_start:
            faces.append((tuple(reversed(range(n))), start_slot))
        if cap_end:
            faces.append((tuple(last + i for i in range(n)), end_slot))
        return self._shell(points, faces)

    def revolve_closed(self, profile, segments, center, axis, start_angle, slot_fn):
        """Torus-like closed shell: a closed (r, a) profile (a along axis) swept around the axis."""
        ex, ey = _perpendicular_axes(axis)
        n = len(profile)
        points = []
        for j in range(segments):
            angle = start_angle + 2.0 * math.pi * j / segments
            radial = add(mul(ex, math.cos(angle)), mul(ey, math.sin(angle)))
            for (r, a) in profile:
                points.append(add(center, add(mul(axis, a), mul(radial, r))))
        faces = []
        for j in range(segments):
            k = (j + 1) % segments
            for i in range(n):
                m = (i + 1) % n
                faces.append(((j * n + i, j * n + m, k * n + m, k * n + i), slot_fn(i, j)))
        return self._shell(points, faces)

    def revolve_capped(self, profile_fn, n_profile, segments, center, axis, start_angle, slot_fn, pole_front, pole_back):
        """Solid of revolution between two poles on the axis: pole_front (a), ring points profile_fn(i, j) -> (r, a)
        for i in 0..n_profile-1, then pole_back (a). slot_fn(i, j): i = -1 front fan, n_profile-1 back fan."""
        ex, ey = _perpendicular_axes(axis)
        points = [add(center, mul(axis, pole_front)), add(center, mul(axis, pole_back))]
        for j in range(segments):
            angle = start_angle + 2.0 * math.pi * j / segments
            radial = add(mul(ex, math.cos(angle)), mul(ey, math.sin(angle)))
            for i in range(n_profile):
                r, a = profile_fn(i, j)
                points.append(add(center, add(mul(axis, a), mul(radial, r))))

        def v(i, j):
            return 2 + (j % segments) * n_profile + i

        faces = []
        for j in range(segments):
            faces.append(((0, v(0, j), v(0, j + 1)), slot_fn(-1, j)))
            for i in range(n_profile - 1):
                faces.append(((v(i, j), v(i + 1, j), v(i + 1, j + 1), v(i, j + 1)), slot_fn(i, j)))
            faces.append(((v(n_profile - 1, j + 1), v(n_profile - 1, j), 1), slot_fn(n_profile - 1, j)))
        return self._shell(points, faces)

    # ---------- prisms and boxes ----------

    def prism(self, polygon, origin, ex, ey, back, front, slot, side_slot=None):
        """Polygon (u, v) in the plane origin + u*ex + v*ey, extruded along ez = ex x ey from -back to +front."""
        ez = norm(cross(ex, ey))
        if _area2(polygon) < 0.0:
            polygon = list(reversed(polygon))
        n = len(polygon)
        points = []
        for w in (-back, front):
            for (u, v) in polygon:
                points.append(add(origin, add(add(mul(ex, u), mul(ey, v)), mul(ez, w))))
        side = slot if side_slot is None else side_slot
        faces = [(tuple(n + i for i in range(n)), slot), (tuple(reversed(range(n))), slot)]
        for i in range(n):
            j = (i + 1) % n
            faces.append(((i, j, n + j, n + i), side))
        return self._shell(points, faces)

    def box(self, center, size, slot, axes=None):
        return self.chamfer_box(center, size, 0.0, slot, axes)

    def chamfer_box(self, center, size, bevel, slot, axes=None):
        """Box with 45-degree chamfers of width `bevel` on all edges (bevel 0 = plain box). axes = (ex, ey, ez)."""
        ex, ey, ez = axes if axes is not None else ((1.0, 0.0, 0.0), (0.0, 1.0, 0.0), (0.0, 0.0, 1.0))
        h = (size[0] * 0.5, size[1] * 0.5, size[2] * 0.5)

        def at(local):
            return add(center, add(add(mul(ex, local[0]), mul(ey, local[1])), mul(ez, local[2])))

        signs = [(sx, sy, sz) for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1)]
        if bevel <= 0.0:
            points = [at((s[0] * h[0], s[1] * h[1], s[2] * h[2])) for s in signs]
            index = {s: k for k, s in enumerate(signs)}
            faces = []
            for axis in range(3):
                for sign in (-1, 1):
                    corners = [s for s in signs if s[axis] == sign]
                    faces.append((_convex_order([index[s] for s in corners], points, center), slot))
            return self._shell(points, faces)

        b = bevel
        points = []
        index = {}
        for s in signs:
            for axis in range(3):
                local = [s[k] * (h[k] - b) for k in range(3)]
                local[axis] = s[axis] * h[axis]
                index[(s, axis)] = len(points)
                points.append(at(local))
        faces = []
        for axis in range(3):            # main faces
            for sign in (-1, 1):
                ids = [index[(s, axis)] for s in signs if s[axis] == sign]
                faces.append((_convex_order(ids, points, center), slot))
        for axis in range(3):            # edge strips along `axis`
            others = [k for k in range(3) if k != axis]
            for s1 in (-1, 1):
                for s2 in (-1, 1):
                    ids = []
                    for s in signs:
                        if s[others[0]] == s1 and s[others[1]] == s2:
                            ids.append(index[(s, others[0])])
                            ids.append(index[(s, others[1])])
                    faces.append((_convex_order(ids, points, center), slot))
        for s in signs:                  # corner triangles
            ids = [index[(s, axis)] for axis in range(3)]
            faces.append((_convex_order(ids, points, center), slot))
        return self._shell(points, faces)

    # ---------- info ----------

    def bounds(self):
        lo = [min(p[k] for p in self.verts) for k in range(3)]
        hi = [max(p[k] for p in self.verts) for k in range(3)]
        return lo, hi


def _ear_clip(idx, points):
    """Triangulates a planar simple polygon (keeps its winding). Never emits zero-area ears, so collinear points
    on cap outlines are kept without degenerate triangles. Deterministic: always takes the first valid ear."""
    n = (0.0, 0.0, 0.0)
    for k in range(len(idx)):
        a = points[idx[k]]
        b = points[idx[(k + 1) % len(idx)]]
        n = add(n, ((a[1] - b[1]) * (a[2] + b[2]), (a[2] - b[2]) * (a[0] + b[0]), (a[0] - b[0]) * (a[1] + b[1])))
    axis = max(range(3), key=lambda k: abs(n[k]))
    u, v = [(1, 2), (2, 0), (0, 1)][axis]
    sign = 1.0 if n[axis] > 0 else -1.0
    p2 = {i: (points[i][u], points[i][v]) for i in idx}

    def cross2(o, a, b):
        return ((a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])) * sign

    remaining = list(idx)
    tris = []
    while len(remaining) > 3:
        for k in range(len(remaining)):
            i0, i1, i2 = remaining[k - 1], remaining[k], remaining[(k + 1) % len(remaining)]
            a, b, c = p2[i0], p2[i1], p2[i2]
            if cross2(a, b, c) <= 1e-10:
                continue
            blocked = False
            for j in remaining:
                if j in (i0, i1, i2):
                    continue
                p = p2[j]
                if cross2(a, b, p) >= -1e-12 and cross2(b, c, p) >= -1e-12 and cross2(c, a, p) >= -1e-12:
                    blocked = True
                    break
            if not blocked:
                tris.append((i0, i1, i2))
                remaining.pop(k)
                break
        else:
            raise ValueError("geo: cannot triangulate cap")
    if cross2(p2[remaining[0]], p2[remaining[1]], p2[remaining[2]]) <= 1e-10:
        raise ValueError("geo: degenerate last ear")
    tris.append(tuple(remaining))
    return tris


def _perpendicular_axes(axis):
    helper = (0.0, 1.0, 0.0) if abs(axis[1]) < 0.9 else (1.0, 0.0, 0.0)
    ex = norm(cross(helper, axis))
    ey = norm(cross(axis, ex))
    return ex, ey


def _area2(polygon):
    s = 0.0
    for i in range(len(polygon)):
        a = polygon[i]
        b = polygon[(i + 1) % len(polygon)]
        s += a[0] * b[1] - b[0] * a[1]
    return s


def _convex_order(ids, points, shape_center):
    """Orders the vertices of a planar convex face counter-clockwise seen from outside (away from shape_center)."""
    c = (0.0, 0.0, 0.0)
    for i in ids:
        c = add(c, points[i])
    c = mul(c, 1.0 / len(ids))
    outward = sub(c, shape_center)
    if dot(outward, outward) < 1e-18:
        raise ValueError("geo: face through the shape centre")
    n = norm(outward)
    first = norm(sub(points[ids[0]], c))
    second = cross(n, first)
    keyed = []
    for i in ids:
        d = sub(points[i], c)
        keyed.append((math.atan2(dot(d, second), dot(d, first)), i))
    keyed.sort()
    return tuple(i for _, i in keyed)


# ---------- Blender objects ----------

def make_object(name, shape, slot_names, used_slot_names, collection):
    """Creates mesh + object `name` (mesh name = object name), triangulated with fixed methods, smooth faces plus
    sharp edges from angle, materials = the used slots in slot order. Returns the object."""
    used = [s for s in slot_names if s in used_slot_names]
    slot_to_local = {slot_names.index(s): k for k, s in enumerate(used)}

    bm = bmesh.new()
    verts = [bm.verts.new(coords.to_blender(p)) for p in shape.verts]
    for idx, slot in shape.faces:
        face = bm.faces.new([verts[i] for i in reversed(idx)])  # mirror to Blender space: reverse the winding
        face.material_index = slot_to_local[slot]
    bm.verts.index_update()
    bmesh.ops.triangulate(bm, faces=list(bm.faces), quad_method='FIXED', ngon_method='EAR_CLIP')
    for face in bm.faces:
        face.smooth = True
    bm.faces.index_update()
    bm.edges.index_update()

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    mesh.set_sharp_from_angle(angle=math.radians(SHARP_ANGLE_DEGREES))
    for s in used:
        mesh.materials.append(bpy.data.materials[s])
    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    if obj.name != name or mesh.name != name:
        raise ValueError("geo: name clash for %s (got %s / %s)" % (name, obj.name, mesh.name))
    return obj


def used_slots(shape, slot_names):
    present = sorted({slot for _, slot in shape.faces})
    return [slot_names[s] for s in present]


def check_closed(obj):
    """Raises unless every edge has exactly two faces with consistent winding, no face is degenerate and the mesh
    encloses a positive volume. Returns (triangles, volume in m^3)."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    try:
        for e in bm.edges:
            if not e.is_manifold or not e.is_contiguous:
                raise ValueError("%s: open or inconsistent edge %d" % (obj.name, e.index))
        volume = 0.0
        for f in bm.faces:
            if len(f.verts) != 3:
                raise ValueError("%s: face %d is not a triangle" % (obj.name, f.index))
            if f.calc_area() < 1e-9:
                raise ValueError("%s: degenerate face %d" % (obj.name, f.index))
            a, b, c = (v.co for v in f.verts)
            volume += a.dot(b.cross(c)) / 6.0
        if volume <= 0.0:
            raise ValueError("%s: inside-out (volume %f)" % (obj.name, volume))
        return len(bm.faces), volume
    finally:
        bm.free()

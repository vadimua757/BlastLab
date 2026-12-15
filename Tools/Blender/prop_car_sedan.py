"""prop_car_sedan (TASK 016a.1): generic four-door sedan, 9 x 3 x 4 cells = 4.5 x 1.5 x 2 m.

Run headless (see README.md / build_all.ps1):
    blender -b --factory-startup --python-exit-code 1 -P prop_car_sedan.py -- --out <dir>
Writes <dir>/prop_car_sedan.fbx and <dir>/prop_car_sedan.parts.json.

Unity space (as YardPropsBuilder): +X = front, +Y = up, +Z = left side, pivot at the bottom centre. No brand, badge,
plate or people: plain generic shapes. Names = the 014b contract (body pieces, AssemblyConfig parts and their pieces).
Body pieces get two procedural dent stages exported as <piece>__dent1 / __dent2 (same vertex/polygon/loop order).
"""

import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import bpy  # noqa: E402

from blastlab_lib import coords, dents, export, geo, manifest, uv, version  # noqa: E402
from blastlab_lib.coords import add, mul, norm, sub  # noqa: E402

OBJECT_ID = "prop_car_sedan"
CELLS = (9, 3, 4)
SLOTS = ["Paint", "Rubber", "Accent"]  # YardPropsBuilder sub-mesh slots: Paint, Rubber, Accent (= glass)
PAINT, RUBBER, ACCENT = 0, 1, 2

# ---------- dimensions (YardPropsBuilder sedan, TASK 014b; copied verbatim where named the same) ----------
SEDAN_HALF_WIDTH = 0.9          # SedanHalfWidth
SEDAN_WHEEL_X = 1.4             # SedanWheelX
SEDAN_WHEEL_RADIUS = 0.33       # SedanWheelRadius
WHEEL_Z = 0.81                  # C# 0.8 + outward disc; part centre 0.814 in the 014b assets
DENT_DEPTH = 0.1                # DentDepth (we stay 5 mm under it)
DENT_MIN_HEIGHT = 0.32          # DentMinHeight
SEED = 20261215                 # BuildSedan's System.Random seed (our own random.Random sequence)

# Lower body: side top line (deck) and bottom line, x -> y.
LOWER_TOP = [(-2.23, 0.70), (-2.17, 0.80), (-2.05, 0.885), (-1.45, 0.92), (1.05, 0.90), (1.85, 0.845),
             (2.08, 0.78), (2.16, 0.71), (2.215, 0.60)]
LOWER_BOTTOM = [(-2.23, 0.46), (-2.17, 0.34), (-2.08, 0.30), (2.08, 0.30), (2.16, 0.33), (2.215, 0.40)]
WELL_INNER = 0.62               # inner wall of the wheel wells (tyres sit at |z| 0.70..0.92)
ARCH_RADIUS = 0.40
SILL_BEVEL = 0.03

# Cabin: SedanCabin profile (x ascending) and the tumblehome (half width by height).
CABIN_TOP = [(-1.45, 0.89), (-0.85, 1.42), (0.0, 1.44), (0.32, 1.40), (1.02, 0.88)]
CABIN_BOTTOM = 0.86
WINDSHIELD = ((1.02, 0.88), (0.32, 1.40))   # SedanCabin[1] -> [2]
REAR_GLASS = ((-0.85, 1.42), (-1.45, 0.89))  # SedanCabin[4] -> [0]
FRONT_WINDOW = [(0.03, 0.96), (0.85, 0.96), (0.33, 1.35), (0.03, 1.35)]
REAR_WINDOW = [(-1.32, 0.96), (-0.09, 0.96), (-0.09, 1.35), (-0.86, 1.35)]
GLASS_OUT, GLASS_IN = 0.002, 0.010          # pane 12 mm thick (as 014b), 2 mm proud of its frame

# Volume shares of the 014b glass shards (Yard016aBaseline.json); keeps each shard's mass within tolerance.
WINDSHIELD_SHARES = [0.003317, 0.003196, 0.003044, 0.002671]
REAR_GLASS_SHARES = [0.002263, 0.003225, 0.004965]


def pl(points, x):
    """Piecewise-linear y(x), clamped at the ends."""
    if x <= points[0][0]:
        return points[0][1]
    for (x0, y0), (x1, y1) in zip(points, points[1:]):
        if x <= x1:
            return y0 + (y1 - y0) * (x - x0) / (x1 - x0)
    return points[-1][1]


# ---------- body ----------

def half_width(x):
    """Plan view: 0.9 m half width with elliptic corners at both ends."""
    t = (abs(x) - 1.93) / 0.30
    if t <= 0.0:
        return SEDAN_HALF_WIDTH
    t = min(t, 1.0)
    return 0.76 + 0.14 * math.sqrt(1.0 - t * t)


def arch_height(x):
    for xa in (SEDAN_WHEEL_X, -SEDAN_WHEEL_X):
        d = x - xa
        if abs(d) < ARCH_RADIUS:
            return SEDAN_WHEEL_RADIUS + math.sqrt(ARCH_RADIUS * ARCH_RADIUS - d * d)
    return -1.0


def deck(x, z):
    """Top of the lower body at (x, z): crowned 22 mm between the shoulders."""
    yt = pl(LOWER_TOP, x)
    return yt + 0.01 - 0.022 * min(1.0, abs(z) / (half_width(x) - 0.045))


def lower_ring(x):
    yb = pl(LOWER_BOTTOM, x)
    yt = pl(LOWER_TOP, x)
    w = half_width(x)
    ys = max(yb + 0.06, arch_height(x))
    b = SILL_BEVEL
    shoulder = yt - 0.075
    mid = 0.5 * (ys + b + shoulder)
    half = [(WELL_INNER, yb), (WELL_INNER, ys), (w - b, ys), (w, ys + b), (w, mid), (w, shoulder),
            (w - 0.045, yt - 0.012)]
    ring = half + [(0.0, yt + 0.01)] + [(-z, y) for (z, y) in reversed(half)]
    return [(x, y, z) for (z, y) in ring]


LOWER_DARK = {0, 1, 12, 13, 14}  # wheel-well walls and ceilings, underbody


def lower_loft(shape, stations):
    shape.loft([lower_ring(x) for x in stations], lambda s, i: RUBBER if i in LOWER_DARK else PAINT, PAINT, PAINT)


def cabin_half_width(y):
    return 0.83 - (y - CABIN_BOTTOM) * (0.17 / 0.58)


def cabin_profile(x):
    yt = pl(CABIN_TOP, x)
    crown = 0.02 if -0.85 < x < 0.32 else 0.0
    h = yt - CABIN_BOTTOM
    bevel = min(0.035, 0.3 * h)
    s = yt - bevel
    r1 = min(0.96, CABIN_BOTTOM + 0.3 * (s - CABIN_BOTTOM))
    r2 = min(1.35, s - min(0.02, 0.25 * (s - CABIN_BOTTOM)))
    return yt, crown, bevel, s, r1, r2


def cabin_ring(x):
    yt, crown, bevel, s, r1, r2 = cabin_profile(x)
    w = cabin_half_width
    half = [(w(CABIN_BOTTOM), CABIN_BOTTOM), (w(r1), r1), (w(r2), r2), (w(s), s), (w(yt) - 1.3 * bevel, yt),
            (0.58, yt + 0.6 * crown)]
    ring = half + [(0.0, yt + crown)] + [(-z, y) for (z, y) in reversed(half)]
    return [(x, y, z) for (z, y) in ring]


def inside(polygon, p, eps=1e-6):
    """Point in convex polygon (counter-clockwise), with tolerance."""
    n = len(polygon)
    for i in range(n):
        a = polygon[i]
        b = polygon[(i + 1) % n]
        if (b[0] - a[0]) * (p[1] - a[1]) - (b[1] - a[1]) * (p[0] - a[0]) < -eps:
            return False
    return True


def ccw(polygon):
    area = sum(polygon[i][0] * polygon[(i + 1) % len(polygon)][1] - polygon[(i + 1) % len(polygon)][0] * polygon[i][1]
               for i in range(len(polygon)))
    return polygon if area > 0 else list(reversed(polygon))


def cabin_loft(shape, stations):
    """Cabin with dark (Rubber) faces under the glass, so a broken window shows a dark interior."""
    windows = [ccw(FRONT_WINDOW), ccw(REAR_WINDOW)]
    profiles = [cabin_profile(x) for x in stations]

    def slot(s, i):
        x0, x1 = stations[s], stations[s + 1]
        if i in (5, 6):  # roof centre strips: under windshield / rear glass
            lo, hi = min(x0, x1), max(x0, x1)
            if lo >= WINDSHIELD[1][0] - 1e-9 or hi <= REAR_GLASS[0][0] + 1e-9:
                return RUBBER
        if i in (1, 10):  # side window band
            corners = [(x0, profiles[s][4]), (x0, profiles[s][5]), (x1, profiles[s + 1][4]), (x1, profiles[s + 1][5])]
            for window in windows:
                if all(inside(window, c) for c in corners):
                    return RUBBER
        return PAINT

    shape.loft([cabin_ring(x) for x in stations], slot, PAINT, PAINT)


def bumper(shape, front):
    """Bumper wrapped round the rounded nose: a 6-point section swept along a rounded-rectangle path."""
    sx = 1.0 if front else -1.0
    face_x, corner = 2.225, 0.20
    cx = face_x - corner
    y0, y1 = (0.30, 0.475) if front else (0.31, 0.485)
    section = [(-0.10, 0.5 * (y0 + y1)), (0.0, y0), (0.025, y0 + 0.025), (0.025, y1 - 0.025), (0.0, y1)]
    path = [((1.86, 0.90), (0.0, 1.0))]
    for deg in (90.0, 45.0, 0.0):
        a = math.radians(deg)
        path.append(((cx + corner * math.cos(a), 0.70 + corner * math.sin(a)), (math.cos(a), math.sin(a))))
    for deg in (0.0, -45.0, -90.0):
        a = math.radians(deg)
        path.append(((cx + corner * math.cos(a), -0.70 + corner * math.sin(a)), (math.cos(a), math.sin(a))))
    path.append(((1.86, -0.90), (0.0, -1.0)))
    rings = []
    for (px, pz), (nx, nz) in path:
        rings.append([(sx * (px + nx * n), y, pz + nz * n) for (n, y) in section])
    shape.loft(rings, lambda s, i: RUBBER, RUBBER, RUBBER)


def build_body():
    arch = [k * (ARCH_RADIUS * 2.0 / 6.0) for k in range(7)]  # 0 .. 0.8
    front_st = [1.0] + [1.0 + a for a in arch[1:]] + [1.95, 2.08, 2.17, 2.215]
    middle_st = [-1.4, -1.4 + arch[1], -1.4 + arch[2], -1.0, -0.5, 0.0, 0.5, 1.0]
    rear_st = [-2.23, -2.17, -2.08, -1.95, -1.8, -1.8 + arch[1], -1.8 + arch[2], -1.4]

    front = geo.Shape()
    lower_loft(front, front_st)
    bumper(front, True)
    front.box((2.212, 0.53, 0.0), (0.03, 0.10, 0.62), RUBBER)                 # grille
    for z in (-0.60, 0.60):
        front.box((2.165, 0.655, z), (0.08, 0.075, 0.30), ACCENT)            # headlamps

    middle = geo.Shape()
    lower_loft(middle, middle_st)
    for side in (-1.0, 1.0):  # rear doors: seam and handle (the front doors are parts)
        middle.box((-0.93, 0.61, side * 0.902), (0.012, 0.44, 0.006), RUBBER)
        middle.box((-0.40, 0.76, side * 0.905), (0.12, 0.025, 0.012), RUBBER)

    rear = geo.Shape()
    lower_loft(rear, rear_st)
    bumper(rear, False)
    for z in (-0.58, 0.58):
        rear.box((-2.20, 0.735, z), (0.07, 0.08, 0.32), ACCENT)              # tail lamps
    for side in (-1.0, 1.0):
        # Rear wheel-well liners on the inner well wall: dark, mostly hidden. The 014b rear piece reached x = -0.99
        # (its arch trim); the liners keep this piece's bounds there for the balance baseline.
        rear.box((-1.40, 0.45, side * 0.625), (0.70, 0.22, 0.012), RUBBER)

    cabin_front = geo.Shape()
    cabin_loft(cabin_front, [1.0, 0.78, 0.55, 0.32, 0.17, 0.03, -0.09, -0.30])
    cabin_rear = geo.Shape()
    cabin_loft(cabin_rear, [-0.30, -0.55, -0.85, -1.04, -1.25, -1.43])
    return [("body_front", front), ("body_middle", middle), ("body_rear", rear),
            ("body_cabin_front", cabin_front), ("body_cabin_rear", cabin_rear)]


# ---------- parts ----------

def wheel(x, side):
    shape = geo.Shape()
    centre = (x, SEDAN_WHEEL_RADIUS, side * WHEEL_Z)
    axis = (0.0, 0.0, side)
    tyre = [(0.33, -0.09), (0.33, 0.09), (0.31, 0.115), (0.23, 0.11), (0.23, -0.11), (0.31, -0.115)]
    shape.revolve_closed(tyre, 14, centre, axis, -math.pi / 2.0, lambda i, j: RUBBER)
    rim = [(0.065, 0.10), (0.15, 0.09), (0.222, 0.09), (0.222, -0.105)]

    def profile(i, j):
        r, a = rim[i]
        if i == 1 and j % 3 == 2:
            a = 0.05  # dished window between two spokes
        return r, a

    def slot(i, j):
        if i == -1:
            return PAINT
        if i in (0, 1):
            return PAINT if j % 3 == 0 else RUBBER  # 5 painted spokes, dark windows
        return RUBBER if i == 3 else PAINT

    shape.revolve_capped(profile, len(rim), 15, centre, axis, -math.pi / 2.0, slot, 0.105, -0.105)
    return shape


def door(side):
    shape = geo.Shape()
    shape.chamfer_box((0.51, 0.61, side * 0.908), (0.92, 0.48, 0.03), 0.008, PAINT)            # skin
    shape.box((0.16, 0.76, side * 0.927), (0.12, 0.025, 0.012), RUBBER)                       # handle
    shape.chamfer_box((0.90, 0.955, side * 0.915), (0.10, 0.08, 0.15), 0.015, PAINT)          # mirror
    shape.box((0.90, 0.925, side * 0.82), (0.04, 0.03, 0.07), RUBBER)                         # mirror arm
    return shape


def lid(x0, x1):
    """Hood / trunk: 25 mm panel 2 mm above the crowned deck, edges rolled down 10 mm."""
    shape = geo.Shape()
    zs = [-0.84, -0.80, 0.0, 0.80, 0.84]
    rings = []
    for x in (x0, x1):
        top = []
        for z in zs:
            y = deck(x, z) + 0.002 + 0.025 - (0.01 if abs(z) > 0.82 else 0.0)
            top.append((x, y, z))
        bottom = [(x, deck(x, z) + 0.002, z) for z in (0.84, 0.0, -0.84)]
        rings.append(top + bottom)
    shape.loft(rings, lambda s, i: PAINT, PAINT, PAINT)
    return shape


def fan_shards(polygon, shares, rng):
    """Splits a convex polygon (u, v) into len(shares) convex shards by rays from a jittered point near its centre.
    Ray angles are solved so the shard areas follow `shares`."""
    cu = sum(p[0] for p in polygon) / len(polygon)
    cv = sum(p[1] for p in polygon) / len(polygon)
    span_u = max(p[0] for p in polygon) - min(p[0] for p in polygon)
    span_v = max(p[1] for p in polygon) - min(p[1] for p in polygon)
    q = (cu + (rng.random() * 2.0 - 1.0) * 0.08 * span_u, cv + (rng.random() * 2.0 - 1.0) * 0.08 * span_v)
    start = rng.random() * 2.0 * math.pi

    def hit(angle):
        d = (math.cos(angle), math.sin(angle))
        best = None
        for i in range(len(polygon)):
            a = polygon[i]
            b = polygon[(i + 1) % len(polygon)]
            e = (b[0] - a[0], b[1] - a[1])
            den = d[0] * e[1] - d[1] * e[0]
            if abs(den) < 1e-12:
                continue
            w = (a[0] - q[0], a[1] - q[1])
            t = (w[0] * e[1] - w[1] * e[0]) / den
            s = (w[0] * d[1] - w[1] * d[0]) / den
            if t > 0.0 and -1e-9 <= s <= 1.0 + 1e-9 and (best is None or t < best):
                best = t
        return (q[0] + d[0] * best, q[1] + d[1] * best)

    def sector(a0, a1):
        shard = [q, hit(a0)]
        corners = []
        for c in polygon:
            rel = (math.atan2(c[1] - q[1], c[0] - q[0]) - a0) % (2.0 * math.pi)
            if 1e-6 < rel < (a1 - a0) - 1e-6:
                corners.append((rel, c))
        corners.sort()
        shard.extend(c for _, c in corners)
        shard.append(hit(a1))
        return shard

    def area(poly):
        return 0.5 * sum(poly[i][0] * poly[(i + 1) % len(poly)][1] - poly[(i + 1) % len(poly)][0] * poly[i][1]
                         for i in range(len(poly)))

    total = sum(shares)
    full = area(polygon)
    angles = [start]
    for k in range(len(shares) - 1):
        target = full * shares[k] / total
        lo, hi = angles[-1], angles[-1] + 2.0 * math.pi * 0.999
        for _ in range(60):
            mid = 0.5 * (lo + hi)
            if area(sector(angles[-1], mid)) < target:
                lo = mid
            else:
                hi = mid
        angles.append(0.5 * (lo + hi))
    angles.append(start + 2.0 * math.pi)
    return [sector(angles[k], angles[k + 1]) for k in range(len(shares))]


def slope_pane(ends, inset_a, inset_b, half_a, half_b, shares, rng):
    """Glass on the cabin edge a->b (Unity xy). Returns (frame, [Shape per shard]). Pane X = across the car (+Z),
    Y = along a->b, as YardPropsBuilder.GlassPane."""
    a = (ends[0][0], ends[0][1], 0.0)
    b = (ends[1][0], ends[1][1], 0.0)
    length = math.sqrt(coords.dot(sub(b, a), sub(b, a)))
    ey = norm(sub(b, a))
    ex = (0.0, 0.0, 1.0)
    origin = add(a, mul(ey, 0.5 * (inset_a + length - inset_b)))
    hl = 0.5 * (length - inset_a - inset_b)
    polygon = [(-half_a, -hl), (half_a, -hl), (half_b, hl), (-half_b, hl)]
    shapes = []
    for shard in fan_shards(polygon, shares, rng):
        shape = geo.Shape()
        # ez = ex x ey points into the cabin here, so the outer face is at -GLASS_OUT.
        shape.prism(shard, origin, ex, ey, GLASS_OUT, GLASS_IN, ACCENT)
        shapes.append(shape)
    return coords.frame_quaternion(ex, ey), shapes


def side_pane(window, side):
    """Side window on the tilted cabin side (left side = +Z). Returns (frame, Shape)."""
    slope = -0.17 / 0.58  # dz/dy of the cabin side (left)
    ex = (1.0, 0.0, 0.0)
    ey = norm((0.0, 1.0, side * slope))
    origin = (0.0, CABIN_BOTTOM, side * cabin_half_width(CABIN_BOTTOM))
    polygon = [(x, (y - CABIN_BOTTOM) / ey[1]) for (x, y) in window]
    shape = geo.Shape()
    # ez = ex x ey points outwards on the left side and inwards on the right.
    back, front = (GLASS_IN, GLASS_OUT) if side > 0 else (GLASS_OUT, GLASS_IN)
    shape.prism(polygon, origin, ex, ey, back, front, ACCENT)
    return coords.frame_quaternion(ex, ey), shape


def build_parts():
    """[(group, [(piece name, Shape, frame)])] in AssemblyConfig order."""
    rng = random.Random(SEED)
    parts = []
    for name, x, side in (("wheel_fl", SEDAN_WHEEL_X, 1.0), ("wheel_fr", SEDAN_WHEEL_X, -1.0),
                          ("wheel_rl", -SEDAN_WHEEL_X, 1.0), ("wheel_rr", -SEDAN_WHEEL_X, -1.0)):
        parts.append((name, [(name, wheel(x, side), coords.IDENTITY)]))
    for name, side in (("door_left", 1.0), ("door_right", -1.0)):
        parts.append((name, [(name, door(side), coords.IDENTITY)]))
    parts.append(("hood", [("hood", lid(1.08, 1.82), coords.IDENTITY)]))
    parts.append(("trunk", [("trunk", lid(-2.02, -1.48), coords.IDENTITY)]))
    frame, shards = slope_pane(WINDSHIELD, 0.05, 0.01, 0.72, 0.60, WINDSHIELD_SHARES, rng)
    parts.append(("glass_windshield", [("windshield_%d" % k, s, frame) for k, s in enumerate(shards)]))
    frame, shards = slope_pane(REAR_GLASS, 0.01, 0.03, 0.56, 0.66, REAR_GLASS_SHARES, rng)
    parts.append(("glass_rear", [("rear_glass_%d" % k, s, frame) for k, s in enumerate(shards)]))
    for group, side in (("glass_side_left", 1.0), ("glass_side_right", -1.0)):
        pieces = []
        for suffix, window in (("front", FRONT_WINDOW), ("rear", REAR_WINDOW)):
            frame, shape = side_pane(window, side)
            pieces.append(("%s_%s" % (group, suffix), shape, frame))
        parts.append((group, pieces))
    return parts


# ---------- dent mask: no dents under parts that keep their shape (they would float above a dented body) ----------

COVERED = [  # Unity-space boxes (x, y, |z| ranges) under hood, trunk, glass and front doors
    ((1.02, 1.88), (0.80, 2.0), (0.0, 0.90)),     # hood
    ((-2.08, -1.42), (0.84, 2.0), (0.0, 0.90)),   # trunk
    ((0.28, 1.06), (0.84, 2.0), (0.0, 0.80)),     # windshield
    ((-1.50, -0.80), (0.84, 2.0), (0.0, 0.80)),   # rear glass
    ((-1.36, 0.89), (0.92, 1.39), (0.55, 1.0)),   # side glass
    ((0.01, 1.01), (0.33, 0.90), (0.80, 1.0)),    # front doors
]
MASK_MARGIN = 0.10


def dent_mask(p):
    """1 on bare body, 0 inside covered boxes, smooth over MASK_MARGIN metres outside them."""
    q = (p[0], p[1], abs(p[2]))
    m = 1.0
    for box in COVERED:
        d = 0.0
        for k in range(3):
            lo, hi = box[k]
            out = max(lo - q[k], q[k] - hi, 0.0)
            d = max(d, out)
        t = min(1.0, d / MASK_MARGIN)
        m = min(m, t * t * (3.0 - 2.0 * t))
    return m


# ---------- reference (014b assets, Yard016aBaseline.json): centre/extents ±0.10 m, volume ±25 % ----------

REFERENCE_PARTS = {  # AssemblyConfig part: localCenter, localExtents (bounds + 0.02)
    "wheel_fl": ((1.4, 0.33, 0.814), (0.35, 0.35, 0.144)), "wheel_fr": ((1.4, 0.33, -0.814), (0.35, 0.35, 0.144)),
    "wheel_rl": ((-1.4, 0.33, 0.814), (0.35, 0.35, 0.144)), "wheel_rr": ((-1.4, 0.33, -0.814), (0.35, 0.35, 0.144)),
    "door_left": ((0.52, 0.68, 0.87), (0.5, 0.34, 0.12)), "door_right": ((0.52, 0.68, -0.87), (0.5, 0.34, 0.12)),
    "hood": ((1.451, 0.885, 0.0), (0.391, 0.060, 0.87)), "trunk": ((-1.751, 0.915, 0.0), (0.291, 0.051, 0.87)),
    "glass_windshield": ((0.677, 1.150, 0.0), (0.333, 0.255, 0.68)),
    "glass_rear": ((-1.158, 1.164, 0.0), (0.279, 0.250, 0.66)),
    "glass_side_left": ((-0.229, 1.155, 0.767), (1.091, 0.215, 0.026)),
    "glass_side_right": ((-0.229, 1.155, -0.767), (1.091, 0.215, 0.026)),
}
REFERENCE_BODY = {  # FractureSet fragment: centre, half size (collider), volume
    "body_front": ((1.62, 0.6002, 0.0), (0.63, 0.3002, 0.92), 1.228794),
    "body_middle": ((-0.2, 0.6098, 0.0), (1.2, 0.3098, 0.91), 2.635308),
    "body_rear": ((-1.62, 0.61, 0.0), (0.63, 0.31, 0.92), 0.905242),
    "body_cabin_front": ((0.36, 1.16, 0.0), (0.66, 0.28, 0.76), 0.787685),
    "body_cabin_rear": ((-0.875, 1.1591, 0.0), (0.575, 0.2738, 0.76), 0.694239),
}
REFERENCE_PIECE_VOLUME = {
    "wheel_fl": 0.078218, "wheel_fr": 0.078218, "wheel_rl": 0.078218, "wheel_rr": 0.078218,
    "door_left": 0.013636, "door_right": 0.013636, "hood": 0.031546, "trunk": 0.023007,
    "windshield_0": 0.003317, "windshield_1": 0.003196, "windshield_2": 0.003044, "windshield_3": 0.002671,
    "rear_glass_0": 0.002263, "rear_glass_1": 0.003225, "rear_glass_2": 0.004965,
    "glass_side_left_front": 0.002572, "glass_side_left_rear": 0.004633,
    "glass_side_right_front": 0.002572, "glass_side_right_rear": 0.004633,
}
TRIANGLE_BUDGET = 6000  # YardBudgets; counted here with every dent stage mesh as its own mesh
CENTER_TOLERANCE = 0.10
VOLUME_TOLERANCE = 0.25


def unity_bounds(objs):
    lo = [1e9] * 3
    hi = [-1e9] * 3
    for obj in objs:
        for v in obj.data.vertices:
            p = coords.to_unity(tuple(v.co))
            for k in range(3):
                lo[k] = min(lo[k], p[k])
                hi[k] = max(hi[k], p[k])
    centre = tuple(0.5 * (lo[k] + hi[k]) for k in range(3))
    half = tuple(0.5 * (hi[k] - lo[k]) for k in range(3))
    return centre, half, lo, hi


def fmt(v):
    return "(%s)" % ", ".join("%.3f" % c for c in v)


def compare(label, centre, ref_centre, extents, ref_extents, problems):
    dc = max(abs(centre[k] - ref_centre[k]) for k in range(3))
    de = max(abs(extents[k] - ref_extents[k]) for k in range(3))
    print("  %-22s centre %s (ref %s, d %.3f)  extents %s (ref %s, d %.3f)" %
          (label, fmt(centre), fmt(ref_centre), dc, fmt(extents), fmt(ref_extents), de))
    if dc > CENTER_TOLERANCE or de > CENTER_TOLERANCE:
        problems.append("%s: centre/extents off by %.3f/%.3f m" % (label, dc, de))


def check_volume(label, volume, ref, problems):
    ratio = volume / ref
    print("  %-22s volume %.5f m3 (ref %.5f, %+.0f %%)" % (label, volume, ref, (ratio - 1.0) * 100.0))
    if abs(ratio - 1.0) > VOLUME_TOLERANCE:
        problems.append("%s: volume %.5f vs %.5f" % (label, volume, ref))


# ---------- main ----------

def parse_out():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if "--out" not in argv:
        raise SystemExit("usage: blender -b --factory-startup --python-exit-code 1 -P prop_car_sedan.py -- --out <dir>")
    return os.path.abspath(argv[argv.index("--out") + 1])


def main():
    out_dir = parse_out()
    blender_version = version.check()
    collection = export.clear_scene()
    export.make_materials(SLOTS)

    entries = []   # (obj, group, frame)
    seed = 1000
    body = []
    for name, shape in build_body():
        obj = geo.make_object(name, shape, SLOTS, geo.used_slots(shape, SLOTS), collection)
        uv.box_project(obj, seed)
        seed += 1
        body.append(obj)
        entries.append((obj, "body", coords.IDENTITY))
    part_objs = {}
    for group, pieces in build_parts():
        for name, shape, frame in pieces:
            obj = geo.make_object(name, shape, SLOTS, geo.used_slots(shape, SLOTS), collection)
            uv.box_project(obj, seed)
            seed += 1
            part_objs.setdefault(group, []).append(obj)
            entries.append((obj, group, frame))

    # Dents: blob centres on the visible outside of the body (sides, top, ends), in mesh order.
    pool = []
    for obj in body:
        for v in obj.data.vertices:
            p = coords.to_unity(tuple(v.co))
            if p[1] > 0.5 and (abs(p[2]) > 0.7 or p[1] > 0.86 or abs(p[0]) > 2.0) and dent_mask(p) > 0.9:
                pool.append(p)
    field = dents.DentField(SEED + 1, pool, 2, DENT_DEPTH - 0.005, DENT_MIN_HEIGHT, 0.50, 0.75, 5, (0.18, 0.30),
                            dent_mask)
    stage_entries = {1: [], 2: []}
    for obj in body:
        keys = dents.add_shape_keys(obj, field)
        for stage, key in enumerate(keys, start=1):
            copy = dents.stage_object(obj, key, "%s__dent%d" % (obj.name, stage), collection)
            stage_entries[stage].append((copy, obj.name, stage))
        obj.shape_key_clear()

    # Checks: closed shells, budgets, placement against the 014b assets.
    problems = []
    total = 0
    volumes = {}
    print("BlastLab: %s parts" % OBJECT_ID)
    all_objs = [e[0] for e in entries] + [s[0] for st in (1, 2) for s in stage_entries[st]]
    for obj in all_objs:
        tris, vol = geo.check_closed(obj)
        total += tris
        volumes[obj.name] = vol
        print("  %-26s %5d triangles  %d verts  materials %s" %
              (obj.name, tris, len(obj.data.vertices), [m.name for m in obj.data.materials]))
    for stage in (1, 2):
        for copy, base, _ in stage_entries[stage]:
            b = bpy.data.objects[base].data
            worst = 0.0
            for v0, v1 in zip(b.vertices, copy.data.vertices):
                d = (v1.co - v0.co).length
                worst = max(worst, d)
                if coords.to_unity(tuple(v0.co))[1] < DENT_MIN_HEIGHT and d != 0.0:
                    problems.append("%s: vertex below DentMinHeight moved" % copy.name)
                    break
            if worst > DENT_DEPTH + 0.001:
                problems.append("%s: dent %.4f m deeper than %.3f" % (copy.name, worst, DENT_DEPTH))
            if stage == 2:
                one = bpy.data.objects[base + "__dent1"].data
                for v0, v1, v2 in zip(b.vertices, one.vertices, copy.data.vertices):
                    if (v2.co - v0.co).length < (v1.co - v0.co).length - 1e-6:
                        problems.append("%s: shallower than stage 1" % copy.name)
                        break
            print("  %-26s deepest offset %.4f m" % (copy.name, worst))
    body_tris = sum(len(o.data.polygons) for o in body)
    part_tris = sum(len(o.data.polygons) for objs in part_objs.values() for o in objs)
    print("BlastLab: triangles body %d, parts %d, prefab (body + parts) %d, with 2 dent stages %d (budget %d)" %
          (body_tris, part_tris, body_tris + part_tris, total, TRIANGLE_BUDGET))
    if total > TRIANGLE_BUDGET:
        problems.append("%d triangles > budget %d" % (total, TRIANGLE_BUDGET))

    print("BlastLab: placement vs 014b (part extents include the 0.02 m margin YardPropsBuilder adds)")
    for name, (ref_c, ref_h, ref_v) in REFERENCE_BODY.items():
        c, h, _, _ = unity_bounds([bpy.data.objects[name]])
        compare(name, c, ref_c, h, ref_h, problems)
        check_volume(name, volumes[name], ref_v, problems)
    for group, (ref_c, ref_e) in REFERENCE_PARTS.items():
        c, h, _, _ = unity_bounds(part_objs[group])
        compare(group, c, ref_c, tuple(x + 0.02 for x in h), ref_e, problems)
    for name, ref_v in REFERENCE_PIECE_VOLUME.items():
        check_volume(name, volumes[name], ref_v, problems)
    c, h, lo, hi = unity_bounds(all_objs)
    foot = coords.footprint(CELLS)
    print("BlastLab: model bounds %s .. %s (footprint %s)" % (fmt(lo), fmt(hi), fmt(foot)))
    if lo[1] < -1e-4 or hi[1] > foot[1] or max(-lo[0], hi[0]) > foot[0] / 2 or max(-lo[2], hi[2]) > foot[2] / 2:
        problems.append("model sticks out of its footprint")
    hood_x = unity_bounds(part_objs["hood"])[0][0]
    door_z = unity_bounds(part_objs["door_left"])[0][2]
    if not (hood_x > 0.0 and door_z > 0.0):
        problems.append("orientation: hood.x %.2f, door_left.z %.2f" % (hood_x, door_z))

    if problems:
        for p in problems:
            print("BlastLab: ERROR: " + p)
        raise SystemExit(1)

    # Export.
    names = [e[0].name for e in entries] + [s[0].name for st in (1, 2) for s in stage_entries[st]]
    export.check_scene_rules(names)
    os.makedirs(out_dir, exist_ok=True)
    fbx_path = os.path.join(out_dir, OBJECT_ID + ".fbx")
    export.export_fbx(fbx_path)
    parts = [manifest.part_entry(obj, group, frame) for obj, group, frame in entries]
    for stage in (1, 2):
        for copy, base, k in stage_entries[stage]:
            parts.append(manifest.part_entry(copy, "body", coords.IDENTITY, stage_of=base, stage=k))
    manifest.write(os.path.join(out_dir, OBJECT_ID + ".parts.json"), OBJECT_ID, blender_version, SLOTS, parts)
    print("BlastLab: wrote %s (+ .parts.json, %d parts)" % (fbx_path, len(parts)))


if __name__ == "__main__":
    main()

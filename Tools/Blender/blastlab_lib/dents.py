"""Procedural dent stages (TASK 016, owner decision: shape keys in Blender, one mesh per stage).

The offset of a vertex is a function of its position only (seeded blobs in Unity space), so vertices shared by two
body pieces at a cut move together and the seams stay closed. Offsets point inwards (towards the object's centre
line), fade in above `min_height` (vertices below it never move, bit-exact), and stage k+1 is never shallower than
stage k (same direction, larger magnitude). The deepest offset is `depth` metres.
"""

import math
import random

from . import coords


class DentField:
    def __init__(self, seed, centres_pool, stages, depth, min_height, fade_height, centre_y, blobs_per_stage,
                 radius_range, mask=None):
        """centres_pool: candidate blob centres (Unity space, deterministic order); stages: number of stages.
        mask(p) in [0, 1] (function of position) scales the dent, e.g. 0 under separate parts that do not dent."""
        rng = random.Random(seed)
        self.mask = mask
        self.depth = depth
        self.min_height = min_height
        self.fade_height = fade_height
        self.centre_y = centre_y
        self.stages = stages
        self.blobs = []  # per stage: list of (centre, radius, amplitude)
        for _ in range(stages):
            blobs = []
            for _ in range(blobs_per_stage):
                c = centres_pool[rng.randrange(len(centres_pool))]
                r = radius_range[0] + rng.random() * (radius_range[1] - radius_range[0])
                a = 0.75 + rng.random() * 0.5
                blobs.append((c, r, a))
            self.blobs.append(blobs)

    def offset(self, p, stage):
        """Offset (Unity space) of point p at stage 1..stages."""
        if p[1] < self.min_height:
            return (0.0, 0.0, 0.0)
        strength = 0.0
        for k in range(stage):  # stage s = blobs of stages 1..s
            for (c, r, a) in self.blobs[k]:
                d = coords.sub(p, c)
                strength += a * math.exp(-coords.dot(d, d) / (2.0 * r * r))
        strength = min(1.0, strength)
        t = min(1.0, (p[1] - self.min_height) / (self.fade_height - self.min_height))
        fade = t * t * (3.0 - 2.0 * t)
        if self.mask is not None:
            fade *= self.mask(p)
        # Stage depth grows linearly; with min(1, sum) over a superset of blobs the magnitude never shrinks.
        magnitude = self.depth * (stage / float(self.stages)) * strength * fade
        if magnitude <= 0.0:
            return (0.0, 0.0, 0.0)
        direction = (p[0] * 0.25, (p[1] - self.centre_y), p[2])
        length = math.sqrt(coords.dot(direction, direction))
        if length < 1e-6:
            return (0.0, 0.0, 0.0)
        return coords.mul(direction, -magnitude / length)


def stage_coordinates(obj, field, stage):
    """Flat Blender-space co list of obj's vertices at `stage` (vertices below min_height copied unchanged)."""
    out = []
    for v in obj.data.vertices:
        b = tuple(v.co)
        u = coords.to_unity(b)
        if u[1] < field.min_height:
            out.extend(b)
            continue
        o = field.offset(u, stage)
        out.extend(coords.to_blender(coords.add(u, o)))
    return out


def add_shape_keys(obj, field):
    """Adds Basis + dent1..dentN shape keys to obj. Returns the keys (without Basis)."""
    obj.shape_key_add(name="Basis", from_mix=False)
    keys = []
    for stage in range(1, field.stages + 1):
        key = obj.shape_key_add(name="dent%d" % stage, from_mix=False)
        key.data.foreach_set("co", stage_coordinates(obj, field, stage))
        keys.append(key)
    return keys


def stage_object(obj, key, name, collection):
    """Copy of obj's mesh with key's positions baked in and no shape keys (same vertex/polygon/loop order)."""
    import bpy

    mesh = obj.data.copy()
    mesh.name = name
    copy = bpy.data.objects.new(name, mesh)
    collection.objects.link(copy)
    co = [0.0] * (len(key.data) * 3)
    key.data.foreach_get("co", co)
    copy.shape_key_clear()
    mesh.vertices.foreach_set("co", co)
    mesh.update()
    if copy.name != name or mesh.name != name:
        raise ValueError("dents: name clash for %s" % name)
    base = obj.data
    if (len(mesh.vertices), len(mesh.polygons), len(mesh.loops)) != (len(base.vertices), len(base.polygons), len(base.loops)):
        raise ValueError("dents: %s topology differs from %s" % (name, obj.name))
    for a, b in zip(mesh.loops, base.loops):
        if a.vertex_index != b.vertex_index:
            raise ValueError("dents: %s loop order differs" % name)
    return copy

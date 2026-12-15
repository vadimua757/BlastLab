"""Box-projected UVs in metres (1 UV unit = 1 m) in Unity space, with a seeded offset per object so neighbouring
pieces do not repeat the same texture area. Each triangle is projected on the plane of its dominant normal axis."""

import random

from . import coords

LAYER = "UVMap"


def box_project(obj, seed):
    """Writes the UV layer of obj (triangulated mesh). Offsets come from random.Random(seed)."""
    rng = random.Random(seed)
    offset = (rng.random() * 4.0, rng.random() * 4.0)
    mesh = obj.data
    layer = mesh.uv_layers.get(LAYER) or mesh.uv_layers.new(name=LAYER)
    data = layer.data
    verts = mesh.vertices
    for poly in mesh.polygons:
        n = coords.to_unity(tuple(poly.normal))
        ax, ay, az = abs(n[0]), abs(n[1]), abs(n[2])
        for li in poly.loop_indices:
            p = coords.to_unity(tuple(verts[mesh.loops[li].vertex_index].co))
            if ax >= ay and ax >= az:
                u, v = p[2], p[1]
            elif ay >= az:
                u, v = p[0], p[2]
            else:
                u, v = p[0], p[1]
            data[li].uv = (u + offset[0], v + offset[1])

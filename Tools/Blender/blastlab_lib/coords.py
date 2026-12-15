"""Unity <-> Blender space.

Scripts author geometry in Unity space: metres, +X = front of the object, +Y = up, +Z = the object's left side,
pivot at the bottom centre (same as YardPropsBuilder). The FBX export (export.py: axis_forward -Z, axis_up Y,
bake_space_transform True) plus the Unity 6000.6 importer (bakeAxisConversion) give identity nodes and

    unity = (blender.x, blender.z, blender.y)          blender = (unity.x, unity.z, unity.y)

(verified by importing into Unity 6000.6: hood.x > 0, door_left.z > 0, all nodes identity). The mapping is its own
inverse and a mirror (determinant -1), so face windings are reversed when a mesh is created; normals stay outward.
"""

import math

CELL_SIZE = 0.5  # ObjectAuthoring.CellSize, metres


def to_blender(p):
    return (p[0], p[2], p[1])


def to_unity(p):
    return (p[0], p[2], p[1])


def footprint(cells):
    """Footprint in metres for a SizeInCells triple."""
    return tuple(c * CELL_SIZE for c in cells)


# ---------- small vector helpers (Unity space, plain tuples) ----------

def add(a, b):
    return (a[0] + b[0], a[1] + b[1], a[2] + b[2])


def sub(a, b):
    return (a[0] - b[0], a[1] - b[1], a[2] - b[2])


def mul(a, s):
    return (a[0] * s, a[1] * s, a[2] * s)


def dot(a, b):
    return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]


def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def norm(a):
    length = math.sqrt(dot(a, a))
    return (a[0] / length, a[1] / length, a[2] / length)


def frame_quaternion(x_axis, y_axis):
    """Unity Quaternion (x, y, z, w) of the rotation whose X and Y axes are the given directions (Z = X x Y).

    Same as YardPropsBuilder.Frame (Quaternion.LookRotation(Cross(x, y), y)); w >= 0.
    """
    z = norm(cross(x_axis, y_axis))
    y = norm(y_axis)
    x = cross(y, z)
    m00, m01, m02 = x[0], y[0], z[0]
    m10, m11, m12 = x[1], y[1], z[1]
    m20, m21, m22 = x[2], y[2], z[2]
    trace = m00 + m11 + m22
    if trace > 0.0:
        s = math.sqrt(trace + 1.0) * 2.0
        q = ((m21 - m12) / s, (m02 - m20) / s, (m10 - m01) / s, 0.25 * s)
    elif m00 > m11 and m00 > m22:
        s = math.sqrt(1.0 + m00 - m11 - m22) * 2.0
        q = (0.25 * s, (m01 + m10) / s, (m02 + m20) / s, (m21 - m12) / s)
    elif m11 > m22:
        s = math.sqrt(1.0 + m11 - m00 - m22) * 2.0
        q = ((m01 + m10) / s, 0.25 * s, (m12 + m21) / s, (m02 - m20) / s)
    else:
        s = math.sqrt(1.0 + m22 - m00 - m11) * 2.0
        q = ((m02 + m20) / s, (m12 + m21) / s, 0.25 * s, (m10 - m01) / s)
    if q[3] < 0.0:
        q = (-q[0], -q[1], -q[2], -q[3])
    return q


IDENTITY = (0.0, 0.0, 0.0, 1.0)

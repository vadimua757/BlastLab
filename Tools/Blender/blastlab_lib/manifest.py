"""Sidecar <id>.parts.json (format 1) and the canonical mesh hash.

Format 1 (fixed in TASK 016a.1; Unity reads it with JsonUtility, see Tools/Blender/README.md):
{
  "format": 1, "id": "<object id>", "blender": "5.3.1",
  "slots": ["Paint", "Rubber", "Accent"],               # material names in the FBX = YardPropsBuilder slots
  "dims": {"wallHalf": .., "boardThickness": .., "wallHeight": ..},  # shed only (all > 0); omitted for the sedan
  "parts": [ {                                           # build order
      "name": "<FBX object / mesh name>", "group": "body | <AssemblyConfig part name> | <shed group>",
      "wall": "", "board": -1,
      "frame": {"x": 0, "y": 0, "z": 0, "w": 1},         # piece frame, Unity-space quaternion (never zero)
      "stageOf": "", "stage": 0,                         # dent stage meshes: base piece name and 1..N
      "triangles": 0, "hash": "<sha256 of the canonical mesh>" } ]
}
"""

import hashlib
import json
import struct

from . import coords

FORMAT = 1
QUANT = 1e-6  # metres / UV units


def _q(value):
    return int(round(value / QUANT))


def mesh_hash(obj):
    """SHA-256 of vertex positions (Unity space), triangles, per-triangle material names, sharp edges and UVs,
    quantised to 1e-6, in mesh order. Independent of FBX writer metadata."""
    mesh = obj.data
    h = hashlib.sha256()
    h.update(struct.pack("<3i", len(mesh.vertices), len(mesh.polygons), len(mesh.loops)))
    for v in mesh.vertices:
        u = coords.to_unity(tuple(v.co))
        h.update(struct.pack("<3q", _q(u[0]), _q(u[1]), _q(u[2])))
    names = [m.name for m in mesh.materials]
    for poly in mesh.polygons:
        h.update(struct.pack("<%di" % len(poly.vertices), *poly.vertices))
        h.update(names[poly.material_index].encode("utf-8") + b"\0")
    sharp = mesh.attributes.get("sharp_edge")
    if sharp is not None:
        for k, item in enumerate(sharp.data):
            if item.value:
                e = mesh.edges[k].vertices
                h.update(struct.pack("<2i", min(e[0], e[1]), max(e[0], e[1])))
    layer = mesh.uv_layers.active
    if layer is not None:
        for item in layer.data:
            h.update(struct.pack("<2q", _q(item.uv[0]), _q(item.uv[1])))
    return h.hexdigest()


def part_entry(obj, group, frame=coords.IDENTITY, wall="", board=-1, stage_of="", stage=0):
    return {
        "name": obj.name,
        "group": group,
        "wall": wall,
        "board": board,
        "frame": {"x": round(frame[0], 7) + 0.0, "y": round(frame[1], 7) + 0.0,
                  "z": round(frame[2], 7) + 0.0, "w": round(frame[3], 7) + 0.0},
        "stageOf": stage_of,
        "stage": stage,
        "triangles": len(obj.data.polygons),
        "hash": mesh_hash(obj),
    }


def write(path, object_id, blender_version, slots, parts, dims=None):
    data = {"format": FORMAT, "id": object_id, "blender": blender_version, "slots": list(slots)}
    if dims is not None:
        for key in ("wallHalf", "boardThickness", "wallHeight"):
            if not dims.get(key, 0.0) > 0.0:
                raise ValueError("manifest: dims.%s must be > 0" % key)
        data["dims"] = dims
    data["parts"] = parts
    for part in parts:
        f = part["frame"]
        if abs(f["x"]) + abs(f["y"]) + abs(f["z"]) + abs(f["w"]) < 0.5:
            raise ValueError("manifest: zero frame on %s" % part["name"])
    text = json.dumps(data, indent=2, ensure_ascii=True) + "\n"
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)

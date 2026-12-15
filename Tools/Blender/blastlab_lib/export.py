"""Scene reset and deterministic FBX export.

Determinism patches (fail loudly when the exporter changes):
- io_scene_fbx.export_fbx_bin.fbx_header_elements gets a fixed time (2026-01-01 00:00:00) instead of now().
- io_scene_fbx.fbx_utils uses hash(key) for FBX object UUIDs; Blender's Python ignores PYTHONHASHSEED and randomises
  str hashes per run, so `hash` in that module is replaced by a stable SHA-256 based hash of the key.
"""

import datetime
import hashlib
import inspect

import bpy

FIXED_TIME = datetime.datetime(2026, 1, 1, 0, 0, 0)

SLOT_COLORS = {  # viewport colours only; Unity assigns its own materials by slot name
    "Paint": (0.42, 0.47, 0.52, 1.0),
    "Rubber": (0.055, 0.055, 0.06, 1.0),
    "Accent": (0.07, 0.095, 0.115, 1.0),
    "Main": (0.45, 0.36, 0.26, 1.0),
    "Trim": (0.5, 0.5, 0.5, 1.0),
}


def clear_scene():
    """Removes everything the factory startup file brings (objects, meshes, materials, cameras, lights, ...)."""
    for collection in (bpy.data.objects, bpy.data.meshes, bpy.data.materials, bpy.data.cameras, bpy.data.lights,
                       bpy.data.images, bpy.data.textures, bpy.data.node_groups, bpy.data.actions):
        for item in list(collection):
            collection.remove(item)
    for child in list(bpy.context.scene.collection.children):
        bpy.data.collections.remove(child)
    scene = bpy.context.scene
    scene.unit_settings.system = 'METRIC'
    scene.unit_settings.scale_length = 1.0
    scene.unit_settings.length_unit = 'METERS'
    return scene.collection


def make_materials(slot_names):
    for name in slot_names:
        material = bpy.data.materials.new(name)
        if material.name != name:
            raise ValueError("export: material name clash %s" % material.name)
        material.diffuse_color = SLOT_COLORS.get(name, (0.8, 0.8, 0.8, 1.0))


def _stable_hash(key):
    digest = hashlib.sha256(repr(key).encode("utf-8")).digest()
    return int.from_bytes(digest[:8], "little") & ((1 << 63) - 1)


def patch_fbx_exporter():
    import io_scene_fbx.export_fbx_bin as fbx_bin
    import io_scene_fbx.fbx_utils as fbx_utils

    params = list(inspect.signature(fbx_bin.fbx_header_elements).parameters)
    if params != ["root", "scene_data", "time"]:
        raise RuntimeError("export: fbx_header_elements signature changed: %s" % params)
    if getattr(fbx_bin.fbx_header_elements, "_blastlab_fixed", False) is False:
        original = fbx_bin.fbx_header_elements

        def fixed(root, scene_data, time=None):
            return original(root, scene_data, FIXED_TIME)

        fixed._blastlab_fixed = True
        fbx_bin.fbx_header_elements = fixed

    source = inspect.getsource(fbx_utils._key_to_uuid)
    if "hash(key)" not in source:
        raise RuntimeError("export: fbx_utils._key_to_uuid no longer uses hash(key); update the determinism patch")
    fbx_utils.hash = _stable_hash  # module global shadows the builtin inside _key_to_uuid
    fbx_utils._keys_to_uuids.clear()
    fbx_utils._uuids_to_keys.clear()


def check_scene_rules(object_names):
    """Identity transforms, no parents, mesh name == object name, no '.001' style names, only listed objects."""
    names = sorted(o.name for o in bpy.data.objects)
    if names != sorted(object_names):
        raise ValueError("export: scene objects differ from the contract")
    for obj in bpy.data.objects:
        if obj.type != 'MESH' or obj.parent is not None:
            raise ValueError("export: %s must be a mesh without parent" % obj.name)
        if obj.data.name != obj.name:
            raise ValueError("export: mesh of %s is named %s" % (obj.name, obj.data.name))
        if obj.data.shape_keys is not None:
            raise ValueError("export: %s still has shape keys" % obj.name)
        if any(abs(c) > 0.0 for c in obj.location) or any(abs(c) > 0.0 for c in obj.rotation_euler) or \
                any(abs(c - 1.0) > 0.0 for c in obj.scale):
            raise ValueError("export: %s transform is not identity" % obj.name)
        if "." in obj.name:
            raise ValueError("export: bad name %s" % obj.name)


def export_fbx(path):
    patch_fbx_exporter()
    result = bpy.ops.export_scene.fbx(
        filepath=path,
        check_existing=False,
        use_selection=False,
        use_visible=False,
        use_active_collection=False,
        object_types={'MESH'},
        use_mesh_modifiers=True,
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_UNITS',
        use_space_transform=True,
        bake_space_transform=True,
        axis_forward='-Z',
        axis_up='Y',
        mesh_smooth_type='OFF',
        use_subsurf=False,
        use_mesh_edges=False,
        use_tspace=False,
        use_triangles=True,
        use_custom_props=False,
        colors_type='NONE',
        add_leaf_bones=False,
        bake_anim=False,
        path_mode='STRIP',
        embed_textures=False,
        batch_mode='OFF',
        use_metadata=True,
    )
    if result != {'FINISHED'}:
        raise RuntimeError("export: FBX export failed: %s" % result)

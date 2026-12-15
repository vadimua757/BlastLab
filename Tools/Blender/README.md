# Tools/Blender — yard models (TASK 016)

The yard props are modelled by Python scripts running in Blender **5.3.1** in background mode. The scripts write FBX
and a JSON sidecar to `Assets/_BlastLab/Art/Models/Yard/Source/`, and both are committed. Unity
(`BlastLab ▸ Build Yard Props`) reads them, so Unity, CI and Android builds never need Blender. `.blend` files are not
created or committed.

## Commands

```powershell
# Build every object into Assets/_BlastLab/Art/Models/Yard/Source (the committed files)
pwsh Tools/Blender/build_all.ps1
# Other Blender, other folder, one object
pwsh Tools/Blender/build_all.ps1 -Blender "D:\Blender 5.3\blender.exe" -Out Tools/Blender/out/try -Only prop_car_sedan
# Build twice and compare the SHA-256 of each output between runs and with the committed files
pwsh Tools/Blender/verify_determinism.ps1
```

You can set the Blender path with `-Blender`, or with the environment variable `BLASTLAB_BLENDER`. The default is
`C:\Program Files\Blender Foundation\Blender 5.3\blender.exe`.

`build_all.ps1` logs `blender --version` and stops unless the version is 5.3.x. It warns on any patch other than 5.3.1.
Each object is then built with:

```
blender -b --factory-startup --python-exit-code 1 -P <id>.py -- --out <dir>
```

| Script | Output | Status |
|---|---|---|
| `prop_car_sedan.py` | `prop_car_sedan.fbx`, `prop_car_sedan.parts.json` | 016a.1 |
| `block_shed_wood.py` | `block_shed_wood.fbx`, `block_shed_wood.parts.json` | 016a.2 |

`Tools/Blender/out/` is scratch space and is ignored by git.

## Library (`blastlab_lib/`)

| Module | Purpose |
|---|---|
| `version.py` | `bpy.app.version[:2] != (5, 3)` → exit code 3; another patch version → warning |
| `coords.py` | Unity ↔ Blender space, cell size, `frame_quaternion` (same as `YardPropsBuilder.Frame`) |
| `geo.py` | closed shells in Unity space: loft, revolve, prism, (chamfered) box. Also: its own ear-clip for caps (no zero-area triangles), Blender objects via bmesh, the closed-manifold check |
| `uv.py` | box projection in metres (1 UV = 1 m), offset seeded per object |
| `dents.py` | procedural dent stages (shape keys → stage objects) |
| `manifest.py` | sidecar format 1, canonical mesh hash |
| `export.py` | scene reset, materials, scene rules, FBX export with determinism patches |

## Conventions (name contract)

- **Space.** Scripts author geometry in Unity space: metres, +X = front, +Y = up, +Z = the object's left side, pivot at the bottom centre. The axes match `YardPropsBuilder`.
- **Blender mapping.** `blender = (x_unity, z_unity, y_unity)` and `unity = (x_blender, z_blender, y_blender)`. The mapping is its own inverse and a mirror (det −1), so face windings are reversed when a mesh is created.
- **Unity import** (`YardModelImportRules`): FBX export with `axis_forward -Z`, `axis_up Y`, `bake_space_transform True`, `apply_unit_scale`, `FBX_SCALE_UNITS`, `global_scale 1`. Unity 6000.6 uses `useFileScale`, `bakeAxisConversion` and `globalScale 1`. Verified in Unity: every node has an identity transform, `hood.x > 0` and `door_left.z > 0`. With `bake_space_transform False`, every node carried a +90° X rotation and the car was turned 180° about Y.
- **Objects.** Each part is one object with an identity transform and no parent. The object name equals the mesh name, and both equal the Unity piece name. No `.001` suffixes, and no `__` except `__dentN`.
- **Mesh.** Each part is a closed manifold made only of triangles. It is triangulated in bmesh before any shape key (quads `FIXED`, n-gons by our ear clip; never `BEAUTY`). Faces are smooth. The `sharp_edge` attribute comes from `Mesh.set_sharp_from_angle(40°)`.
- **Materials.** Material names are the slot names, and each object gets only the slots it uses, in slot order. Sedan slots: `Paint`, `Rubber`, `Accent` (= `Car_Paint`, `Rubber_Dark`, `Glass_Tinted` in `YardPropsBuilder`). Shed slots: `Main`, `Trim`.
- **Order.** Scripts emit everything in contract order, with no set iteration and `random.Random(seed)` only.

### Sedan (`prop_car_sedan`, 9×3×4 cells = 4.5×1.5×2 m)

| Group (sidecar `group`) | Objects (pieces) |
|---|---|
| `body` | `body_front`, `body_middle`, `body_rear`, `body_cabin_front`, `body_cabin_rear` |
| `wheel_fl`, `wheel_fr`, `wheel_rl`, `wheel_rr` | same name |
| `door_left`, `door_right`, `hood`, `trunk` | same name |
| `glass_windshield` | `windshield_0..3` |
| `glass_rear` | `rear_glass_0..2` |
| `glass_side_left` / `glass_side_right` | `glass_side_left_front`, `glass_side_left_rear` / `glass_side_right_front`, `glass_side_right_rear` |
| `body` (dent stages) | `<body piece>__dent1`, `<body piece>__dent2` (`stageOf` = body piece, `stage` = 1/2) |

Glass frames: windshield and rear glass shards use the pane frame (X across the car, Y along the slope, as in
`YardPropsBuilder.GlassPane`). Side panes use a frame tilted with the cabin side. Every other piece has an identity frame.

## Dents

Dents are generated procedurally in `dents.py` with a seed. Only the body pieces get dents.

- The offset is a function of position only: seeded Gaussian blobs, pointing inwards. Vertices that two pieces share at a cut therefore move together, and the seams stay closed.
- Vertices below `DentMinHeight` = 0.32 m are fixed, bit-exact. Above that, dents fade in up to 0.50 m.
- The deepest offset is 0.095 m (`DentDepth` 0.1). Stage 2 is never shallower than stage 1.
- A position mask turns dents off under parts that do not deform: hood, trunk, glass and the front doors. Otherwise those parts would float above a dented body.
- Each stage is a copy of the base mesh with the shape key's positions and no shape keys. It has the same vertices, polygons and loops in the same order, and the same UVs and sharp edges.

## Sidecar `<id>.parts.json` (format 1)

```json
{ "format": 1, "id": "prop_car_sedan", "blender": "5.3.1", "slots": ["Paint", "Rubber", "Accent"],
  "parts": [ { "name": "body_front", "group": "body", "wall": "", "board": -1,
               "frame": {"x": 0, "y": 0, "z": 0, "w": 1}, "stageOf": "", "stage": 0,
               "triangles": 438, "hash": "<sha256>" } ] }
```

- `parts` are in build order: body pieces, then the AssemblyConfig parts with their pieces, then all `__dent1`, then all `__dent2`.
- `frame` is a Unity-space quaternion object, never zero.
- `board` is always written; −1 means not a board.
- `dims` (`wallHalf`, `boardThickness`, `wallHeight`, all > 0) is written for the shed only.
- `hash` is a SHA-256 of the mesh in mesh order: positions (Unity space), triangles, material names, sharp edges and UVs, quantised to 1e-6. It does not depend on FBX metadata.
- Game logic (kinds, integrity, detach stages, shed variants) stays in C#.

## Determinism and tolerances

- **FBX timestamp.** `export_fbx_bin.fbx_header_elements` is patched to the fixed time 2026-01-01 00:00:00.
- **Object UUIDs.** The FBX exporter derives them from `hash(key)`. Blender's Python ignores `PYTHONHASHSEED` and randomises string hashes, so `fbx_utils.hash` is replaced by a SHA-256 hash of the key.
- **Fail loudly.** Both patches raise an error if the exporter's code changes.
- **Expected result.** On the same Blender build, two runs give byte-identical `.fbx` and `.parts.json`; `verify_determinism.ps1` checks this.
- **Other versions.** Another Blender version may legitimately change bytes. Treat it as a model change: rebuild, then review the diff and the sidecar hashes.

Each object script also checks its own build. The build fails on:

- an open or degenerate mesh;
- the triangle budget, counting every dent stage as its own mesh (sedan ≤ 6000);
- the footprint or orientation;
- part centre and extents more than ±0.10 m from the 014b assets (`Yard016aBaseline.json`);
- piece volumes more than ±25 % from the baseline;
- dent rules (fixed vertices, depth, stage order).

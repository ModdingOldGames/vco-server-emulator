# Voyage Century Online (2007 beta 1.21) client resource formats

Reverse-engineered for OpenVCO. Readers live in `src/OpenVCO.Formats` (netstandard2.1), the inspection tool
in `tools/OpenVCO.Dump`, and tests in `tests/OpenVCO.Formats.Tests`.

How this was established: the client's own data (survey over every file, see the end of this document) plus
clean-room static analysis of `voyage/DLL/Geometry.dll` (GM loader), `DX8Render.dll` (texture loader),
`Animation.dll` (AN/BON loader and pose evaluation) and `GameProj.dll` (scene/COL glue) with Ghidra 12.1.4. Only
behaviour is described here; no decompiled code was copied.

Confidence: **confirmed** = read from the loader code and true for every shipped file; **verified** = inferred from
data and checked over all files (or by rendering); **guess** = plausible, not proven.

All numbers are little-endian. "string offset" means a byte offset into the GM string table.

## Coordinate system and conventions

* Direct3D 8, **left-handed, +Y up** (verified). Default D3D culling (CCW culled), so front faces are **clockwise**:
  for 94.4% of the 11.9 M triangles `dot(cross(b-a, c-a), vertexNormal) > 0` in raw coordinates. The remaining
  ones are double-sided or flipped decals. The technique files (`voyage/DLL/Techniques/**/*.sha`) set
  `CullMode = none` for most materials, so the renderer often draws both sides.
* Matrices are D3DX **row-vector** matrices (`v' = v * M`, translation in row 4). This is the same layout as
  `System.Numerics.Matrix4x4`. Quaternions are D3DX `(x, y, z, w)` and `Matrix4x4.CreateFromQuaternion` gives the same
  matrix as `D3DXMatrixRotationQuaternion`.
* Texture coordinates: D3D, so v = 0 is the **top** row of the image. The .tx level data is stored top row first.
* Units: metres, more or less. A character is about 1.75 high, and Athens is about 460 x 490.
* **Unity** is also left-handed with +Y up, so positions, normals and winding can be used as they are (Unity's front
  faces are clockwise too). Two changes are needed:
  * Flip v: `uv.y = 1 - v`. Uploading a top-first DXT image as-is instead leaves the texture vertically flipped.
  * Transpose D3D row-vector matrices into Unity's column-vector form. Quaternions need no change.
* **glTF** (used by the dumper) is right-handed with +Y up. The dumper negates Z of positions and normals, mirrors
  matrices with `S*M*S` where `S = diag(1,1,-1)`, and maps quaternions `(x,y,z,w) -> (-x,-y,z,w)`. Mirroring reverses
  the winding, so the dumper swaps the 2nd and 3rd index of every triangle to keep counter-clockwise front faces.

## TX textures (`*.tga.tx`, `*.bmp.tx`)

17,502 files, all parse (confirmed by `DX8Render.dll` and the survey). The original extension (.tga or .bmp) only
records the source image and has no effect.

| Offset | Type | Meaning |
|---|---|---|
| 0x00 | u32 | flags. 0 = 2D texture. Bit 0 (0x1) = a palette follows the header (Storm behaviour; no shipped file). Bit 1 (0x2) = cube map. For cube maps, bits 10..15 select the faces +X,-X,+Y,-Y,+Z,-Z (DDSCAPS2-style; 0xFE02 = cube map, all faces); a cube map without face bits stores all six faces in the engine's own order (below). |
| 0x04 | i32 | width |
| 0x08 | i32 | height |
| 0x0C | i32 | mip level count for 2D textures. Cube maps with face bits store 6 here (the face count) with 1 level per face. |
| 0x10 | u32 | D3DFORMAT: 21 A8R8G8B8, 22 X8R8G8B8, 23 R5G6B5, 25 A1R5G5B5, 26 A4R4G4B4, or FourCC 'DXT1' / 'DXT3' / 'DXT5' (the loader also accepts DXT2/4; none ship) |
| 0x14 | i32 | byte size of the top level ("linear size"); always equals the computed size |
| 0x18 | ... | level data: for each face, for each level, the exact LockRect payload (DXT blocks, or packed pixels with no row padding), largest level first. Level sizes are `max(1,w>>i) x max(1,h>>i)`; DXT levels round up to whole 4x4 blocks. |

* Survey counts: DXT1 7691, R5G6B5 3821, A8R8G8B8 2996, DXT5 1303, DXT3 924, X8R8G8B8 335, A1R5G5B5 217, A4R4G4B4 215.
* Cube maps: ten 64x64 A8R8G8B8 files with flags 0xFE02 (6 faces x 1 level; environment and bump maps under
  `TEXTURES/object`). One file, `object/40002092.bmp.tx`, has flags 0x2, no face bits, and 6 faces x 4 DXT1
  levels. This is the Storm engine's own cube layout (Storm behaviour: six full mip chains in the order front, right, back,
  left, top, bottom = +Z, +X, -Z, -X, +Y, -Y). VCO's face-bit variant (0xFE02) is Snail's. `TxTexture.CubeFaces` gives the
  face of every stored face for both layouts (`IsStormCubeLayout`, `FaceIndex`). The reader works out the level count
  from the data size.
* **Palette** (Storm behaviour): with flag bit 0, 256 palette entries of 4 bytes (R, G, B, a Windows PALETTEENTRY flag
  byte, not alpha) follow the 24-byte header, before the level data. It goes with format P8 (41). The engine's format
  list also has L8 (50), V8U8 (60) and L6V5U5 (61); the reader and CPU decoder accept all four. No shipped file uses any
  of them or the palette flag (survey).
* At a lower texture quality, Storm skips top mip levels until a side is 32 or less.
* The loader can skip the top levels at lower texture quality: it seeks forward using the size field.
* Pixel byte order (memory): A8R8G8B8 = B,G,R,A; 16-bit formats are little-endian words.
* DXT1 with `c0 <= c1` uses 1-bit alpha (index 3 = transparent black). Scenes rely on it for foliage.

API: `TxTexture.Load/Read` returns `Format`, `Width`/`Height`, `Faces[face][level]` (raw bytes, ready for
`Texture2D.LoadRawTextureData` with `TextureFormat.DXT1/DXT5`) and `DecodeRgba32(level, face)` (CPU decoder).

## GM models (`*.GM` / `*.gm`, "50.1")

6,230 files (scenes, objects, ships, actors, effects). All parse with no leftover bytes. The layout is confirmed by
the loader in `Geometry.dll`.

### Header (0x48 bytes)

| Offset | Type | Meaning |
|---|---|---|
| 0x00 | char[4] | "50.1" (the loader rejects anything else: "invalid version") |
| 0x04 | u32 | flags. Bit 1 = a collision block follows the vertex buffers (all scene geometry, 3,156 files). Other bits are unused. |
| 0x08 | i32 | string table size in bytes |
| 0x0C | i32 | name count |
| 0x10 | i32 | texture count |
| 0x14 | i32 | material count |
| 0x18 | i32 | light count |
| 0x1C | i32 | label count |
| 0x20 | i32 | object count |
| 0x24 | i32 | triangle count |
| 0x28 | i32 | vertex buffer count |
| 0x2C | float[3] | bounding-box size (max - min) (verified: 6,213 of 6,230 files match exactly) |
| 0x38 | float[3] | bounding-box centre |
| 0x44 | float | bounding-sphere radius |

### Body, in file order

1. **String table**: `stringSize` bytes of NUL-terminated names (exporter node, material and texture names).
2. **Name table**: `nameCount` x i32 string offsets (every distinct string; informational).
3. **Texture table**: `textureCount` x i32 string offsets. A name like `KA004t.tga` refers to the file `KA004t.tga.tx`.
4. **Materials**, 56 bytes each:

   | +0x00 | i32 | string: parent (multi-)material name |
   |---|---|---|
   | +0x04 | i32 | string: sub-material name |
   | +0x08 | float[4] | **diffuse, specular, specular power (gloss), self-illumination** (Storm behaviour: the engine builds a D3D material with grey diffuse and specular and Power = gloss; self-illumination is unused). 0.70: scenes (0.4, 0.6, 10, 0) or (0.5, 0.5, 316, 0); actors (0.5, 0.5, 0, 0). `GmMaterial.Diffuse/Specular/Power/SelfIllumination`. |
   | +0x18 | i32[4] | layer kinds: 0 = unused, 1 = base map, 2/3 = extra maps (detail/bump; the second layer of terrain materials; kind 3 is a VCO addition, Storm knows 1 and 2). How the client draws them: "GM material layers" below. |
   | +0x28 | i32[4] | layer texture index into the texture table (-1 when unused). The loader resolves these to texture handles. |

   **GM material layers** (Geometry.dll material setup and DX8Render.dll device defaults, read in Ghidra; 0.70 survey of
   7,633 GM files: kinds `1,0,0,0` 23,668 objects, `1,2,0,0` 3,504 (in 2,375 files: terrain, ground decals, buildings),
   `3,0,0,0` 576, `3,3,0,0` 359, `3,3,3,0` 18, `1,2,2,2` 1). The loader keeps the record as kinds + texture handles; the
   per-draw setup then programs the D3D8 texture stages from the kinds alone (the value 2 vs 3 of a later layer does not
   matter, only non-zero):

   * Device defaults (DX8Render, after device creation): every stage `i` samples **texture coordinate set `i`**
     (TEXCOORDINDEX = stage), linear min/mag/mip filters, COLORARG1 = current, COLORARG2 = texture; the per-frame state
     reset gives stage 0 an anisotropic min filter (max anisotropy 3) and leaves later stages linear.
   * Stage 0 colour op from layer 0's kind: 3 = MODULATE, 4 = SUBTRACT, 5 = ADDSIGNED, otherwise MODULATE2X when layer 1
     is unused and **SELECTARG2 (the texture alone)** when layer 1 is used. Arguments: the diffuse (vertex colour = baked
     COL for scene models) and the texture, or the texture factor when the material carries one. Alpha = texture alpha.
   * Layer 1 used (and the card has at least 3 stages): stage 1 = **ADDSIGNED** (current + layer-1 texel - 0.5) on texture
     coordinate set 1, then the next stage = **MODULATE2X** of the result with the diffuse. Layer 2 likewise adds a stage
     (ADDSIGNED, set 2) before the final MODULATE2X. Fewer than 3 stages: the detail is skipped and stage 1 does the
     MODULATE2X with the diffuse. Stages after layer 0 have their alpha op disabled.
   * So a two-layer terrain pixel is `saturate(saturate(base + detail - 0.5) * COL * 2)` in the stages' gamma-space
     fixed point: a per-scene painted colour map (low texel density) plus a tiled, mid-grey (mean ~135/255) detail
     texture that only adds signed high-frequency structure. The `.sha` techniques used by scenes (`island`, city
     `base`) set no stage-1 states, so the material setup decides; a technique that does set them (`island_lightmap`
     ColorOp[1] = modulate, `lightmap`, `doubletex`) sets its states before `Render.Draw`; the material setup inside the
     draw then (presumably, order inferred from the call path) overrides the colour ops it touches.
   * Example: Athens Suburb (scene 1024999, `MODELS/scene/024/999/1024999.gm`, 52 objects). Its main ground object uses
     material 18 = `yddi.bmp` (2048x2048 DXT1, UV set 0 spans the whole ~470 m walkable area once: **~4.4 texels/m**) +
     `sdtjw03.BMP` (512x512, UV set 1 repeating every 8.7 m: ~59 texels/m). The outer hills use `kxj08.bmp` (1024x512,
     31 m per repeat) + `sdtjw04.tga` (512, 20 m), the far ring `kxj001.BMP` (512, 81 m) + `sdtjw04.tga`. Buffer 1 of
     the GM (the two-layer objects) has 2 UV sets; buffer 0 (single-layer) has 1.
   * Mip chains: the .tx chains stop at the 4x4 level (256x256 -> 7 levels) and DX8Render creates textures with the
     file's level count (a texture-quality setting may skip top levels). Renderers must accept partial chains.

5. **Lights**, 80 bytes each. Only 9 files have them, all "firelight" point lights. The record is the Storm engine's
   geometry light (Storm behaviour), which the engine turns into a live point light (`GmLight`):

   | +0x00 | i32 | flags (bit 0 = casts shadows; 0 in all files) |
   |---|---|---|
   | +0x04 | i32 | type: 0 point, 1 spot, 2 directional (0 in all files) |
   | +0x08 | i32 | string: group name. The loader replaces this field with a handle. |
   | +0x0C | i32 | string: name |
   | +0x10 | float[3] | colour RGB 0..1 |
   | +0x1C | float | range (4..18) |
   | +0x20 | float[3] | position (model space) |
   | +0x2C | float[3] | attenuation constant, linear, quadratic: Direct3D intensity 1 / (a0 + a1 d + a2 d^2) within the range (e.g. 9, 0.01, 0.01) |
   | +0x38 | float | inner cone angle (spot) |
   | +0x3C | float | outer cone angle (spot) |
   | +0x40 | float | falloff (spot) |
   | +0x44 | float[3] | direction (spot, directional). On the shipped point lights +0x38..+0x4F hold exporter garbage. |

6. **Labels** (attachment points / locators), 108 bytes each:

   | +0x00 | i32 | string: node name. For actors this is the bone name ("Bip01 R Hand"); in scene `locator` models it is a group name ("locator"). |
   |---|---|---|
   | +0x04 | i32 | string: label name ("s_weapon", "s_head", "s_rfoot", "out", ...) |
   | +0x08 | i32 | 0 |
   | +0x0C | float[16] | 4x4 row-vector matrix (the label frame). On actors it is relative to the bone, and the client attaches weapons, heads and effects there; animation events name labels, e.g. `"t, 139, s_head"`. |
   | +0x4C | i32[4] | bones: slot 0 is the skeleton bone index the label follows (e.g. 19 = R Hand in the 26-bone human skeleton) (verified); slots 1..3 are zero or garbage |
   | +0x5C | float[4] | bone weights (Storm behaviour: the loader copies bones and weights as two 16-byte blocks). Zero or garbage in VCO, except `RigidBone` labels, whose small ints sit in these slots (a VCO reuse or junk; `GmLabel.Bones/Weights`, raw in `Tail`). |

   **Locators** (Storm behaviour): label groups are point sets; a point's position is matrix row 4 and its facing about +Y is
   atan2(m31, m33), the X and Z of the forward row (0 = +Z, clockwise from above). `GmLabel.Yaw/YawTenths`; see
   "Locators" below.

7. **Objects** (mesh parts), 104 bytes each. Vertices are already in model space; objects have **no transform or pivot**.

   | +0x00 | i32 | string: parent name (normally "") |
   |---|---|---|
   | +0x04 | i32 | string: node name |
   | +0x08 | u32 | flags (Storm behaviour, `GmObjectFlags`): 0x1 visible (drawn; the engine skips objects without it), 0x2 static light, 0x4 dynamic light, 0x8 casts shadow, **0x10 part of the collision tree**, 0x20 vertex weights, 0x40 merged, 0x80 single-sided. 0x400 and 0x800 are VCO-only, meaning unknown (kept raw). Props 0x1, actors 0x801, scene parts 0x41F/0xC1F; 0.70 scene GMs: 0xC1F 15,565, 0x41F 3,650, 0xC0F 1,492 (drawn, not collidable), 0xC1E 125 and 0x41E 9 (**invisible collision walls**), 0x40F 81 |
   | +0x0C | float[3] | bounding-sphere centre (= object bbox centre) (verified) |
   | +0x18 | float | bounding-sphere radius |
   | +0x1C | i32 | vertex buffer index |
   | +0x20 | i32 | triangle count |
   | +0x24 | i32 | first triangle (in triangles) |
   | +0x28 | i32 | vertex count |
   | +0x2C | i32 | first vertex in the buffer. **Triangle indices are relative to it.** |
   | +0x30 | i32 | material index |
   | +0x34 | i32[8] + i32[4] | light slots and bone slots (Storm behaviour); never read by the loader (uninitialised exporter memory) |
   | +0x64 | i32 | **atriangles**: on collision objects (0x10) the inclusive running total of collision faces over the 0x10 objects in file order; the loader keeps it in a side array to map a collision face id back to (object, triangle). Garbage on other objects. Verified on every collision file of both installs (`GmModel.CollisionFaceOwner`). |

8. **Index list**: `triangleCount` x 3 x u16 (one shared list; each object uses a slice).
9. **Vertex buffer table**: `bufferCount` x {i32 type, i32 byteSize}.
10. **Vertex buffers**, back to back. Stride = `36 + 8*(type & 3) + 8*(type >> 2)` (confirmed: the loader uses this formula):

    | type | stride | layout | files |
    |---|---|---|---|
    | 0 | 36 | pos f3, normal f3, D3DCOLOR, uv0 f2 (D3DFVF_XYZ\|NORMAL\|DIFFUSE\|TEX1) | 4521 buffers |
    | 1 | 44 | ... + uv1 (TEX2) | 1201 |
    | 3 | 60 | ... + uv1..uv3 (TEX4) | 1 |
    | 4 | 44 | pos f3, **weight f1, bone indices u8[4]**, normal f3, D3DCOLOR, uv0 (XYZB2 + LASTBETA_UBYTE4) | 500 |
    | 5 | 52 | skinned + uv1 | 434 |

    * Bit 2 means skinned; bits 0-1 give the number of extra UV sets.
    * Skinned vertices use two bones: byte 0 = bone A with `weight`, byte 1 = bone B with `1 - weight`; bytes 2-3 are unused.
      Indices refer to the skeleton (.AN/.BON) bone order.
    * The vertex colour is 0xFF7F7F7F in most models; scene models get it replaced from .col files.

11. **Collision block** (only when header bit 1 is set): i32 nodeCount, i32 vertexCount, i32 faceCount, then
    * `nodeCount x 24` bytes: a BSP over the collision faces (Storm behaviour, decoded in `GmCollisionNode`):
      plane normal f3 and distance f1, then a packed u32. Its bits from the lowest are: 22 bits child base index, 1 sign bit,
      1 "has left child" bit, 4 bits face count (0..15), 2 bits right-child offset (0 = none) and 2 bits type. The left
      child (the negative side, n.p - d < 0) is node `base`; the right child is node `base + offset`. The node's face
      ids are 24-bit little-endian values stored back to back from +0x14. A node with more than one face runs on into
      the bytes of the following node records, so not every record is a node: only nodes reached from the root (node 0)
      are real (0.70: 21.6 M of 25.4 M records). Walked from the root, every child lies after its parent and in range, and
      every face id is in range, in all 3,156 (1.21) and 4,128 (0.70) collision files. Every face is reachable except 30
      of 2,800 in the 0.70 ship 2011064 (twice).
    * **Trace** (Storm behaviour): a segment walk, near side first, with a ray-triangle test on each node's faces. It returns
      the fraction along the segment, or 2.0 for a miss. `GmCollision.Trace` gives the same result as a brute-force test
      over all faces on thousands of random segments in both installs (StormSemanticsTests). Also `HeightAt` (a vertical
      trace), `LineOfSight` and `FacesInSphere` (the engine's clip query, without the polygon clipping).
    * **Scene collision** (`OpenVCO.Formats.Scenes.SceneCollision`, cached by `SceneCollisionCache`): the trees of every
      model of a scene that has one, except the walk patch, helper models (locator, sound) and water/sea techniques.
      In sea scenes the drawn island (objects 0xC0F, no collision block) is not in it: the island's collision is the
      hidden camera-patch model `small` (0xC1F, a simplified hull of ~1,500 faces; 1024003, 1001003). In towns the main
      model carries its own tree (1024002: 8,809 faces).
    * `vertexCount x 12`: welded collision positions.
    * `faceCount x 9`: three **24-bit** vertex indices per face (verified: always in range). faceCount equals the triangle
      count of the 0x10 objects; in every shipped collision file that is all the triangles. Face f is triangle
      f - (atriangles - triangles) of the first 0x10 object with f < atriangles; its corners equal that render triangle's
      positions.

### Model families

* Scenes: `MODELS/scene/<area>/<n>/`, with names `<sceneId>.gm` (terrain and buildings), `walk_patch.GM` (walkable surface
  for the server), `locator.gm` (labels), `tree`, `xiao`, `light`, `sound1`, and so on. All are in world coordinates.
* Ships: `MODELS/object/ship/<id>/`, with textures in `TEXTURES/object/ship/<variant 0..4>/`. They have many labels (masts, sails, cannons).
* Actors: `MODELS/object/<id>.GM` plus `ini/objects/<id>.ini` (see below). Body, head and equipment parts are separate GMs.
  Heads attach through the `RigidBone` label.

## Skeletal animation

Loader and pose code are in `Animation.dll` (confirmed). 115 .an, 478 .BON and 229 .ani files; all parse.

### .AN / .an: keyframes and hierarchy

| Offset | Type | Meaning |
|---|---|---|
| 0 | i32 | frameCount |
| 4 | i32 | boneCount (1..256) |
| 8 | float | frames per second (15 in 107 files, 30 in 8; the loader range-checks it) |
| 12 | i32[boneCount] | parent index (-1 for bone 0) |
| ... | f3[boneCount] | **only in 2 files** (3300037, 3300038): start joint offsets. They are detected by file size, and normally come from the .BON instead. |
| ... | f3[frameCount] | root (bone 0) translation per frame |
| ... | quat[boneCount][frameCount] | local rotation (x,y,z,w), bone-major |

One .an usually holds every action of a skeleton back to back. `man.AN`, for example, has 18,760 frames.

### .BON: bind offsets

`boneCount x f3` (offset of each joint from its parent, in the parent's local frame, Biped-style: bones run along +X),
followed by one **f3 root scale** (confirmed). The bone count is implied by the size, `(size - 12) / 12`, and must match the
.AN. In all 768 BONE/ANIMATION pairs referenced by `ini/objects` the counts match.

### Pose evaluation (confirmed from code; the bind pose was verified numerically)

```
local(b, f)  = rotation(q[b][f]); translation = BON.offset[b] (or the AN start offset, or zero)
local(0, f)  : translation = lerp(rootPos[f], rootPos[f+1]) * BON.rootScale   (component-wise)
world(b, f)  = local(b, f) * world(parent[b])                                   (row-vector)
interpolation: slerp between integer frames, lerp for the root translation
```

The root scale is what makes the stored root track fit the model. For example, man.AN frame 0 root y = 0.5008, times
3201001.BON scale y 2.1428 gives 1.0733, which is the BON root offset.

**Bind pose = frame 0** of the skeleton's .an, with the root at its BON offset. Skin matrix = `inverse(bindWorld[b]) * world(b, f)`.
Skinned GM vertices are stored in that pose (verified):
* At frame 0 every edge keeps its length exactly.
* Walking frames distort edges by about 0.4% on average (the test asserts below 5%).
* Identity bind rotations give more than 100% distortion.

Blender renders of the exported glTF show a correct standing bind pose and walking animation. The loader also allocates a
second matrix per bone for this bind data. The exact code path was not traced; confidence is high from the data.

Human skeleton (26 bones, man.AN / woman.AN with 3201xxx.BON), with sides taken from the GM labels:
* 0 Bip01 (root), 1 footsteps
* 2 pelvis, 3 spine, 12-15 spine/neck/head chain (15 = Head)
* 4-7 right leg (6 = R Foot), 8-11 left leg (10 = L Foot)
* 16-20 right arm (19 = R Hand), 21-25 left arm (24 = L Hand)

### .ani: clip list (INI text)

```
animation = man.an
[walking0]
start_time = 64        ; first frame (inclusive)
end_time   = 90        ; last frame (inclusive)
event = "asuba0_1", 170, normal     ; zero or more: sound/effect name (or "t, <id>, <label>"), frame, mode
```

* Optional keys per clip (Storm behaviour, `AnimationClip`):
  * `speed`: a rate multiplier, default 1. Playback advances 0.001 x fps / (end - start) x speed of the range per ms.
  * `type`: `normal` (start -> end), `reverse` (end -> start), `pingpong` (start -> end -> start) or
    `rpingpong`. An unknown word means normal.
  * `loop`: `true` / `false`. A missing key loops: the engine only stops at the end on an explicit `false`.
  * `data = "key", "value"`: user data.
  * Events can give the time as `N%` of the range. Times are clamped into the range, at most 8 events per action are
    kept, and the mode is `always`, `normal` (the default; also what a typo like `mormal` means) or `reverse`
    (`AnimationEvent.EventMode`, `FiresWhen`).
  * VCO adds `blendweight`, `fadein` and `fadeout`, all 0 in the data.
  * `AnimationClip.FrameAt(seconds, fps)` and `IsReversedAt` evaluate playback type, rate and loop.
* 0.70 data (animation + animation_new): `speed` on 1,786 clips, `type` on 1,001 (300 reverse, 42 pingpong, the rest
  normal), `loop` on 659 (all true). Readers that ignore `type` play 300 clips forwards that should run backwards.
* 46 clips reference frames beyond their .an (data bugs; clamp them).
* `ini/objects/<id>.ini` links a model to `ANIMATION=<ani name>` and `BONE=<bon name>`.
* `ANIMATION=GLOBAL` (475 parts) means a shared or global animation set that is not stored as a file.

## Scene definitions: `resource/ini/scenes/<sceneId>.ini`

208 files. Format: the generic INI described below. Section names are numbered (`[MODEL1]`, ...).

* **Global part (before the first section).** Bare flags `CITY`, `SEA`, `ISLAND`, `LOCATION`, `WEATHER`, and keys:
  * `VIDICON` (camera preset), `FOGTYPE`
  * `WEATHERINI`/`WEATHERDIR`, `SCENEPIC` (loading picture)
  * `SOUNDPEACE`/`SOUNDATTACK` (music), `AMBIENT`
  * `premodelnum` and `premodelN = <model>;<texture folder>` (models to preload, e.g. `object\4002031;object\`). Note: `;` is
    a separator here, not a comment.
* **`[MODELn]`.** Flags `MainModel`, `Visible` / `Unvisible` (helpers like walk_patch, locator, sound) and `UVSlide`, and keys:
  * `MODELPATH` (folder under MODELS), `FILENAME` (base name; the file is `FILENAME.GM`, any case)
  * `TEXPATH1..n` (texture folders under TEXTURES, searched in order), `LIGHTPATH` (folder of the .col files)
  * `Technic` (technique name, matching `voyage/DLL/Techniques/**/<name>.sha`: island, alpha5, grass, ...)
  * `LayerAdd` (`sun_trace:12;shadow:12`), `IsCamPatch`, `grass`, `U0`/`V0` (UV scroll speed)
  * rare ones: `MOTIVE`, `AREA`, `RENDERSTYLE`, `MODELVIS`, ship-related `MAST#`, `SAIL`, `FLAG#`
  * Models have **no position keys**: all scene geometry is authored in world coordinates.
* **Other sections.** `[Role#]`, `[SeaAni#]`, `[MainShip]` and `[TraceShip]` (scripted NPCs and ships with `POSX/Y/Z`, `ID`, `BODYTYPE`, ...).
  They are kept in the generic INI.
* **Model resolution** (verified with the survey):
  * 1,157 models are found at `MODELPATH/FILENAME.GM`.
  * 122 time-of-day models (`light`, `sound1`, `night`, `*_particles`) exist only in `MODELPATH/day/<n>/` and
    `MODELPATH/night/<n>/` (n = 3 or 4), each with its own `LIGHT_k.COL`.
  * 111 references are missing from this install (e.g. `BAIYUN` clouds).
* The server takes the walkable surface from `walk_patch` (or `walkpatch`/`walk`). The visible models are everything flagged `Visible`.

## COL: baked vertex lighting (`<model>_<k>.COL`)

* No header. One D3DCOLOR (u32 0xAARRGGBB, bytes B,G,R,A) **per vertex of the matching GM**, with all vertex buffers
  concatenated in order (confirmed: the loader overwrites each vertex's colour at +0x18 from this stream).
* Variants k = 0..4 (sometimes 5) are lighting phases. `Core.INI [colmap] col0..col5` maps the 6 time-of-day phases to a
  file index (0,1,2,3,4,3).
* The file name comes from `LIGHTPATH` and the model's base name (`resource\models\%s%s%d.col`).
* Survey: 2,572 files match their GM's vertex count. 16 are stale (e.g. `scene/016/999/TREE_*.COL` has 39,661 colours for
  39,825 vertices). These are data bugs.
* **Rule** (Storm behaviour): the engine applies a COL only when its colour count equals the model's total vertex count, and
  otherwise ignores the whole file; the model keeps its own vertex colours. Survey: 16 files ignored in 1.21, 56 in 0.70
  (including the 5 damaged ones). `GmModel.TryApplyVertexColors` implements
  this (false, model untouched). Ignore stale and damaged files; do not pad them. Geometry.dll has not been checked for
  the same test (RE open).

## PATH grids: `resource/PATH/<sceneId>.path`

197 files, all 128x128 (verified; the semantics also match the C++ reference server).
* Layout: i32 columns, i32 rows, then signed i32 run lengths in row-major order: `+n` = n open cells, `-n` = n blocked cells.
* The world frame is not stored. It comes from `ini/window/map/<sceneId>.ini [Path] centerx, centerz, width, height`;
  row 0 is the max-Z edge.
* `Path/DisableArea.ini` holds extra blocked rectangles.
* The client loads the grid for every scene (GameProj, after the premodels) and runs its `RealAstar` on it only when the
  "findpath (auto route-seek)" option is on (system_set.ini `[game] findpath`, default 0); the route goes to the server as
  a `#` native path (protocol.md).
* In sea scenes the grid does not line up with the scene: the `[Path]` frame of 1024003 spans z -2071..-262 while the
  scene's ships and links sit at z 250..420. The sea mask is the sea scene's `walk_patch` instead: a flat mesh at y = 0
  covering the water (54 of 55 sea scenes; 1000004 has none). It cuts the coasts only coarsely and leaves small islands in
  the water, so the visible scene geometry above y = 0.2 is cut out as well (every cell it overlaps, not just cells whose
  centre it covers), see `OpenVCO.Formats.Navigation`.

## Grass: `MODELS/grass/<FILENAME>.grs` ("Grss1.00") and `ini/grass.ini`

Decoded from 0.70 `DLL/EffectAction.dll` (class `AncGrass`, source `MyGrass.cpp`). Readers: `OpenVCO.Formats.Scenes.GrassFile`,
`GrassIni` / `GrassType` and the constants in `GrassRendering`. All 64 files of 0.70 (1,915,808 tufts) and all 56 of
1.21 (1,744,190 tufts) decode with 0 failures, and every structural rule below holds for every cell and tuft.

**Which file belongs to which model.** A scene `[MODELn]` section with `grass=<n>` and `Technic=Grass` (always also
`Unvisible`) is a hidden mesh that only marks where grass grows. GameProj sends EffectAction the model's `FILENAME`
and the integer `grass=` value (default -1). EffectAction reads `resource\ini\grass.ini` section `[<n>]`
(`sprintf("%ld")`) and loads `RESOURCE\models\grass\<FILENAME>.grs` [RE]. The name rule is simply "FILENAME + .grs".
For example, Athens Suburb 1024999 MODEL7/MODEL8 load `gr0249991.grs` / `gr0249992.grs`, type 4. If the file is missing,
the client generates the grass from the mesh (see below) and tries to save it [RE]. 0.70 has 70 grass models, and four of
them (scenes 1701003, 1702003, 1703002, 1703003) have no .grs. 1.21 has 57, all with a file. Every .grs is used. At most
100 grass objects can be loaded [RE].

### File layout [RE, verified on all files]

```
header   28 bytes: char[8] "Grss1.00", i32 columns, i32 rows, f32 originX, f32 originZ, i32 tuftCount
cells    columns*rows x 28 bytes, row-major (index = row*columns + column; X runs fastest)
  +0  i32 firstTuft      running sum of the counts before this cell (the client rejects the file otherwise)
  +4  i32 count          tufts in the cell (0..18)
  +8  i32 lod1Count      = count >> 1   (always)
  +12 i32 lod2Count      = count >> 2
  +16 i32 lod3Count      = count >> 3
  +20 f32 minY           lowest tuft Y in the cell; empty cell: ray-cast top (bbox top + 10)
  +24 f32 boundsTop      meant to be the cell's max height (Storm behaviour); generator bug: holds a tuft's height step (0..15, whole numbers), not a Y;
                         empty cell: ray-cast bottom (bbox bottom - 10), so minY > boundsTop marks an empty cell
tufts    tuftCount x 10 bytes, grouped by cell
  +0  u8  offsetX        0..63, X offset in the cell in 1/64 of BlockDist
  +1  u8  offsetZ        0..63, Z offset in the cell in 1/64 of BlockDist
  +2  u8  size           low nibble = width step w (0..15), high nibble = height step h (0..15)
  +3  u8  frame          atlas frame selector
  +4  f32 y              world Y of the ground (the ray hit on the grass mesh)
  +8  u8  rotation       yaw in 1/255 turns
  +9  u8  0
```

* The file size is exactly `tuftCount*10 + (columns*rows + 1)*28`. The client checks this and requires
  1 <= columns, rows <= 100000 [RE].
* The cell size is **not** in the file. It is `BlockDist` of the grass type. The tuft root is
  `X = originX + (column + offsetX/64) * BlockDist`, `Z = originZ + (row + offsetZ/64) * BlockDist`, `Y = y` [RE].
* The grid covers the grass model's bounding box: origin = bbox centre - size/2 in X/Z, and
  `columns = trunc(sizeX / BlockDist) + 1` (the same for rows) [measured on every model]. For a sample of tufts from
  every model, the root lies on the model's highest triangle at that X/Z within 0.02 [measured; test
  `TuftsLandOnTheirGrassModel`]. Two original data faults: scene 1001999 reuses `g11001001`, which was baked as type 0
  (BlockDist 1.0), as type 3 (BlockDist 1.2), so the client spreads it 20% too wide. `gr036001` (scene 1036001) was
  baked at Y about 0, and its mesh now lies at Y 5.7..7.0, so that grass is buried in the original game.
* LOD subsets are prefixes: level k draws the first `lodkCount` tufts of the cell.
* Coordinates are the scene GM space (D3D, left-handed, Y up). Per the conventions above, Unity uses them as they are.

* The engine's grass format calls cell +24 the cell's maximum height, so the original Y cull with the stored value is
  wrong for most cells. Cull with the real extent instead: lowest root and highest card top
  (`GrassFile.CellExtent(cell, type)`). In Athens Suburb's `gr0249991` the stored value is off by more than 0.5 for over
  90 % of the non-empty cells.
* Storm also pushes grass away from every character within 0.8 m and |dy| < 0.7, using the average of the current and
  previous positions (`GrassRendering.CharacterPushRadius/MaxHeight`). VCO's AncGrass has one lean point.

### Generator (when the .grs is missing) [RE]

For each cell: `rand()%7 + 12` attempts (12..18) at distinct 1/64 sub-positions, tracked on a 64x64 occupancy bitmap.
Each attempt casts a vertical ray at the mesh, from bbox top + 10 down to bbox bottom - 10, and keeps a tuft only on a
hit (Y = hit). Size nibbles, frame and rotation are `rand()` bytes. Then `lodN = count >> N`. This is why only about 10
tufts per non-empty cell exist (1.92 M tufts in 189,515 non-empty cells of 2.10 M, 0.70).

### ini/grass.ini (`GrassIni`)

`[n]` sections, read with these defaults when a key is missing [RE]: `texture` (string, e.g. `grass\\grass.tga` with a
literal doubled backslash, TEXTURES-relative), `technique` (unused in data), `BlockDist` (1.0), `GrassFrameWidth`
(atlas columns, 4), `GrassFrameHigh` (atlas rows, 4), `GrassMaxWidth` (0.4), `GrassMaxHigh` (0.7). Shipped (same in
0.70 and 1.21):

| n | texture | BlockDist | frames | MaxWidth (half width) | MaxHigh | used by |
|---|---------|-----------|--------|-----------------------|---------|---------|
| 0 | grass\grass.tga | 1.0 | 4x4 | 0.5 | 0.6 | 2 models |
| 1 | grass\xg.tga | 1.5 | 2x2 | 0.15 | 0.3 | - |
| 2 | grass\flower.tga | 2.0 | 2x2 | 1.0 | 0.9 | - |
| 3 | grass\01grass.tga | 1.2 | 4x4 | 0.8 | 1.0 | 6 |
| 4 | grass\grass.tga | 1.6 | 4x4 | 0.6 | 0.8 | 58 (0.70) / 45 (1.21) |
| 5 | grass\grass.tga | 1.6 | 4x4 | 0.8 | 1.0 | 4 |

### Grass rendering (original)

From `AncGrass` draw/update in EffectAction.dll, plus the `Grass` block in `DLL/Techniques/Effects/maineffects.sha`.

**Geometry** [RE]. One quad per tuft (6 vertices = 2 triangles, a triangle list). It is a vertical card with a fixed yaw,
**not** a camera-facing billboard and not crossed quads. Vertex format XYZ | DIFFUSE | TEX1 (FVF 0x142, 24 bytes). The
client batches up to about 3,200 triangles per `DrawPrimitiveUP` with technique "Grass". For a tuft with root P = (X, Y, Z):

* half width `hw = (0.8 + w * 0.2/15) * GrassMaxWidth` (0.8..1.0 x MaxWidth, so the full card is 1.6..2.0 x MaxWidth wide)
* height `ht = (0.7 + h * 0.02) * GrassMaxHigh * shrink` (0.7..1.0 x MaxHigh; shrink is the LOD factor below)
* yaw `a = rotation/255 * 2pi + asin(r)`, with `r = ht / (|X - Tx| + |Z - Tz| + ht)`. T is the lean point (see below),
  and the distance is Manhattan in XZ.
* `c = cos(a)`, `s = sin(a)`. The bottom edge runs from `(X + c*hw, Y, Z - s*hw)` to `(X - c*hw, Y, Z + s*hw)`.
* The top edge is the bottom edge raised by ht and shifted by `D = (lean*s + windX, 0, lean*c + windZ)`, with
  `lean = r * ht`. Both top vertices get the same D, and the bottom vertices never move.
* Triangles: (B0, B1, T1) and (B0, T1, T0), where B0/T0 are the +c side.
* UV: frame column `fc = frame & (cols-1)`, frame row `fr = (frame / rows) & (rows-1)` (assumes power-of-two counts).
  `u0 = fc/cols`, `v0 = fr/rows`. B0 (u0, v0+1/rows), B1 (u0+1/cols, v0+1/rows), T1 (u0+1/cols, v0), T0 (u0, v0).
  These are D3D v values with 0 at the top, so Unity uses `1 - v`.

**Lean** [RE formula; point T inferred]. `lean = ht^2 / (manhattan + ht)` tilts each card along its own normal
`(sin a, cos a)`, with up to its full height at T, and also turns it by up to +90 degrees (asin r). T is a point the
render service returns (`0x370`). The draw also forms the normalised direction from the eye point to T, so T
is most likely the camera's look-at target, the player in third person. The effect is that grass near the player
flattens and turns. [assumed: player position]

**Wind** [RE]. There are six phases `ph[0..5]`, starting at (0.1, 0.51, 0.01, -0.2, 0.03, 0.04). Each frame, with dt in
seconds, `ph[i] += W * 3 * (1 + 0.2*sin(ph[5-i])) * speed[i] * dt`, where speed = (0.8, 0.73, 0.04, 0.02, 0.033,
0.024), and 2pi is subtracted once a phase exceeds 2pi.

* Wind strength `W = weather(0x1F) / 12 * cos(1 rad)`, clamped to >= 0.05 in the update and >= 0.01 in the draw. With no
  weather service, W = 0.05. The weather value is [assumed] the wind level (0..12: weather INIs have WindLevel0..12).
* Amplitude `A = 0.4 * sqrt(W)`, and the spatial factor `k = 1 / (5W + 1)`.
* Per tuft (root X, Z):
  `windX = A * sin((0.2 X^2 + 0.4 Z^2) * k + ph[4]) * sin(0.27 X + 0.33 Z + sin(ph[2]) + ph[0])`
  `windZ = A * sin((0.1 X + 0.3 Z) * Z * k + ph[5]) * cos(0.3 X + 0.2 Z + sin(ph[3]) + ph[1])`
* So only the two top vertices sway, by a world-space XZ offset of at most A (0.09 m at W = 0.05, 0.29 m at W = 0.54).
  The wind direction is not used.

**Distance, LOD and culling** [RE]. The client walks a square of cells around the camera, with radius
`trunc(100/BlockDist + 0.5) + 1` cells. For each non-empty cell with centre C and XZ distance d from the camera (the eye point the render service returns,
[inferred]):

* skip when d^2 >= 10000 (view distance **100**);
* frustum-test the cell box `[corner - 2*MaxWidth, corner + BlockDist + 2*MaxWidth]` in XZ, `[minY, boundsTop]` in Y,
  against the 4 frustum side planes plus a fifth plane through the camera (normal = mean of the side-plane normals, i.e.
  a near plane). Holding key J skips this test (a debug leftover);
* `t = max(0, (d - 20) * 0.0125)`, `f = t^0.8 * 3.9999`, `lod = floor(f)` (0..3), `shrink = clamp(1 - (f - lod), 0, 1)`;
* draw the first `count_lod` tufts (count, count>>1, count>>2, count>>3). Those with index >= `count_(lod+1)` (0 when
  lod = 3) are drawn with height x shrink, so they shrink to nothing before the next level drops them. Full density
  is kept to 20 m. The bands are about 20-34.1 / 34.1-53.6 / 53.6-75.9 / 75.9-100 m (f crosses 1, 2, 3 at t = 0.177, 0.420,
  0.698). There is no alpha fade: grass vanishes by shrinking.

**Colour, lighting and blending** [RE]. The vertex diffuse is the current `D3DRS_AMBIENT` render state with alpha forced to
255, read once per frame. All tufts get the same colour: no COL, no per-vertex light, no normal. The 0x380..0x3A4 light
direction and colours the draw computes are not used by the vertices. Technique `Grass`: lighting off, fog **on**, cull
none (double-sided), `ColorOp = MODULATE2X(diffuse, texture)` (so the result is 2 x ambient x texel),
`AlphaOp = MODULATE(diffuse, texture)` (= texel alpha), AlphaTestEnable with `alpharef = 80`, AlphaBlendEnable
SRCALPHA/INVSRCALPHA, and default z-test/z-write. `AlphaFunc` is not set by the block. Other techniques set
`AlphaFunc = greater`, so the effective test is [assumed] "alpha > 80/255" (about 0.31).

**Enable / density options** [RE]. EffectAction draws grass only while its global enable flag (message 0xC3502 from
GameProj, on scene setup) is set. No `system_set.ini` option feeds grass: no density or distance setting exists, and the
only density is the baked count.

## Locators (`locator.gm` labels) [Storm behaviour]

A scene's `locator` model (a `[MODELn]` with `FILENAME=locator`, usually `Unvisible`) carries named points as GM
labels. Each label group is a point set; the position is matrix row 4 and the facing is atan2(m31, m33)
(`OpenVCO.Formats.Scenes.SceneLocators`, `LocatorPoint.Yaw/YawTenths`). Groups seen in 165 0.70 locator files:
`sound/SE....` (618, soundlist positions), `particles/<particles.ini system>` (fire_medium 124, candle 94, ...),
`locator/start` (68) and `locator/out` (40), `npc/npc` (41), `Animals/butterfly|firefly|dragonfly`, `Group_lamp/firelight`.
The server does not use them yet: player arrival is in ClientSession.Scene.cs, which another change holds.

## particles.ini (`resource/ini/particles.ini`) [Storm behaviour]

VCO uses the Storm engine's old ini particle keys. 0.70 has 469 systems, 1.21 has 348. Units and rules, as in the engine's
ini particle class (`OpenVCO.Formats.Effects.ParticlesIni`, `ParticleSystemDefinition`, `ParticleCurve`,
`ParticleMotion`):
* **Times are milliseconds.** The update integrates with the raw ms delta.
* **Speed.** `speed` (+- `speed_deviation`/2) is in **metres per millisecond**. It is multiplied each step by
  `key_pspeed(age)`, so a particle stands still until its first curve update.
* **Sinking.** `weight` x `gravity` is a **constant sinking speed** per millisecond, not an acceleration. `gravity`
  defaults to 0.
* **Spin.** `spin` is in radians per ms x `key_spin(age)`. A `key_angle` curve, when present, sets the angle outright.
* **Wind.** Each step adds dt x `key_windeffect(age)` x `windeffect` x wind power along the wind direction.
* **Deviations and direction.** Every `*_deviation` adds a uniform +- half of it. `ddeviation` jitters each axis of the
  emit direction by +- half before normalising. `randomdirection` makes the direction uniform. Particles start within
  +- `emit_radius`/2 of the emitter. Each particle has a per-step speed damping of 0.9..1.0.
* **Curves.** Up to 16 lines `key_x = value, time_ms` per curve. A curve runs linearly from an implicit (0 ms, 0) to its
  first key, returns a key's value at its time, and holds the last value after the last key. A curve without keys is 0
  everywhere. Correction to the analysis's "0 after the last key": 0 only when all 16 slots are used.
* **Size and alpha.** `key_psize` is the full quad edge in metres; `key_alpha` x 255 is the vertex alpha.
* **Emission and defaults.** One particle per `emissiontime` + rand(`emissiontime_rand`) ms into a free slot;
  `nonstopemit` keeps emitting. Defaults: `particles_num` 32, `lifetime` 1000.
* **VCO's own keys** (`frames_u/v`, `tailtime`, `emit_radiusX/Y/Z`, `psize_min/max`, `initial_speed`, `wave_active`,
  ...) are not in the engine and are kept raw in `Section` (RE of Particles.dll open).

## lights.ini (`resource/ini/lights.ini`) [Storm behaviour]

The 0.70 `[lamp]` uses exactly the Storm engine's location light keys (`OpenVCO.Formats.Effects.LightsIni`, `LampType`,
`LampFlicker`):
* **Keys and defaults.** `r g b` (1), `range` (10), `att0 att1 att2` (0, 0, 1; Direct3D attenuation),
  `flicker`/`freq`, `flickerSlow`/`freqSlow`, `corona` (texture), `coronaRange` (20), `coronaSize` (1).
  Amplitudes are clamped to 1. An amplitude <= 0 turns its frequency off, and a frequency <= 0 turns its amplitude off.
* **Flicker.** A fast offset is redrawn uniformly in +-flicker every 1/freq s. A slow offset moves linearly from its last
  random target (+-flickerSlow) to a new one every 1/freqSlow s. The colour is the type colour x max(0, 1 + fast + slow).
  0.70 lamp: colour (3, 1.5, 1), att (0.2, 10, 0.01), flicker 0.19 at 9 Hz, slow 0.5 at 1.5 Hz.
* **Coronas.**
  * Visibility fades in and out at 0.008 per ms while a trace from the camera is clear.
  * With d = distance / coronaRange (capped at 1), the alpha ramps from 0.2 to 1 over d 0..0.3, holds to 0.4, then falls
    as (1 - (d - 0.4) / 0.6)^2.
  * The flicker scales both size and alpha by 1 + clamp(0.4 x offset, -0.1, 0.1).
  * 0.70: `jmcorona.tga`, range 80, size 2.5.

## blade.ini (`resource/ini/blade.ini`, SaberArc.dll)

33 sections `[bladeN_M]` (styles 1-5, M = 0..9, an alpha ramp, probably the refine level) plus `[seafoam_0]`
(`OpenVCO.Formats.Effects.BladeIni`, `BladeStyle`):
* Colours: `alpha1 red1 green1 blue1` is the head colour and `alpha2 red2 green2 blue2` the tail colour (0..255).
* `life time` (with a space: the engine keeps inner spaces of INI keys; 4 sections have it, blade1_0=10000, seafoam_0=1000, blade4_0=500, blade5_0=500, probably ms).
* `texture` (`particles\bladefire*.tga`).
* Storm behaviour: the trail keeps 64 samples of the blade's start/end locators, fades each colour channel from head to tail
  over its life (default 0.15 s) and is drawn with the `blade` technique (additive srcalpha/one, no z-write, no culling;
  VCO's blade.sha is identical to Storm's).
* RE open: which .ani event switches the trail, and how an item picks `bladeN_M`.

## .sha techniques (`voyage/DLL/Techniques/**/*.sha`) [Storm behaviour]

58 files with 199 blocks in both installs, parsed with 0 warnings (`OpenVCO.Formats.Shaders.ShaFile`, `ShaLibrary`).
* **Grammar** (the Storm engine's technique language):
  * `//` and `;` start comments. `#include` and `#define` lines.
  * `block Name(params) { technique [name] { pass [name] { ... } } }`.
  * Pass lines:
    * `State = value;` by Direct3D render-state name, or `State[n] = value;` for texture-stage and sampler states
      (`ColorOp[0]`, `AddressU[0]`, `texture[0]`).
    * A leading `!` sets a state without saving it for the restore.
    * `Render.Draw` hands over to the caller to draw.
    * `Restore.States` puts the saved states back.
  * `VertexShader Name { decl { ... } asm { ... } }` and `PixelShader Name { asm { ... } }` programs (vs.1.0 / ps.1.1)
    are kept as text. A pass names them with `VertexShader = "Name"`.
* **Selection.** Only technique 0 is ever used. The block is chosen by name: a scene model's `Technic=`, an object INI's
  `TECHNIC`, or a module's fixed block (Grass, blade, Geforce3Sea, ...).
* **Material states.** `ShaRenderStates` (from `ShaPass.States`) gives what technique 0 pass 0 sets before it draws: blend,
  alpha test and reference, alpha function, cull, z-enable and z-write, fog, lighting, texture factor, and the per-stage
  colour and alpha ops and arguments. Later assignments win, as on the device. The Unity client can map these to material
  keywords instead of guessing per `Technic`.
* **Examples.**
  * `tga` (city.sha): alpha test greater 0x10, srcalpha/invsrcalpha, z-write on.
  * `alpha1`..`alpha9`: texture factor alpha 0x19..0xE3 modulating the texture alpha, z-write off.
  * `blade`: srcalpha/one, cull none.
  * 81 block names are exact Storm names (STORM_ENGINE_ANALYSIS.md 1.2).

## Other files (identified, not decoded)

* `.drm` (91 files, magic "DMRC", version words 1,1, followed by counts and a string table). Used by GameProj for
  cannon-ball and ship-effect meshes (`resource\models\qqwave.drm`, `zhuiji.drm`, ...).
* `motive/*.tsx` (147 files, starting "00.1d"): motive/effect descriptors that reference `.ifl` texture animations.
* `DLL/Techniques/**/*.sha`: decoded, see ".sha techniques" below.

## folderinfo.dat: patcher manifest

One per directory (1,597 files; 32,414 entries; all parse). 6 reserved bytes (0), u32 count, then count x
{u16 nameLength, name, u32 fileSize, u32 version}. Only files in that directory are listed. Sizes match the files on disk;
9 listed files are missing. Version is 1 for most files and up to 14. It is not needed for rendering.

## INI text files (generic reader: `OpenVCO.Formats.Ini.IniFile`)

4,055 files parse.
* The encoding is GBK/Big5 Chinese mixed with ASCII. The reader scans bytes GBK-aware, so a lead byte 0x81-0xFE swallows its
  trail byte; a trail byte equal to `[`/`]` cannot break a token. It decodes as Latin-1 (lossless; re-decode with
  `Latin1.Reencode(s, gbk)`), or with an encoding you pass in.
* Comments are lines starting with `;`, `#` or `//`. **An inline `;` is data** (used as a list separator). The Storm
  engine's INI reader (Storm behaviour) only knows `;` at the start of a line. The extra `#` and `//` are a leniency of
  this reader for the hand-edited files.
* Keys are trimmed but **inner spaces are kept** (Storm behaviour): `life time` (blade.ini), `modules path` (Core.INI),
  `add count`, `far choice`, `relax time` (animals.ini). A section name ends at the first `]`. Lines before the first
  section form the nameless global section (`IniFile.Global`, `Sections[0]`). These rules are tested in
  `StormSemanticsTests.IniKeysKeepInnerSpacesAndTheGlobalSection`.
* Lines without `=` are flags. Duplicate sections and keys are preserved; lookups are case-insensitive and return the
  first match, and `GetAll` returns every match.
* Notable files:
  * `ini/mainmodel.ini`: `premodelnum` and `PreMODELn = object\4000000;object\` (global preloads).
  * `ini/shipinfo.ini`: `[<shipModelId>]` with ShipSize, speed1..3, speedmax, offsetN_min/max (wave/draft bands) and FishNet model.
  * `ini/objects/<id>.ini` (3,192 files): character, NPC, ship and object assembly (see below).

### ini/objects/<id>.ini (`ObjectDefinition`)

* Global keys:
  * `SHIP`, `MAIN`, `RADIUS`, `HEIGHT`, `MODELTYPE`
  * `MODEL = object\3201001` (MODELS-relative, no extension), `TEX1..TEX3` (texture folders)
  * `ANIMATION` (.ani name), `BONE` (.BON name), `POINT`, `TECHNIC`, `ISTRANSPARENCY`, `UVslide`
  * `SubModel = resource\ini\objects\zt.ini`
* Sections such as `[HeadT]` add parts with the same keys. `POINT` names the label the part attaches to.

## Sound and music (`Sound.dll`, `SoundService.dll`)

Read by `Sound::ReadSoundConfig` (strings in Sound.dll); playback (PCM and Vorbis decoders, 3D and stereo buffers, separate
FX / music / speech volumes) in SoundService.dll. Files live in `resource/sound`: 482 PCM `.wav` (8/16 bit, mono or stereo,
11-44 kHz) and 42 Vorbis `.ogg` (music, 44.1 kHz stereo).

* **`ini/sound/soundconfig.ini`**: playback classes. `[Listener]` Distance / Doppler / Rolloff; each other section is a class
  with `MaxPlay` (voices of one sound at once), DirectSound flags as bare keys (`DSBCAPS_CTRL3D` = positional,
  `DSBCAPS_MUTE3DATMAXDISTANCE`, `DSBCAPS_STATIC` ...), `MinDistance` / `MaxDistance` (m), cone keys and the bare flags
  `rand_volume` / `rand_pan`. Classes: default, defaultnormal (2D UI), condition (2D ambience, random volume and pan),
  music, act (2..10 m), littlescene, scene (10..20), farscene, chute / bigchute (waterfalls), distance, fardistance,
  farbigdistance (thunder), shotwater (20..250), runshot / shothit (40..900), voyage (22..60), footfall (2..20), landwind,
  animalscry, wolfcry.
* **`ini/sound/soundlist.ini`**: `[SExxxx]` sounds: `file0..fileN`, `number` (how many of the files are picked from at random;
  SE4008 lists two files with number = 1), bare `loop`, `min_time` / `max_time` (ms pause before an ambient one-shot repeats),
  `volume` (0..1, e.g. 0.8), `config` (class). Groups: SE2001-2011 weather (rain, wind, thunder), SE3001-3032 interface
  (SE3001 page/tab, SE3002 state button, SE3003 window opens, SE3004/3005 item gained/lost, SE3006 money, SE3009 skill up,
  SE3011 task done, SE3018 plain button, SE3024 window closes, SE3027 option click, SE3028 error), SE4001-4067 scene ambience,
  SE5000+ action / combat / ship sounds (SE5034 cannon, SE5035 ball hits a ship, SE5036 ball in the water, SE5100/5101 sailing,
  SE5102 water under the hull, SE5028 seagull ...). `Soundeffect.ini` only lists the SE5000+ names.
* **Effect numbers.** `sound.ini` (`[stepNN]` ground material -> n, `[asubXN_M]` / `[attackN]` struck material -> n),
  `CannonEffect.ini` (`sound = 34`), `ShellEffect.ini` (`sound1 = 35`) and `.ani` events `"t, n, label"` all mean SE(5000 + n).
  `.ani` events `"stepNN"` pick the footstep by ground (grass 2, dirt 32, flagstone 30, snow 33, board 31, water 109;
  animal steps 37-40, 89, 91); `eftNN` / `patNN` / `zskill*` / `"o, n"` are particle effects.
* **Scene sounds.** Scene INIs carry `SOUNDPEACE` / `SOUNDATTACK` (.ogg music; GameProj.dll reads both) and an invisible
  `sound` / `sound1` model whose GM labels are named after soundlist entries (Athens Port `day/3/sound1.gm`: SE4008 SE4009
  SE4013 SE4049 SE4050 SE4053 SE4054) at world positions; time-of-day variants under `MODELPATH/day|night/<n>/`.
  The front end plays `1025_1.ogg` (Login.dll).
* **`ini/weather/WeatherSound.ini`** `[sea]`: RainLevel1-4 se2003, 5-8 se2004, 9-12 se2005; WindLevel7-9 se2006, 10-12
  se2007; Thunder se2008..se2012. **`ini/window/viewsound.ini`**: item pick-up/put-down sound by `[KIND]` (small kind) else
  `[IT]` (big class). **`ini/window/systeminfo.ini` `[sound]`**: system message kind -> sound. UI templates in
  `ini/window/control.ini` carry `sound_mouseDown` / `sound_disable`.

## Weather.dll

Sources named in the binary: weather.cpp, sky.cpp, rain.cpp, lightning.cpp, sunglow.cpp, waterflare.cpp (plus a rainbow
texture). Rain keys: RainEnable, RainNumDrops, RainDropLength, RainColor, RainHeight, RainRadius, RainSpeed, RainJitter,
RainWindSpeedJitter, RainMaxBlend, RainTimeBlend. **There is no snow** in the 2007 client. Scene `WEATHERINI` files
(dockweather/cityweather) enable rain in sections [4] and [5] (200 drops), scene 1900003 in all (5000 drops).

## Login stage camera frames (`Login.ini` CAMFRAMES = 4)

Login.dll reads `camerapath`, `campos` and `rolepos`; the data are labels of the login main ship
`MODELS/object/ship/login/2011000.GM` (ship space):
* `camerapath1..4` / `fromNN` camera positions and `toNN` look-at points: 1 sweeps around the ship (53 points),
  2 runs from the sea to character select (34 points, ending low on the main deck at (-2.08, 12.54, -23.72) looking up at
  (-0.56, 13.05, -26.59)), 3 from select to creation, 4 back.
* `rolepos0/pos00, pos01`: the two character-select places on the stern deck (y 12.22, z -26.56), facing +Z.
* `rolepos1/pos00..03` + `campos00..03`: the four creation archetypes (Login.ini [Role0..3]) on the main deck by the crates,
  with the point the camera turns to for each.
* Also `shippp` (the [TraceShip] start), `jingyu` (whale) and `mousepatch/toNN`.

## Survey (OpenVCO.Dump survey, 2026-12-04)

```
TX textures                     17502 files  0 failures
GM models                        6230 files  0 failures
BON skeletons                     478 files  0 failures
AN animations                     115 files  0 failures
ANI clip lists                    229 files  0 failures
object skeleton pairs            3192 files  0 failures   (768 BON/AN pairs, all bone counts match)
INI files (generic)              4055 files  0 failures
scene INIs                        208 files  0 failures
COL vertex light files           2618 files  0 failures   (16 stale vs. their GM)
PATH grids                        197 files  0 failures
GRS grass (full decode)            56 files  0 failures   (64 in 0.70; GrassTests)
DRM / TSX (magic only)            238 files  0 failures
folderinfo.dat                   1597 files  0 failures
```

## Survey (2026-12-08, engine-behaviour fields)

`OpenVCO.Dump survey` over both installs: **0 failures** in every category (1.21: 17,502 TX, 6,230 GM, 229 ANI, 2,618 COL,
58 .sha, 3 effect INIs ...; 0.70: 22,256 TX, 7,653 GM, 288 ANI, 3,342 COL, 58 .sha, 3 effect INIs ...). New checks:
* **GM.** The collision tree is walked from the root in every file (children after their parent and in range, face ids in
  range); faces equal the triangles of the 0x10 objects; +0x64 is their running total. 1.21: 3,156 files, 9.83 M reachable
  nodes of 11.87 M records. 0.70: 4,128 files, 21.58 M of 25.45 M, and 2 files with faces outside the tree.
  Invisible collision objects: 135 (1.21) and 142 (0.70). All 225 lights are point lights with flags 0.
* **ANI.** 1.21: 252 reverse, 42 pingpong, 982 clips with speed != 1. 0.70: 300 reverse, 42 pingpong, 1,006 clips with
  speed != 1, 659 explicit `loop = true`.
* **COL.** Ignored by the count rule: 16 (1.21) and 56 (0.70).
* **.sha.** 199 blocks (199 techniques, 3 blocks whose pass has no Render.Draw) and 9 shader programs in each install.
* **Effects.** particles.ini: 348 / 469 systems, 284 / 400 with `key_pspeed`, 163 / 183 with a weight x gravity sink.
  lights.ini: 1 lamp type with a corona. blade.ini: 33 styles.
* **TX.** No file has the palette flag; one Storm-layout cube map in each install.

## Client 0.70 (Sept 2009, primary target)

Every format above reads the same in 0.70. The survey reports 0 failures over the 0.70 install: 22,256 TX, 7,653 GM,
543 BON, 177 AN, 288 ANI, 249 scene INIs, 1,078 UI files, 210 PATH and 1,609 folderinfo files. Notes:

- **COL**: five 0.70 COL files are damaged, with a size that is not a multiple of 4 (`scene/011/001/SENG_3`,
  `011/002/SENG_0`, `011/002/SENG_4`, `601/002/LEAF_4`, `701/002/TREE_0`). `ColFile` drops the trailing partial
  colour (`ColFile.IsWholeSize`).
- **PATH**: grids are 128, 256, 512 or 1024 cells square. The world frame still comes from the map INI.
- **GM**: vertex type 2 (stride 52, 9 files) and type 3 (stride 60, 1 file) appear.
- **resource/animation_new**: a second main-character action set (`man.an`, `woman.an`, `mainman.ani`,
  `mainwoman.ani`; no BON). `system_set.ini [game] OldAction = 0` selects it, and the shipped value is 1.
  `ResourceLocator.NewActions` / `FindAnimation` follow the same rule.
- **Version detection**: `OpenVCO.Formats.ClientVersion.Detect` (0.70 = `animation_new`, `VoyCli.dll` or
  `UIEdit.dll` present).
- Tests: `Client070Tests` re-run the bulk readers against `$VCO_CLIENT_PATH_070`.
- Everything else that changed: [client-070-diff.md](client-070-diff.md).

## Open questions

* (Answered from the Storm engine, see the sections above: GM material floats, object flags 0x1-0x80 and +0x64, the label
  tail, the light record, the collision tree, .ani speed/type/loop, the .sha grammar, particles.ini units, the .tx palette
  and cube order, the COL count rule.)
* GM object flag bits 0x400 and 0x800, material layer kind 3, and the RigidBone ints in the label weight slots (VCO-only).
* Whether Geometry.dll ignores a COL with the wrong count exactly as Storm does.
* Particles.dll's VCO extensions; SaberArc's trigger events and the blade.ini level mapping; Sea.dll's use of the harmonic
  phase fields.
* The DRM and TSX bodies.
* Which COL index the client picks at a given in-game hour (`Core.INI [colmap]` gives phase-to-file; the phase-from-clock
  mapping is in GameProj and was not traced).
* How technique (.sha) render states map to Unity materials (alpha test and blending per `Technic`).

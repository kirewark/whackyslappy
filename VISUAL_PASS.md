# WhackySlappy — Visual Refinement Pass (portfolio build)

Written 2026-12-11. This is the **tactical** list for the visual-only pass on the portfolio
prototype. `STRATEGY.md` holds the tracks and the store fork (§3.1: the long-lived `store` branch
is cut from `main` later); `Design.md` holds the gameplay spec; `AGENTS.md` holds the repo rules.
Every phase here lands on `main` and must not change the store fork plan.


## The 2026-12 look (replaces older rules where they disagree)

The owner approved a full visual overhaul on 2026-12-22. It changes looks only, never slap feel.

- **Shaders:** our own, in `Resources/Shaders/`. `WsCommon.cginc` holds the sun, haze, wind and slap ripple every
  surface shares. `Toon` is the default surface, `ToonOutline` adds ink for characters and the glove. `Ground`, `Grass`,
  `Foliage` and `Sky` draw the world, `Fx` draws effect sprites, `Post` does bloom and colour grade.
- **Shadow passes** must not use `SHADOW_COORDS` or `SHADOW_ATTENUATION`; guard lit code with `UNITY_PASS_SHADOWCASTER`.
- **Effects:** `SlapFx` recipes, drawn by `FxParticles` as one mesh and one draw call. `ImpactBurst` is gone.
- **Lettering:** `ChunkyText` (strokes in code) for all interface text, `ComicWord` for hit words. `VoxelText` is gone.
- **Interface colours:** the project is linear, so pass `.linear` colours to `GUI.color`.
- **Speed:** `WorldFx` lowers the graphics by itself when the frame rate stays below 42. `?q=low|high|off` fixes the
  level and `?fps=1` shows the rate. The old 140 draw call limit no longer applies; judge by real frame rate.
- **Still in force:** no screen shake, no flash frames, no new camera reactions to hits (the small existing kick stays).

## 1. Goal and limits

Goal: the browser build must look deliberate, warm and funny in one glance — a "silly cartoon"
toy that makes a visitor laugh and shows the CI/CD pipeline working. Not realistic, not violent,
no blood, no gore, no faces in pain beyond cartoon silliness.

**Hard limits (unchanged repo rules):**

| Limit | Value |
|---|---|
| Materials | `Core/DefaultLitMaterial.Create()` only. No `Shader.Find`, no primitive `sharedMaterial`, no runtime shader keywords (`_EMISSION`, `_ALPHABLEND_ON`, normal maps), no transparent or unlit materials. |
| Text | IMGUI (`OnGUI`) for screen text; **voxel letter meshes** for text inside the 3D scene (no imported fonts or textures). |
| Art assets | None. Procedure C# and Unity primitives only. Generated `Texture2D` (grass, rounded UI shapes) is allowed and already used. |
| Draw calls | ≤ 140. Combine every static prop group into one mesh per group (`Mesh.CombineMeshes`). |
| Frame rate | Target 60 fps `?fps=1` on the owner's machine. |
| Verification | CI frames only (`screenshot.png`, `overview-*`, `slap-*`, `getup-*`) plus `smoke.json`. No Editor on the agent host. |
| Scope | Visual only. Do not touch tuning that changes feel (impulse, masses, tier borders, timestep, input). |

**Design decisions taken for this pass (owner may overrule):**

1. **Warm, saturated cartoon palette** replaces the cool/flat pastel: sky is a deeper blue, the
   ground a warmer yellow-green, accents gold, red and cream. Colour does the work that outlines
   cannot (see the material limit above).
2. **Comedy is placed where the camera looks most**: the NPC faces and bodies (close range), the
   impact moment, and the launch card (first impression). Scenery is third.
3. **Text inside the 3D world is built from voxel letters** (`Core/VoxelText.cs`), not textures,
   so comic words ("WHAP!", "BONK!") can appear at the hit point as one merged, opaque mesh.
4. **No screen-shake, no flash frames, no camera filters** (the owner dropped the impact frame;
   do not re-propose it).
5. **NPC proportions may change once** (head scale 0.60 → 0.68) with every dependent value
   re-derived in the same change. Nothing else may resize the body.

## 2. Current look — what the frames actually show (2026-12-11, `main` 62819d3)

Reviewed from `screenshots-62819d35af957dcadf0e7278c9879b8c8d52e069`:

- **Launch card**: plain dark rectangle, gold band, small white Arial lines, unadorned
  "CLICK TO PLAY". Reads as a dialog box, not a cartoon.
- **HUD**: hard-edged dark rectangle in the top-right corner, plain text, overlaps a tree canopy,
  big empty area beside "KOS 0".
- **Sky**: flat mid-blue; clouds are 8-10 small grey-white flattened spheres that read as stones
  or discs, not clouds.
- **Ground**: bright flat green plane with dark speckles; 20 000 grass blades read as dark green
  needles scattered everywhere, including outside the arena.
- **Arena**: fence is plain brown planks; bunting flags are ~0.4 m specks on the horizon line; the
  centre circle is a faint white ring; the arena interior reads empty.
- **NPCs**: purple capsule body, plain sphere head, tiny arms, white sphere hands. At the 1.5 m
  camera distance the frame is almost entirely purple body. The face (eyes, brows, mouth) is
  tiny and unreadable.
- **Impact**: one small thin white ring plus 5-6 pale 0.3 m stars. Against green it reads as a
  speck of dust, not a comedy hit.
- **Glove**: small plain white hand, no cuff, low in frame.

## 3. Phase list

Order = visible payoff per unit of risk. Every phase is 1-2 files and one CI round. A phase ships
only when its named CI frame shows the change.

### V1 — Photo-mode shot framing (evidence first)

Small, code-only, and it makes every later phase gradeable from the frames.

| Item | Value |
|---|---|
| Files | `Scripts/Core/PhotoMode.cs` |
| `?shot=slap` | Player camera stays; scenario NPC spawns 2.6 m ahead (was 1.5 m), so the NPC fills about 45 % of frame height with the burst beside it. Keep the existing slap drive and aggro re-arm timing. |
| `?shot=getup` | Fixed camera at NPC + `right * 3.4` + `up * 1.25`, looking at NPC + `up * 0.75`. NPC fills about 55 % of frame height. |
| Acceptance | `slap-1..4` show one NPC, its face side or three-quarter view, and the impact burst in frame. `getup-1..4` show a full NPC body with feet in frame. Telemetry `y`, `tilt`, `tumbling` unchanged in kind. |

### V2 — Launch card, cartoon pass

| Item | Value |
|---|---|
| Files | `Scripts/Core/PauseOverlay.cs`, new `Scripts/Core/UiShapes.cs` |
| `UiShapes` | Cached `Texture2D` 9-slice rounded rect (radius 12 px, white, mip-less) with `DrawRoundedRect(Rect, Color, int radius)` drawn as 9 `GUI.DrawTexture` slices so corners do not stretch; plus `DrawPill(Rect, Color)` (= rounded rect with radius = height/2). One static `WarmUp()`; guard against rebuilds. |
| Card | Cream `(1.00, 0.97, 0.88)`, opaque; dark border `(0.14, 0.11, 0.09)` 4 px; drop shadow black 0.30 offset `(0, 7)`; width 0.62 w, height 0.74 h, centred, rotated -1.5°. |
| Title band | Gold `(1.00, 0.78, 0.15)` band rotated -2.5°, dark text `(0.10, 0.09, 0.09)` with a 3 px white outline; band padding 0.5 title height each side. |
| Tagline | Dark brown `(0.36, 0.22, 0.10)`, bold, no outline (rule: outline only on the title). |
| Body / controls | Dark text `(0.20, 0.16, 0.12)` on the cream card. Each control row gets a **key cap**: a dark `(0.18, 0.16, 0.20)` rounded rect, height 1.35x the row font, 6 px horizontal padding, white label, then the action text after a 10 px gap. Four rows. |
| CTA | Gold `(1.00, 0.70, 0.10)` pill with dark border and dark text; pulse scale 1.00 → 1.05 at 1.2 Hz (`Mathf.Sin`); floor height 1.9 x font + padding (rule 41). |
| Acceptance | Boot frame (`screenshot.png`) shows a cream rounded card with a visible dark border and shadow, a gold title band with dark outlined letters, four key caps, and a gold CTA pill. No clipped line at 1280x720 or at h = 440. |

### V3 — HUD plaque, cartoon pass

| Item | Value |
|---|---|
| Files | `Scripts/Core/ScoreHud.cs` |
| Plaque | Rounded dark `(0.10, 0.11, 0.16, 0.88)` with a 3 px gold `(1.00, 0.80, 0.25)` rounded border; inset 26 px from the top and 26 px from the right; width 0.26 w, height 0.17 h. |
| Content | Small gold "SCORE" chip label above the number; number white with a 3 px black outline (existing 8-way outline); punch scale 1.18 x on change (exists). Second row: "SLAPPED  0" (renamed from "KOS 0") in white, 0.45 x the score font. |
| Combo | At combo ≥ 3, a gold rounded chip appears under the plaque with "x2 COMBO" in dark text; the chip pulses 1.0 → 1.06 on each increase. |
| Acceptance | Frames show a rounded, bordered plaque that does not touch the screen edge; text is fully inside it; no text overlap with the plaque border. |

### V4 — Sky and clouds

| Item | Value |
|---|---|
| Files | `Scripts/Core/SkyDressing.cs`, `Scripts/Core/EnvironmentBuilder.cs` (colours only) |
| Sky | `SkyColor` `(0.42, 0.60, 0.88)`; `HorizonHaze` `(0.74, 0.84, 0.94)`; ambient sky `(0.52, 0.62, 0.78)`. |
| Clouds | 14 clusters (was 10); ring 130-210 m; y 58-84 (was 52-76); lump radius 16-34 m (was 14-26); 4-7 lumps per cluster, overlapping at least 40 % so the silhouette is one cloud; vertical flatten 0.55 (was flatter), colour `(1.00, 0.99, 0.96)`. Keep the camera-clearance skip and the single merged mesh per cluster. |
| Sun light | `SunColor` `(1.00, 0.95, 0.86)`, intensity unchanged. |
| Acceptance | Boot and getup frames show 4+ clearly rounded white clouds (not grey discs) against a visibly bluer sky. Pixel check: cloud tops ≥ 230/255 on at least one channel each; sky is darker than 0.70 in red. |

### V5 — NPC comedy: face

| Item | Value |
|---|---|
| Files | `Scripts/NPC/NpcFace.cs` |
| Eyes | `EyeBaseScale` 0.16 → 0.20; right eye 0.20 x 0.16 → 0.24 x 0.20; pupils 0.07 → 0.09, black, sitting on the eye surface. |
| Brows | Thickness 0.03 → 0.05, length 0.14 → 0.16, y 0.17 → 0.19. |
| Mouth | Idle: a 3-part grin (three cubes 0.10 x 0.035 x 0.03 at local x -0.07/0/+0.07, y -0.06/ -0.075/ -0.06, so it curves up at the ends). Keep Hurt/Angry/Dizzy/Dead states and every animation target field. |
| Blush | Two new pink `(1.00, 0.60, 0.68)` flattened spheres 0.10 x 0.05 x 0.03 at head-local (±0.17, -0.02, 0.22); scale to 0 in the Dead state. |
| Acceptance | `slap-1`/`getup-3` frames show two big white eyes with black pupils, brows, a curved mouth and pink cheeks on a full head. Face parts stay on the head sphere (no floating). |

### V6 — NPC comedy: body extras

| Item | Value |
|---|---|
| Files | `Scripts/NPC/NpcBodyBuilder.cs`, `Scripts/NPC/NpcController.cs` (head scale), `Scripts/NPC/NpcLook.cs` (`HeadLocalScale`) |
| Head | Head child scale 0.60 → 0.68. `NpcLook.HeadLocalScale` 0.6 → 0.68 so hats keep their metre size. Re-derive: head collider radius, neck joint anchor (already derived by `InverseTransformPoint`), head mass 0.5 kg unchanged, standing root y in telemetry unchanged (±0.02 m). |
| Shoes | Two dark `(0.15, 0.13, 0.18)` cubes 0.20 x 0.09 x 0.28 at the feet, toes forward, parented to the leg parts (they must ragdoll with the legs). |
| Mitten hands | Hand sphere 0.10 radius + a thumb sphere 0.055 offset 0.06 toward the body, both on the arm parts. |
| Belly | One flattened light sphere 0.34 x 0.28 x 0.05 on the torso front, tinted `Color.Lerp(shirt, white, 0.45)`. |
| Acceptance | `slap`, `getup` and `overview` frames show shoes and mitten hands; standing height in `smoke.json` stays 0.78-0.82 m; no NPC part floats away from the body. |

### V7 — Comic impact: voxel words + bolder burst

| Item | Value |
|---|---|
| Files | new `Scripts/Core/VoxelText.cs`, `Scripts/Core/ImpactBurst.cs` (+ 1-line hook if needed) |
| `VoxelText` | A 5x7 glyph table for `A-Z 0-9 ! ?` plus space. `Build(string, float cellSize, Color)` returns one `Mesh` (filled cells as quads, shared vertex list, explicit `Vector3.back` normals per rule 30, no `RecalculateNormals` on mirrored winding). Cached by `(text, cellSize)` in a static dictionary. A companion `Spawn(word, position, Color, float height, Transform parent)` creates one GameObject with `MeshFilter` + `MeshRenderer` on a `DefaultLitMaterial.Create()` material, billboards to the camera each frame while alive. |
| Callouts | On every accepted hit: one voxel word at `hit.Point + up * 0.35`, height 0.42 m, pop to 1.25x in 0.06 s then shrink to 0 in 0.30 s, then destroy. Word and colour by tier: reel "WHAP!" white, stagger "BONK!" yellow `(1.00, 0.88, 0.25)`, launch "SPROING!" orange `(1.00, 0.55, 0.15)`. Pooled, max 6 live. |
| Burst | Stars 0.30 → 0.45 m long, 7 per hit; ring 0.40 → 2.00 m over 0.32 s and a second ring at 45° starting 0.06 s later; dust 4 spheres 0.20 → 0.70 m. |
| Acceptance | `slap-1` or `slap-2` frame shows a readable blocky word above the hit point plus a ring at least 1 m across. No magenta meshes in the boot frame (material check). |

### V8 — Arena dressing

| Item | Value |
|---|---|
| Files | `Scripts/Core/ArenaDressing.cs` |
| Bunting | Flags 0.42 x 0.30 → 0.60 x 0.45, cord top y 3.25 → 2.95, three runs (north, west, east fence) built into one merged mesh per run. |
| Sign | Voxel-text board on the north fence facing the arena: "WHACKY SLAPPY" in 0.34 m blocky letters on a cream board 3.6 x 0.9 m with a dark frame, at y 1.6, one merged mesh. |
| Props | Hay bales: 1.2 x 0.7 x 0.7 → 1.4 x 0.8 x 0.8, 6 of them, each yaw-rotated 10-20°. Barrels: add 2 (total 5). Centre circle: chalk ring radius 3.0 m, width 0.12 m (was 0.15). |
| Acceptance | `overview` frame shows bunting on three sides, a readable sign board, and larger props. Draw-call estimate written in the report; no new per-frame code. |

### V9 — Ground and grass

| Item | Value |
|---|---|
| Files | `Scripts/Core/GrassTufts.cs`, `Scripts/Core/EnvironmentBuilder.cs` (grass texture colours) |
| Turf | `GrassLightGreen` `(0.48, 0.70, 0.28)`, `GrassDarkGreen` `(0.42, 0.64, 0.24)`, mow band 6 m (was 8 m). |
| Blades | High tier 20 000 → 12 000; height 0.12-0.30 → 0.10-0.22 m; width 0.04-0.06 → 0.05-0.07 m; gradient base `(0.24, 0.42, 0.12)`, tip `(0.68, 0.86, 0.34)`; lean 0.17 → 0.24 rad. |
| Flowers | 44 daisies: white 5-petal disc 0.10 m on a 0.16 m stem, scattered inside ±18 m, combined into one mesh. |
| Acceptance | Boot and getup frames show a warmer, less needle-like field with visible white daisies; blade count change does not raise draw calls. |

## 4. Order and gates

V1 → V2 → V3 → V4 → V5 → V6 → V7 → V8 → V9.

Each phase: worker writes the code (one concern, 1-2 files, does not commit), orchestrator reviews
`git diff`, commits, pushes, waits for `lint` + `test` + `build-webgl`, reads the CI frames,
merges when green and the frame shows the change. A phase that looks wrong gets one fix task, not
a new design.

Owner review points (do not merge past these without a note):
- V2 + V3: the whole on-screen UI look (IMGUI layout is the owner's call).
- V6: NPC proportions (head scale).
- V9: overall ground feel.

## 5. Out of scope

Sound, gameplay balance, new mechanics, new stages, menus beyond the launch/pause card, store fork
work, ads, meta progression, GitHub Pages or CI changes. Those live in `STRATEGY.md` / `PLAN.md`.

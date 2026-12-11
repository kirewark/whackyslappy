# WhackySlappy — Follow-up Plan

Status at 2026-11-14: Step 1 (arena, player) works in play test. Steps 2–5 exist in code but feel wrong.
Reference: `Design.md` (sections cited below). Each task = 1–2 files, done by a Qwen worker, reviewed + committed by the orchestrator.

> **Visual refinement pass moved to `VISUAL_PASS.md`** (2026-12-11): phases V1-V9, the
> portfolio-build look (launch card, HUD, sky, NPC comedy, comic impact words, dressing,
> ground). Visual only; it does not change gameplay tuning.
>
> **Strategic plan moved to `STRATEGY.md`** (2026-11-29): portfolio finalization phases F/G,
> the ad-supported store fork (G6–G9), and the content roadmap (stages, mechanics). This file
> stays the tactical list for phases A–E.

## Phase A — Fix NPCs that "fall dead" (Design.md 4.1–4.3)

Likely causes (from code review, not yet confirmed in play):
1. **Center of mass is too high.** The head sphere is part of the compound collider at +1 m, so Unity puts the auto center of mass high. Gravity tips the NPC over more strongly than the righting torque (`uprightStrength` 8) can push back.
2. **A fallen NPC stays stuck in Wander.** NPCs go to Tumbling only from a slap or a speed above 4 m/s. An NPC that tips over slowly stays in Wander, where the righting torque is weak, and it never reaches GettingUp.
3. **The wander push makes NPCs tip.** `AddForce` pushes at the center of mass of a tall, narrow body.
4. **The body shape does not match Design 4.1.** The physics material (friction 0.4, bounce 0.2) and the eyes are missing.

Tasks:
- [ ] A1 `NpcController.cs`: set `rb.centerOfMass` low (about 0.3 m above the feet), like an inflatable punching clown. Add a [SerializeField] for it.
- [ ] A2 `NpcController.cs`: add a "fallen" check in Wander. If the NPC tilts more than 45°, go to Tumbling, so the normal recovery steps (settle, then GettingUp) run.
- [ ] A3 `NpcController.cs`: raise the righting strength. Add a tilt-proportional term, test at 25–40, and keep the damping.
- [ ] A4 `NpcController.cs`: add the physics material and two eye spheres (Design 4.1). Make sure the feet are at y=0 when the NPC spawns.
- [ ] A5 Add an on-screen debug overlay, toggled with F1 (Design 8). Show each NPC state count, the last hand speed and the last impulse. Do this first if A1–A3 do not fix the problem, because it shows the real state.

Done when: NPCs stand still and wander without falling over, and they get back up within 2 s after a slap.

## Phase B — Make the slap stronger and longer (Design 3.2–3.6)

Likely causes:
1. **No forward push.** `forwardBias` (0.6 × camera forward) is in the design but not in `SlapHand`, so NPCs get pushed sideways and do not fly away from the player.
2. **Short reach and small hit area.** `m_reach` is 0.8 m and `m_sweepRadius` is 0.2 m.
3. **Low impulse.** The impulse comes from the hand's speed in the swing animation, and the min/max limits (6–30 N·s) may never be reached.

Tasks:
- [ ] B1 `SlapHand.cs`: use the full Design 3.5 formula: `direction = normalize(normalize(handVel) + camFwd*forwardBias + up*upBias)`, `magnitude = clamp(|handVel|*slapStrength, min, max)`. Add `forwardBias` and `minImpulse` fields.
- [ ] B2 `SlapHand.cs`: increase the reach to about 1.3 m and the sweep radius to about 0.35 m. Make the hand bigger and cartoonish.
- [ ] B3 `SlapHand.cs`: log the hand speed and the impulse on each hit, to tune with real numbers. Keep it until the Phase D tuning is done.
- [ ] B4 Draw the impulse vector with `Debug.DrawRay` for 1 s on each hit (Design 8).

Done when: a standing slap knocks an NPC about 3–5 m, and a running slap clearly sends it farther.

## Phase C — Feedback / feel (Design 3.7, build step 6)
- [ ] C1 Play a placeholder slap sound on each hit (a generated tone is fine).
- [ ] C2 Add a camera kick of 1–2°, which recovers in 0.1 s.
- [ ] C3 Add an optional hit-stop (timeScale 0.05 for 0.04 s), toggled with a key.

## Phase D — Tuning pass (build step 7)
- [ ] D1 Test against the success criteria in Design 11. Change the tuning values in Design 3.6 and 4.2, and write the final values into Design.md.
- [ ] D2 Decide the open questions in Design 12 (stay down for comedy? wobbly head joint? backhand swing?).

## Phase E — Ship pipeline (project goal)

Status 2026-11-27: the `ci.yml` pipeline is live — lint → test → build-webgl → staging →
screenshot, on a self-hosted Unity runner. The old E2 guess (GameCI + Pages deploy)
landed in a different shape: license secrets are in place, deploy is LAN staging.

- [x] E1a One scene in Build Settings (single `Assets/Scenes/SampleScene.unity`).
- [ ] E1b Rename that scene to `Arena` (needs the Editor, so owner-side).
- [x] E2 GitHub Actions workflow: `lint` (junk dirs, .meta coverage, no `.github/` edits
  by agents) + game-ci `unity-test-runner@v4.3.2` / `unity-builder@v5.0.1`; the
  `UNITY_LICENSE/EMAIL/PASSWORD` secrets are set.
- [x] E3 WebGL build per push (`build-webgl`), artifact `webgl-<sha>`.
- [x] E4 Staging deploy: every branch plays on the LAN at
  `http://staging.lan/whacky/<branch>/`.
- [x] E5 Screenshot gate: Playwright boot check + `?shot=overview|slap|getup` frames and
  `smoke.json` telemetry; artifact `screenshots-<sha>`.
- [–] E6 Deploy `main` to GitHub Pages — DROPPED by the owner (2026-11-28). Never re-propose.
- [x] E7 Embed the playable build on the portfolio site — shipped as the self-contained
  `portfolio/` folder (G1–G5) and as release → `/games/whackyslappy/` on VM 112 (`DEPLOY.md`).
- [x] E8 Release job — `.github/workflows/release.yml` (nightly AI review gate) published
  `v0.1.0` on 2026-12-02. Agents never tag or release.
- [x] E9 WebGL compression — DECIDED, do not change: Gzip with Decompression Fallback OFF;
  the host sends `Content-Encoding: gzip` and `application/wasm`.
- [x] E10 Performance gate — closed by owner playtest verdict ("fps seems good"), no number on record.
- [–] E11 Strike/kill photo shot — dropped by the owner (2026-11-29).

## Phase H — Impact feel (hit-stop tiers)

Requested by the owner 2026-12-03 (reference: "hitstop" explainer images).
Goal: the strongest slap must *feel* heavy — a short held moment, nothing more.
The black-and-white impact frame was tried and **dropped by the owner after playtesting**
(2026-12-03); only the banded hit-stop ships.

What already exists: `Core/HitFeedback.cs` requests one flat hit-stop (timeScale 0.05 for
0.05 s) for any hit at strength ≥ 0.6, through `Core/TimeScaleController` (the only owner of
`Time.scale`; pause wins over hit-stop). `NPC/WeightyHit.cs` already tiers hits
`Reel / Stagger / Launch` and pins the borders in EditMode tests.

- [ ] **H1 Hit-stop tiers** (`Core/HitFeedback.cs`): replace the one global hit-stop with a
  band plan, so the freeze scales with the hit:
  weak (< 0.60) none; stagger 0.60–0.85 → timeScale 0.05 for 0.06 s;
  launch (≥ 0.85) → timeScale 0.02 for 0.10 s.
  Pure static mapping pinned by EditMode tests (borders, clamps, 0.25 s maximum hold).
  Restore never rises above 1, a pause still wins, and a cancelled stop always releases
  its request first (no stuck slow motion).
- [x] **H2 Impact frame** — **DROPPED by the owner 2026-12-03** after playtesting
  ("after playtesting i no longer like the impact frame...lets pull that out but retain the hit
  feel/hitstop"). The code was removed; never re-propose the shock frame. H1 hit-stop stays.
- [x] **H3 Verification**: the `slap` CI frame shows the hit-stop pose with the boot frame
  unchanged, and photo-mode telemetry keeps its standing heights. A 6-frame band cannot be
  judged from a still, so the owner judges the feel on staging with the `?fps=1` overlay.

Done when: a launch-tier slap freezes the world for ~0.1 s, weak hits are unchanged, and no
request is left behind after the pulse (no stuck slow motion, pause still wins).

## Order
A (A5 first if blind) → B → user play test → C → D → E. Phase E can run in parallel any time after A.
H runs after Track A (F/G done) and before the portfolio release refresh.

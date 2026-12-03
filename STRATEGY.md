# WhackySlappy — Strategy: portfolio ship, store fork, content roadmap

Written 2026-11-29 by the orchestrator. This is the **strategic** document. `Design.md` is the
gameplay spec, `PLAN.md` is the tactical task list, `AGENTS.md` holds the repo rules. When this
file and the code disagree, the code wins and this file gets corrected.

Phase IDs here start at **F** and never renumber (A–E are used by `PLAN.md`).

---

## 0. Where the project stands (facts, not plans)

| Item | State |
|---|---|
| Engine | Unity **6000.3.27f2**, Built-in render pipeline, C# 9, Input System 1.14 only |
| Build | WebGL 2.0, target 60 fps on a mid-range laptop, playable in the browser |
| Gameplay | First-person slap arena, 40 × 40 m, hold-and-release forehand slap, right-mouse leg sweep, `WeightyHit` reel/stagger/launch tiers with head/torso/leg zones, 10-rigidbody NPCs, aggro + no-damage strike, 100 health, ragdoll corpses, score + combo HUD, pause overlay, spatial audio, 4 NPCs alive / 6 corpses |
| Pipeline | GitHub Actions on a self-hosted runner: `lint` → `test` → `build-webgl` → LAN staging → Playwright photo-mode screenshots + `smoke.json` telemetry. One runner, one run per push |
| Dev loop | No Unity Editor on the build host. Workers write C#; **CI screenshots and telemetry are the only visual feedback**. Every visual change is a blind change verified after the fact |
| Hosting | LAN staging only. GitHub Pages deploy is **dropped** by the owner. There is no public URL yet |

**Honest read of the current look** (from the `slap`, `getup` and `overview` CI frames):
the scene is clean, readable and unmistakably a prototype. It is flat pastel green with a
solid grey-blue sky, no impact effects, no title screen, plain white Arial HUD, one NPC colour
and a white glove. Nothing in a frame tells a visitor what the game is or that it is funny.
That is the whole of Track A.

---

## 1. The two products

One codebase, two products. Do not let either one dilute the other.

| | **Portfolio Prototype** (now) | **Store Build** (fork, later) |
|---|---|---|
| Job | Prove the slap feels good and the pipeline is real. Be the thing a recruiter clicks | Be a shippable free-to-play web game that earns ad revenue |
| Success | A visitor plays 60 s, laughs once, and reads the CI story | D1 retention, session length, ad impressions per session |
| Scope | One arena, one slap, comedy; no meta, no menus beyond a title card | Run structure, meta progression, levels, ads, analytics, store compliance |
| Where | `main` | Long-lived `store` branch (see §3.1) |
| Blocks | Nothing | Track A finishing first (art direction, VFX, title screen are all reused) |

**Rule:** `main` stays a prototype. Every store feature arrives as a fork commit behind a
build define, so the portfolio build never grows a shop button.

---

## 2. Track A — Portfolio finalization

Goal: a build that looks deliberate in a screenshot and explains itself in ten seconds.

**Status 2026-11-29 (later):** Track A is complete. F1-F6 and G1-G5 shipped and merged; the owner judged
audio and frame rate good, so F7 and the F8 gate are closed by verdict rather than by a `?fps=1` number.
Hosting decision: Decompression Fallback stays **off**, so `portfolio/` needs a host that sends
`Content-Encoding: gzip` — `portfolio/deploy/nginx-whacky.conf` is the drop-in for that. GitHub Pages is
out, and that is settled.

**Status 2026-12-03:** the owner asked for two feel features after the first public build (`v0.1.0`):
banded **hit-stop** and a black-and-white **impact frame** on the strongest slaps. Phase H in
`PLAN.md` carries the numbers. After playtesting on staging the owner **dropped the impact frame**
and kept the hit-stop, so only the banded hit-stop ships. That was the last gameplay change before
the portfolio page and `portfolio/game/` are refreshed from a green artifact for the final release.


Constraints that make this harder than it looks:
- No imported art, models, textures, fonts or music (repo rule: procedural C# and primitives only).
- No runtime shader keywords, no `Shader.Find`, no emissive/unlit materials — Build everything on
  `DefaultLitMaterial.Create()`. This kills toon outlines, real bloom and post-processing.
  The replacement is **colour, geometry and motion**.
- Draw-call budget: ~85 today (after prop combining). Flair must not push the WebGL build past
  ~140 draw calls or the 60 fps target is at risk. Combine static flair into meshes.
- Every visual task is verified from CI frames, not from the Editor. Specs give numbers, not adjectives.

### Phase F — Visual flair

Ordered by *visible payoff per unit of risk*. Every phase is 1–2 files.

| ID | Change | Why it matters | Key numbers | Files (owner) |
|---|---|---|---|---|
| **F1** | **Sky and horizon life.** Sun disc high in the sky, 7–9 billboard-free cumulus clouds (3–5 flattened spheres each, combined into one mesh per cloud cluster), a distant treeline ridge, and a slightly warmer sun plus a bluer clear colour. | The flat sky is the single biggest "unfinished" tell in every frame | Sun: sphere r = 9 m at (−120, 95, −160), colour 1.0/0.97/0.88. Clouds: y 55–75, r 14–26 m, white 0.97 with equator tint; 20–30 % coverage; skip the camera's initial view centre. Sky 0.55/0.68/0.86, haze 0.68/0.77/0.86 | `Core/EnvironmentBuilder.cs`, `Core/ParkHorizon.cs` |
| **F2** | **Impact VFX.** On every accepted hit: a comic burst at the contact point — 5–7 star quads (a cached star `Mesh`, not a cut-out texture) that fly out and shrink, a dust puff of 4 small spheres that expand and stop, and one expanding ring quad. Colour by tier: reel = white, stagger = yellow, launch = orange. Lifetime 0.45 s, pooled, no allocations per hit. | A slap game with no impact effect reads as "programmer art". This is the comedy | Stars: length 0.5–0.9 m, speed 4–7 m/s, spin 360–720 °/s, shrink to 0 in 0.45 s. Ring: 0.4 m → 1.8 m over 0.3 s. Dust: r 0.15 → 0.55 m, y +0.1. Max 12 live bursts | new `Core/ImpactBurst.cs` (+ 1-line hook in `Core/HitFeedback.cs`) |
| **F3** | **HUD and title card.** Replace plain Arial with a thick outlined cartoon HUD (8-direction offset black shadow under a white/bold face), a rounded-ish plaque drawn from a 1×1 texture via `GUI.DrawTexture`, a score punch-scale on each score change, a combo flash, and a **title/gate screen**: game name, "CLICK TO PLAY", control list, one line of premise. | WebGL needs a click to lock the pointer anyway; today that click lands on a silent scene. A title card turns a tech demo into a game | Title: 96 px name / 28 px subtitle, centred, safe area 80 px; controls block 4 lines. Punch: 1.18× over 0.18 s. HUD plaque: 12 px padding, 65 % black | `Core/ScoreHud.cs`, new `Core/TitleScreen.cs` (WebGL-only, `PhotoMode.Active` hides it) |
| **F4** | **Slap button feedback + hit flash.** A short screen-edge white flash (alpha 0.12 → 0 over 90 ms) and a HUD score bounce wired to the existing `AnyHit` event, plus a stronger camera kick on launch-tier hits. | Cheap, immediate "that landed" signal, complements F2 | Flash 0.12 alpha, 0.09 s. Kick: reel 1°, stagger 1.5°, launch 2.5° | `Core/HitFeedback.cs`, `Core/ScoreHud.cs` |
| **F5** | **Character variety.** Curated 8-colour shirt palette and 4 skin tones assigned deterministically per NPC, plus one of 4 silly hats (party cone, flat cap, propeller cap, bucket) on the head body. Player glove gets a coloured cuff. | Four identical purple NPCs look like placeholders. Hats are the cheapest comedy in the project | Hats: max 0.36 m tall, mass < 0.12 kg so the neck joint does not sag; hats on the head rigidbody, never the root | `NPC/NpcBodyBuilder.cs` (+ palette table in same file) |
| **F6** | **Arena set dressing.** Bunting flags between two posts along the north fence, 4 hay bales and 3 barrels around the outside, a painted centre circle on the floor, a scoreboard sign on the fence facing the player. All static parts combined into ≤ 3 meshes. | An arena needs to look like an event with an audience of none. Frames get a foreground and a background | Bunting: 9 flags per run, 0.45 m triangles, palette from F5. Bales: 1.2 × 0.7 × 0.7 m. Centre circle: 6 m diameter ring at y 0.012 | new `Core/ArenaDressing.cs` (+ 1 line in `EnvironmentBuilder.Build`) |
| **F7** | **Audio bed.** One looping procedural ambient bed (wind + distant crowd murmur, built as a generated `AudioClip` — no files) at −22 dB, ducked by 6 dB during pause. | Silence makes a small build feel dead; music is too much work and too subjective | Loop 8 s, no click at the seam, `spatialBlend` 0 | `Core/SlapAudio.cs` or new `Core/AmbientAudio.cs` |
| **F8** | **Perf and polish gate.** `?fps=1` numbers recorded before/after the F1–F7 work, draw-call estimate, screenshot review of all four shots, and a fix list. | Track A must not ship a 30 fps build | Budget: ≥ 55 fps on the CI runner laptop at 720p, ≤ 140 draw calls | review task, no code |

**Track A acceptance criteria** (the "portfolio final" gate):
1. A stranger can name the game, the verb and the controls from the title screen alone.
2. Every slap frame shows a visible impact burst.
3. No frame contains a flat empty sky or a bare untextured green field.
4. `?fps=1` ≥ 55 fps; notes on any regression.
5. Zero console errors in the boot screenshot; all four photo-mode shots exist.

### Phase G — Portfolio package

| ID | Deliverable | Detail |
|---|---|---|
| **G1** | `portfolio/` folder in the repo | Self-contained static page: `index.html` + `poster.png` + `game/` (the WebGL build copied in). No framework, no CDN, no build step — drop the folder anywhere and it works |
| **G2** | Page structure | Hero with poster image and a big "▶ PLAY IN BROWSER" button (the iframe/build loads only on click, so the first paint is instant and mobile stays light) → what it is (3 lines, funny) → controls table → the CI/CD story with a small pipeline diagram (lint → test → build → staging → screenshot) and the real facts (Unity 6000.3, self-hosted runner, Playwright screenshot gate, one push = one green run) → 4 screenshots → "what I'd build next" → contact |
| **G3** | Poster and screenshot set | Poster = the best slap frame with the title lockup drawn over it (rendered as HTML/CSS over the frame, not baked). Keep the CI frames from the accepted merge as the evidence set |
| **G4** | README pass | Screenshot at the top, one-paragraph pitch, controls, "how the pipeline works", how to run the build locally |
| **G5** | Build hand-off | Build the WebGL player locally (or take the CI artifact), copy `webgl-<sha>` into `portfolio/game/`, verify in a browser from this host, no Pages dependency |

**Blocked / needs Erik:** a public URL and any hosting decision (GitHub Pages or other) — Pages was
dropped, so the package ships as a folder he can drop on any static host. Do not propose Pages again.

### Phase F/G order and why

F1 → F2 → F3 → F5 → F6 → F4 → F7 → (review) → G1–G5.
Sky first (biggest frame-wide gain, lowest risk), then impact bursts (the game's own signature),
then the title card (turns it into a product), then variety and dressing (composition), then the
cheap feedback polish, then audio. Screenshots are taken after every merged phase; a phase that
looks wrong in CI is fixed before the next one starts.

---

## 3. Track B — Ad-supported store fork

### 3.1 Branching and build defines

- Long-lived branch `store`, cut from `main` after G5. `main` keeps the prototype.
- All store code behind `#if WACKY_STORE` (a scripting define, no `ProjectSettings` risk beyond one
  symbol that needs owner approval) so `main` can still merge gameplay fixes into `store` with
  `git merge main` and no ad code leaks back.
- Rebase/merge policy: gameplay lives on `main`, monetization lives on `store`. Never the reverse.

### 3.2 Portal choice (pick one to build for first)

| Portal | Integration | Pros | Costs / risks |
|---|---|---|---|
| **CrazyGames** | CrazyGames HTML5 SDK v3 (JS bridge via `.jslib`): `gameLoadingStart/Stop`, `gameplayStart/Stop`, `requestAd('midgame'/'rewarded')` | Large audience, explicit ad API, WebGL-focused, good docs | You upload a zip to their dashboard; their QA review; their branding rules; ads only work on their domain |
| **Poki** | Poki SDK: `gameLoadingFinished`, `gameplayStart/Stop`, `commercialBreak`, `rewardedBreak`, `happyTime` | Very large audience, playtime-based payout | Stricter integration rules (hard break requirements, no own ads), SDK call discipline |
| **GameDistribution** | Their SDK + hosted build | Simple, revenue share | Smaller audience, lower CPMs |

Recommendation: **CrazyGames first** — its API maps cleanly onto a run-based loop (midgame ad between
runs, rewarded ad for a revive or a score multiplier), and the integration is one `.jslib` plus one
C# wrapper. Build the wrapper behind an interface (`IAdService`) with a `NoAds` implementation, so the
same build also runs on itch.io and on the portfolio page unchanged. **Verify each portal's current
terms, revenue share and ad rules before signing up — do not quote remembered numbers.**

### 3.3 Gameplay changes the ads force (the real work)

Ads need **natural break points**, and a prototype with no runs and no failure state has none. The
store build must become run-based:

| ID | Change | Design |
|---|---|---|
| **G6** | **Run structure** | 90-second timed runs. Score target per stage. End-of-run card: score, best, "WATCH AD FOR x2" (rewarded) then "PLAY AGAIN" (midgame ad every 2nd run). This card *is* the ad break; no ad ever interrupts a slap |
| **G7** | **Stage select + unlocks** | 6 stages, 3 unlocked at start. Unlock by score. Each stage is a rules modifier on the same arena (see Track C) — cheap to build, sells as content |
| **G8** | **Meta loop** | Star ratings per stage, a coin counter, 4 cosmetic glove skins and 2 NPC hat packs bought with coins. Cosmetics only: no pay-to-win, no IAP in v1 |
| **G9** | **Fatigue and economy tuning** | Ad cooldown ≥ 60 s, rewarded only on the end card and once per run, midgame at most every 2 runs. Losing a run must cost < 30 s to retry, or retention dies |

### 3.4 Compliance, quality and submission

- No blood, no gore, no real-world brands, no chat, no user-generated content → COPPA/GDPR-K safe by construction. Keep the cartoon violence comedic and non-directed.
- No external network calls except the portal SDK and (optional) a leaderboard. No personal data.
- Build size: WebGL payload should stay under **25 MB gzipped** (portal upload limits and load patience). Current artifact is ~11 MB uncompressed; measure, do not guess.
- Required per portal: loading screen with progress (portals require a visible load state), keyboard *and* mouse support, pause on focus loss, no reliance on pointer lock (portals embed in an iframe where pointer lock can be denied → keep the drag-to-slap fallback), and a mute toggle.
- Analytics (optional, aggregate only): runs started, runs finished, median score, ad impressions, rewarded watch rate, stage completion curve. Cheap: post counters to a portal-provided endpoint or none at all.

### 3.5 Why this fork is cheap

The entire game is code-generated: stages are parameter sets, cosmetics are colour tables, the ad
wrapper is one interface. The expensive parts of a store build (art, animation, monetization UI,
compliance) are mostly *configuration* here. That is the argument for doing Track A properly first —
the art direction is the only thing that cannot be forked cheaply later.

---

## 4. Track C — Content roadmap (levels, stages, mechanics)

Everything below is a rules modifier or a prop set on the existing arena and NPC rig, so it is
worker-sized, not art-sized.

### 4.1 Stage concepts (each = one `StageRules` entry + optional prop set)

| Stage | Name | Rule | Why it plays well |
|---|---|---|---|
| 1 | **The Practice Field** | Current arena, 90 s, score 1 000 | Teaches the slap; the baseline |
| 2 | **Cliffside Panic** | Arena shrinks to 26 m, edges are the payoff | Turns every slap into a decision |
| 3 | **Piñata Party** | NPCs carry balloons; popping a balloon = bonus + props float | Visual comedy, easy score juice |
| 4 | **Windy Ridge** | Slow lateral gusts (2–5 m/s, 6 s period) push NPCs and the hand | Physics as level design, nearly free to build |
| 5 | **The Gauntlet** | 8 NPCs, faster aggro, shorter telegraph | Pressure, tests crowd combat |
| 6 | **Big Slappy (boss)** | One 3 m NPC, 500 health, 3 zones, falls only when off-balance | A climax; reuses the rig scaled up |
| 7+ | **Event stages** | Snow (white ground, icier physics), Night (dark ambient, floodlights) | Cheap seasonal content for re-promotion |

### 4.2 New mechanics backlog (ordered by fun-per-risk)

1. **Charged overhead slam** (hold 0.6 s, release) — ground-pound AoE, 2.5 m radius, sends everything up. Reuses the hold-and-release input already shipped.
2. **Air slap** — a slap while airborne gets a down-forward bias; dive-slaps are inherently funny.
3. **Prop interaction** — NPCs throw watermelons; a slap can volley them back for double points.
4. **Corpse physics play** — kick corpses (leg sweep on a dead ragdoll) for a small bonus; corpses are the funniest objects in the game.
5. **NPC personalities** — coward (runs), brawler (charges), dizzy (wanders in circles), poser (stops to taunt). One `enum` and three steering tweaks per personality.
6. **Grade callouts** — "SLAPTASTIC!", "WHOOPSIE", "SEVEN-UP" comic text on big hits (needs the F2 burst system).
7. **Ragdoll bowling** — a stage where the only score is knocking NPCs into each other.

### 4.3 What NOT to build

Multiplayer, real character animation rigs, imported asset packs, a level editor, a story mode, or
any economy with real money. Each one costs more than everything above combined and none of them
improve the portfolio story.

---

## 5. Sequencing

| Slot | Work | Gate |
|---|---|---|
| Now | **F1 sky**, **F2 impact bursts** | CI frames reviewed |
| +1 | **F3 title card**, **F5 character variety** | Title card visible in boot shot |
| +2 | **F6 set dressing**, **F4 hit flash** | Overview shot reads as an arena |
| +3 | **F7 ambient bed**, **F8 perf gate** | fps numbers written down |
| +4 | **G1–G5 portfolio package** | Page loads from a local static server, game plays in an iframe |
| Later | Track B fork; Track C stages 2–4 | One stage shipped end-to-end first, then batch |

Between slots, the usual rule applies: merge on green (lint + test + build-webgl), one push per
task, orchestrator reviews frames, worker writes code.

## 6. Risks and guardrails

| Risk | Guardrail |
|---|---|
| Blind visual work drifts from intent | Numbers in every spec (F-table), CI frame review after every phase, revert instead of iterate-blind |
| Draw calls creep, fps drops | Combine static flair; F8 measures; ≤ 140 draw calls |
| WebGL stripping kills a new mesh or material | DefaultLit only, no keywords, `link.xml` untouched, boot screenshot checked for magenta |
| Store fork rots behind `main` | Weekly `git merge main` into `store`, or accept a rebase at fork time |
| Portal QA rejects the build | Read the portal SDK checklist before writing the wrapper, not after |
| Ad SDK on the portfolio page | `IAdService` with a null implementation; the portfolio build never links a portal SDK |

## 7. Decisions needed from Erik

1. **Portal for the store fork** — CrazyGames recommended (§3.2).
2. **Global leaderboard?** (needs a backend or a portal service; skip = simpler, no data handling).
3. **Cents per ad / revenue target** — sets how aggressive the ad cadence may be; default is the conservative cadence in G9.
4. **Public URL for the portfolio page** — a folder is ready; where it lives is his call.

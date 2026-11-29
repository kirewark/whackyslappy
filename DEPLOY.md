# Deployment (where this game actually lives)

Facts as of 2026-11-29, from the owner. Do not re-derive them, and do not propose enabling
Decompression Fallback — it is switched off on purpose and stays off.

| Piece | Where |
|---|---|
| Production web VM | **VM 112** — Caddy behind a Cloudflare Tunnel |
| Staging | **CT 111** — same headers as production |
| Header behaviour (tested) | `Content-Encoding: gzip` **and** `Content-Type: application/wasm` on `Build/*.gz` |
| Player Settings | Unchanged. `webGLCompressionFormat: 1` (Gzip), `webGLDecompressionFallback: 0` |
| Game's public path | `/games/whackyslappy/` on the web VM, served from a **GitHub Release** |
| `portfolio/` | A **local preview only** — `serve_gz.py`, not a deployment target |

Because the header config is proven on both boxes, the build ships compressed and needs no
JavaScript decompressor. That is the whole reason fallback stays off.

## Release flow

The live site loads the game from `/games/whackyslappy/`, deployed from a GitHub Release.

**Releases are created only by release.yml (AI gate); agents never push tags or create releases.**

The gate runs after each green `ci` run on `main`, reuses that run's `webgl-<sha>` artifact,
reviews it, and creates the tag and release with a provenance attestation. VM 112 deploys only
releases signed by that workflow, so a hand-made release is rejected there. A hand-made `v0.1.0`
tag would also block the gate's first run — the gate's first release *is* `v0.1.0`, and it needs
the owner's approval.

So the only steps that belong to an agent are: keep `main` green, and if the gate opens an issue
labelled `ai-review`, fix it on a branch like any other task — never by editing `.github/`.

1. CI builds `webgl-<sha>` on every push (lint → test → build-webgl → staging → screenshots).
2. `release.yml` gates a green `main` run and publishes the tag + release + attestation.
3. On the web VM, the release is unpacked so that `/games/whackyslappy/index.html`,
   `Build/` and `TemplateData/` sit under the served root.
4. Caddy adds the headers — `portfolio/deploy/Caddyfile.example` is the snippet.

## portfolio/ is the orchestrator's own preview folder

`portfolio/` exists so the agent (orchestrator) can put frames on screen and check them
locally. The owner does not use it: he plays the main-line build and gives feedback, and pulls
screenshots himself when a write-up needs them.

So `portfolio/game/` is a **snapshot**, refreshed whenever the orchestrator wants new frames to
look at — not per build, not per merge, and never on a schedule. Left alone it drifts, which is
fine and intended; it is a viewing aid, not a deployment artefact.

```bash
cd portfolio && python3 serve_gz.py    # http://127.0.0.1:8766/
```

## Quoting a frame rate

Append `?fps=1` to the game URL (live or local) and read the overlay. Record the machine,
browser and viewport with the number: a figure from a software-rendered CI-class host is not
quotable, and the build host is exactly that.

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

The live site loads the game from `/games/whackyslappy/`, deployed from a GitHub Release:

1. CI builds `webgl-<sha>` on every push (lint → test → build-webgl → staging → screenshots).
2. Cut a release from the green commit and attach the built player (the `webgl-<sha>`
   artifact, which unpacks to `WebGL/`).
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

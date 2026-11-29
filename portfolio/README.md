# WhackySlappy portfolio package

A self-contained static package: `index.html` plus the playable WebGL build in `game/`.
Drop the whole folder on any static host and the page works — **if** the host sends the
right headers (see below).

```
portfolio/
  index.html      the page (no framework, no CDN, no build step)
  poster.png      hero image, cropped game frame (960x600)
  shots/          overview.png, slap.png, getup.png — CI screenshot frames
  game/           the WebGL player (index.html + Build/ + TemplateData/)
```

## Hosting requirements (read this before deploying)

This folder is the orchestrator's **own preview**: `portfolio/game/` is a snapshot refreshed
whenever the agent wants new frames to look at. The owner plays the main-line build instead and
supplies feedback and screenshots, so this folder is never a deployment target.
The live site loads the game from `/games/whackyslappy/` on the web VM, deployed from a
GitHub Release. See `../DEPLOY.md` for the topology and the release flow.

Locally the folder needs the same header the real server sends, which is what
`serve_gz.py` provides:

```bash
cd portfolio && python3 serve_gz.py     # then open http://127.0.0.1:8766/
```

If you ever host this folder directly, Caddy is the tested path —
`deploy/Caddyfile.example` sends `Content-Encoding: gzip` plus `Content-Type: application/wasm`
on the three Unity streams. GitHub Pages and plain drag-and-drop hosts cannot set those
headers and will fail to load the game; that is the price of keeping Decompression Fallback
off, and it is a decision, not a bug.

## Where the files come from

- `game/` is the `webgl-<sha>` CI artifact of the commit this package was cut from;
  `Build/` + `TemplateData/` are copied as-is.
- `poster.png` and `shots/*.png` are frames from the same run's `screenshots-<sha>`
  artifact, cropped to the 960x600 game viewport (the raw frames carry a white letterbox).

Refresh both with:

```bash
# after a green CI run, from the repo root
gh run download <run-id> -n webgl-<sha> -D /tmp/pkg && cp -r /tmp/pkg/WebGL/* portfolio/game/
gh run download <run-id> -n screenshots-<sha> -D /tmp/shots
ffmpeg -i /tmp/shots/slap-1.png -vf "crop=960:600:160:39" portfolio/shots/slap.png
```

## Local preview

```bash
cd portfolio && python3 serve_gz.py     # any static server that sets Content-Encoding: gzip on .gz
# then open http://127.0.0.1:8766/
```

## Page notes

- The build loads only after a click on "PLAY IN BROWSER": the first paint stays light and
  the 11 MB payload is not fetched by visitors who just read the page.
- Every image has a solid background and `alt` text, so a missing file never leaves a
  broken-image icon.
- The controls table matches `Design.md` §7 and the pause overlay's own wording.

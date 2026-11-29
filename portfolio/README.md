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

The Unity build is produced with **compression on and decompression fallback off**, so
`game/Build/*.data.gz`, `*.wasm.gz` and `*.framework.js.gz` are gzip streams that the
server must send with a matching `Content-Encoding: gzip` header. A host that serves the
raw `.gz` bytes without that header fails with a load error in the browser.

Options, in order of preference:

1. **Enable Decompression Fallback** (Project Settings → Player → Publishing Settings →
   Decompression Fallback), rebuild, and replace `game/`. The player then decompresses in
   JavaScript and works on any static host, including GitHub Pages. This is the only
   option that makes the folder truly portable.
2. Configure the host to send the header:
   - nginx: `gzip_static on;` plus `types { application/gzip gz; }` (or `location ~ \.gz$ { add_header Content-Encoding gzip; }`)
   - Apache: `AddEncoding gzip .gz`
   - S3/CloudFront: set `Content-Encoding: gzip` metadata on the three `Build/*.gz` objects.
3. Serve it from the LAN staging server, which already serves the build correctly.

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

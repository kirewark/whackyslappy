#!/usr/bin/env bash
# Evidence for the AI release gate, and the release package itself.
# Usage: collect.sh <src-checkout> <webgl-artifact-dir> <screenshots-artifact-dir> <evidence-dir>
# Env:   HEAD_SHA, PREV_TAG + PREV_SHA (the gate's last release and the commit it shipped; empty for
#        the first release), VERSION, BREAKING (true|false),
#        GITHUB_REPOSITORY, GH_TOKEN (contents + issues read), GITLEAKS (path to the binary)
# Writes into <evidence-dir>: changed_files.txt diffstat.txt diff.patch excluded_stat.txt commits.txt
#   gitleaks.json gitleaks_exit.txt smoke.json screenshot.png frames/ meta.json
#   and the package: whackyslappy-webgl.tar.gz + .sha256 (the exact bytes that were reviewed)
# Reads the repository only as data: nothing from it is executed.
set -euo pipefail
src=$(realpath "$1"); art=$(realpath "$2"); shots=$(realpath "$3"); mkdir -p "$4"; ev=$(realpath "$4")
ASSET=whackyslappy-webgl.tar.gz

# --- Package: the WebGL folder holding index.html, packed with index.html at the top.
web=$(dirname "$(find "$art" -maxdepth 3 -name index.html | head -1)")
[ -n "$web" ] && [ -f "$web/index.html" ] || { echo "No index.html in the WebGL artifact"; find "$art" -maxdepth 3; exit 1; }
tar -czf "$ev/$ASSET" -C "$web" --owner=0 --group=0 --numeric-owner --sort=name .
(cd "$ev" && sha256sum "$ASSET" > "$ASSET.sha256")
build_bytes=$(du -sb "$web" | cut -f1)
package_bytes=$(stat -c %s "$ev/$ASSET")
prev_package_bytes=""
if [ -n "$PREV_TAG" ]; then
  prev_package_bytes=$(gh release view "$PREV_TAG" --repo "$GITHUB_REPOSITORY" --json assets \
    -q ".assets[] | select(.name == \"$ASSET\") | .size" 2>/dev/null || true)
fi

# --- What changed since the last release. First release: everything (and the size check escalates).
cd "$src"
if [ -n "$PREV_SHA" ]; then base="$PREV_SHA"; logrange="$PREV_SHA..$HEAD_SHA"
else base=$(git hash-object -t tree /dev/null); logrange="$HEAD_SHA"; fi
NOISE=(':(exclude)*.meta' ':(exclude)*.unity' ':(exclude)*.prefab' ':(exclude)*.mat' ':(exclude)*.anim'
       ':(exclude)*.controller' ':(exclude)*.asset' ':(exclude)*.wav' ':(exclude)*.ogg' ':(exclude)*.mp3'
       ':(exclude)portfolio/game/')
git diff --name-only "$base" "$HEAD_SHA" > "$ev/changed_files.txt"
git diff --stat=200 "$base" "$HEAD_SHA" > "$ev/diffstat.txt"
git diff "$base" "$HEAD_SHA" -- . "${NOISE[@]}" > "$ev/diff.patch"
git diff "$base" "$HEAD_SHA" -- 'Whackyslappy/ProjectSettings/*.asset' >> "$ev/diff.patch"   # settings matter
git diff --stat=200 "$base" "$HEAD_SHA" -- '*.meta' '*.unity' '*.prefab' '*.mat' '*.anim' '*.controller' \
  '*.asset' '*.wav' '*.ogg' '*.mp3' 'portfolio/game/' ':(exclude)Whackyslappy/ProjectSettings/*.asset' \
  > "$ev/excluded_stat.txt"
git log --format='%h %an: %s' "$logrange" > "$ev/commits.txt"

# --- Secret scan of the new commits. 0 = clean, 2 = findings, anything else = the scan failed.
set +e
"$GITLEAKS" git --no-banner --redact --log-opts="$logrange" \
  --report-format json --report-path "$ev/gitleaks.json" --exit-code 2 "$src" > "$ev/gitleaks.log" 2>&1
echo $? > "$ev/gitleaks_exit.txt"
set -e

# --- Browser evidence from the ci run's screenshot job.
[ -f "$shots/smoke.json" ] && cp "$shots/smoke.json" "$ev/"
[ -f "$shots/screenshot.png" ] && cp "$shots/screenshot.png" "$ev/"
mkdir -p "$ev/frames"
# the third frame of each scripted shot (1.5 s in), at most three shots
find "$shots" -maxdepth 1 -name '*-3.png' | sort | head -3 | xargs -r cp -t "$ev/frames/"

# --- Earlier fix requests still open (the third fix in a row escalates).
open_fix=$(gh issue list --repo "$GITHUB_REPOSITORY" --label ai-review --state open \
  --author app/github-actions --json number -q 'length' 2>/dev/null || echo 0)

# Values pass through the environment, never pasted into code.
OPEN_FIX="$open_fix" BUILD_BYTES="$build_bytes" PACKAGE_BYTES="$package_bytes" \
PREV_PACKAGE_BYTES="$prev_package_bytes" python3 -I - "$ev/meta.json" <<'PY'
import json, os, sys
e = os.environ
num = lambda k: int(e.get(k) or 0) if (e.get(k) or "0").isdigit() else 0
json.dump({"version": e["VERSION"], "prev_tag": e.get("PREV_TAG", ""), "prev_sha": e.get("PREV_SHA", ""),
           "head_sha": e["HEAD_SHA"], "breaking": e.get("BREAKING") == "true",
           "open_fix_issues": num("OPEN_FIX"), "build_bytes": num("BUILD_BYTES"),
           "package_bytes": num("PACKAGE_BYTES"), "prev_package_bytes": num("PREV_PACKAGE_BYTES")},
          open(sys.argv[1], "w"), indent=1)
PY
echo "Evidence: $(ls "$ev" | tr '\n' ' ')"

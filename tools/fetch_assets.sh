#!/usr/bin/env bash
# Downloads every pack listed in tools/asset_sources.txt into Assets/Resources/Downloaded/<name>/ (CI only, never committed).
# Line format: name|url|fallback-url|fallback-url ...   (first URL that works wins)
# Zips are extracted, other files are copied. A failed pack only prints a warning and the game falls back to
# its built-in primitives for that part, so this script never fails the build.
set -u
SRC="tools/asset_sources.txt"
DEST="Assets/Resources/Downloaded"
UA="Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Safari/537.36"

[ -f "$SRC" ] || { echo "No $SRC, skipping."; exit 0; }
mkdir -p "$DEST"

# Keep only what Unity can import and the game uses. Everything under Resources ends up in the APK,
# so duplicate formats, preview renders and .blend files (which need Blender to import) are removed.
prune() {
  local d="$1"
  if [ -n "$(find "$d" -type f -iname '*.fbx' -print -quit)" ]; then
    find "$d" -type f \( -iname '*.obj' -o -iname '*.mtl' -o -iname '*.dae' -o -iname '*.stl' \
      -o -iname '*.blend' -o -iname '*.blend1' -o -iname '*.gltf' -o -iname '*.glb' -o -iname '*.bin' \
      -o -iname '*.usd' -o -iname '*.usdz' -o -iname '*.abc' \) -delete
  fi
  find "$d" -depth -type d \( -iname 'isometric' -o -iname 'side' -o -iname 'sideview' -o -iname 'preview' \
    -o -iname 'previews' -o -iname 'samples' -o -iname 'sample' -o -iname 'screenshots' \) -exec rm -rf {} + 2>/dev/null
  find "$d" -type f \( -iname '*.url' -o -iname '*.html' -o -iname '*.pdf' -o -iname '*.mp4' -o -iname '*.gif' -o -iname '*.psd' \) -delete
  # Unity ignores folders/files starting with '.' or ending with '~'; drop macOS junk that would only add noise
  find "$d" -name '__MACOSX' -exec rm -rf {} + 2>/dev/null
  find "$d" -name '.DS_Store' -delete 2>/dev/null
}

while IFS= read -r line || [ -n "$line" ]; do
  line="${line%$'\r'}"
  case "$line" in ""|\#*) continue ;; esac
  IFS='|' read -ra parts <<< "$line"
  name="$(echo "${parts[0]}" | xargs)"
  [ -z "$name" ] && continue

  tmp="$(mktemp)"
  ok=0
  for ((i = 1; i < ${#parts[@]}; i++)); do
    url="$(echo "${parts[$i]}" | xargs)"
    [ -z "$url" ] && continue
    echo "Downloading $name from $url"
    if curl -fL --retry 3 --retry-delay 2 -A "$UA" -o "$tmp" "$url"; then
      ok=1
      break
    fi
    echo "  failed, trying next mirror (if any)"
  done

  if [ "$ok" -ne 1 ]; then
    echo "WARNING: download failed for $name (the game will use its built-in fallback)"
    rm -f "$tmp"
    continue
  fi

  rm -rf "${DEST:?}/$name"
  mkdir -p "$DEST/$name"
  if unzip -tq "$tmp" >/dev/null 2>&1; then
    unzip -q -o "$tmp" -d "$DEST/$name"
    prune "$DEST/$name"
    echo "  extracted $name: $(find "$DEST/$name" -type f -iname '*.fbx' | wc -l) fbx files"
  elif head -c 200 "$tmp" | grep -qiE '<html|<!doctype'; then
    echo "WARNING: $name returned a web page instead of a file, skipping"
    rm -rf "${DEST:?}/$name"
  else
    cp "$tmp" "$DEST/$name/$(basename "${url%%\?*}")"
  fi
  rm -f "$tmp"
done < "$SRC"
exit 0

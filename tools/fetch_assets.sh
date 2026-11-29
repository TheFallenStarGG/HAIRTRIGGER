#!/usr/bin/env bash
# Downloads every "name|direct-url" line from tools/asset_sources.txt into Assets/Downloaded/<name>.
# Zips are extracted, other files are copied. A failed download only prints a warning.
set -u
SRC="tools/asset_sources.txt"
DEST="Assets/Downloaded"
[ -f "$SRC" ] || { echo "No $SRC, skipping."; exit 0; }
mkdir -p "$DEST"
while IFS='|' read -r name url; do
  name="$(echo "${name:-}" | xargs)"
  url="$(echo "${url:-}" | xargs)"
  case "$name" in ""|\#*) continue ;; esac
  [ -z "$url" ] && continue
  echo "Downloading $name from $url"
  tmp="$(mktemp)"
  if curl -fL --retry 3 -o "$tmp" "$url"; then
    mkdir -p "$DEST/$name"
    if unzip -tq "$tmp" >/dev/null 2>&1; then
      unzip -q -o "$tmp" -d "$DEST/$name"
    else
      cp "$tmp" "$DEST/$name/$(basename "${url%%\?*}")"
    fi
  else
    echo "WARNING: download failed for $name"
  fi
  rm -f "$tmp"
done < "$SRC"
exit 0

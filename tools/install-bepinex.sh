#!/usr/bin/env bash
# Installs the pinned BepInEx release into the game folder.
# The download is verified against a pinned SHA-256 and unpacked into a staging
# directory first, so nothing unverified ever touches the game installation.
source "$(dirname "$0")/common.sh"

VERSION=5.4.23.6
ASSET="BepInEx_win_x64_${VERSION}.zip"
SHA256=6c57a714a892efb4e9e1fef63d608a3391f30ec984031c465404e4ee381a0755
URL="https://github.com/BepInEx/BepInEx/releases/download/v${VERSION}/${ASSET}"

# Dorfromantik ships stripped .NET core libraries; Doorstop is pointed at unstripped ones
# (see tools/fetch-corlibs.sh for the details).
CORLIB_DIR='BepInEx\\unstripped_corlib'

fetch() { # url file sha256
  echo "Downloading $(basename "$2") ..."
  curl -fsSL --proto '=https' --tlsv1.2 -o "$2" "$1"
  echo "$3  $2" | sha256sum -c --quiet || die "checksum mismatch for $(basename "$2")"
}

require_game
require_game_stopped
corlibs_ok || die "unstripped core libraries missing - run tools/fetch-corlibs.sh first"

if [ -f "$GAME/.doorstop_version" ] && [ -f "$GAME/BepInEx/core/BepInEx.dll" ] && [ "${1:-}" != "--force" ]; then
  echo "BepInEx is already installed in '$GAME' (use --force to reinstall)."
  exit 0
fi

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

fetch "$URL" "$work/$ASSET" "$SHA256"
echo "Checksum OK."

if unzip -Z1 "$work/$ASSET" | grep -qE '(^/|(^|/)\.\.(/|$))'; then
  die "archive contains unsafe paths"
fi
mkdir "$work/stage"
unzip -q "$work/$ASSET" -d "$work/stage"

for f in "${BEPINEX_ROOT_FILES[@]}"; do
  [ -e "$work/stage/$f" ] || die "unexpected archive layout: '$f' missing"
done
unexpected="$(cd "$work/stage" && ls -A | grep -vxF -e BepInEx "${BEPINEX_ROOT_FILES[@]/#/-e}" || true)"
[ -z "$unexpected" ] || die "unexpected files in archive: $unexpected"

mkdir -p "$work/stage/BepInEx/unstripped_corlib" "$work/stage/BepInEx/plugins"
cp "$CORLIB_CACHE"/*.dll "$work/stage/BepInEx/unstripped_corlib/"

# The file uses CRLF line endings; keep them.
grep -qE $'^dll_search_path_override *=\r?$' "$work/stage/doorstop_config.ini" \
  || die "doorstop_config.ini: dll_search_path_override not found or already set"
sed -i -E "s|^(dll_search_path_override *=)(\r?)\$|\1 ${CORLIB_DIR}\2|" "$work/stage/doorstop_config.ini"

# Dorfromantik destroys foreign root objects on scene changes; hiding the BepInEx manager object
# keeps plugins alive. BepInEx adds all other settings to this file on first start.
if [ ! -f "$GAME/BepInEx/config/BepInEx.cfg" ]; then
  mkdir -p "$work/stage/BepInEx/config"
  printf '[Chainloader]\r\n\r\nHideManagerGameObject = true\r\n' > "$work/stage/BepInEx/config/BepInEx.cfg"
else
  sed -i -E 's|^(HideManagerGameObject *= *)false|\1true|' "$GAME/BepInEx/config/BepInEx.cfg"
fi

rm -rf "$GAME/BepInEx/core" "$GAME/BepInEx/unstripped_corlib"
cp -r "$work/stage/." "$GAME/"
echo "BepInEx $VERSION installed in '$GAME'."

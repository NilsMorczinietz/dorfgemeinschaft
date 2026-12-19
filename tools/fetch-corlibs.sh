#!/usr/bin/env bash
# Fetches the unstripped Windows .NET core libraries for the game's Unity version into a local cache.
#
# Why: Dorfromantik ships stripped core libraries (mscorlib lacks types the BepInEx preloader needs),
# so the game crashes on startup with BepInEx unless Doorstop is pointed at unstripped ones.
# They must match the game's Mono runtime exactly and must be the Windows flavour, so they are taken
# from Unity's own editor download. (The corlibs on unity.bepinex.dev for 2021.3.45 are the macOS
# flavour and do not work.) The archive is about 3.3 GB; it is streamed, only 15 DLLs are kept.
# These files are Unity's and must never be committed or redistributed.
source "$(dirname "$0")/common.sh"

ARCHIVE_URL="https://download.unity3d.com/download_unity/${UNITY_HASH}/LinuxEditorInstaller/Unity-${UNITY_VERSION}.tar.xz"
ARCHIVE_SHA256=faaeafc17dd251ae0d3489ef762929f393928ad19b60d1f9b4155bb7d25d76d3   # pinned on first download, 2026-12-18
SUBDIR="Editor/Data/MonoBleedingEdge/lib/mono/unityjit-win32"

if corlibs_ok; then
  echo "Core libraries already cached in '$CORLIB_CACHE'."
  exit 0
fi

work="$(mktemp -d "${TMPDIR:-$HOME/.cache}/corlibs.XXXXXX")"
trap 'rm -rf "$work"' EXIT

echo "Streaming Unity $UNITY_VERSION editor archive (about 3.3 GB, several minutes) ..."
curl -fsSL --proto '=https' --tlsv1.2 "$ARCHIVE_URL" \
  | tee >(sha256sum | cut -d' ' -f1 > "$work/archive.sha256") \
  | xz -dc -T0 \
  | tar -x -C "$work" --wildcards "$SUBDIR/*.dll"
sleep 1
[ "$(cat "$work/archive.sha256")" = "$ARCHIVE_SHA256" ] || die "checksum mismatch for the Unity archive"

(cd "$work/$SUBDIR" && sha256sum -c --quiet "$CORLIB_MANIFEST") || die "extracted libraries do not match the manifest"
mkdir -p "$CORLIB_CACHE"
while read -r _ name; do
  cp "$work/$SUBDIR/$name" "$CORLIB_CACHE/"
done < "$CORLIB_MANIFEST"
echo "Core libraries cached in '$CORLIB_CACHE'."

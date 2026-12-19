#!/usr/bin/env bash
# Builds the player package: artifacts/release/Dorfgemeinschaft-<version>.zip plus .zip.sha256, and the
# signed release manifest the mod's update check reads (dorfgemeinschaft-release.txt + .sig).
#
# The ZIP holds only the mod's own files (plugin DLLs, installer, guides, checksums). It is checked
# against a fixed file list and against every file of the game, BepInEx and the Unity core libraries,
# so nothing that belongs to others can slip in. Same sources and timestamp -> byte-identical ZIP
# (SOURCE_DATE_EPOCH, else the last commit's time).
# Publishing is a separate, manual step: see docs/RELEASING.md.
#
# Signing needs the private key from tools/make-signing-key.sh (DORF_SIGNING_KEY, default
# ~/.config/dorfgemeinschaft/release-signing-key.pem). PACKAGE_VERSION=0.1.1-test builds a test package
# with another version into artifacts/test-release/ (for tools/update-test.sh; never publish it).
source "$(dirname "$0")/common.sh"

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
VERSION="$(sed -n 's|.*<Version>\(.*\)</Version>.*|\1|p' "$ROOT/Directory.Build.props")"
OUT="$ROOT/artifacts/release"
BUILD_VERSION=()
if [ -n "${PACKAGE_VERSION:-}" ]; then
  VERSION="$PACKAGE_VERSION"
  OUT="$ROOT/artifacts/test-release"
  BUILD_VERSION=("-p:Version=$VERSION")
fi
[[ "$VERSION" =~ ^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?$ ]] \
  || die "version '$VERSION' is not SemVer (as the mod reads it)"
NAME="Dorfgemeinschaft-$VERSION"
KEY="${DORF_SIGNING_KEY:-$HOME/.config/dorfgemeinschaft/release-signing-key.pem}"
PUB="$ROOT/tools/release-signing-key.pub.pem"
MANIFEST="dorfgemeinschaft-release.txt"
STAGE="$OUT/$NAME"
INSTALLER="$ROOT/packaging/installer/Dorfgemeinschaft.Installer.ps1"
INSTALLER_WINDOW="$ROOT/packaging/installer/Dorfgemeinschaft.InstallerWindow.ps1"
PLUGIN_BIN="$ROOT/src/Dorfgemeinschaft.Plugin/bin/Release/net472"

# Every file of the package; anything else fails the build.
EXPECTED=(
  CHANGELOG.txt
  Install.cmd
  LICENSE.txt
  LIESMICH.txt
  README.txt
  SHA256SUMS.txt
  THIRD-PARTY-NOTICES.txt
  Uninstall.cmd
  "installer/corlibs-${UNITY_VERSION}-win32.sha256"
  installer/Dorfgemeinschaft.Installer.ps1
  installer/Dorfgemeinschaft.InstallerWindow.ps1
  plugin/Dorfgemeinschaft.Core.dll
  plugin/Dorfgemeinschaft.Core.pdb
  plugin/Dorfgemeinschaft.dll
  plugin/Dorfgemeinschaft.pdb
)

step() { printf '\n== %s\n' "$*"; }
crlf() { sed 's/\r$//; s/$/\r/' "$1" > "$2"; }

step "Pinned versions"
# The installer repeats the pins of the developer scripts; they must not drift apart.
pin() { grep -c -F -- "$1" "$INSTALLER" >/dev/null || die "installer does not pin $2 ($1)"; }
pin "'$UNITY_VERSION'" "Unity version"
pin "'$UNITY_HASH'" "Unity build hash"
bepinex_sha="$(sed -n 's/^SHA256=\([0-9a-f]\{64\}\)$/\1/p' "$ROOT/tools/install-bepinex.sh")"
bepinex_version="$(sed -n 's/^VERSION=\(.*\)$/\1/p' "$ROOT/tools/install-bepinex.sh")"
pin "'$bepinex_sha'" "the BepInEx checksum"
pin "'$bepinex_version'" "the BepInEx version"
for f in "${BEPINEX_ROOT_FILES[@]}"; do pin "'$f'" "BepInEx root file $f"; done
[ "$(wc -l < "$CORLIB_MANIFEST")" -eq 15 ] || die "corlib manifest must list 15 files"
[ -n "${PACKAGE_VERSION:-}" ] || grep -q "^## \[$VERSION\]" "$ROOT/CHANGELOG.md" || die "CHANGELOG.md has no section for $VERSION"
echo "OK: Unity $UNITY_VERSION ($UNITY_HASH), BepInEx $bepinex_version, version $VERSION"

step "Signing key"
[ -f "$KEY" ] || die "no signing key at $KEY (tools/make-signing-key.sh creates one; restore it from your backup on a new machine)"
[ "$(stat -c %a "$KEY")" = 600 ] || die "$KEY must be readable by you only (chmod 600)"
cmp -s <(openssl pkey -in "$KEY" -pubout 2>/dev/null) "$PUB" \
  || die "$KEY does not belong to tools/release-signing-key.pub.pem, which the mod trusts"
echo "OK: $KEY matches the key built into the mod"

step "Build and test (Release)"
require_game
log="$(mktemp)"
trap 'rm -f "$log"' EXIT
(cd "$ROOT" && dotnet build -c Release --nologo -tl:off -v n "${BUILD_VERSION[@]}") > "$log" 2>&1 || { tail -30 "$log"; die "build failed"; }
grep -q "Stripping check: every member Dorfgemeinschaft.dll uses from the game exists." "$log" \
  || die "the stripping check did not pass (see tools/StrippingCheck)"
grep -E "^ *[0-9]+ (Warning|Error)\(s\)" "$log"
(cd "$ROOT" && dotnet test -c Release --no-build --nologo) | tail -3
[ "${PIPESTATUS[0]}" -eq 0 ] || die "tests failed"

step "Installer tests (Windows PowerShell)"
(cd /mnt/c && powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$(wslpath -w "$ROOT/packaging/tests/Installer.Tests.ps1")") \
  | tr -d '\r' | tail -1
[ "${PIPESTATUS[0]}" -eq 0 ] || die "installer tests failed"

step "Stage $NAME"
mkdir -p "$OUT"
rm -rf "$STAGE" "$OUT/$NAME.zip" "$OUT/$NAME.zip.sha256" "$OUT/$MANIFEST" "$OUT/$MANIFEST.sig"
mkdir -p "$STAGE/installer" "$STAGE/plugin"
for f in Install.cmd Uninstall.cmd LIESMICH.txt README.txt THIRD-PARTY-NOTICES.txt; do
  crlf "$ROOT/packaging/$f" "$STAGE/$f"
done
crlf "$ROOT/LICENSE" "$STAGE/LICENSE.txt"
crlf "$ROOT/CHANGELOG.md" "$STAGE/CHANGELOG.txt"
cp "$INSTALLER" "$INSTALLER_WINDOW" "$STAGE/installer/"
crlf "$CORLIB_MANIFEST" "$STAGE/installer/$(basename "$CORLIB_MANIFEST")"
for f in Dorfgemeinschaft.dll Dorfgemeinschaft.pdb Dorfgemeinschaft.Core.dll Dorfgemeinschaft.Core.pdb; do
  cp "$PLUGIN_BIN/$f" "$STAGE/plugin/"
done
for f in "$STAGE"/installer/*.ps1; do
  head -c 3 "$f" | cmp -s - <(printf '\xef\xbb\xbf') \
    || die "$(basename "$f") must be UTF-8 with BOM (Windows PowerShell 5.1 reads other files as ANSI)"
  ! grep -q -v $'\r$' "$f" || die "$(basename "$f") must use CRLF line ends"
done
(cd "$STAGE" && find . -type f ! -name SHA256SUMS.txt | sed 's|^\./||' | LC_ALL=C sort | xargs sha256sum) \
  | sed 's/$/\r/' > "$STAGE/SHA256SUMS.txt"

step "Check contents"
actual="$(cd "$STAGE" && find . -type f | sed 's|^\./||' | LC_ALL=C sort)"
expected="$(printf '%s\n' "${EXPECTED[@]}" | LC_ALL=C sort)"
[ "$actual" = "$expected" ] || die "unexpected package contents:
$(diff <(echo "$expected") <(echo "$actual"))"
version_in_dll="$(strings -el "$STAGE/plugin/Dorfgemeinschaft.dll" | grep -m1 -x -E "$VERSION(\+[0-9a-f]+)?" || true)"
[ -n "$version_in_dll" ] || die "plugin DLL does not carry version $VERSION"
# No file may be identical to a file of the game, of BepInEx or of the Unity core libraries.
foreign="$(mktemp)"
trap 'rm -f "$log" "$foreign"' EXIT
{
  find "$GAME" -type f ! -path "*/BepInEx/plugins/*" ! -path "*/BepInEx/Dorfgemeinschaft/*" -size +0 -print0 | xargs -0 sha256sum
  find "$CORLIB_CACHE" -type f -print0 2>/dev/null | xargs -0 -r sha256sum
} | cut -d' ' -f1 | sort -u > "$foreign"
clashes="$(cd "$STAGE" && find . -type f -print0 | xargs -0 sha256sum | sort | join - "$foreign" || true)"
[ -z "$clashes" ] || die "package contains files of the game, BepInEx or Unity:
$clashes"
echo "OK: ${#EXPECTED[@]} files, only own files, version $VERSION"

step "Zip"
epoch="${SOURCE_DATE_EPOCH:-$(git -C "$ROOT" log -1 --format=%ct 2>/dev/null || date +%s)}"
find "$STAGE" -exec touch -h -d "@$epoch" {} +
(cd "$OUT" && find "$NAME" | LC_ALL=C sort | TZ=UTC zip -X -D -q -9 "$NAME.zip" -@)
(cd "$OUT" && sha256sum "$NAME.zip" > "$NAME.zip.sha256")

step "Verify the ZIP"
check="$(mktemp -d)"
trap 'rm -f "$log" "$foreign"; rm -rf "$check"' EXIT
unzip -q "$OUT/$NAME.zip" -d "$check"
(cd "$check/$NAME" && tr -d '\r' < SHA256SUMS.txt | sha256sum -c --quiet) || die "ZIP contents do not match SHA256SUMS.txt"
diff -r "$STAGE" "$check/$NAME" >/dev/null || die "ZIP differs from the staged files"

step "Sign the release manifest"
# Same text as ReleaseManifest.Format in Core; the mod reads it strictly and checks the signature first.
size="$(stat -c %s "$OUT/$NAME.zip")"
sha="$(cut -d' ' -f1 "$OUT/$NAME.zip.sha256")"
printf 'dorfgemeinschaft-release 1\nversion %s\npackage %s\nsize %s\nsha256 %s\npage %s\n' \
  "$VERSION" "$NAME.zip" "$size" "$sha" "https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/tag/v$VERSION" > "$OUT/$MANIFEST"
signature="$(mktemp)"
trap 'rm -f "$log" "$foreign" "$signature"; rm -rf "$check"' EXIT
openssl dgst -sha256 -sign "$KEY" -out "$signature" "$OUT/$MANIFEST"
openssl dgst -sha256 -verify "$PUB" -signature "$signature" "$OUT/$MANIFEST" >/dev/null || die "signature does not verify"
# Base64 text: the game's networking can only hand over text.
{ openssl base64 -A -in "$signature"; echo; } > "$OUT/$MANIFEST.sig"
echo "OK: $MANIFEST signed and verified"

printf '\nRelease assets in %s:\n' "$OUT"
for f in "$NAME.zip" "$NAME.zip.sha256" "$MANIFEST" "$MANIFEST.sig"; do printf '  %s\n' "$f"; done
printf '%s\n' "$(cat "$OUT/$NAME.zip.sha256")"

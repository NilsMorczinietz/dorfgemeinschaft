#!/usr/bin/env bash
# End-to-end check of the update path, the way a player meets it:
#   1. builds the release package of the current version and a signed test package one patch
#      version up (<version+1>-test, artifacts/test-release/), and serves the test package on
#      127.0.0.1 as if it were the newest GitHub release;
#   2. installs the current package with its own installer (no shortcuts);
#   3. starts the game in multiplayer mode (update self-test): the mod finds the newer release,
#      photographs the multiplayer screen with the notice and presses "Update now"; the game closes,
#      the installer copy downloads and checks the package, installs it and starts the game again,
#      which must then run the new version and be up to date;
#   4. puts the current package and the plugin settings back, whatever happened.
# Needs Steam running and logged in, and the signing key (tools/make-signing-key.sh). Runs in the
# multiplayer sandbox; the player's profile is compared before and after.
# Pictures: $GAME/BepInEx/Dorfgemeinschaft/update-selftest-result-update.png (notice), -starting.png
# (after the click) and -current.png (the new version, up to date).
source "$(dirname "$0")/common.sh"

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
PORT="${UPDATE_TEST_PORT:-47613}"
TIMEOUT="${TIMEOUT_SECONDS:-300}"
VERSION="$(sed -n 's|.*<Version>\(.*\)</Version>.*|\1|p' "$ROOT/Directory.Build.props")"
[[ "$VERSION" =~ ^([0-9]+)\.([0-9]+)\.([0-9]+)$ ]] || die "the current version '$VERSION' must be a plain release version"
TEST_VERSION="${BASH_REMATCH[1]}.${BASH_REMATCH[2]}.$((BASH_REMATCH[3] + 1))-test"
RESULT="$PLUGIN_DATA/update-selftest-result.txt"
WIN_USER="$(cd /mnt/c && cmd.exe /c 'echo %USERNAME%' 2>/dev/null | tr -d '\r')"
LOCAL_DATA="/mnt/c/Users/$WIN_USER/AppData/Local/Dorfgemeinschaft"

require_game
require_game_stopped
[ -f "$PLUGIN_CONFIG" ] || die "$PLUGIN_CONFIG missing - start the game once with the plugin installed"

step() { printf '\n== %s\n' "$*"; }
first_line() { [ -f "$RESULT" ] && head -1 "$RESULT" | tr -d '\r' || true; }
result_version() { [ -f "$RESULT" ] && sed -n 's/^version: //p' "$RESULT" | tr -d '\r' || true; }
wait_game_closed() {
  local waited=0
  while game_running; do
    sleep 2; waited=$((waited + 2))
    [ "$waited" -lt 60 ] || die "the game did not close"
  done
}

step "Packages: $VERSION (installed first) and $TEST_VERSION (served as the newest release)"
"$ROOT/tools/package-release.sh" > /dev/null || die "packaging $VERSION failed (run tools/package-release.sh)"
PACKAGE_VERSION="$TEST_VERSION" "$ROOT/tools/package-release.sh" > /dev/null || die "packaging $TEST_VERSION failed"
echo "OK"

"$ROOT/tools/backup-saves.sh" > /dev/null

WORK="$(mktemp -d "/mnt/c/Users/$WIN_USER/AppData/Local/Temp/dorf-update-test.XXXXXX")"
local_data_existed=false
[ -d "$LOCAL_DATA" ] && local_data_existed=true
cp "$PLUGIN_CONFIG" "$WORK/plugin.cfg"
server=""

install_package() {
  local zip="$1" name
  name="$(basename "$zip" .zip)"
  rm -rf "${WORK:?}/$name"
  unzip -q "$zip" -d "$WORK"
  if ! (cd /mnt/c && powershell.exe -NoProfile -ExecutionPolicy Bypass -File \
      "$(wslpath -w "$WORK/$name/installer/Dorfgemeinschaft.Installer.ps1")" -Yes -NoShortcuts -NoLaunchOption \
      -DataDirectory "$(wslpath -w "$WORK/data")") > "$WORK/install.log" 2>&1; then
    tr -d '\r' < "$WORK/install.log" | tail -15
    return 1
  fi
  tr -d '\r' < "$WORK/install.log" | grep -E '^(> |Dorfgemeinschaft ist|Dorfgemeinschaft is)' || true
}

restore() {
  local code=$?
  [ -z "$server" ] || kill "$server" 2>/dev/null || true
  if game_running; then
    echo "warning: the game is still running; settings and package are restored once it is closed." >&2
    while game_running; do sleep 3; done
  fi
  step "Restore $VERSION and the plugin settings"
  install_package "$ROOT/artifacts/release/Dorfgemeinschaft-$VERSION.zip" || echo "warning: reinstalling $VERSION failed" >&2
  cat "$WORK/plugin.cfg" > "$PLUGIN_CONFIG"
  # What the update left for the player (download, update log) belongs to this test only.
  $local_data_existed || rm -rf "$LOCAL_DATA"
  rm -rf "$WORK"
  restore_screen_settings
  exit "$code"
}
trap restore EXIT
save_screen_settings

step "Install $VERSION with its installer"
install_package "$ROOT/artifacts/release/Dorfgemeinschaft-$VERSION.zip" || die "installing $VERSION failed"
grep -q "^Version = $VERSION" "$PLUGIN_DATA/installer.ini" || die "installer.ini does not name $VERSION"
[ -f "$GAME/BepInEx/plugins/Dorfgemeinschaft/installer/Dorfgemeinschaft.Installer.ps1" ] || die "the installer copy is missing"

step "Serve $TEST_VERSION on http://127.0.0.1:$PORT/"
python3 -m http.server "$PORT" --bind 127.0.0.1 --directory "$ROOT/artifacts/test-release" > "$WORK/server.log" 2>&1 &
server=$!
sleep 1
(cd /mnt/c && powershell.exe -NoProfile -Command \
  "(Invoke-WebRequest -UseBasicParsing 'http://127.0.0.1:$PORT/dorfgemeinschaft-release.txt').Content") | tr -d '\r' | grep -q "^version $TEST_VERSION$" \
  || die "Windows cannot reach the test server on 127.0.0.1:$PORT (WSL networking)"
echo "OK: reachable from Windows"

set_option Debug UpdateSource "http://127.0.0.1:$PORT/"
set_option Debug UpdateSelfTest true
set_option Debug LobbySelfTest false
set_option Debug SteamProbe false

step "Game with $VERSION: find the update and start it"
prune_sandbox
profile_before="$(profile_fingerprint)"
rm -f "$RESULT" "$PLUGIN_DATA"/update-selftest-result-*.png
(cd /mnt/c && powershell.exe -NoProfile -Command "Start-Process 'steam://rungameid/1455840'")
waited=0
until [ -n "$(first_line)" ]; do
  sleep 3; waited=$((waited + 3))
  [ "$waited" -lt "$TIMEOUT" ] || die "no result after ${TIMEOUT}s - see $GAME/BepInEx/LogOutput.log"
done
tr -d '\r' < "$RESULT"
[ "$(first_line)" = UPDATING ] || die "the mod did not offer the update"

step "Installer: download, check, install, start the game again"
waited=0
until [ "$(result_version)" = "$TEST_VERSION" ] && [ -n "$(first_line)" ] && [ "$(first_line)" != UPDATING ]; do
  sleep 3; waited=$((waited + 3))
  # A started game whose BepInEx skipped the plugin never answers.
  if grep -q "Chainloader startup complete" "$GAME/BepInEx/LogOutput.log" 2>/dev/null \
      && ! grep -q "Dorfgemeinschaft .* loaded" "$GAME/BepInEx/LogOutput.log"; then
    die "the restarted game runs without the plugin (BepInEx: $(grep -o '[0-9]* plugins to load' "$GAME/BepInEx/LogOutput.log"))"
  fi
  [ "$waited" -lt "$TIMEOUT" ] || die "the game did not come back with $TEST_VERSION after ${TIMEOUT}s - see $LOCAL_DATA/update.log and installer.log"
done
tr -d '\r' < "$RESULT"
wait_game_closed

step "Checks"
failed=0
check() { if eval "$2"; then echo "ok    $1"; else echo "FAIL  $1"; failed=1; fi; }
check "the new version reports up to date" "[ \"\$(first_line)\" = OK ]"
check "installer.ini names $TEST_VERSION" "grep -q '^Version = $TEST_VERSION' '$PLUGIN_DATA/installer.ini'"
check "BepInEx loaded $TEST_VERSION" "grep -q 'Dorfgemeinschaft $TEST_VERSION loaded' '$GAME/BepInEx/LogOutput.log'"
check "the package was fetched from the test server" "grep -q 'GET /Dorfgemeinschaft-$TEST_VERSION.zip HTTP/1.1\" 200' '$WORK/server.log'"
check "no shortcuts were created (installed without)" "grep -q '^Shortcuts = false' '$PLUGIN_DATA/installer.ini'"
check "the menu was photographed before and after" "[ -s '$PLUGIN_DATA/update-selftest-result-update.png' ] && [ -s '$PLUGIN_DATA/update-selftest-result-current.png' ]"
check "the player's profile is unchanged" "[ \"\$(profile_fingerprint)\" = '$profile_before' ]"
[ "$failed" -eq 0 ] || die "update test failed"
echo
echo "Update test OK: $VERSION -> $TEST_VERSION through the mod's own button."

# Shared settings for the tool scripts. Source, do not execute.
set -euo pipefail

GAME="${GAME:-/mnt/c/Program Files (x86)/Steam/steamapps/common/Dorfromantik}"
SAVES="${SAVES:-/mnt/c/Users/$(cd /mnt/c && cmd.exe /c 'echo %USERNAME%' 2>/dev/null | tr -d '\r')/AppData/LocalLow/Toukana Interactive/Dorfromantik}"

# Files BepInEx adds to the game root (everything else lives in BepInEx/).
BEPINEX_ROOT_FILES=(winhttp.dll doorstop_config.ini .doorstop_version changelog.txt)

die() { echo "error: $*" >&2; exit 1; }

require_game() {
  [ -f "$GAME/Dorfromantik.exe" ] || die "Dorfromantik not found at '$GAME' (set GAME=...)"
}

# The process list is read completely before searching it: with pipefail, a grep that stops at
# the first match would make tasklist fail and a running game look stopped.
game_running() {
  local list
  list="$(cd /mnt/c && tasklist.exe 2>/dev/null)" || true
  grep -qi '^Dorfromantik.exe' <<<"$list"
}

require_game_stopped() {
  if game_running; then
    die "Dorfromantik is running - close it first"
  fi
  return 0
}

# Unstripped .NET core libraries for the game's Unity version (see tools/fetch-corlibs.sh).
UNITY_VERSION=2021.3.45f2
UNITY_HASH=88f88f591b2e
CORLIB_CACHE="${XDG_CACHE_HOME:-$HOME/.cache}/dorfgemeinschaft/corlibs/${UNITY_VERSION}-win32"
CORLIB_MANIFEST="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/corlibs-${UNITY_VERSION}-win32.sha256"

corlibs_ok() {
  [ -d "$CORLIB_CACHE" ] && (cd "$CORLIB_CACHE" && sha256sum -c --quiet "$CORLIB_MANIFEST" >/dev/null 2>&1)
}

# --- unattended runs (autopilot, probes) -------------------------------------------------------

PLUGIN_CONFIG="$GAME/BepInEx/config/dorfgemeinschaft.cfg"
PLUGIN_DATA="$GAME/BepInEx/Dorfgemeinschaft"

# set_option <section> <key> <value>: sets a value in the plugin's BepInEx config (CRLF file).
# Only the key inside that section is changed (several sections have a key "Enabled"). A key the
# file does not have yet is appended under its section header; BepInEx merges that.
set_option() {
  [ -f "$PLUGIN_CONFIG" ] || die "$PLUGIN_CONFIG missing - start the game once with the plugin installed"
  if awk -v section="[$1]" -v key="$2" '
      { line = $0; sub(/\r$/, "", line) }
      line ~ /^\[/ { inside = (line == section) }
      inside && line ~ ("^" key " *=") { found = 1 }
      END { exit !found }' "$PLUGIN_CONFIG"; then
    awk -v section="[$1]" -v key="$2" -v value="$3" '
      { line = $0; sub(/\r$/, "", line) }
      line ~ /^\[/ { inside = (line == section) }
      inside && line ~ ("^" key " *=") { printf "%s = %s\r\n", key, value; next }
      { print }' "$PLUGIN_CONFIG" > "$PLUGIN_CONFIG.tmp" && cat "$PLUGIN_CONFIG.tmp" > "$PLUGIN_CONFIG" && rm -f "$PLUGIN_CONFIG.tmp"
  else
    printf '\r\n[%s]\r\n\r\n%s = %s\r\n' "$1" "$2" "$3" >> "$PLUGIN_CONFIG"
  fi
}

# get_option <section> <key>: prints a value of the plugin's BepInEx config; empty if it is not set.
get_option() {
  [ -f "$PLUGIN_CONFIG" ] || return 0
  awk -v section="[$1]" -v key="$2" '
    { line = $0; sub(/\r$/, "", line) }
    line ~ /^\[/ { inside = (line == section) }
    inside && line ~ ("^" key " *=") { sub("^" key " *= *", "", line); print line; exit }' "$PLUGIN_CONFIG"
}

# use_ui_language: applies UI_LANGUAGE (Auto, English or German), if given, to the mod's texts for
# this run; restore_ui_language puts the player's own setting back (call it from the EXIT trap).
ui_language_before=""
use_ui_language() {
  [ -n "${UI_LANGUAGE:-}" ] || return 0
  [[ "$UI_LANGUAGE" =~ ^(Auto|English|German)$ ]] || die "UI_LANGUAGE must be Auto, English or German"
  ui_language_before="$(get_option Interface Language)"
  ui_language_before="${ui_language_before:-Auto}"
  set_option Interface Language "$UI_LANGUAGE"
  echo "Mod texts in: $UI_LANGUAGE"
}
restore_ui_language() {
  [ -n "$ui_language_before" ] || return 0
  set_option Interface Language "$ui_language_before"
  ui_language_before=""
}

# save_screen_settings: remembers the game's window size and mode (Unity keeps them in the registry
# and writes back whatever the last instance used, e.g. a small test window); restore_screen_settings
# puts the player's values back (call it from the EXIT trap). Both are safe to call more than once.
GAME_REG='HKCU\Software\Toukana Interactive\Dorfromantik'
screen_settings=""
save_screen_settings() {
  [ -z "$screen_settings" ] || return 0
  screen_settings="$( (cd /mnt/c && reg.exe query "$GAME_REG" 2>/dev/null) | tr -d '\r' \
    | grep -E '^ +(Screenmanager |UnitySelectMonitor_)' || true)"
}
restore_screen_settings() {
  local line name type data
  [ -n "$screen_settings" ] || return 0
  while IFS= read -r line; do
    [[ "$line" =~ ^\ +(.+)\ {4}(REG_[A-Z_]+)\ {4}(.*)$ ]] || continue
    name="${BASH_REMATCH[1]}" type="${BASH_REMATCH[2]}" data="${BASH_REMATCH[3]}"
    (cd /mnt/c && reg.exe add "$GAME_REG" /v "$name" /t "$type" /d "$data" /f </dev/null >/dev/null) \
      || echo "warning: could not restore the game setting '$name'" >&2
  done <<<"$screen_settings"
  screen_settings=""
}

# run_unattended <result file> <timeout seconds>: starts the game through Steam, waits for the
# plugin's result file, prints it and waits for the game to close. Returns 0 if the result is OK.
run_unattended() {
  local result="$1" timeout="$2" waited=0 profile_before
  prune_sandbox
  profile_before="$(profile_fingerprint)"
  rm -f "$result"
  (cd /mnt/c && powershell.exe -NoProfile -Command "Start-Process 'steam://rungameid/1455840'")
  until [ -f "$result" ]; do
    sleep 3; waited=$((waited + 3))
    [ "$waited" -lt "$timeout" ] || die "no result after ${timeout}s - see $GAME/BepInEx/LogOutput.log"
  done
  tr -d '\r' < "$result"
  for _ in $(seq 1 20); do
    game_running || break
    sleep 2
  done
  if [ "$(profile_fingerprint)" != "$profile_before" ]; then
    echo "player profile: CHANGED - the sandbox leaked into the player's own saves or settings"
    return 1
  fi
  echo "player profile: unchanged (save folder and settings)."
  head -1 "$result" | grep -q '^OK'
}

# profile_fingerprint: one checksum over the player's own profile - every file in the save folder
# and the game's settings in the registry. Left out is what the engine or Steam rewrite on every
# start (logs, window size and position, session counters, Steam Cloud bookkeeping).
profile_fingerprint() {
  {
    (cd "$SAVES" && find . -type f ! -name 'Player*.log' ! -name 'steam_autocloud.vdf' -print0 | sort -z | xargs -0 -r sha256sum)
    (cd /mnt/c && reg.exe query 'HKCU\Software\Toukana Interactive\Dorfromantik' /s 2>/dev/null) | tr -d '\r' \
      | grep -Ev '^ *(Screenmanager |UnitySelectMonitor_|unity\.player_session)'
  } | sha256sum | cut -c1-16
}

# prune_sandbox: removes old sandbox profiles of automated runs (run-<date>-<time>[-name]), keeping
# the newest 20 and anything younger than a day. The manual sandbox profile is never touched.
prune_sandbox() {
  local dir="$PLUGIN_DATA/sandbox" name
  [ -d "$dir" ] || return 0
  find "$dir" -mindepth 1 -maxdepth 1 -type d -regextype posix-extended \
      -regex '.*/run-[0-9]{8}-[0-9]{6}(-[A-Za-z0-9_-]+)?' -printf '%T@ %f\n' \
    | sort -rn | tail -n +21 | while read -r _ name; do
      if [ -n "$(find "$dir/$name" -maxdepth 0 -mtime +0)" ]; then rm -rf -- "${dir:?}/$name"; fi
    done
}

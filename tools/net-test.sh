#!/usr/bin/env bash
# Plays a network game between several game instances on this machine, without any input, and
# checks that all of them ended with the same game - also when something goes wrong on purpose.
#
#   tools/net-test.sh [seed] [moves] [players] [scenario]
#       defaults: seed 12345, 30 placements (0 = until game over), 2 players (2 to 4), scenario normal
#
#   Scenarios (FAULT_AT, default 6, is the placement at which the fault happens):
#     normal      everyone plays to the end
#     leave       client1 leaves the game on purpose; the others play on
#     rejoin      client1 is killed, started again, joins the running game and catches up
#     host-crash  the host is killed; every client must notice and end by itself
#     desync      client1 reports a wrong state once; it must rebuild the game and play on
#
# UI_LANGUAGE=German (or English, Auto) shows the mod's texts in that language for this run.
# WINDOW=1920x1200 sets the size of each instance's window (default 960x540; the player's own
# window settings are put back afterwards).
#
# Groups: each instance keeps its groups in $PLUGIN_DATA/test-groups/<name>/, emptied before the run
# unless KEEP_GROUPS=1. NAMES="anna ben carl" plays with these instance names instead of host,
# client1, ... (the first one hosts; scenario normal only); GROUP=auto|new|latest|founded says which group
# the host plays with (default auto: the suggested one, continuing its open game).
#
# The instances are started directly (not through Steam), so they run without Steam, in the
# sandbox, each on its own empty profile. They talk over TCP on 127.0.0.1 only. Each instance
# also saves one picture of its screen next to its result file.
source "$(dirname "$0")/common.sh"

seed="${1:-12345}"; moves="${2:-30}"; players="${3:-2}"; scenario="${4:-normal}"
port="${PORT:-47800}"; timeout="${TIMEOUT_SECONDS:-600}"; fault_at="${FAULT_AT:-6}"
[[ "$seed" =~ ^-?[0-9]+$ && "$moves" =~ ^[0-9]+$ && "$port" =~ ^[0-9]+$ && "$fault_at" =~ ^[1-9][0-9]*$ ]] \
  || die "seed, moves, port and FAULT_AT must be numbers"
[[ "$players" =~ ^[2-4]$ ]] || die "players must be 2, 3 or 4"
[[ "$scenario" =~ ^(normal|leave|rejoin|host-crash|desync)$ ]] || die "unknown scenario '$scenario'"
group="${GROUP:-auto}"
[[ "$group" =~ ^(auto|new|latest|founded)$ ]] || die "GROUP must be auto, new, latest or founded"
if [ "$moves" -gt 0 ] && [ "$moves" -le "$fault_at" ] && [ "$scenario" != normal ]; then
  die "moves ($moves) must be larger than FAULT_AT ($fault_at)"
fi
# The others play on while client1 restarts (about 20 seconds): the game must last long enough.
if [ "$scenario" = rejoin ] && [ "$moves" -gt 0 ] && [ "$moves" -lt $((fault_at + 40)) ]; then
  die "rejoin needs moves 0 (until game over) or at least $((fault_at + 40))"
fi

require_game
require_game_stopped
prune_sandbox
profile_before="$(profile_fingerprint)"
[ -f "$GAME/BepInEx/plugins/Dorfgemeinschaft/Dorfgemeinschaft.dll" ] || die "plugin not installed - build with -p:Deploy=true"

win_game="$(wslpath -w "$GAME")"
window_size="${WINDOW:-960x540}"
[[ "$window_size" =~ ^([0-9]{3,4})x([0-9]{3,4})$ ]] || die "WINDOW must look like 1920x1200"
window="'-screen-fullscreen','0','-screen-width','${BASH_REMATCH[1]}','-screen-height','${BASH_REMATCH[2]}'"
if [ -n "${NAMES:-}" ]; then
  read -r -a names <<<"$NAMES"
  [ "${#names[@]}" -eq "$players" ] || die "NAMES must name $players instances"
  [ "$scenario" = normal ] || die "NAMES works with scenario normal only"
  for name in "${names[@]}"; do [[ "$name" =~ ^[a-z0-9-]{1,16}$ ]] || die "instance name '$name' must be 1 to 16 of a-z, 0-9, '-'"; done
else
  names=(host)
  for i in $(seq 1 $((players - 1))); do names+=("client$i"); done
fi
host_name="${names[0]}"
if [ "${KEEP_GROUPS:-0}" != 1 ]; then
  for name in "${names[@]}"; do rm -rf "${PLUGIN_DATA:?}/test-groups/$name"; done
fi
declare -A pid_of=()
started="$(mktemp)"
trap 'stop_instances; rm -f "$started"; restore_ui_language; restore_screen_settings' EXIT
use_ui_language
save_screen_settings
trap 'exit 130' INT TERM

# start_instance <name> <mod options as a PowerShell list>: prints the Windows process id.
start_instance() {
  (cd /mnt/c && powershell.exe -NoProfile -Command \
    "(Start-Process -FilePath '$win_game\\Dorfromantik.exe' -WorkingDirectory '$win_game' -PassThru -ArgumentList $window,'-dorf-name','$1','-dorf-port','$port','-dorf-bot',$2).Id") | tr -d '\r'
}

running() {
  local list
  list="$(cd /mnt/c && tasklist.exe /FI "PID eq $1" /FI "IMAGENAME eq Dorfromantik.exe" /NH 2>/dev/null)" || true
  grep -q "Dorfromantik.exe" <<<"$list"
}

# Only ever looks at and stops the instances this script started.
instances_running() {
  local name
  for name in "${!pid_of[@]}"; do running "${pid_of[$name]}" && return 0; done
  return 1
}

kill_instance() { (cd /mnt/c && taskkill.exe /PID "${pid_of[$1]}" /F >/dev/null 2>&1) || true; unset "pid_of[$1]"; }

stop_instances() { local name; for name in "${!pid_of[@]}"; do kill_instance "$name"; done; }

result_of() { echo "$PLUGIN_DATA/net-result-$1.txt"; }
field() { sed -n "s/^$2: //p" "$(result_of "$1")" | tr -d '\r'; }
for name in "${names[@]}"; do rm -f "$(result_of "$name")" "$PLUGIN_DATA/net-result-$name.png"; done

# The sandbox profile of an instance appears as soon as its plugin has loaded.
plugin_loaded() { [ -n "$(find "$PLUGIN_DATA/sandbox" -maxdepth 1 -name "run-*-$1" -newer "$started" 2>/dev/null)" ]; }

# launch <name> <options>: starts one instance and waits until its plugin runs. One after the
# other: instances starting at the same moment collide on BepInEx's own configuration file, and
# the loser then runs without any plugin.
launch() {
  local waited=0
  touch "$started"
  pid_of[$1]="$(start_instance "$1" "$2")"
  until plugin_loaded "$1"; do
    sleep 1; waited=$((waited + 1))
    [ "$waited" -lt 90 ] || die "instance '$1' did not load the plugin - see $GAME/BepInEx/LogOutput.log* and preloader_*.log"
  done
}

# Placements on the host's board so far, from its recording (the first line is the starting tile).
host_placements() {
  local rec
  rec="$(find "$PLUGIN_DATA/recordings" -maxdepth 1 -name "*-$host_name.dfrec" -newer "$host_marker" 2>/dev/null | sort | tail -1)"
  [ -n "$rec" ] || { echo 0; return; }
  echo $(( $(grep -c '^P ' "$rec" || true) - 1 ))
}

wait_for_placements() {
  local waited=0
  until [ "$(host_placements)" -ge "$1" ]; do
    sleep 1; waited=$((waited + 1))
    [ "$waited" -lt "$timeout" ] || die "the game did not reach $1 placements"
  done
}

echo "Starting ${names[*]} (seed $seed, $moves placements, port $port, scenario $scenario) ..."
host_marker="$(mktemp)"
for name in "${names[@]}"; do
  if [ "$name" = "$host_name" ]; then
    options="'-dorf-net','host','-dorf-players','$players','-dorf-seed','$seed','-dorf-moves','$moves','-dorf-group','$group'"
  else
    options="'-dorf-net','client'"
    if [ "$name" = client1 ] && [ "$scenario" = leave ]; then options+=",'-dorf-fault','leave@$fault_at'"; fi
    if [ "$name" = client1 ] && [ "$scenario" = desync ]; then options+=",'-dorf-fault','desync@$fault_at'"; fi
  fi
  launch "$name" "$options"
done

# The faults the script itself causes.
expected=("${names[@]}")
case "$scenario" in
  rejoin)
    wait_for_placements "$fault_at"
    echo "Killing client1 after $(host_placements) placements, then starting it again ..."
    kill_instance client1
    wait_for_placements $((fault_at + 2))
    launch client1 "'-dorf-net','client'"
    ;;
  host-crash)
    wait_for_placements "$fault_at"
    echo "Killing the host after $(host_placements) placements ..."
    kill_instance host
    expected=("${names[@]:1}")
    ;;
esac

all_results() { local name; for name in "${expected[@]}"; do [ -f "$(result_of "$name")" ] || return 1; done; }
waited=0
until all_results; do
  sleep 3; waited=$((waited + 3))
  [ "$waited" -lt "$timeout" ] || die "no result after ${timeout}s - see $GAME/BepInEx/LogOutput.log*"
done
for _ in $(seq 1 20); do instances_running || break; sleep 2; done

status=0
check() { if eval "$2"; then echo "  ok: $1"; else echo "  FAILED: $1"; status=1; fi; }
ok() { head -1 "$(result_of "$1")" | grep -q '^OK'; }

for name in "${expected[@]}"; do
  echo "--- $name"
  tr -d '\r' < "$(result_of "$name")"
done

recording() { echo "$PLUGIN_DATA/recordings/$(field "$1" recording)"; }
same_as_host() { local a b; a="$(recording "$host_name")"; b="$(recording "$1")"; [ -f "$a" ] && [ -f "$b" ] && [ "$a" != "$b" ] && cmp -s "$a" "$b"; }
prefix_of_host() { local b; b="$(recording "$1")"; [ -f "$b" ] && cmp -s "$b" <(head -n "$(wc -l < "$b")" "$(recording "$host_name")"); }
# Every player keeps the same copy of the group: same progress, same open game.
same_group_as_host() {
  [ "$(field "$1" group)" = "$(field "$host_name" group)" ] && [ "$(field "$1" group-progress)" = "$(field "$host_name" group-progress)" ] \
    && [ "$(field "$1" group-title)" = "$(field "$host_name" group-title)" ] \
    && [ "$(field "$1" group-open-game)" = "$(field "$host_name" group-open-game)" ] && [ "$(field "$1" group)" != - ]
}

# The statistics at the end: the host's count of tiles and points per player ("anna 6 120, ben 6 90").
same_tally_as_host() { [ "$(field "$1" tally)" = "$(field "$host_name" tally)" ] && [ "$(field "$1" tally)" != - ]; }
# Every placement counts for its player, so the tiles add up to the placements and the points to the
# score; a continued game's saved part may have been placed by players the test does not know.
tally_adds_up() {
  local tally tiles=0 points=0 entry rest
  [ "$(field "$host_name" restored)" = 0 ] || return 0
  tally="$(field "$host_name" tally)"
  [ "$tally" != - ] || return 1
  while IFS= read -r entry; do
    rest="${entry##* }"; points=$((points + rest))
    entry="${entry% *}"; tiles=$((tiles + ${entry##* }))
  done < <(sed 's/, /\n/g' <<<"$tally")
  [ "$tiles" = "$(field "$host_name" placements)" ] \
    && [ "game over after $tiles placements, score $points" = "$(field "$host_name" message)" ]
}

echo "--- checks ($scenario)"
case "$scenario" in
  normal)
    for name in "${names[@]}"; do check "$name finished the game" "ok $name"; done
    check "no desync reported" '[ "$(field "$host_name" desync-reports)" = 0 ]'
    check "everyone stayed" '[ "$(field "$host_name" players)" = "$players at the start, $players at the end" ]'
    for name in "${names[@]:1}"; do check "$name has the host's board" "same_as_host $name"; done
    for name in "${names[@]:1}"; do check "$name saved the host's group" "same_group_as_host $name"; done
    check "the statistics add up to the game" tally_adds_up
    for name in "${names[@]:1}"; do check "$name got the host's statistics" "same_tally_as_host $name"; done
    if [ "$group" = founded ]; then
      check "the founded group kept its name" '[ "$(field "$host_name" group-title)" = "Wiesen & Wälder ‹b>" ]'
    fi
    for name in "${names[@]}"; do
      check "$name saw where the others held their tiles" '[ "$(field '"$name"' previews-shown)" -gt 0 ]'
      check "$name saw where the others pointed" '[ "$(field '"$name"' pointers-shown)" -gt 0 ]'
      check "$name saw the others' pings" '[ "$(field '"$name"' beacons-shown)" -gt 0 ]'
      # In a very short game the others' tiles may all lie in the middle of the view: one player is enough there.
      if [ "$moves" -eq 0 ] || [ "$moves" -ge 8 ]; then
        check "$name moved the view to another player" '[ "$(field '"$name"' focus-moves)" -gt 0 ]'
      fi
    done
    if [ "$moves" -gt 0 ] && [ "$moves" -lt 8 ]; then
      focus_total=0
      for name in "${names[@]}"; do focus_total=$((focus_total + $(field "$name" focus-moves))); done
      check "someone moved the view to another player" '[ "$focus_total" -gt 0 ]'
    fi
    ;;
  leave)
    for name in "${names[@]}"; do check "$name finished or left as planned" "ok $name"; done
    check "client1 left on purpose" '[ "$(field client1 message)" = "left the game" ]'
    check "the host noticed" '[ "$(field host players)" = "$players at the start, $((players - 1)) at the end" ]'
    check "client1's board is the beginning of the host's" "prefix_of_host client1"
    for name in "${names[@]:2}"; do check "$name has the host's board" "same_as_host $name"; done
    ;;
  rejoin)
    for name in "${names[@]}"; do check "$name finished the game" "ok $name"; done
    check "client1 caught up once" '[ "$(field host catch-ups)" = 1 ]'
    check "everyone is back at the end" '[ "$(field host players)" = "$players at the start, $players at the end" ]'
    check "no desync reported" '[ "$(field host desync-reports)" = 0 ]'
    for name in "${names[@]:1}"; do check "$name has the host's board" "same_as_host $name"; done
    for name in "${names[@]:1}"; do check "$name saved the host's group" "same_group_as_host $name"; done
    ;;
  host-crash)
    for name in "${names[@]:1}"; do
      check "$name noticed the lost host" '[ "$(field '"$name"' message)" = "connection to the host lost" ]'
    done
    ;;
  desync)
    for name in "${names[@]}"; do check "$name finished the game" "ok $name"; done
    check "the fault happened" '[ "$(field client1 fault)" = "desync@$fault_at" ]'
    check "the host saw one desync and one catch-up" '[ "$(field host desync-reports)" = 1 ] && [ "$(field host catch-ups)" = 1 ]'
    check "client1 rebuilt its game once" '[ "$(field client1 catch-ups)" = 1 ]'
    check "everyone stayed" '[ "$(field host players)" = "$players at the start, $players at the end" ]'
    for name in "${names[@]:1}"; do check "$name has the host's board" "same_as_host $name"; done
    for name in "${names[@]:1}"; do check "$name saved the host's group" "same_group_as_host $name"; done
    ;;
esac

# Network games run on empty sandbox profiles; the player's own must be exactly as before.
check "player profile unchanged (save folder and settings)" '[ "$(profile_fingerprint)" = "$profile_before" ]'
rm -f "$host_marker"

[ "$status" -eq 0 ] && echo "NET TEST OK" || echo "NET TEST FAILED"
exit "$status"

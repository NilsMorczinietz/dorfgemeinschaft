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
#     remove      the host removes client1 from the save game; it is sent away and turned away when it comes back
#     late        the host begins alone; the others join the running game after FAULT_AT placements on new seats
# (With NAMES, the second name takes the part of client1.)
#
# UI_LANGUAGE=German (or English, Auto) shows the mod's texts in that language for this run.
# WINDOW=1920x1200 sets the size of each instance's window (default 960x540; the player's own
# window settings are put back afterwards).
#
# Groups: each instance keeps its groups in $PLUGIN_DATA/test-groups/<name>/, emptied before the run
# unless KEEP_GROUPS=1. NAMES="anna ben carl" plays with these instance names instead of host,
# client1, ... (the first one hosts, the second has the faults of the scenarios). GROUP=auto|new|
# latest|founded says which group the host plays with (default auto: the suggested one, continuing
# its open game). UNLOCKS=next-game begins a new group game under the rule of games begun before
# 0.3.0 (unlocks count from the group's next game on; default at-once); a continued game keeps the
# rule it was begun with. MODE=classic|quick|hard|custom|custom:<12 levels 1-9> is how the host's new
# game is played (default: as the group played last), with :201=0 behind it without hearts, with :202=0 the stack is
# shown instead of hidden; a continued game keeps its own.
# HEART_STEPS=50 sets the host's group at least that far on the path to its hearts (5, 15, 30: a red one each, 50: the
# golden one); the bots then put hearts on some of their tiles.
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
# Windows can block whole port ranges without any program listening (seen after a network change with WSL's mirrored
# networking); the host would then wait for nobody. Checked once, before any instance starts.
(cd /mnt/c && powershell.exe -NoProfile -Command "try { \$l = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Loopback, $port); \$l.Start(); \$l.Stop(); exit 0 } catch { exit 1 }") >/dev/null 2>&1 \
  || die "port $port on 127.0.0.1 cannot be opened (blocked by Windows?); choose another one with PORT=..."
[[ "$scenario" =~ ^(normal|leave|rejoin|host-crash|desync|remove|late)$ ]] || die "unknown scenario '$scenario'"
group="${GROUP:-auto}"
[[ "$group" =~ ^(auto|new|latest|founded)$ ]] || die "GROUP must be auto, new, latest or founded"
unlocks="${UNLOCKS:-at-once}"
[[ "$unlocks" =~ ^(at-once|next-game)$ ]] || die "UNLOCKS must be at-once or next-game"
mode="${MODE:-}"
[[ -z "$mode" || "$mode" =~ ^(classic|quick|hard|custom|custom:[1-9]{12})(:201=0)?(:202=0)?$ ]] \
  || die "MODE must be classic, quick, hard, custom or custom:<12 levels 1-9>, with :201=0 for no hearts, :202=0 for an open stack"
heart_steps="${HEART_STEPS:-}"
[[ "$heart_steps" =~ ^[0-9]{0,5}$ ]] || die "HEART_STEPS must be a number up to 99999"
if [ "$moves" -gt 0 ] && [ "$moves" -le "$fault_at" ] && [ "$scenario" != normal ]; then
  die "moves ($moves) must be larger than FAULT_AT ($fault_at)"
fi
# The others play on while client1 restarts (about 20 seconds): the game must last long enough.
if [ "$scenario" = rejoin ] && [ "$moves" -gt 0 ] && [ "$moves" -lt $((fault_at + 40)) ]; then
  die "rejoin needs moves 0 (until game over) or at least $((fault_at + 40))"
fi
# The removed player starts again (and the late ones join) and must find the game still running.
if [[ "$scenario" =~ ^(remove|late)$ ]] && [ "$moves" -gt 0 ] && [ "$moves" -lt $((fault_at + 40)) ]; then
  die "$scenario needs moves 0 (until game over) or at least $((fault_at + 40))"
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
  for name in "${names[@]}"; do [[ "$name" =~ ^[a-z0-9-]{1,16}$ ]] || die "instance name '$name' must be 1 to 16 of a-z, 0-9, '-'"; done
else
  names=(host)
  for i in $(seq 1 $((players - 1))); do names+=("client$i"); done
fi
host_name="${names[0]}"
# The instance the scenarios' faults happen to (client1 unless NAMES says otherwise).
faulty="${names[1]}"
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
for name in "${names[@]}"; do rm -f "$(result_of "$name")" "$PLUGIN_DATA/net-result-$name.png" "$PLUGIN_DATA/net-result-$name-rules.png" "$PLUGIN_DATA/net-result-$name-heart.png"; done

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
    # The host starts when everyone is there, or alone in the scenario late.
    options="'-dorf-net','host','-dorf-players','$([ "$scenario" = late ] && echo 1 || echo "$players")','-dorf-seed','$seed','-dorf-moves','$moves','-dorf-group','$group','-dorf-unlocks','$unlocks'"
    if [ -n "$mode" ]; then options+=",'-dorf-mode','$mode'"; fi
    if [ -n "$heart_steps" ]; then options+=",'-dorf-heart-steps','$heart_steps'"; fi
    if [ "$scenario" = remove ]; then options+=",'-dorf-fault','remove@$fault_at'"; fi
  else
    options="'-dorf-net','client'"
    if [ "$name" = "$faulty" ] && [ "$scenario" = leave ]; then options+=",'-dorf-fault','leave@$fault_at'"; fi
    if [ "$name" = "$faulty" ] && [ "$scenario" = desync ]; then options+=",'-dorf-fault','desync@$fault_at'"; fi
  fi
  if [ "$scenario" = late ] && [ "$name" != "$host_name" ]; then continue; fi
  launch "$name" "$options"
done
if [ "$scenario" = late ]; then
  wait_for_placements "$fault_at"
  echo "The host has placed $(host_placements) tiles alone; the others join ..."
  for name in "${names[@]:1}"; do launch "$name" "'-dorf-net','client'"; done
fi

# The faults the script itself causes.
expected=("${names[@]}")
case "$scenario" in
  rejoin)
    wait_for_placements "$fault_at"
    echo "Killing $faulty after $(host_placements) placements, then starting it again ..."
    kill_instance "$faulty"
    wait_for_placements $((fault_at + 2))
    launch "$faulty" "'-dorf-net','client'"
    ;;
  remove)
    # The host removes the second player; once its game has ended, it tries to sit down again.
    waited=0
    until [ -f "$(result_of "$faulty")" ]; do
      sleep 2; waited=$((waited + 2))
      [ "$waited" -lt "$timeout" ] || die "$faulty was not sent away"
    done
    for _ in $(seq 1 20); do running "${pid_of[$faulty]}" || break; sleep 2; done
    mv "$(result_of "$faulty")" "$PLUGIN_DATA/net-result-$faulty-removed.txt"
    echo "$faulty was sent away after $(host_placements) placements; it tries to join again ..."
    launch "$faulty" "'-dorf-net','client'"
    ;;
  host-crash)
    wait_for_placements "$fault_at"
    echo "Killing the host after $(host_placements) placements ..."
    kill_instance "$host_name"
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
    && [ "$(field "$1" group-open-game)" = "$(field "$host_name" group-open-game)" ] && [ "$(field "$1" group)" != - ] \
    && [ "$(field "$1" group-heart-steps)" = "$(field "$host_name" group-heart-steps)" ] \
    && [ "$(field "$1" group-history)" = "$(field "$host_name" group-history)" ] \
    && [ "$(field "$1" group-history-last)" = "$(field "$host_name" group-history-last)" ]
}

# Every player played the game in the host's mode with the host's rules.
same_settings_as_host() { [ "$(field "$1" game-settings)" = "$(field "$host_name" game-settings)" ] && [ "$(field "$1" game-settings)" != - ]; }
# The mode asked for, as the result file writes it ("quick", "custom 955413155446", "classic 202=0"; plain "custom": any levels).
settings_as_asked() {
  local shown; shown="$(field "$host_name" game-settings)"
  case "$mode" in
    custom|custom:20*) [[ "$shown" =~ ^custom\ [1-9]{12}(.*)$ ]] && [ "custom${BASH_REMATCH[1]}" = "${mode//:/ }" ] ;;
    *) [ "$shown" = "${mode//:/ }" ] ;;
  esac
}

# What the game unlocked: under the same rule, at once (the same rewards in the same order) or for the
# next game, on every computer alike; a player who caught up or rebuilt the game unlocked it again.
same_unlocks_as_host() {
  local key
  [ "$(field "$1" unlock-timing)" != - ] || return 1
  for key in unlock-timing unlocks-in-game unlocks-for-next-game; do
    [ "$(field "$1" "$key")" = "$(field "$host_name" "$key")" ] || return 1
  done
}

# The statistics at the end: the host's count of tiles and points per player ("anna 6 120, ben 6 90").
same_tally_as_host() { [ "$(field "$1" tally)" = "$(field "$host_name" tally)" ] && [ "$(field "$1" tally)" != - ]; }
# The same hearts on the same tiles with the same worth, each with its wooden block on the board.
same_hearts_as_host() {
  local shown placed
  shown="$(field "$1" hearts)"
  [ -n "$shown" ] && [ "$shown" = "$(field "$host_name" hearts)" ] || return 1
  placed="$( (grep -oE '(red|gold) at ' <<<"$shown" || true) | wc -l)"
  [ "$(field "$1" heart-blocks)" = "$placed" ]
}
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
    # The host ended the game for everyone with tiles left: nobody can play on alone on the board left over
    # (after a real game over there is no tile left to try).
    for name in "${names[@]}"; do
      check "$name cannot play on alone after the end" '[[ "$(field '"$name"' left-over-lock)" =~ ^(ok|game\ over)$ ]]'
    done
    check "no desync reported" '[ "$(field "$host_name" desync-reports)" = 0 ]'
    check "everyone stayed" '[ "$(field "$host_name" players)" = "$players at the start, $players at the end" ]'
    for name in "${names[@]:1}"; do check "$name has the host's board" "same_as_host $name"; done
    for name in "${names[@]}"; do
      check "$name shows every tile turned as it lies" '[ "$(field '"$name"' tiles-shown-turned-wrong)" = 0 ]'
    done
    for name in "${names[@]:1}"; do check "$name saved the host's group" "same_group_as_host $name"; done
    for name in "${names[@]:1}"; do check "$name unlocked what the host unlocked" "same_unlocks_as_host $name"; done
    if [ "$(field "$host_name" restored)" = 0 ]; then
      check "a new game unlocks under the rule asked for ($unlocks)" '[ "$(field "$host_name" unlock-timing)" = "$unlocks" ]'
      if [ -n "$mode" ]; then check "a new game is played as asked ($mode)" settings_as_asked; fi
    fi
    for name in "${names[@]:1}"; do check "$name played in the host's mode" "same_settings_as_host $name"; done
    check "the statistics add up to the game" tally_adds_up
    for name in "${names[@]:1}"; do check "$name got the host's statistics" "same_tally_as_host $name"; done
    for name in "${names[@]}"; do check "$name has the hearts of the game on the board" "same_hearts_as_host $name"; done
    if [ "$group" = founded ]; then
      check "the founded group kept its name" '[ "$(field "$host_name" group-title)" = "Wiesen & Wälder ‹b>" ]'
    fi
    for name in "${names[@]}"; do
      check "$name saw where the others held their tiles" '[ "$(field '"$name"' previews-shown)" -gt 0 ]'
      check "$name saw where the others pointed" '[ "$(field '"$name"' pointers-shown)" -gt 0 ]'
      check "$name saw the others' pings" '[ "$(field '"$name"' beacons-shown)" -gt 0 ]'
      # In a very short game the others' tiles may all lie in the middle of the view: one player is enough there.
      if [ "$moves" -eq 0 ] || [ "$moves" -ge 8 ]; then
        check "$name opened and closed the rules" '[ "$(field '"$name"' scoring-card)" = ok ]'
        check "$name moved the view to another player" '[ "$(field '"$name"' focus-moves)" -gt 0 ]'
        check "$name stopped showing a tile the player on turn no longer held" '[ "$(field '"$name"' previews-hidden)" -gt 0 ]'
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
    check "$faulty left on purpose" '[ "$(field "$faulty" message)" = "left the game" ]'
    check "the host noticed" '[ "$(field "$host_name" players)" = "$players at the start, $((players - 1)) at the end" ]'
    check "$faulty's board is the beginning of the host's" "prefix_of_host $faulty"
    for name in "${names[@]:2}"; do check "$name has the host's board" "same_as_host $name"; done
    ;;
  rejoin)
    for name in "${names[@]}"; do check "$name finished the game" "ok $name"; done
    check "$faulty caught up once" '[ "$(field "$host_name" catch-ups)" = 1 ]'
    for name in "${names[@]:1}"; do check "$name played in the host's mode" "same_settings_as_host $name"; done
    check "everyone is back at the end" '[ "$(field "$host_name" players)" = "$players at the start, $players at the end" ]'
    check "no desync reported" '[ "$(field "$host_name" desync-reports)" = 0 ]'
    for name in "${names[@]:1}"; do check "$name has the host's board" "same_as_host $name"; done
    for name in "${names[@]:1}"; do check "$name saved the host's group" "same_group_as_host $name"; done
    for name in "${names[@]:1}"; do check "$name unlocked what the host unlocked" "same_unlocks_as_host $name"; done
    for name in "${names[@]}"; do check "$name has the hearts of the game on the board" "same_hearts_as_host $name"; done
    ;;
  late)
    for name in "${names[@]}"; do check "$name finished the game" "ok $name"; done
    check "the host began alone, everyone was there at the end" '[ "$(field "$host_name" players)" = "1 at the start, $players at the end" ]'
    check "no desync reported" '[ "$(field "$host_name" desync-reports)" = 0 ]'
    for name in "${names[@]:1}"; do check "$name caught up and has the host's board" "same_as_host $name"; done
    for name in "${names[@]:1}"; do check "$name saved the host's save game, as a player of it" "same_group_as_host $name"; done
    check "everyone belongs to the save game" '[ "$(field "$host_name" group | sed "s/.*, //")" = "$players members" ]'
    check "the statistics add up to the game" tally_adds_up
    for name in "${names[@]}"; do check "$name has the hearts of the game on the board" "same_hearts_as_host $name"; done
    ;;
  remove)
    check "the host finished the game" "ok $host_name"
    check "$faulty was told it was removed" '[ "$(sed -n "s/^message: //p" "$PLUGIN_DATA/net-result-$faulty-removed.txt" | tr -d "\r")" = "removed from the save game by the host" ]'
    check "$faulty could not sit down again" '[ "$(field "$faulty" message)" = "removed from the save game by the host" ]'
    check "the host played on without $faulty" '[ "$(field "$host_name" players)" = "$players at the start, $((players - 1)) at the end" ]'
    check "the save game names $faulty as removed" '[ "$(field "$host_name" group-removed)" = "$faulty" ]'
    for name in "${names[@]:2}"; do
      check "$name finished the game" "ok $name"
      check "$name has the host's board" "same_as_host $name"
      check "$name saved the host's group, with the removal" "same_group_as_host $name && [ \"\$(field $name group-removed)\" = \"$faulty\" ]"
    done
    ;;
  host-crash)
    for name in "${names[@]:1}"; do
      check "$name noticed the lost host" '[ "$(field '"$name"' message)" = "connection to the host lost" ]'
    done
    ;;
  desync)
    for name in "${names[@]}"; do check "$name finished the game" "ok $name"; done
    check "the fault happened" '[ "$(field "$faulty" fault)" = "desync@$fault_at" ]'
    check "the host saw one desync and one catch-up" '[ "$(field "$host_name" desync-reports)" = 1 ] && [ "$(field "$host_name" catch-ups)" = 1 ]'
    check "$faulty rebuilt its game once" '[ "$(field "$faulty" catch-ups)" = 1 ]'
    for name in "${names[@]:1}"; do check "$name played in the host's mode" "same_settings_as_host $name"; done
    check "everyone stayed" '[ "$(field "$host_name" players)" = "$players at the start, $players at the end" ]'
    for name in "${names[@]:1}"; do check "$name has the host's board" "same_as_host $name"; done
    for name in "${names[@]:1}"; do check "$name saved the host's group" "same_group_as_host $name"; done
    for name in "${names[@]:1}"; do check "$name unlocked what the host unlocked" "same_unlocks_as_host $name"; done
    for name in "${names[@]}"; do check "$name has the hearts of the game on the board" "same_hearts_as_host $name"; done
    ;;
esac

# Network games run on empty sandbox profiles; the player's own must be exactly as before.
check "player profile unchanged (save folder and settings)" '[ "$(profile_fingerprint)" = "$profile_before" ]'
rm -f "$host_marker"

[ "$status" -eq 0 ] && echo "NET TEST OK" || echo "NET TEST FAILED"
exit "$status"

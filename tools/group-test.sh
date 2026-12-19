#!/usr/bin/env bash
# Plays four evenings of one group of friends with tools/net-test.sh and checks what the groups
# kept in between: progress shared, a paused game continued by other members, a newcomer taken in,
# the longer of two copies of an open game chosen, and a finished game never coming back.
#
#   tools/group-test.sh [seed]
#
#   1. anna hosts ben and carl, a new group, 8 tiles, then they stop.
#   2. carl hosts dora (ben is away): same group, the game is continued after 8 tiles, to 16.
#   3. anna hosts ben and dora: anna has only 8 tiles saved, dora 16; dora's copy is taken in,
#      the game continues after 16 tiles and is played to its end.
#   4. ben hosts carl: carl still has the game open (16 tiles), but it is finished: a new game.
#   5. carl hosts ben: they continue that game to its end.
#   6. carl hosts anna: a new game to its end; by now the group has placed more than 100 tiles,
#      which completes the first level of "Landscaper" during the game: its reward is noted.
#   7. anna hosts ben: the reward unlocked in evening 6 is part of this game, for both alike.
#
# Each instance keeps its groups in $PLUGIN_DATA/test-groups/<name>/ (emptied before evening 1).
source "$(dirname "$0")/common.sh"

seed="${1:-2101}"
[[ "$seed" =~ ^-?[0-9]+$ ]] || die "seed must be a number"
tools="$(dirname "$0")"
for name in anna ben carl dora; do rm -rf "${PLUGIN_DATA:?}/test-groups/$name"; done

field() { sed -n "s/^$2: //p" "$PLUGIN_DATA/net-result-$1.txt" | tr -d '\r'; }
status=0
check() { if eval "$2"; then echo "  ok: $1"; else echo "  FAILED: $1"; status=1; fi; }
evening() {
  local number="$1" names="$2" group="$3" moves="$4" players
  players="$(wc -w <<<"$names")"
  echo "=== evening $number: $names (group $group, $moves tiles)"
  KEEP_GROUPS=1 NAMES="$names" GROUP="$group" "$tools/net-test.sh" "$seed" "$moves" "$players" normal \
    || die "evening $number failed (see above)"
}

evening 1 "anna ben carl" new 8
group="$(field anna group | cut -d, -f1)"
echo "--- checks after evening 1"
for name in anna ben carl; do
  check "$name started a new group" '[ "$(field '"$name"' group-plan)" = newgroup ]'
  check "$name saved the open game (8 tiles)" '[ "$(field '"$name"' group-open-game)" = "8 placements" ]'
done

evening 2 "carl dora" latest 16
echo "--- checks after evening 2"
check "carl continued the group's game" '[ "$(field carl group-plan)" = continue ] && [ "$(field carl group | cut -d, -f1)" = "$group" ]'
check "the 8 saved tiles were placed again, none dropped" '[ "$(field carl restored)" = 8 ] && [ "$(field carl restore-skipped)" = 0 ]'
check "dora joined the group (4 members)" '[ "$(field dora group)" = "$group, 4 members" ]'
check "dora saved the continued game (16 tiles)" '[ "$(field dora group-open-game)" = "16 placements" ]'

evening 3 "anna ben dora" auto 0
echo "--- checks after evening 3"
check "anna took in dora's longer game and continued it" '[ "$(field anna group-plan)" = continue ] && [ "$(field anna restored)" = 16 ]'
check "nothing of it was dropped" '[ "$(field anna restore-skipped)" = 0 ]'
for name in anna ben dora; do
  check "$name closed the finished game" '[ "$(field '"$name"' group-open-game)" = none ] && [ "$(field '"$name"' group-games-finished)" = 1 ]'
done

evening 4 "ben carl" auto 6
echo "--- checks after evening 4"
check "the finished game did not come back: a new game" '[ "$(field ben group-plan)" = newgame ] && [ "$(field ben restored)" = 0 ]'
check "still the same group" '[ "$(field ben group | cut -d, -f1)" = "$group" ]'
check "carl now knows the game as finished" '[ "$(field carl group-games-finished)" = 1 ] && [ "$(field carl group-open-game)" = "6 placements" ]'
check "ben and carl have the same progress" '[ "$(field ben group-progress)" = "$(field carl group-progress)" ]'

evening 5 "carl ben" auto 0
echo "--- checks after evening 5"
check "carl continued the game of evening 4" '[ "$(field carl group-plan)" = continue ] && [ "$(field carl restored)" = 6 ]'
check "both closed it at its end" '[ "$(field carl group-games-finished)" = 2 ] && [ "$(field ben group-games-finished)" = 2 ]'

evening 6 "carl anna" auto 0
echo "--- checks after evening 6"
check "anna caught up with the group's progress" '[ "$(field anna group-progress)" = "$(field carl group-progress)" ]'
check "the group unlocked something during the game (for the next one)" \
  '[ "$(field carl unlocks-for-next-game)" -ge 1 ] && [ "$(field anna unlocks-for-next-game)" = "$(field carl unlocks-for-next-game)" ]'

evening 7 "anna ben" auto 4
echo "--- checks after evening 7"
unlocked="$(field anna group-unlocked | cut -d' ' -f1)"
check "the unlock is in this game, for both alike" '[ "${unlocked:-0}" -ge 1 ] && [ "$(field ben group-unlocked)" = "$(field anna group-unlocked)" ]'
echo "unlocked at the end: $(field anna group-unlocked)"

[ "$status" -eq 0 ] && echo "GROUP TEST OK" || echo "GROUP TEST FAILED"
exit "$status"

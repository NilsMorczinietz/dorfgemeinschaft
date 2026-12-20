#!/usr/bin/env bash
# Plays eight evenings of one group of friends with tools/net-test.sh and checks what the groups
# kept in between: progress shared, the save game opened only by its host, a paused game continued,
# a newcomer taken in, a finished game never coming back, and what a game unlocks taking effect at
# once, also when the game is built again or continued.
#
#   tools/group-test.sh [seed] [at-once|next-game] [classic|modes]
#
#   1. anna hosts ben and carl, a new group (anna's), 8 tiles, then they stop.
#   2. carl hosts dora with the most recent save game: anna's opens only at anna's table, so carl
#      gets a new group of his own; anna's open game stays as it was.
#   3. anna hosts ben and dora: the game is continued after 8 tiles and played to its end; dora
#      joins the group.
#   4. anna hosts carl: carl still has the game open (8 tiles), but it is finished: a new game, 6 tiles.
#   5. anna hosts ben: they continue that game to its end (ben was not there in evening 4).
#   6. anna hosts carl: a new game, 24 tiles; by now the group has placed about 100 tiles, which
#      completes the first level of "Landscaper" during the game: its reward takes effect at once, in
#      both games alike. After 20 tiles carl reports a wrong state on purpose and builds his game
#      again from its start: the reward is reset and unlocked again at the same placement.
#   7. anna hosts carl: they continue that game to its end. Its 24 tiles are placed again, and the
#      reward is unlocked again at the same placement in both games (any other tile would stop the game).
#   8. anna hosts ben: a new game to its end begins with the reward unlocked, for both alike. After
#      6 tiles ben's game is killed; started again, it joins with the same content and catches up.
#
# Copies of guests that are longer than the host's (members who played on without the host) only
# arise in save games from before hosts were noted; the unit tests cover them (GroupDeskTests).
#
# With next-game, every new game is begun under the rule of games begun before 0.3.0 (UNLOCKS of
# tools/net-test.sh): the reward of evening 6 only counts from the next game on, also when evening 7
# places that game again, and evening 8 begins with it. That is how such games are continued.
#
# With modes, the new games of evenings 4 and 8 are played in other modes (Hard; Custom with changed rules, which
# unlocks nothing): evening 5 must continue evening 4's game in Hard, every game must land in everyone's history with
# its mode, and the unlock of evening 6 (Classic) must not depend on it.
#
# Each instance keeps its groups in $PLUGIN_DATA/test-groups/<name>/ (emptied before evening 1).
source "$(dirname "$0")/common.sh"

seed="${1:-2101}"; unlocks="${2:-at-once}"; modes="${3:-classic}"
[[ "$seed" =~ ^-?[0-9]+$ ]] || die "seed must be a number"
[[ "$unlocks" =~ ^(at-once|next-game)$ ]] || die "the rule must be at-once or next-game"
[[ "$modes" =~ ^(classic|modes)$ ]] || die "the modes must be classic or modes"
custom_rules=955413155446
# mode_of <evening>: the mode the host asks for when the evening begins a new game.
mode_of() {
  case "$modes:$1" in
    modes:4) echo hard ;;
    modes:8) echo "custom:$custom_rules" ;;
    *) echo classic ;;
  esac
}
tools="$(dirname "$0")"
for name in anna ben carl dora; do rm -rf "${PLUGIN_DATA:?}/test-groups/$name"; done

field() { sed -n "s/^$2: //p" "$PLUGIN_DATA/net-result-$1.txt" | tr -d '\r'; }
status=0
check() { if eval "$2"; then echo "  ok: $1"; else echo "  FAILED: $1"; status=1; fi; }
# history <name>: the number of games in that player's history.
history() { field "$1" group-history | cut -d' ' -f1; }
# The rewards of an "unlocks-in-game" line ("2 (reward_a, reward_b)"), without the count.
rewards() { [[ "$1" == *" ("* ]] && { local list="${1#* (}"; echo "${list%)}"; }; }
# evening <number> <names> <group> <tiles> [scenario] [fault at]: the second name has the scenario's fault.
evening() {
  local number="$1" names="$2" group="$3" moves="$4" scenario="${5:-normal}" fault_at="${6:-6}" players
  players="$(wc -w <<<"$names")"
  echo "=== evening $number: $names (group $group, $moves tiles, $scenario)"
  KEEP_GROUPS=1 NAMES="$names" GROUP="$group" UNLOCKS="$unlocks" FAULT_AT="$fault_at" MODE="$(mode_of "$number")" \
    "$tools/net-test.sh" "$seed" "$moves" "$players" "$scenario" || die "evening $number failed (see above)"
}

evening 1 "anna ben carl" new 8
group="$(field anna group | cut -d, -f1)"
echo "--- checks after evening 1"
for name in anna ben carl; do
  check "$name started a new group" '[ "$(field '"$name"' group-plan)" = newgroup ]'
  check "$name saved the open game (8 tiles)" '[ "$(field '"$name"' group-open-game)" = "8 placements" ]'
  check "$name knows it as anna's save game" '[ "$(field '"$name"' group-host)" = anna ]'
done

evening 2 "carl dora" latest 4
echo "--- checks after evening 2"
check "carl could not open anna's save game: a new group of his own" \
  '[ "$(field carl group-plan)" = newgroup ] && [ "$(field carl group | cut -d, -f1)" != "$group" ] && [ "$(field carl group-host)" = carl ]'
check "dora plays in carl's group, not anna's" '[ "$(field dora group | cut -d, -f1)" = "$(field carl group | cut -d, -f1)" ]'

evening 3 "anna ben dora" auto 0
echo "--- checks after evening 3"
check "anna continued her game where it was left" '[ "$(field anna group-plan)" = continue ] && [ "$(field anna group | cut -d, -f1)" = "$group" ]'
check "the 8 saved tiles were placed again, none dropped" '[ "$(field anna restored)" = 8 ] && [ "$(field anna restore-skipped)" = 0 ]'
check "dora joined the group (4 members)" '[ "$(field dora group)" = "$group, 4 members" ]'
for name in anna ben dora; do
  check "$name closed the finished game" '[ "$(field '"$name"' group-open-game)" = none ] && [ "$(field '"$name"' group-games-finished)" = 1 ]'
  check "$name has it in the history, in Classic" '[ "$(history '"$name"')" = 1 ] && [[ "$(field '"$name"' group-history-last)" == "finished classic "* ]]'
done

evening 4 "anna carl" auto 6
echo "--- checks after evening 4"
check "the finished game did not come back: a new game" '[ "$(field anna group-plan)" = newgame ] && [ "$(field anna restored)" = 0 ]'
check "still the same group" '[ "$(field anna group | cut -d, -f1)" = "$group" ]'
check "carl now knows the game as finished" '[ "$(field carl group-games-finished)" = 1 ] && [ "$(field carl group-open-game)" = "6 placements" ]'
check "anna and carl have the same progress" '[ "$(field anna group-progress)" = "$(field carl group-progress)" ]'
check "the new game is played as asked ($(mode_of 4))" '[ "$(field anna game-settings)" = "$(mode_of 4)" ]'
check "carl took in the history of the group" '[ "$(history carl)" = 1 ] && [ "$(field carl group-history)" = "$(field anna group-history)" ]'

evening 5 "anna ben" auto 0
echo "--- checks after evening 5"
check "anna continued the game of evening 4" '[ "$(field anna group-plan)" = continue ] && [ "$(field anna restored)" = 6 ]'
check "both closed it at its end" '[ "$(field anna group-games-finished)" = 2 ] && [ "$(field ben group-games-finished)" = 2 ]'
check "it kept its mode ($(mode_of 4))" '[ "$(field anna game-settings)" = "$(mode_of 4)" ]'
check "both have it in the history, in that mode" \
  '[ "$(history anna)" = 2 ] && [ "$(field ben group-history)" = "$(field anna group-history)" ] && [[ "$(field anna group-history-last)" == "finished $(mode_of 4) "* ]]'

unlocked_before="$(field anna group-unlocked | cut -d' ' -f1)"
evening 6 "anna carl" auto 24 desync 20
echo "--- checks after evening 6"
check "a new game under the rule asked for ($unlocks)" '[ "$(field anna group-plan)" = newgame ] && [ "$(field anna unlock-timing)" = "$unlocks" ]'
check "carl caught up with the group's progress" '[ "$(field carl group-progress)" = "$(field anna group-progress)" ]'
check "the group unlocked something during the game" '[ "$(field anna group-unlocked | cut -d" " -f1)" -gt "${unlocked_before:-0}" ]'
in_game_6="$(field anna unlocks-in-game)"
if [ "$unlocks" = at-once ]; then
  check "it took effect at once, in both games alike" \
    '[ "${in_game_6%% *}" -ge 1 ] && [ "$(field carl unlocks-in-game)" = "$in_game_6" ] && [ "$(field anna unlocks-for-next-game)" = 0 ]'
else
  check "it only counts from the next game on, for both alike" \
    '[ "$(field anna unlocks-for-next-game)" -ge 1 ] && [ "$(field carl unlocks-for-next-game)" = "$(field anna unlocks-for-next-game)" ] && [ "$in_game_6" = 0 ]'
fi
echo "unlocked in evening 6: $in_game_6 at once, $(field anna unlocks-for-next-game) for the next game"

evening 7 "anna carl" auto 0
echo "--- checks after evening 7"
check "anna continued the game of evening 6 under its rule" \
  '[ "$(field anna group-plan)" = continue ] && [ "$(field anna restored)" = 24 ] && [ "$(field anna restore-skipped)" = 0 ] && [ "$(field anna unlock-timing)" = "$unlocks" ]'
in_game_7="$(field anna unlocks-in-game)"
if [ "$unlocks" = at-once ]; then
  # The placements of evening 6 unlock the same rewards first, in the same order.
  check "placed again, it unlocked the same rewards again, for both alike" \
    '[ -n "$(rewards "$in_game_6")" ] && [[ "$(rewards "$in_game_7")" == "$(rewards "$in_game_6")"* ]] && [ "$(field carl unlocks-in-game)" = "$in_game_7" ]'
else
  check "placed again, it still only noted the unlock for the next game" \
    '[ "$in_game_7" = 0 ] && [ "$(field anna unlocks-for-next-game)" -ge 1 ] && [ "$(field carl unlocks-for-next-game)" = "$(field anna unlocks-for-next-game)" ]'
fi
check "both closed it at its end" '[ "$(field anna group-open-game)" = none ] && [ "$(field carl group-games-finished)" = "$(field anna group-games-finished)" ]'
check "both have three games in the history, the same" '[ "$(history anna)" = 3 ] && [ "$(field carl group-history)" = "$(field anna group-history)" ]'

evening 8 "anna ben" auto 0 rejoin 6
echo "--- checks after evening 8"
unlocked="$(field anna group-unlocked | cut -d' ' -f1)"
check "a new game" '[ "$(field anna group-plan)" = newgame ] && [ "$(field anna restored)" = 0 ]'
check "the unlock is in this game from the start, for both alike" \
  '[ "${unlocked:-0}" -gt "${unlocked_before:-0}" ] && [ "$(field ben group-unlocked)" = "$(field anna group-unlocked)" ]'
if [ "$unlocks" = at-once ]; then
  first="$(rewards "$in_game_6")"; first="${first%%,*}"
  check "it was not unlocked a second time" '[[ ", $(rewards "$(field anna unlocks-in-game)")," != *", $first,"* ]]'
fi
check "the new game is played as asked ($(mode_of 8))" '[ "$(field anna game-settings)" = "$(mode_of 8 | tr : " ")" ]'
check "both have four games in the history, the same" '[ "$(history anna)" = 4 ] && [ "$(field ben group-history)" = "$(field anna group-history)" ]'
echo "unlocked at the end: $(field anna group-unlocked)"
echo "history at the end: $(field anna group-history), last: $(field anna group-history-last)"

[ "$status" -eq 0 ] && echo "GROUP TEST OK" || echo "GROUP TEST FAILED"
exit "$status"

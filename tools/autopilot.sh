#!/usr/bin/env bash
# Runs the game unattended with the mod's autopilot and prints the result.
#
#   tools/autopilot.sh play [seed] [moves]    new Classic game, place tiles automatically
#   tools/autopilot.sh replay <file.dfrec>    place the tiles of a recording again and compare
#
# The autopilot always runs in the sandbox (own profile, nothing written to Steam). The autopilot
# setting is switched off again when this script ends, so a normal start of the game is unaffected.
source "$(dirname "$0")/common.sh"

usage() { sed -n '2,6p' "$0" | sed 's/^# \{0,1\}//'; exit 2; }

mode="${1:-}"
case "$mode" in
  play)   seed="${2:-12345}"; moves="${3:-30}"; file="" ;;
  replay) [ -n "${2:-}" ] || usage; seed=0; moves=0; file="$(basename "$2")"
          [ -f "$PLUGIN_DATA/recordings/$file" ] || die "recording '$file' not found in $PLUGIN_DATA/recordings" ;;
  *) usage ;;
esac
[[ "$seed" =~ ^-?[0-9]+$ && "$moves" =~ ^[0-9]+$ ]] || die "seed and moves must be numbers"
[[ "$file" =~ ^[A-Za-z0-9._-]*$ ]] || die "unexpected characters in file name"

require_game
require_game_stopped

trap 'set_option Autopilot Mode Off; restore_screen_settings' EXIT
save_screen_settings
set_option Autopilot Mode "${mode^}"
set_option Autopilot Seed "$seed"
set_option Autopilot Moves "$moves"
set_option Autopilot ReplayFile "$file"
set_option Autopilot QuitWhenDone true

echo "Starting Dorfromantik (autopilot $mode) ..."
run_unattended "$PLUGIN_DATA/autopilot-result.txt" "${TIMEOUT_SECONDS:-420}"

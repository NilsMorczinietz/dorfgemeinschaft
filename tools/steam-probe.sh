#!/usr/bin/env bash
# Checks the mod's Steam integration against the real Steam client, in two starts of the game:
#   1. bindings: private lobby, call result, callbacks, lobby data, a networking message to oneself
#   2. multiplayer mode: host a lobby the way the "Host a game" button does, then leave it; host again and close the
#      game with the lobby open: it must close the connection first and not crash (Steam shuts down at the same time)
# UI_LANGUAGE=German (or English, Auto) shows the mod's texts in that language for this run.
# Needs Steam running and logged in. Runs in the sandbox; the settings are switched off afterwards.
source "$(dirname "$0")/common.sh"

require_game
require_game_stopped

trap 'set_option Debug SteamProbe false; set_option Debug LobbySelfTest false; restore_ui_language; restore_screen_settings' EXIT
save_screen_settings
use_ui_language
set_option Debug LobbySelfTest false
set_option Debug SteamProbe true

echo "Starting Dorfromantik (Steam probe) ..."
run_unattended "$PLUGIN_DATA/steam-probe-result.txt" "${TIMEOUT_SECONDS:-240}"

set_option Debug SteamProbe false
set_option Debug LobbySelfTest true
require_game_stopped
# Steam still counts the game as running for a few seconds after it exited ("game is already running").
sleep 15

echo "Starting Dorfromantik (multiplayer lobby self-test) ..."
run_unattended "$PLUGIN_DATA/lobby-selftest-result.txt" "${TIMEOUT_SECONDS:-240}"

# The game closed with the lobby open: no crash, the connection closed before Steam shut down.
for _ in $(seq 1 30); do game_running || break; sleep 2; done
if grep -q "Crash!!!" "$SAVES/Player.log"; then
  echo "closing the game with a lobby open: CRASHED - see $SAVES/Player.log"
  exit 1
fi
# BepInEx's own log file loses what is written while the game closes; the game's Player.log keeps it.
grep -q "Net: the game is closing; the connection is closed first." "$SAVES/Player.log" \
  || { echo "closing the game with a lobby open: the connection was not closed first"; exit 1; }
echo "closing the game with a lobby open: connection closed first, no crash."

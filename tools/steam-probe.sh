#!/usr/bin/env bash
# Checks the mod's Steam integration against the real Steam client, in two starts of the game:
#   1. bindings: private lobby, call result, callbacks, lobby data, a networking message to oneself
#   2. multiplayer mode: host a lobby the way the "Host a game" button does, then leave it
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

echo "Starting Dorfromantik (multiplayer lobby self-test) ..."
run_unattended "$PLUGIN_DATA/lobby-selftest-result.txt" "${TIMEOUT_SECONDS:-240}"

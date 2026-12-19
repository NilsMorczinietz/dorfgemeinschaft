#!/usr/bin/env bash
# Development tool: starts the game once (in the sandbox), writes its whole interface - layout, texts, fonts, colors,
# images and the game's own UI components - to BepInEx/Dorfgemeinschaft/ui-dump.txt, with a picture of the main menu
# next to it, and closes the game. Used to build the mod's menu entries from the game's own elements.
source "$(dirname "$0")/common.sh"

require_game
require_game_stopped

trap 'set_option Debug DumpUi false; restore_screen_settings' EXIT
save_screen_settings
set_option Debug DumpUi true

echo "Starting Dorfromantik (interface dump) ..."
run_unattended "$PLUGIN_DATA/ui-dump-result.txt" "${TIMEOUT_SECONDS:-240}"
echo "dump: $PLUGIN_DATA/ui-dump.txt"

#!/usr/bin/env bash
# Takes a picture of every state of the multiplayer screen: update check, hosting, joining, the group
# choices of host and guests, the running game and how games end. The tables are made up inside the
# mod (nothing is hosted or joined), so one Steam account is enough.
# UI_LANGUAGE=German (or English, Auto) shows the mod's texts in that language for this run.
# Needs Steam running. Runs in the sandbox; the setting is switched off afterwards.
# Pictures: $GAME/BepInEx/Dorfgemeinschaft/gallery/NN-<state>.png
source "$(dirname "$0")/common.sh"

require_game
require_game_stopped

trap 'set_option Debug MenuGallery false; restore_ui_language; restore_screen_settings' EXIT
use_ui_language
save_screen_settings
set_option Debug MenuGallery true

echo "Starting Dorfromantik (menu gallery) ..."
run_unattended "$PLUGIN_DATA/gallery/result.txt" "${TIMEOUT_SECONDS:-300}"
echo "Pictures:"
ls -1 "$PLUGIN_DATA/gallery/"*.png

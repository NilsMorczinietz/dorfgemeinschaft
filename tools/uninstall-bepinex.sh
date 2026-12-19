#!/usr/bin/env bash
# Removes BepInEx (and with it every plugin) from the game folder, restoring the vanilla game.
source "$(dirname "$0")/common.sh"

require_game
require_game_stopped

for f in "${BEPINEX_ROOT_FILES[@]}"; do
  rm -f "$GAME/$f"
done
rm -rf "$GAME/BepInEx"
echo "BepInEx removed from '$GAME'."

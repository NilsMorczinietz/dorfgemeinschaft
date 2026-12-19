#!/usr/bin/env bash
# Copies the game's save folder to ~/backups/dorfromantik/<timestamp>.
source "$(dirname "$0")/common.sh"

[ -d "$SAVES" ] || die "save folder not found at '$SAVES' (set SAVES=...)"
target="$HOME/backups/dorfromantik/$(date +%Y-%m-%d_%H%M%S)"
mkdir -p "$target"
cp -a "$SAVES/." "$target/"
echo "Saves backed up to '$target'."

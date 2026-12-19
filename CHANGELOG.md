# Changelog

All notable changes for players. Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), versions follow
[Semantic Versioning](https://semver.org/). Every player in a game needs the same version.

## [0.2.1] - 2026-12-19

### Fixed
- The question "delete this group?" shows the group's picture filling its card, flush with the card's edges, instead of
  leaving strips at the sides; the stray line above the name is gone.

## [0.2.0] - 2026-12-19

### Added
- Statistics at the end of a game: the multiplayer screen lists every player with the tiles they placed and the points
  their placements brought, as the host counted them. A continued game counts the earlier evenings too.

### Changed
- The lines above the "Multiplayer" tab on the start screen use the game's own lettering (like "Highscore" below the
  mode tab) instead of outlined text.
- Network protocol 9 and group files version 3 (older group files are still read, no progress is lost). Everyone at a
  table needs this version; players on 0.1.0 are asked to update on the multiplayer screen.

## [0.1.0] - 2026-12-19

First public preview. Built for Dorfromantik 1.2.3.3 (Unity 2021.3.45f2) on Windows.

### Added
- Co-op multiplayer for up to four players over Steam: one shared landscape, players take turns, Classic mode.
- Multiplayer screen in the game's main menu ("Multiplayer" tab at the right edge): host a game, invite friends through
  the Steam overlay, start. Invited friends join by accepting the invitation in Steam.
- Live view of the player on turn: the tile in hand moves across everyone's board with the player's name; the others
  can point at spots, and `G` pings the spot under the mouse.
- Quiet player row at the top; clicking a name moves the view to that player.
- Groups: each circle of friends keeps its own unlocks and challenge levels, which grow from game to game; an unfinished
  game can be continued another evening, also with players missing or new players invited.
- Robust sessions: players who drop out can be invited again and catch up; a drifting board is rebuilt from the host's
  record of the game.
- German and English texts, following the game's language.
- Installer for players, in a window in the game's style: finds the game through Steam, sets up BepInEx and the
  required Unity libraries (downloaded and checked on the player's computer), creates a "Dorfromantik - Multiplayer"
  shortcut and, if ticked, adds the Steam launch option `-dorf-multiplayer`, so the game started from Steam runs in
  multiplayer mode (Steam closes for a moment for that). The uninstaller restores the original game, removes the
  launch option and keeps the group progress.
- Update check: in multiplayer mode the mod looks for a newer release on GitHub. Since everyone at a table needs the
  same version, a newer release must be installed before hosting or joining; "Update now" on the multiplayer screen
  downloads and installs it and starts the game again.
- Hidden stack in multiplayer: only the tile in hand is shown, the next tiles lie face down.
- GitHub button on the multiplayer screen (bottom right), opening the project page in the Steam overlay.
- While a lobby is open but the game has not started, the board says so in the game's own question panel (with the
  table's places) and offers the multiplayer menu or leaving the lobby to play alone; the start screen shows the table
  and the group above the "Multiplayer" tab.
- Groups as cards on the multiplayer screen, made from the game's save cards: the board of the group's last game as
  the picture, the name in big letters, the players when pointed at. "+" founds a named group, a click on a group's
  card opens a table with it, the hexagon in its corner deletes it on this computer (the others keep their copy).
- Shorter texts throughout the multiplayer screen; the lobby shows the group's name in its title and marks players new
  to the group at their seat.
- Face-down tiles on the stack in multiplayer show a patterned back instead of their meadow.
- In the lobby the game's own rewards screen shows the chosen group's challenges and unlocks ("Unlocks" button).
- Open groups: a table is visible to the host's Steam friends; members of its group see "Open at <host>" on their card
  and sit down with one click, without an invitation. Only members of the group and the host's Steam friends are let
  in. The lobby lists the group's absent members, pale.
- The multiplayer screen uses the fonts of the game's "Classic mode" page; deleting a group asks like the game asks
  about a save game, with the card in the question.
- In multiplayer mode the start screen no longer shows the normal game's highscore and leaderboard.

### Changed
- No undo in multiplayer: a placed tile stays placed, and the undo button is hidden during shared games.

### Safety
- Multiplayer runs on a separate profile: saves, unlocks, achievements and leaderboards of the normal game are never
  touched.
- The host checks every move and limits message rates; all network input is validated.
- Updates are signed: the mod only accepts a release whose manifest carries the project's signature, and the installer
  only installs the package with exactly the checksum from that manifest.

[0.2.1]: https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/tag/v0.2.1
[0.2.0]: https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/tag/v0.2.0
[0.1.0]: https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/tag/v0.1.0

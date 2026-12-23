# Changelog

All notable changes for players. Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), versions follow
[Semantic Versioning](https://semver.org/). Every player in a game needs the same version.

## [Unreleased]

## [0.8.1] - 2026-12-23

### Added
- The host sees who is on the way: a guest's name stands on a free seat with *Joining …* until they sit.

### Changed
- A click on another player's save game that is not open says why: its host is offline, not playing Dorfromantik, playing
  but without this save game open, or not a Steam friend. Once the host opens it, **Join** appears right there.
- If joining does not work, a panel names the reason in plain words and offers what helps: **Try again**, or
  **Look for update** when the host has a newer version of the mod. A save game open in another version now shows as
  open too and says who has to update.
- "Game ended" only stands over a finished game, no longer over a failed attempt to join.

## [0.8.0] - 2026-12-23

### Added
- **Hearts**, as in the board game: small wooden blocks the players of a shared game place together. On your turn click
  the heart at the right edge below the challenges (or press <kbd>H</kbd>) and it lies on the tile in hand; placed, it
  stays there. At the end it brings 20 points for each edge of its tile that matches, the golden one 40. Everyone
  sees the hearts, also on the tile another player holds.
- The **heart path**: a save game earns its hearts. Each finished game brings one step for every 1000 points; at 5, 15 and 30
  steps a red heart joins the stock, at 50 the golden one. The settings tab shows how far you are. Finished games you
  already have in the history count.
- The host can switch the hearts off on the settings tab.

### Changed
- Save games are kept, but once played with this version, older versions of the mod can no longer open them. An open game
  goes on without hearts; they begin with the next one.

## [0.7.0] - 2026-12-23

### Added
- A settings tab (the gear) at the table, beside the players and the history. Its first switch is **Hide the stack**:
  on, as before, the next tiles lie face down; off, everyone sees them as in single player. The host chooses, for a new
  game or before an open one is continued; the guests see the choice.

### Changed
- Save games are kept, but once played with this version, older versions of the mod can no longer open them.

## [0.6.0] - 2026-12-23

### Added
- The rules at a glance in a shared game: the question mark below the game's menu icon (top left) opens a small card
  with what gives points and tiles, what counts as matching and perfect, and when the game ends. A second click, or a
  click on the card, closes it. Every player opens it for themselves; the game goes on meanwhile.

### Changed
- While you host or sit at a table, the start screen says "Multiplayer" with two figures at the top right instead of the
  mode of your own game.

## [0.5.3] - 2026-12-23

### Fixed
- The water train station the game hands out at 2500 points (and again at higher scores) can be placed in shared
  games: every player's game now gets the very same tile. Before, each game drew its own, the placement never matched
  and the game got stuck or sent a player away.
- River and rail tiles no longer show up turned the wrong way after a game was continued or a player caught up: the
  picture of a tile could stay in the position the game first turned it to, while the tile counted in its real one.

## [0.5.2] - 2026-12-21

### Security
- Games over Steam go through Steam's relays only: the mod switches off direct connections, so players no longer see
  each other's IP address, whatever their Steam settings say.
- A guest's copy of a save game can no longer change who belongs to it, whose it is or its unfinished game: the host
  takes in only what the games left in it (placements, progress, finished games), and only from a member. Time stamps
  from the future are left out, so a copy cannot fix a name or a removal for good.
- A table can no longer rewrite a save game that belongs to another host: the guest plays, but its copy stays as it
  was, and it sends its copy only to the save game's own host.
- A guest sends its copy of a save game once per game; further copies are ignored, so they cannot hold up the start.

## [0.5.1] - 2026-12-21

### Fixed
- On the history and players pages the last button no longer runs into the GitHub button in the corner: the history
  shows five games per page with turning pages and the rewards in one row, the players page four players per page.
  The button to the save game's challenges is called "Rewards" now, like the game's screen it opens.
- The multiplayer screen's buttons click like the game's again: the buttons, the "+" card, the menu entry and the
  buttons of questions had lost the game's click sound. The tabs sound like the game's too: on every tab under the
  pointer, a click on the chosen one, and the game's "invalid" sound for one that cannot be chosen.

## [0.5.0] - 2026-12-20

### Changed
- A save game always goes out from its host: only the player who created it opens a table with it, and the others
  join while it is open. Their card names the host, and a click explains it. Save games from earlier versions belong
  to whoever opens one first.
- Network protocol 13 and save game files version 8 (older files are still read).

### Fixed
- When the player on turn tries a few spots and then moves the mouse away from the board, the others no longer keep
  seeing the tile at the last spot tried, as if it were placed there: it leaves their board too.
- After the host ends a game for everyone (or the connection to the host is lost), the other players can no longer go
  on playing the shared board alone. It is locked, the multiplayer screen opens with what happened, and the player's
  own game comes back behind it. The save game goes on only when its host opens it again.
- A player's ping no longer shows a second name tag on the spot where their tile or pointer already shows one: the red
  tag stands in for the white one while the ping lasts, and pinging the same spot again starts the ping over.

## [0.4.0] - 2026-12-20

### Changed
- Groups are now called save games, like the game's own save cards, and the multiplayer screen is clearer: the table
  shows who sits at it and the free places as empty rows, and "Close" closes it; the tabs stay in place on every
  page and lead back to the table. More save games than fit on the screen are paged instead of switched in the lobby.
- At the table the title names the chosen mode, as on the game's own save game pages; the save game's name stands
  below it.
- "Multiplayer" is the last entry of the start screen's menu on the left again (instead of a tab at the right edge);
  the menu's entries stand centred between the logo and the icon row.
- Players and history are tabs with an icon at the right of the mode tabs, so the table needs one row of
  buttons less. Notes (why a table could not be opened or joined) stand at the top of the save games, and the start
  screen's entry on the left no longer stays lit beside the multiplayer screen. With mouse and keyboard no button is
  preselected (it looked pointed at); the rewards screen, opened from the history, leads back to the multiplayer screen.
- Shared games are kept apart from your own: they are no longer saved as games of your own (and no longer take the
  place of your own game of the same mode), and when a shared game is over or left, your own game comes back behind
  the menu.
- Starting, continuing and catching up are much faster: a game is set up in about 2.5 seconds instead of 6.5, and the
  tiles of a continued game are put down one per frame for everyone, not at the pace of a turn: without sounds and
  effects, and without the game's frame cap meanwhile, so it is as quick as the computer draws.
- A quest tile always starts its next quest before the next tile is placed, at any pace, so fast players and continued
  games come out the same for everyone.

### Added
- Players page: everyone of a save game, at the table or away. The host removes a player (also during a game: whoever
  sits at the table has to leave at once). A removed player is no longer listed and cannot sit down at that save game
  any more, not even as the host's Steam friend; their own card says so.
- A game can begin with the host alone. Friends can join a running game on a seat of their own while the table has
  room (up to four), not only on the seat of someone who left; they catch up and play along.
- Deleting a save game says that only your copy is deleted.
- The host renames the save game by clicking its name at the table; every player's copy takes the newest name.
- Network protocol 12 and save game files version 7 (older files are still read).

## [0.3.0] - 2026-12-20

### Added
- The host chooses how the next game is played, with the game's own mode tabs at the top of the lobby: Classic, Quick,
  Hard or Custom. Custom opens the game's twelve rule sliders ("Probabilities" and "Other"), with Standard and Random.
  Everyone sees the choice at once; guests can look at the rules but not change them. An open game keeps its mode.
- History of the group: every game with its date, mode, rules, points, tiles, unlocks and each player's share, newest
  first, six per page; a click shows the details. Above it the group's games, best and average score. No maps are kept.
- "New game" while a game is open now asks first and only sets the open game aside: "Keep playing" brings it back until
  the new game starts, then it is noted as abandoned in the history.

### Fixed
- Closing the game while at a table (a lobby open) could crash it on its way out: the mod left the Steam lobby after
  the game had already shut Steam down. The connection now closes first, while Steam still runs.

### Changed
- The lobby is laid out anew: mode tabs, players, one line on what the next game will be, buttons in three rows.
- What a group game unlocks takes effect at once, in the same game, as in a game of your own (until now from the group's
  next game on). Everyone's game unlocks at the same tile. A game your group began before this version still counts its
  unlocks from the next game on until it is finished, so that its saved tiles stay the same.
- Network protocol 11 and group files version 5 (older group files are still read, no progress is lost; their open game
  continues in Classic). Everyone at a table needs this version. The end of a game is timed by the host, so every
  player's history is the same.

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

[Unreleased]: https://github.com/NilsMorczinietz/dorfgemeinschaft/compare/v0.8.1...HEAD
[0.8.1]: https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/tag/v0.8.1
[0.8.0]: https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/tag/v0.8.0
[0.7.0]: https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/tag/v0.7.0
[0.6.0]: https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/tag/v0.6.0
[0.5.3]: https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/tag/v0.5.3
[0.5.2]: https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/tag/v0.5.2
[0.5.1]: https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/tag/v0.5.1
[0.5.0]: https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/tag/v0.5.0
[0.4.0]: https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/tag/v0.4.0
[0.3.0]: https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/tag/v0.3.0
[0.2.1]: https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/tag/v0.2.1
[0.2.0]: https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/tag/v0.2.0
[0.1.0]: https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/tag/v0.1.0

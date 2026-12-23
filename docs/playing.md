# Playing together

Dorfgemeinschaft adds a **Multiplayer** tab to Dorfromantik's main menu. From there one player hosts a table, up to
three friends join, and everyone builds one landscape in turn. This guide follows an evening from start to finish.

## Starting in multiplayer mode

Multiplayer runs on a profile of its own, so the game has to be started in multiplayer mode:

- from Steam, if the installer added the launch option `-dorf-multiplayer` (the default), or
- with the shortcut *Dorfromantik - Multiplayer*, or
- by accepting a friend's invitation in Steam while the game is closed: it starts in multiplayer mode by itself.

Started without any of these, Dorfromantik is the normal single-player game. **Multiplayer** is the last entry of the
start screen's menu on the left; at the bottom right the mod shows the current table and save game once you sit at one.

<p align="center">
  <img src="images/start-screen.webp" alt="Start screen with the Multiplayer entry and the current table" width="85%">
</p>

## Save games

Every shared landscape lives in a **save game**, like the save cards of the single-player game. A save game keeps

- its **players**: everyone who has sat at its table. Any number of friends can belong to it; up to four play at a time,
- its own **unlocks and challenge levels**, which grow from game to game, whoever of its players is there,
- at most one **unfinished game**, which can be continued another evening,
- a **history** of its games (no maps).

The multiplayer screen shows the save games as cards: the picture is the board of the last game, pointing at a card
shows who plays in it. **+** creates a new save game with a name. More cards than fit are paged with **Newer** and
**Older**. Every player keeps a copy of their save games; when players meet, the copies are merged and nothing is lost
(for every challenge and unlock the furthest state counts, of two unfinished games the longer one). Deleting a save game
only removes your copy; the others keep theirs.

<p align="center">
  <img src="images/groups.webp" alt="The multiplayer screen with the save game cards, one saying Open at Tim" width="85%">
</p>

## Hosting a table

1. Click a save game's card (or create one with **+**).
2. **Invite friends** opens the Steam overlay; pick your friends there. Whoever sits down becomes a player of the save
   game and can join again whenever its table is open.
3. Choose how to play with the game's mode tabs at the top: **Classic**, **Quick**, **Hard** or **Custom**. Custom
   opens the game's twelve rule sliders (**Standard** and **Random** included); a slider counts when you let go of it.
   Everyone at the table sees your choice at once. The line below the players says what the game will be, and whether
   the mode unlocks anything (Custom does not, as in the game itself).
4. Press **Start game**, alone or with whoever is there: friends can still join while the game runs, up to four. If
   the save game has an unfinished game, choose **Continue** (its tiles are placed again in fast motion, then the host
   is on turn; it keeps its mode) or **New game**. After a question, New game sets the open game aside and frees the
   tabs; **Keep playing** brings it back until the new game starts. Then the open game is dropped (its unlocks stay)
   and noted as abandoned in the history.

<p align="center">
  <img src="images/lobby.webp" alt="The table of a save game with an unfinished game" width="85%">
</p>

As on the game's own save game pages, the title names the chosen mode and changes with the tabs; the save game's name
stands below it. The table has four rows: who sits at it, then the free places as empty rows. The save game's other
players can sit down without an invitation; the players tab lists them. **Close** closes the table. The host renames the
save game by clicking its name; everyone's copy takes the new name.

<p align="center">
  <img src="images/rules.webp" alt="The custom mode's rules with the game's sliders in two columns" width="85%">
</p>

The three tabs at the right of the tab row open the table's other pages: **players** (two figures), **history** (a
clock) and **settings** (a gear). The open page's tab is outlined; a click on it, or on the chosen mode's tab, leads back
to the table. **Rewards** on the history page opens the game's rewards screen; closing it leads back here.

**Players** lists everyone of the save game: at the table, then away. The host clicks a name to **remove** that player
(also during a game: whoever sits at the table has to leave at once). A removed player is no longer listed and cannot
join that save game any more, not even as the host's Steam friend. Guests see the list but cannot change it.

<p align="center">
  <img src="images/players.webp" alt="The players of a save game: at the table and away" width="85%">
</p>

**History** lists the save game's games, newest first: mode, date, points and tiles, and above them the number of
finished games, the best and the average score. Click a game for its details: when it ended, the rules it was played
with, what it unlocked and each player's tiles and points. **Rewards** there (or the game's own **Rewards** screen while
at a table) shows the save game's challenges and unlocks. Latecomers can be invited during the game: they get a seat
of their own while the table has room (or the seat of someone who left) and catch up.

**Settings** holds what the host switches on or off for everyone at the table. **Hide the stack** (on at first): the
next tiles lie face down; switched off, everyone sees them as in single player. It can be changed for a new game and
before an open one is continued, not while a game runs. The save game remembers it. **Hearts** (on at first): a new game
begins with the hearts the save game has earned; an open game keeps those it began with. Below, the **heart path** shows
how far the save game is, see [Hearts](#hearts).

<p align="center">
  <img src="images/history.webp" alt="The save game's history: games with mode, date, points and tiles" width="85%">
</p>

<p align="center">
  <img src="images/group-unlocks.webp" alt="The game's rewards screen showing the save game's challenges and unlocks" width="85%">
</p>

## Joining

- **With an invitation:** accept it in Steam. If the game is closed, it starts in multiplayer mode and joins; if it is
  already running in multiplayer mode, it joins right away.
- **Open tables:** when a Steam friend hosts one of your save games, its card says *Open at …* (see the picture under
  [Save games](#save-games)). One click sits you down, no invitation needed.
- **Not open yet:** a click on the card says where its host is (offline, not playing, playing without this save game
  open). Leave the panel open: once the host opens the save game, **Join** appears in it.

Only the save game's players and the host's Steam friends are let in, never a player who was removed from it.
Everyone needs the same version of Dorfromantik and of the mod. If joining does not work, a panel names the reason and
offers what helps (**Try again**, **Look for update**). The host sees who is on the way as *Joining …* on a free seat.

## A shared game

- Players take turns; the shared stack, score and quests belong to everyone. The next tiles of the stack lie face down,
  only the tile in hand is shown, unless the host switched that off in the table's settings.
- A quiet row at the top lists the players (a house for the host, a figure for everyone else). The player on turn is
  white, the others pale; clicking a name moves the view to where that player was last seen.
- The tile in hand moves across everyone's board, with the player's name above it. While waiting, the others can point
  at free spots with the mouse; everyone sees a paler tag there.
- <kbd>G</kbd> pings the spot under the mouse: red rings spread there for six seconds and the name tag lights up for
  everyone. Tags whose spot is off screen wait at the edge with an arrow; clicking one moves the view there.
- The question mark at the top left opens a small card with what gives points and tiles; another click closes it. Only
  you see it, and the game goes on.
- There is no undo: a placed tile stays placed.
- Unlocks reached during a game take effect at once, as in a game of your own, for everyone at the same tile. (A game
  your save game began before version 0.3.0 still counts them from its next game on, until it is finished.)

<p align="center">
  <img src="images/in-game.webp" alt="A shared game with four players" width="85%">
</p>

## Hearts

Hearts are small wooden blocks, as in the board game. What a shared game has left is shown at the right edge, below the
challenges: a number and the heart.

- On your turn click a heart there, or press <kbd>H</kbd> (again for the next kind, then none). It hovers over the tile
  in hand, for everyone; place the tile and it stays there for good. Once per turn, not on quest tiles or special tiles.
- At the end of the game each heart brings 20 points for every edge of its tile that matches the neighbor there, up to
  120; the golden heart 40, up to 240. So it pays to build around it. The score at the top right does not contain the hearts; the result does.
- A save game earns its hearts on the **heart path** (settings tab): each finished game brings one step for every 1000
  points. After 5, 15 and 30 steps you get a red heart, after 50 the golden one, from the next game on. Every game begins with
  all of them.

## At the end

When the landscape is finished, the multiplayer screen says how the game went: tiles placed and points together, and
below one row per player with the tiles they placed and the points their placements brought (quests they completed
included). The host counts for everyone, so all players see the same numbers; a game continued over several evenings
counts all of them.

## When something happens

- **A player drops out:** the others play on; the free seat can be offered to someone else (**Invite to the free
  seat**). A player who comes back catches up automatically.
- **A board drifts** (it should not, but games are complex): the mod notices it at the next move and rebuilds that
  player's board from the host's record of the game.
- **The host leaves:** the game ends for everyone. The save game's unfinished game is saved with every player and can be
  continued another time, by any of its players.
- **You were removed:** the card of that save game says so; you can still delete your copy. Someone of the save
  game can let you in again.

Until the host starts the game, the board shows a note with the way back to the multiplayer menu or out of the lobby to
play alone.

## Settings

The mod's settings live in `<game>\BepInEx\config\dorfgemeinschaft.cfg` (created on the first start):

| Section | Setting | Default | Meaning |
|---|---|---|---|
| `[Multiplayer]` | `Enabled` | `false` | Always start in multiplayer mode, like the launch option |
| `[Interface]` | `Language` | `Auto` | Language of the mod's texts: `Auto` (follows the game), `English` or `German` |
| `[Interface]` | `PingKey` | `G` | Key that pings the spot under the mouse |
| `[Interface]` | `HeartKey` | `H` | Key that puts a heart on the tile in hand |
| `[Updates]` | `Check` | `true` | Look for a newer release on GitHub in multiplayer mode |

The `[Debug]`, `[Sandbox]` and `[Autopilot]` sections are development tools; see the [developer guide](development.md).

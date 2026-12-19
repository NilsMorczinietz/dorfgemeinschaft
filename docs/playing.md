# Playing together

Dorfgemeinschaft adds a **Multiplayer** tab to Dorfromantik's main menu. From there one player hosts a table, up to
three friends join, and everyone builds one landscape in turn. This guide follows an evening from start to finish.

## Starting in multiplayer mode

Multiplayer runs on a profile of its own, so the game has to be started in multiplayer mode:

- from Steam, if the installer added the launch option `-dorf-multiplayer` (the default), or
- with the shortcut *Dorfromantik - Multiplayer*, or
- by accepting a friend's invitation in Steam while the game is closed: it starts in multiplayer mode by itself.

Started without any of these, Dorfromantik is the normal single-player game. The **Multiplayer** tab sits at the right
edge of the start screen; above it the mod shows the current table and group once you are in a lobby.

<p align="center">
  <img src="images/start-screen.webp" alt="Start screen with the Multiplayer tab and the current table" width="85%">
</p>

## Groups

A **group** is a circle of friends that plays together. Each group has

- its own **unlocks and challenge levels**, which grow from game to game, whoever of the group plays,
- at most one **unfinished game**, which can be continued another evening,
- a card on the multiplayer screen, like a save game: the picture shows the board of its last game, pointing at it shows
  who plays in it.

Click **+** to found a group and give it a name. Whoever joins a group's game becomes a member, so the next evening
others of the group can continue with them. Every player keeps a copy of their groups; when members meet, the copies
are merged and nothing is lost (for every challenge and unlock the furthest state counts, of two unfinished games the
longer one). Deleting a group only removes your copy; the others keep theirs.

<p align="center">
  <img src="images/groups.webp" alt="The multiplayer screen with the group cards, one saying Open at Tim" width="85%">
</p>

## Hosting a table

1. Click a group's card (or found a new group).
2. **Invite friends** opens the Steam overlay; pick your friends there.
3. Choose how to play with the game's mode tabs at the top: **Classic**, **Quick**, **Hard** or **Custom**. Custom
   opens the game's twelve rule sliders (**Standard** and **Random** included); a slider counts when you let go of it.
   Everyone at the table sees your choice at once. The line below the players says what the game will be, and whether
   the mode unlocks anything (Custom does not, as in the game itself).
4. When everyone is there, press **Start game**, or, if the group has an unfinished game, **Continue** (its tiles are
   placed again in fast motion, then the host is on turn; it keeps its mode) or **New game**. After a question, New
   game sets the open game aside and frees the tabs; **Keep playing** brings it back until the new game starts. Then
   the open game is dropped (its unlocks stay) and noted as abandoned in the history.

<p align="center">
  <img src="images/lobby.webp" alt="Lobby of a group with an unfinished game" width="85%">
</p>

<p align="center">
  <img src="images/rules.webp" alt="The custom mode's rules with the game's sliders in two columns" width="85%">
</p>

The lobby lists who is there and, pale, the members who are not (yet) there. **Unlocks** opens the game's own rewards
screen with the group's challenges and unlocks. **History** lists the group's games, newest first: mode, date, points
and tiles, and above them the number of finished games, the best and the average score. Click a game for its details:
when it ended, the rules it was played with, what it unlocked and each player's tiles and points. Maps are not kept.
Guests see the same tabs, rules and history, but only the host chooses.

<p align="center">
  <img src="images/history.webp" alt="The group's history: games with mode, date, points and tiles" width="85%">
</p> Two players are enough to start; latecomers can be
invited during the game and catch up.

<p align="center">
  <img src="images/group-unlocks.webp" alt="The game's rewards screen showing the group's challenges and unlocks" width="85%">
</p>

## Joining

- **With an invitation:** accept it in Steam. If the game is closed, it starts in multiplayer mode and joins; if it is
  already running in multiplayer mode, it joins right away.
- **Open tables:** when a Steam friend hosts one of your groups, its card says *Open at …* (see the picture under
  [Groups](#groups)). One click sits you down, no invitation needed.

Only members of the group and the host's Steam friends are let in. Everyone needs the same version of Dorfromantik and
of the mod; if something differs, the message names the reason.

## A shared game

- Players take turns; the shared stack, score and quests belong to everyone. The next tiles of the stack lie face down,
  only the tile in hand is shown.
- A quiet row at the top lists the players (a house for the host, a figure for everyone else). The player on turn is
  white, the others pale; clicking a name moves the view to where that player was last seen.
- The tile in hand moves across everyone's board, with the player's name above it. While waiting, the others can point
  at free spots with the mouse; everyone sees a paler tag there.
- <kbd>G</kbd> pings the spot under the mouse: red rings spread there for six seconds and the name tag lights up for
  everyone. Tags whose spot is off screen wait at the edge with an arrow; clicking one moves the view there.
- There is no undo: a placed tile stays placed.
- Unlocks reached during a game take effect at once, as in a game of your own, for everyone at the same tile. (A game
  your group began before version 0.3.0 still counts them from the group's next game on, until it is finished.)

<p align="center">
  <img src="images/in-game.webp" alt="A shared game with four players" width="85%">
</p>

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
- **The host leaves:** the game ends for everyone. The group's unfinished game is saved with every player and can be
  continued another time, by any member.

Until the host starts the game, the board shows a note with the way back to the multiplayer menu or out of the lobby to
play alone.

## Settings

The mod's settings live in `<game>\BepInEx\config\dorfgemeinschaft.cfg` (created on the first start):

| Section | Setting | Default | Meaning |
|---|---|---|---|
| `[Multiplayer]` | `Enabled` | `false` | Always start in multiplayer mode, like the launch option |
| `[Interface]` | `Language` | `Auto` | Language of the mod's texts: `Auto` (follows the game), `English` or `German` |
| `[Interface]` | `PingKey` | `G` | Key that pings the spot under the mouse |
| `[Updates]` | `Check` | `true` | Look for a newer release on GitHub in multiplayer mode |

The `[Debug]`, `[Sandbox]` and `[Autopilot]` sections are development tools; see the [developer guide](development.md).

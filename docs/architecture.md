# Architecture

Dorfromantik is a single-player game. Dorfgemeinschaft turns it into a turn-based co-op game without changing how the
game plays a move: every player runs the normal game, the mod decides **who** may place the next tile and makes sure
**every board places the same tiles in the same order**.

## Two layers

| Project | Target | Role |
|---|---|---|
| `Dorfgemeinschaft.Core` | `net472` and `net10.0` | Everything that can be decided without the game: messages and their encoding, host and guest sessions, turn order, game settings, groups and their file format and history, recordings, launch options, update manifests and signatures, texts. No Unity, no game references, unit-tested (about 450 tests) and built in CI. |
| `Dorfgemeinschaft.Plugin` | `net472` | A thin BepInEx 5 adapter: Harmony patches on the game, the Steam and TCP transports, the menu and the in-game interface, the isolated profile. |

Every build of the plugin runs `tools/StrippingCheck`: the game ships a stripped Unity, so the build fails if the plugin
uses a member that does not exist in the game's own assemblies.

## Host and guests

```mermaid
sequenceDiagram
    participant G as Guest on turn
    participant H as Host
    participant O as Other guests
    G->>H: PlaceRequest (slot, rotation)
    Note over H: checks player, tile and slot<br/>against the rules
    H->>H: places the tile, records the event
    H-->>G: PlaceConfirmed (move + check values)
    H-->>O: PlaceConfirmed (move + check values)
    Note over G,O: each places the same tile<br/>and compares the check values
```

- **The host is the authority.** Guests send requests; nothing changes on a board before the host confirms it, not even
  the guest's own move. The host checks every request against the game's rules and limits message rates per peer.
- **Same start, same moves, same game.** Everyone starts from the same seed and the same game content (unlocks and
  challenge levels of the group), and applies the confirmed moves in the same order. All moves, seat changes and other
  events go through one ordered queue.
- **Trust, but verify.** With every move the host sends check values: tile seed, score, stack height, generated tiles
  and a checksum over all open quests. A guest whose board differs reports it and is rebuilt.
- **Rebuild by replay.** The host keeps an ordered log of every event since the start. A guest who drifts, drops out
  and returns, or joins late restarts the game with the seed and replays the log, checking every move against its stored
  values. The same path continues a group's unfinished game on another evening.
- **Handshake.** Before a guest gets a seat, mod version, protocol version, game version and a fingerprint of the
  game content (unlocks, challenges, mode) are compared; a mismatch is turned away with its reason.

## Messages and transports

Messages are encoded by hand with a small binary reader and writer (`PacketReader`, `PacketWriter`) that enforce hard
limits: packet size, list lengths, value ranges and known message types. A malformed packet disconnects the peer and never
throws on the game's thread. Nothing chooses types from data and no code or assets are ever loaded from other players.

Transports implement `INetTransport` and only see peer ids and byte packets:

- **`SteamTransport`** for real games: a Steam lobby is the guest list (friends only), messages travel through
  `ISteamNetworkingMessages` over Steam's relay, so players never see each other's IP addresses. The host accepts
  messages only from lobby members, guests only from the lobby owner. A lobby member without a seat is shown to the host
  as joining (`JoiningPlayers`). Whoever does not get a seat is told why by a `JoinProblem` (from Steam's answer, the
  lobby's data or the host's refusal); a `GameOutcome` is only about games one sat in.
- **`TcpTransport`** for development: two to four instances on one machine, listening on `127.0.0.1` only.

### Using Steam without touching the game's Steam setup

The game's Steamworks.NET assembly is stripped and Steam delivers every callback to a single dispatcher, which the game
already runs. The mod therefore never initialises Steam and never pumps callbacks itself:

- missing native functions are bound by P/Invoke to the game's `steam_api64.dll` (`SteamNative`),
- callbacks and call results use the game's own `Callback<T>` and `CallResult<T>` with structures the mod defines; one
  small hook supplies their callback numbers.

## Save games (groups) and progress

```mermaid
flowchart LR
    A[Group file<br/>per player] -->|lobby| M{Merge on<br/>the host}
    B[Group file<br/>of a guest] -->|lobby| M
    M --> S[Start state of<br/>the game]
    S --> P[Shared game]
    P -->|after every move| A
    P -->|after every move| B
```

A save game (a group in the code, `Core/Groups`) holds its members, its progress (unlocks and challenge levels), at most one unfinished game
(seed, settings, start state, move log), the ids of finished games and a history of its last 50 games (settings, result,
each player's tiles and points; no maps). Files are versioned and checksummed; older versions stay
readable. When members meet, the host merges the copies: for every unlock and challenge the furthest state wins, of two
unfinished games the longer one, and finished or dropped games never come back. Histories are united by game id; the
end of a game is timed by the host, so every copy records the same entry.

Who may sit down is decided by the host for every hello (`OpenTable.Admits`): the save game's members and the host's
Steam friends, never a member a host removed. A removal (or letting in again) is a state per member with a revision
counter: of two copies the higher revision counts, at a tie "removed", so copies that meet always agree, and a copy
that never heard of a removal cannot undo it. A removed player at the table is told why and disconnected
(`HostSession.SendAway`); in a running game the seat stays free like a player's who left.

Before a game starts, the mod sets the game's progress to exactly the group's start state (`ProgressBridge`), because
which tiles appear depends on it: quest tiles only enter the stack once their reward is unlocked. Unlocks reached during
a game take effect at once, as in a game of one's own: challenges advance with the same placements in the same order on
every machine (the checksum of every placement covers them), so every game unlocks at the same placement. The mod sets
the reward directly in memory, without the profile's file or Steam's achievements. Each game keeps the rule it was begun
with (`UnlockTiming`): games begun before 0.3.0 counted unlocks from the group's next game on and are continued that way,
or their saved placements would bring other tiles.

## Game settings

How a game is played is a `GameSettings` value (`Core/Settings`): an ordered list of *id → value* entries described by
`SettingsCatalog` (1 = mode, 101–116 = the custom mode's rule levels, 200 and up for the mod's own features). Only the
entries that apply to the chosen mode are allowed, each within its range; anything else is rejected when read. The host
shows its choice in the lobby (`LobbySettingsMessage`, display only) and sends it with the start (`StartGameMessage`);
an open game keeps the settings it was begun with, except those that only change what players see
(`SettingDefinition.IsDisplayOnly`, so far 202 = hidden stack): the host may change them before it is continued. In the game, `GameModeSetup` starts the chosen mode and, while a
network game is set up, replaces the game's random seed with the shared one and, for Custom, the rule string with the
host's (encoded as the game's own rules screen does). The mode and rule levels the game actually set up are verified and
part of the content fingerprint. A new setting is one catalog entry, its effect in the plugin, its text and, for
the mod's features, a switch on the settings page (`SteamLobby.AddSettingsPage`). It also raises the protocol version and
the group file version; a feature an older group file does not name is read as its default.

## Hearts

The wooden hearts (`Core/Hearts`, setting 201) are the mod's own rule; the game knows nothing of them. A heart is a field of
the placement it came with (`PlacementRecord.Heart`), so it travels, is recorded, caught up with and continued like the
move itself. The stock belongs to the start of a game (`StartGameMessage`, `OpenGame.Hearts`): the host takes it from the
group's steps (`Group.HeartSteps`, `HeartPath.StockAt`), and an open game keeps it. Host and guests keep one `HeartTable`
each; the host refuses a heart the stock does not have, a guest that is sent one leaves the game. Hearts never touch
the game's score, which the checksums cover: their points (`HeartPoints`) are counted at the end from the edges the game
itself counts as matching and stored beside the score. In the plugin `NetGame.Hearts` holds the heart in hand,
`HeartPieces` draws the blocks (`HeartMesh`, children of their tiles) and `HeartStockDisplay` the stock.

## Isolated profile

Multiplayer runs in a sandbox profile (`Sandbox`): save files are redirected into the mod's folder, preference changes
stay in memory and every write to Steam (achievements, stats, leaderboards) is dropped, both in the game's code and in
Steamworks.NET. A shared game never writes to the normal saves. Outside multiplayer mode the mod changes nothing.

## Interface

The multiplayer screen (`MultiplayerMenu`) is built from cloned elements of the game's own menus: the save-game page,
its cards, strips, buttons and fonts, the mode tabs and the custom mode's rule sliders, filled through `MenuContent`. The turn row and the name tags on the board use the
game's fonts and sprites on an overlay canvas. Should a game update remove the parts the screen is built from, a plain
fallback panel takes its place instead of a broken menu.

## Updates

```mermaid
flowchart LR
    R[GitHub release:<br/>manifest + signature] -->|mod checks<br/>RSA-3072 signature| V{Newer?}
    V -->|no| O[Multiplayer open]
    V -->|yes| U[Update now]
    U --> I[Installer copy in the game:<br/>download, SHA-256 from manifest,<br/>wait for the game to close,<br/>install, restart]
```

Everyone at a table needs the same version, so in multiplayer mode the mod reads the latest release's manifest and its
signature (plain text over `UnityWebRequest`). The signature is checked first, against the key built into the mod; then
the manifest is parsed strictly. No answer blocks nothing; a newer version blocks hosting and joining until it is
installed. The installer verifies the package against the SHA-256 from the signed manifest before it changes anything.

## Installer

The installer (`packaging/installer`) is a Windows PowerShell 5.1 script without dependencies, with a WPF window in the
game's style. It verifies its package, installs a pinned BepInEx, fetches Unity's complete .NET libraries from Unity
(only the 15 needed files are kept, each with a pinned checksum), copies the mod and can set the Steam launch option by a
targeted edit of Steam's `localconfig.vdf`. Everything is staged and verified before the game folder changes. Its pure
helper functions are covered by `packaging/tests/Installer.Tests.ps1`, which also runs in CI.

## Where to read on

- [Game internals](game-internals.md): every game class the mod reads or hooks.
- [Project plan](PLAN.md) (German): decisions, findings and their reasons, milestone by milestone.

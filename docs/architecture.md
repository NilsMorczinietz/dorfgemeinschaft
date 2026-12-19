# Architecture

Dorfromantik is a single-player game. Dorfgemeinschaft turns it into a turn-based co-op game without changing how the
game plays a move: every player runs the normal game, the mod decides **who** may place the next tile and makes sure
**every board places the same tiles in the same order**.

## Two layers

| Project | Target | Role |
|---|---|---|
| `Dorfgemeinschaft.Core` | `net472` and `net10.0` | Everything that can be decided without the game: messages and their encoding, host and guest sessions, turn order, groups and their file format, recordings, launch options, update manifests and signatures, texts. No Unity, no game references, unit-tested (about 380 tests) and built in CI. |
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
  messages only from lobby members, guests only from the lobby owner.
- **`TcpTransport`** for development: two to four instances on one machine, listening on `127.0.0.1` only.

### Using Steam without touching the game's Steam setup

The game's Steamworks.NET assembly is stripped and Steam delivers every callback to a single dispatcher, which the game
already runs. The mod therefore never initialises Steam and never pumps callbacks itself:

- missing native functions are bound by P/Invoke to the game's `steam_api64.dll` (`SteamNative`),
- callbacks and call results use the game's own `Callback<T>` and `CallResult<T>` with structures the mod defines; one
  small hook supplies their callback numbers.

## Groups and progress

```mermaid
flowchart LR
    A[Group file<br/>per player] -->|lobby| M{Merge on<br/>the host}
    B[Group file<br/>of a guest] -->|lobby| M
    M --> S[Start state of<br/>the game]
    S --> P[Shared game]
    P -->|after every move| A
    P -->|after every move| B
```

A group (`Core/Groups`) holds its members, its progress (unlocks and challenge levels), at most one unfinished game
(seed, start state, move log) and the ids of finished games. Files are versioned and checksummed; older versions stay
readable. When members meet, the host merges the copies: for every unlock and challenge the furthest state wins, of two
unfinished games the longer one, and finished or dropped games never come back.

Before a game starts, the mod sets the game's progress to exactly the group's start state (`ProgressBridge`), because
which tiles appear depends on it: quest tiles only enter the stack once their reward is unlocked. Unlocks reached during
a game are deferred to the group's next game, so that a challenge finishing one move earlier on one machine cannot change
the tiles there.

## Isolated profile

Multiplayer runs in a sandbox profile (`Sandbox`): save files are redirected into the mod's folder, preference changes
stay in memory and every write to Steam (achievements, stats, leaderboards) is dropped, both in the game's code and in
Steamworks.NET. A shared game never writes to the normal saves. Outside multiplayer mode the mod changes nothing.

## Interface

The multiplayer screen (`MultiplayerMenu`) is built from cloned elements of the game's own menus: the save-game page,
its cards, strips, buttons and fonts, filled through `MenuContent`. The turn row and the name tags on the board use the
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

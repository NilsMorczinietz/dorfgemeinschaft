<p align="center">
  <img src="docs/images/banner.png" alt="Dorfgemeinschaft: co-op multiplayer for Dorfromantik" width="100%">
</p>

<p align="center">
  <a href="https://github.com/NilsMorczinietz/dorfgemeinschaft/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/NilsMorczinietz/dorfgemeinschaft/ci.yml?branch=main&label=CI" alt="CI status"></a>
  <a href="https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/latest"><img src="https://img.shields.io/github/v/release/NilsMorczinietz/dorfgemeinschaft?include_prereleases&label=release&color=7a9442" alt="Latest release"></a>
  <img src="https://img.shields.io/badge/Dorfromantik-1.2.3.3-7a9442" alt="Dorfromantik 1.2.3.3">
  <img src="https://img.shields.io/badge/platform-Windows%20%C2%B7%20Steam-586e2e" alt="Windows, Steam">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-586e2e" alt="MIT license"></a>
</p>

<p align="center">
  <b>Build one landscape together.</b><br>
  An unofficial mod that brings co-op multiplayer to Dorfromantik: up to four friends share one board,<br>
  take turns placing tiles and grow their village together, connected through Steam, no server needed.
</p>

<p align="center">
  <a href="#install">Install</a> ·
  <a href="#play-together">Play together</a> ·
  <a href="docs/README.md">Documentation</a> ·
  <a href="CHANGELOG.md">Changelog</a> ·
  <a href="packaging/LIESMICH.txt">Deutsch</a>
</p>

<p align="center">
  <img src="docs/images/in-game.webp" alt="A shared game: the player on turn moves the tile across everyone's board" width="88%">
</p>

> [!NOTE]
> **Preview.** Version 0.4.0 is a public preview, built for Dorfromantik 1.2.3.3 on Windows. Games between
> several instances are tested automatically on every change; a full game between two Steam accounts is the last check
> still open, so please [report](https://github.com/NilsMorczinietz/dorfgemeinschaft/issues/new/choose) anything odd.

## Features

- **One landscape, taking turns.** Up to four players place tiles in turn on a shared game; the host may begin alone
  and friends join while it runs. Everyone sees the tile in hand move across the board with the player's name above
  it, can point at spots while waiting and press <kbd>G</kbd> to ping a place for all.
- **Shared save games.** Every shared save game keeps its players, its unlocks and challenge levels, which grow from
  game to game, and its unfinished game, which can be continued another evening, also with someone missing or someone
  new. What a game unlocks takes effect at once, as in a game of your own. At the end, everyone sees what each player
  added.
- **Every mode, a history.** The host picks Classic, Quick, Hard or a custom mode with the game's own twelve
  rule sliders; everyone sees the choice at the table. Each save game keeps a history of its games: date, mode, rules,
  points and each player's share, with the best and the average score.
- **Open tables, up to four at a time.** Any number of friends can belong to a save game. When one of them hosts it, its
  card says *Open at …* and one click sits you down, no invitation needed. The host can remove a player (and let them
  in again); only the save game's players and the host's Steam friends get a seat.
- **Made of the game's own parts.** The multiplayer screen is assembled from the game's menus, cards and fonts,
  so it looks and feels like Dorfromantik. Texts follow the game's language (German or English).
- **Safe for your saves.** Multiplayer runs on a profile of its own: saves, unlocks, achievements and leaderboards of
  the normal game are never touched.
- **Robust sessions.** The host checks every move. A player who drops out can come back and catches up; a board that
  ever drifts is rebuilt from the host's record of the game.
- **Easy to install and update.** A small installer in the game's style sets everything up. When a new release is out,
  the multiplayer screen offers it, and every release is signed.

<table>
  <tr>
    <td width="50%"><img src="docs/images/groups.webp" alt="Multiplayer screen with the save game cards, one saying Open at Tim"></td>
    <td width="50%"><img src="docs/images/lobby.webp" alt="The table of a save game with an unfinished game"></td>
  </tr>
  <tr>
    <td align="center"><sub>Every shared save game has its card, as in the game. <i>Open at Tim</i>: one click to join.</sub></td>
    <td align="center"><sub>The table: the game's mode tabs, who sits there, the open game, continue or start anew.</sub></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/images/rules.webp" alt="The custom mode's rules with the game's sliders in two columns"></td>
    <td width="50%"><img src="docs/images/history.webp" alt="The save game's history: games with mode, date, points and tiles"></td>
  </tr>
  <tr>
    <td align="center"><sub>Custom mode: the game's own twelve rules, chosen by the host, seen by everyone.</sub></td>
    <td align="center"><sub>Every save game keeps its history: each game with its mode, points and each player's share.</sub></td>
  </tr>
</table>

## Install

**You need:** Windows 10 or 11, Dorfromantik on Steam (every player their own copy) and an internet connection for
the one-time setup. Everyone at a table needs the same version of the mod.

1. Close Dorfromantik.
2. Download `Dorfgemeinschaft-<version>.zip` from the
   [latest release](https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/latest) and extract it.
3. Double-click `Install.cmd` and choose **Install**.

<p align="center">
  <img src="docs/images/installer.webp" alt="The installer window" width="80%">
</p>

The installer finds the game through Steam, checks that it matches, sets up the mod loader
[BepInEx](https://github.com/BepInEx/BepInEx) and the complete .NET libraries Unity ships for the game's engine (about
0.7 GB, downloaded once from Unity and checked file by file), and copies the mod. If you tick it, it also adds the Steam
launch option `-dorf-multiplayer`, so Dorfromantik started from Steam runs in multiplayer mode. Every download is
verified against a pinned SHA-256 checksum before anything in the game folder changes.

`Uninstall.cmd` restores the original game and removes the launch option; your save games are kept for a later
installation. Details, troubleshooting and what exactly changes: [installation guide](docs/installation.md).

## Play together

**Host:** start Dorfromantik, choose **Multiplayer** in the main menu on the left, click a save game (or create one
with **+**), pick a mode with the tabs at the top, invite friends through the Steam overlay and press **Start game**
when everyone is there.

**Friends:** accept the invitation in Steam, the game starts in multiplayer mode by itself. Players of a save game can also
simply click its card when it says *Open at …*.

The whole guide, from the lobby to the end of a game: [playing together](docs/playing.md).

## FAQ

<details>
<summary><b>Does the mod change my saves, achievements or leaderboards?</b></summary>

No. Multiplayer runs on a separate profile inside the mod's folder. The normal game's saves, unlocks, achievements and
leaderboard entries stay exactly as they are, and nothing is written to Steam from a multiplayer game.
</details>

<details>
<summary><b>Why does the installer download 0.7 GB from Unity?</b></summary>

The game ships a trimmed version of Unity's .NET libraries. The mod loader needs the complete ones, and they may not be
redistributed, so the installer fetches them from Unity's own servers once and keeps only the 15 files it needs,
each checked against a fixed checksum.
</details>

<details>
<summary><b>Which game modes are supported?</b></summary>

Classic, Quick, Hard and Custom (with all twelve rules of the game), chosen by the host for each new game. An
unfinished game keeps its mode. As in the game itself, the custom mode unlocks nothing. Creative and the monthly
challenge are not supported.
</details>

<details>
<summary><b>Can I undo a move?</b></summary>

Not in a shared game: a placed tile stays placed, and the next tiles of the stack lie face down for everyone.
</details>

<details>
<summary><b>Does it run on Linux, macOS or the Steam Deck?</b></summary>

Only Windows is supported and tested so far.
</details>

<details>
<summary><b>Is it safe to install?</b></summary>

The package contains only the mod's own files. Downloads come from their original sources (GitHub for BepInEx, Unity
for the libraries) and are checked against pinned checksums; updates are signed with the project's key. Every network
message between players is validated by the host. See [SECURITY.md](SECURITY.md).
</details>

## Build from source

You need the .NET 10 SDK and Dorfromantik installed through Steam (the plugin compiles against the game's assemblies,
which never leave your machine).

```bash
dotnet build                  # mod, core library and tools
dotnet test                   # unit tests of the game-independent core
dotnet build -p:Deploy=true   # also copy the plugin into the game's BepInEx folder
```

Setting up BepInEx for development, the test tools (automated multi-instance games, Steam probe) and
the release process are described in the [developer guide](docs/development.md).

## Project layout

| Path | Content |
|---|---|
| [`src/Dorfgemeinschaft.Core`](src/Dorfgemeinschaft.Core) | Protocol, sessions, save games (groups), updates; no Unity or game references, fully unit-tested |
| [`src/Dorfgemeinschaft.Plugin`](src/Dorfgemeinschaft.Plugin) | The BepInEx plugin: Harmony patches, Steam transport, menu and in-game interface |
| [`tests`](tests) | xUnit tests of the core |
| [`packaging`](packaging) | Player package: installer (Windows PowerShell), its window, read-me files |
| [`tools`](tools) | Build checks, automated test games, packaging and release scripts |
| [`docs`](docs) | Guides, architecture, notes on the game's internals, the project plan |

## Contributing

Bug reports and ideas are welcome, see [CONTRIBUTING.md](CONTRIBUTING.md). Please never attach or commit files of the
game or decompiled game code.

## Legal

Dorfgemeinschaft is an unofficial fan project. It is not affiliated with, endorsed or supported by Toukana Interactive.
Dorfromantik, its name, logo and artwork belong to Toukana Interactive; the screenshots in this repository show the
game with the mod installed, only to illustrate what the mod does. This repository and the player package contain no
files of the game and no decompiled code; the mod works with each player's own copy. BepInEx (LGPL-2.1) and Unity's
libraries are downloaded from their original sources, see
[THIRD-PARTY-NOTICES](packaging/THIRD-PARTY-NOTICES.txt).

The mod's own code is released under the [MIT license](LICENSE).

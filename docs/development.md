# Developer guide

How to build the mod, run it in the game and test it without clicking through the game by hand.

## Requirements

- **Windows 10/11 with Dorfromantik on Steam.** The plugin compiles against the game's assemblies, which stay on your
  machine and are never committed.
- **.NET 10 SDK** (see `global.json`). Building works on Windows and in WSL.
- **WSL 2** (or another bash with access to the Windows side) for the scripts in `tools/`. They reach the game through
  `/mnt/c` and start Windows programs through `powershell.exe`. With WSL's mirrored networking, the update test's local
  web server is reachable from Windows.
- Optional: Python 3 with Pillow (pictures), Inkscape (GitHub button icon).

The scripts expect the game in the default Steam library. Elsewhere, set `GAME=/mnt/d/…/Dorfromantik` for the scripts
and copy `Local.props.example` to `Local.props` (git-ignored) with your `GamePath` for the build.

## Build and test

```bash
dotnet build                  # everything, including tools/StrippingCheck
dotnet test                   # unit tests of Dorfgemeinschaft.Core
dotnet build -p:Deploy=true   # also copy the plugin to <game>/BepInEx/plugins/Dorfgemeinschaft
```

Warnings are errors, nullable reference types are on, analyzers run on every build. Every plugin build ends with
*Stripping check: every member Dorfgemeinschaft.dll uses from the game exists.*; if it fails, use an overload that the
game's Unity really has.

## BepInEx for development

```bash
tools/backup-saves.sh       # copy your saves to ~/backups/dorfromantik first
tools/fetch-corlibs.sh      # Unity's complete .NET libraries (one-time, streamed from Unity, checked)
tools/install-bepinex.sh    # pinned, checksum-verified BepInEx 5 into the game folder
tools/uninstall-bepinex.sh  # back to the original game
```

The game crashes on start with BepInEx unless BepInEx finds the complete (Windows) core libraries in
`BepInEx/unstripped_corlib`; the install script takes care of that.

## Test tools

All automated runs use the mod's isolated profile and check afterwards that your real profile is unchanged (save folder
and game settings). Never start a test while you play.

| Command | What it does |
|---|---|
| `tools/autopilot.sh play [seed] [moves]` | Plays a Classic game automatically and records it (`.dfrec`) |
| `tools/autopilot.sh replay <file.dfrec>` | Places a recording again and compares the result (exit code 0 = identical) |
| `tools/net-test.sh [seed] [moves] [players] [scenario]` | Two to four instances play a game over `127.0.0.1`; boards and recordings must match byte for byte. Scenarios `leave`, `rejoin`, `host-crash` and `desync` break something on purpose and check the recovery |
| `tools/group-test.sh [seed]` | Seven evenings of one group in changing line-ups: continue with others, take in newcomers, merge copies, unlocks across games |
| `tools/steam-probe.sh` | Checks the Steam integration with one account: bindings, callbacks, lobby data, a message to oneself, a lobby hosted from the menu |
| `tools/update-test.sh` | The whole update path: installs the package, serves a signed test release on `127.0.0.1`, lets the mod press its own update button, then restores everything |
| `tools/ui-dump.sh` | Writes the game's interface tree (layout, fonts, colours) to `ui-dump.txt` |

`UI_LANGUAGE=German` (or `English`) in front of a test shows the mod's texts in that language;
`NAMES="anna ben" tools/net-test.sh …` plays with these instance names and `WINDOW=1920x1200` sets the size of the
test windows. `MODE=classic|quick|hard|custom|custom:<12 levels 1-9>` sets the mode the host chooses for a new game;
`:201=0` behind it switches the hearts off, and `HEART_STEPS=50` gives the host's group all hearts and the bots place them;
the test then also checks that every instance ran with these settings and keeps the same group history. Screenshots of every instance land in `BepInEx/Dorfgemeinschaft/net-result-<name>.png`. Every test puts
the game's own window settings (size, full screen) back afterwards.

A real game between two Steam accounts cannot be automated; it needs a second account with its own copy of the game.

## Installer

`packaging/installer/Dorfgemeinschaft.Installer.ps1` runs on Windows PowerShell 5.1 (UTF-8 with BOM, CRLF, no
dependencies), its window lives in `Dorfgemeinschaft.InstallerWindow.ps1`.

```powershell
.\packaging\tests\Installer.Tests.ps1                                   # unit tests of the pure helpers
.\packaging\installer\Dorfgemeinschaft.Installer.ps1 -UiPreview <dir>   # pictures of every page of the window
```

Test installations always with `-NoLaunchOption`, or the installer closes Steam and edits your real launch option. The
installer test into a throw-away copy of the game is described in [Releasing](RELEASING.md#installer-test).

## Pictures

```bash
python3 -I tools/make-tile-back.py src/Dorfgemeinschaft.Plugin/Resources   # back of the face-down tiles
python3 tools/make-github-icon.py                                          # GitHub button (Pillow + Inkscape)
python3 -I tools/make-readme-images.py <net-results> <installer-previews>   # docs/images
```

The README pictures of the game come from a four-player game
(`UI_LANGUAGE=German WINDOW=1920x1200 NAMES="anna ben carl dora" tools/net-test.sh 1001 24 4`) and the installer's
`-UiPreview`. The script sets them in a window frame with a soft shadow on a transparent background (WebP), uncut in the screen's
aspect ratio (16:10); banner and social preview are own artwork. The menu pictures (groups, lobby, rules, history,
players, start screen, unlocks) are kept as they are; the script no longer makes them.

## Project rules

- **No game files, no decompiled code** in the repository or the package (`.gitignore` blocks `*.dll` and
  `.decompiled/`). Findings about the game go into [game internals](game-internals.md) as names and behaviour.
- **Game-independent logic belongs in `Core`** and gets tests; the plugin stays a thin adapter.
- **Every network message is untrusted:** check sizes and ranges, never deserialize types from data.
- **Everything that changes the board or the turn order** after the start goes through `HostSession.RecordEvent`
  (for replay) and, on guests, through the one ordered queue.
- **Steam:** never initialise it or pump callbacks; native calls through `SteamNative`, callbacks through the game's
  `Callback<T>` with own structures (numbers in `SteamCallbackIdentities`).
- **Texts for players** only through `Core/Localization/UiStrings.cs`, in English and German. Logs stay English.
- **The menu is built from cloned game elements**, filled through `MenuContent`, never redrawn by hand.
- **Format or protocol changes** bump `RecordingFormat.Version` or `ProtocolVersion.Current`; group files keep reading
  older versions.
- **Package versions** only in `Directory.Packages.props`; new feeds need an entry in the source mapping of
  `nuget.config`; lock files are committed.
- Code, comments, commit messages and these docs in English; the [project plan](PLAN.md) is German.

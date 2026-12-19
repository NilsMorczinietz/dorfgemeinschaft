<p align="center">
  <img src="images/banner.png" alt="Dorfgemeinschaft" width="100%">
</p>

# Documentation

Everything about Dorfgemeinschaft beyond the [project page](../README.md): for players who want to know exactly what
happens, and for anyone who wants to build, test or improve the mod.

## For players

| Guide | What it covers |
|---|---|
| [Installation](installation.md) | Requirements, the installer step by step, what it changes, updates, uninstalling, troubleshooting |
| [Playing together](playing.md) | Hosting and joining, groups, open tables, the lobby, a shared game, settings |
| [Read-me of the package](../packaging/README.txt) · [Deutsch](../packaging/LIESMICH.txt) | The short version that ships in the ZIP |

<p align="center">
  <img src="images/start-screen.webp" alt="The game's start screen with the multiplayer tab and the open table" width="80%">
</p>

## How it works

| Page | What it covers |
|---|---|
| [Architecture](architecture.md) | Host and guests, turn order, keeping every board identical, groups, Steam, profile isolation, updates |
| [Game internals](game-internals.md) | The game classes the mod reads or hooks, with their behaviour (names only, no game code) |

## For developers

| Page | What it covers |
|---|---|
| [Developer guide](development.md) | Building, BepInEx for development, the automated test tools, project rules |
| [Releasing](RELEASING.md) | Player package, signing, the release checklist, installer and update tests |
| [Contributing](../CONTRIBUTING.md) · [Security](../SECURITY.md) | How to report bugs, propose changes and report vulnerabilities |
| [Project plan](PLAN.md) | Milestones, decisions and findings, in German (*Projektplan*) |
| [Changelog](../CHANGELOG.md) | Changes for players, per version |

## Pictures

The screenshots in these pages are taken by the mod's own test tools (`tools/menu-gallery.sh`, `tools/net-test.sh` and
the installer's `-UiPreview`) on an isolated profile with made-up players, then set in a window frame with a transparent background by
`tools/make-readme-images.py`. They show Dorfromantik, © Toukana Interactive, with the mod installed, only to illustrate
the mod. The banner and the emblem are the project's own artwork.

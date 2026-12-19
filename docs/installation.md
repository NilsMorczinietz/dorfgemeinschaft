# Installation

Dorfgemeinschaft comes as a ZIP file with a small installer. It needs no other software: the installer runs on the
Windows PowerShell that every Windows ships with and opens a window in the game's style.

## Requirements

- Windows 10 (version 1803 or later) or Windows 11
- Dorfromantik on Steam, version 1.2.3.3; every player needs their own copy
- The same version of Dorfgemeinschaft for everyone at a table
- Internet for the one-time setup (about 0.7 GB, see [below](#what-the-installer-does))

## Install

1. Close Dorfromantik.
2. Download `Dorfgemeinschaft-<version>.zip` from the
   [latest release](https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/latest). The release page also shows
   the ZIP's SHA-256 checksum.
3. Extract the whole ZIP (right-click › *Extract All*).
4. Double-click `Install.cmd`. The window shows the game folder it found and what it will set up; **Install** starts.

<p align="center">
  <img src="images/installer.webp" alt="The installer: game folder, setup steps and options" width="80%">
</p>

If Windows says *Windows protected your PC*, choose *More info* › *Run anyway*. If the game folder needs administrator
rights, Windows asks for them and the window opens again with the same choices.

<p align="center">
  <img src="images/installer-done.webp" alt="The installer after a successful installation" width="80%">
</p>

## What the installer does

1. **Checks the package** against its `SHA256SUMS.txt`, and the game: the right folder, the expected Unity version.
2. **Sets up the mod loader** [BepInEx 5.4.23.6](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6), downloaded
   from its GitHub release and checked against a pinned SHA-256. An existing compatible BepInEx stays as it is.
3. **Provides the complete .NET libraries** of Unity 2021.3.45f2. The game ships them trimmed; BepInEx needs them
   complete and they may not be redistributed. The installer streams Unity's official editor archive from
   `download.unity3d.com`, stops after the part that holds the 15 needed files (about 690 MB) and checks each file
   against a pinned checksum. They are cached in `%LOCALAPPDATA%\Dorfgemeinschaft`, so this happens once; an installed
   Unity 2021.3.45f2 editor is used instead, if there is one.
4. **Copies the mod** into `<game>\BepInEx\plugins\Dorfgemeinschaft`, together with a copy of the installer for updates.
5. **Creates the shortcut** *Dorfromantik - Multiplayer* on the desktop and in the Start menu (optional).
6. **Adds the Steam launch option** `-dorf-multiplayer` (optional, ticked by default), so Dorfromantik started from Steam
   runs in multiplayer mode. Steam keeps its settings in memory and writes them when it exits, so a running Steam is
   closed for a moment and started again. Only this one value in Steam's `localconfig.vdf` changes; the file is backed
   up first as `localconfig.vdf.dorfgemeinschaft-backup`.

Nothing in the game folder changes before every download has been checked. Outside the game folder the installer only
writes to `%LOCALAPPDATA%\Dorfgemeinschaft` (cache, logs, saved groups) and, for the two options above, the shortcuts
and Steam's launch option.

> [!TIP]
> With the launch option, the game started from Steam always uses the multiplayer profile: your normal saves stay
> untouched but are not shown then. To play alone on your normal profile, remove the option in Steam (*Dorfromantik* ›
> *Properties* › *Launch options*), or leave the tick out when installing and start multiplayer with the shortcut.

## Updates

Everyone at a table needs the same version. In multiplayer mode the mod asks GitHub for the newest release (two small,
signed text files). When there is a newer one, hosting and joining wait for it and the multiplayer screen offers
**Update now**: the mod hands over to its copy of the installer, which downloads the release, checks the project's
signature and the package's checksum, installs it once the game has closed and starts the game again. Groups are kept.

Without an answer from GitHub (offline, for example) nothing is blocked. To switch the check off, set `Check = false`
under `[Updates]` in `<game>\BepInEx\config\dorfgemeinschaft.cfg`. To update by hand, extract the new version and run
its `Install.cmd`.

## Uninstall

Double-click `Uninstall.cmd` and choose **Uninstall**. The mod, its shortcuts and the Steam launch option are removed;
BepInEx too, if this installer set it up and no other mod uses it. The groups' progress is saved to
`%LOCALAPPDATA%\Dorfgemeinschaft\saved-groups` and restored by a later installation (untick *Keep the groups'
progress* to delete it).

Steam's *Verify integrity of game files* does not remove the mod; use `Uninstall.cmd`.

## Troubleshooting

| Problem | What to do |
|---|---|
| *This game version uses Unity …* | The game was updated. Wait for a new version of the mod. |
| No *Multiplayer* tab in the main menu | Start the game in multiplayer mode: from Steam with the launch option, or with the shortcut. |
| A friend cannot join | Everyone needs the same version of Dorfromantik and of the mod; the message in the game names the reason. |
| The update does not start | Download the new version from the release page and run its `Install.cmd`. |
| Something else | Look at the logs, and please [open an issue](https://github.com/NilsMorczinietz/dorfgemeinschaft/issues/new/choose) with them. |

Logs: `%LOCALAPPDATA%\Dorfgemeinschaft\installer.log` (installer), `update.log` (updates) and
`<game>\BepInEx\LogOutput.log` (mod).

## Options for advanced use

The installer is a PowerShell script and can run without its window:

```powershell
.\installer\Dorfgemeinschaft.Installer.ps1                     # console instead of the window
.\installer\Dorfgemeinschaft.Installer.ps1 -GamePath "D:\Games\Dorfromantik"
.\installer\Dorfgemeinschaft.Installer.ps1 -NoShortcuts -NoLaunchOption
.\installer\Dorfgemeinschaft.Installer.ps1 -Uninstall [-RemoveData]
```

`-UnityEditorPath <folder>` takes the libraries from an installed Unity 2021.3.45f2 editor instead of downloading them.

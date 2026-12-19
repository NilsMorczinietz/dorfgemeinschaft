# Releasing

How a player package is built, checked and published. Publishing is always a manual, deliberate step.

## What players get

`Dorfgemeinschaft-<version>.zip` with

| File | Purpose |
|---|---|
| `Install.cmd`, `Uninstall.cmd` | Double-click starters for the installer's window (`-Gui`, `-Uninstall`) |
| `installer/Dorfgemeinschaft.Installer.ps1` | The installer (Windows PowerShell 5.1, UTF-8 with BOM, CRLF) |
| `installer/Dorfgemeinschaft.InstallerWindow.ps1` | Its window in the game's style (WPF; without WPF the console runs) |
| `installer/corlibs-2021.3.45f2-win32.sha256` | Pinned checksums of the 15 Unity core libraries |
| `plugin/Dorfgemeinschaft*.dll`, `*.pdb` | The mod (Release build) |
| `LIESMICH.txt`, `README.txt` | Player guide in German and English |
| `CHANGELOG.txt`, `LICENSE.txt`, `THIRD-PARTY-NOTICES.txt` | Changes, MIT license, what the installer downloads |
| `SHA256SUMS.txt` | Checksum of every other file; the installer verifies the package before it starts |

Besides the ZIP, every release carries the signed manifest the mod's update check reads (see "Updates" below):
`dorfgemeinschaft-release.txt` and `dorfgemeinschaft-release.txt.sig`.

Nothing else: no game files, no BepInEx, no Unity files, no decompiled code. The packaging script enforces the file list
and compares every file against the game folder, BepInEx and the core library cache.

## Why the installer downloads from Unity

The game ships stripped .NET core libraries; BepInEx needs the unstripped Windows build of exactly the game's Unity
version. They belong to Unity and are not redistributed. Unity's Windows player modules do not contain them, only the
editor does. The installer therefore streams Unity's official Linux editor archive
(`LinuxEditorInstaller/Unity-2021.3.45f2.tar.xz`, 3.3 GB, one xz block) through Windows' own `tar.exe` with
`--fast-read`: the 15 files sit within the first ~690 MB, so the download stops there. Each file is checked against
the pinned SHA-256 before use and cached in `%LOCALAPPDATA%\Dorfgemeinschaft\cache`. An installed Unity 2021.3.45f2 editor
(Unity Hub default path or `-UnityEditorPath`) is used instead when present.

## Build the package

```bash
tools/package-release.sh
```

It checks that the installer's pins match `tools/common.sh` and `tools/install-bepinex.sh`, builds and tests in Release
(including the stripping check against the game), runs the installer tests in Windows PowerShell, stages the files
(CRLF for Windows text files), checks the contents, writes `SHA256SUMS.txt`, and creates a reproducible ZIP plus
`.zip.sha256` in `artifacts/release/`. Same sources and `SOURCE_DATE_EPOCH` give a byte-identical ZIP. Finally it
writes the release manifest (version, package name, size, SHA-256, release page) and signs it with the release key.

Installer tests alone: `powershell.exe -NoProfile -ExecutionPolicy Bypass -File packaging\tests\Installer.Tests.ps1`.

## Checklist for a release

1. Version in `Directory.Build.props` (SemVer; it is also checked in the network handshake, so players of different
   versions cannot play together). Bump `ProtocolVersion.Current` / `RecordingFormat.Version` if formats changed.
2. `CHANGELOG.md`: section `## [<version>] - <date>`.
3. Full checks on the developer machine: `dotnet test`, `tools/net-test.sh` scenarios, `tools/group-test.sh`,
   `tools/steam-probe.sh`, `tools/update-test.sh`.
4. `tools/package-release.sh`.
5. Installer end to end on Windows (see "Installer test" below), at least the fresh install into a test folder and the
   update of the real game, then start the game with the shortcut.
6. Before the first public release: inform Toukana Interactive (docs/PLAN.md, section 6, "Recht"), and create the
   GitHub repository (public, MIT) with the CI workflow.
7. Commit, tag `v<version>`, push (only on the maintainer's explicit go).
8. GitHub release (only on the maintainer's explicit go):

   ```bash
   gh release create v<version> artifacts/release/Dorfgemeinschaft-<version>.zip \
     artifacts/release/Dorfgemeinschaft-<version>.zip.sha256 \
     artifacts/release/dorfgemeinschaft-release.txt artifacts/release/dorfgemeinschaft-release.txt.sig \
     --title "Dorfgemeinschaft <version>" --notes-file <notes.md>
   ```

   Notes: the changelog section, the game version it was built for, and the ZIP's SHA-256. Mark it as the latest
   release (not a pre-release): the mod looks at `releases/latest` only. From that moment every player's multiplayer
   screen asks for the update.

## Installer test

Fresh install into a throw-away copy of the game's top level (no real game files are changed):

```powershell
$t = "$env:TEMP\dorf-installer-test\Dorfromantik"
New-Item -ItemType Directory "$t\Dorfromantik_Data\Managed" -Force
Copy-Item "<game>\Dorfromantik.exe", "<game>\UnityPlayer.dll" $t
New-Item -ItemType File "$t\Dorfromantik_Data\Managed\Assembly-CSharp.dll"
.\installer\Dorfgemeinschaft.Installer.ps1 -GamePath $t -Yes -NoShortcuts -NoLaunchOption -DataDirectory "$env:TEMP\dorf-installer-test\data"
.\installer\Dorfgemeinschaft.Installer.ps1 -GamePath $t -Yes -NoShortcuts -NoLaunchOption -DataDirectory "$env:TEMP\dorf-installer-test\data" -Uninstall
```

After the install, `doorstop_config.ini`, `BepInEx\core` and `BepInEx\unstripped_corlib` must equal those of a working
installation; after the uninstall only the three test files may remain. `-NoLaunchOption` keeps Steam's settings out of
the test (without it the installer closes Steam and edits the real launch option). The window takes the same switches
plus `-Gui`; with `-Yes` it starts working right away. Pictures of all its pages without a click:
`.\installer\Dorfgemeinschaft.Installer.ps1 -UiPreview <folder>`.

## Updates

Everyone at a table needs the same version (the handshake refuses others). So the mod, in multiplayer mode, fetches
`releases/latest/download/dorfgemeinschaft-release.txt` and `.sig` from GitHub (two small text files):

1. The signature is checked first, against the RSA-3072 key built into the mod (`ReleaseKeys.cs`, RSASSA-PKCS1-v1_5
   with SHA-256). An unsigned, foreign or damaged answer is ignored, as is no answer at all (offline, no release yet):
   multiplayer stays open, the handshake still keeps different versions apart.
2. A newer version blocks hosting and joining; the screen offers "Update now" and "What's new?".
3. "Update now" starts the copy of the installer the installation put into `BepInEx\plugins\Dorfgemeinschaft\installer`
   with the package URL (from the release's tag, not "latest"), the version and the SHA-256 from the signed manifest,
   and closes the game. The installer downloads the package, checks the SHA-256, extracts it (only below its own
   folder), waits for the game to close, runs the new package's installer (`-Yes -Restart`, shortcuts as recorded in
   `installer.ini`) and starts the game again in multiplayer mode through Steam, once Steam itself no longer counts the
game as running (`HKCU\Software\Valve\Steam\Apps\1455840`, `Running`; earlier it refuses with "game is already running").
   Steam counts every process the game started as part of the game, so the installer first restarts itself through
   WMI (`Win32_Process.Create`) outside the game's process tree (`-Detached`); the process the game started ends at once. Log: `%LOCALAPPDATA%\Dorfgemeinschaft\update.log`.

Why signed: a hijacked GitHub account or a swapped release asset alone cannot push code to players; that also needs
the private key. Why not Steam Workshop: only the game's developer can enable it, the game would have to load Workshop
content itself, and Workshop items cannot install BepInEx.

**The release key** is created once with `tools/make-signing-key.sh` and lives outside the repository in
`~/.config/dorfgemeinschaft/release-signing-key.pem` (or `DORF_SIGNING_KEY`). Keep an offline backup (password
manager, USB stick). Lost key: players must install the next version by hand from a package whose mod trusts a new key.
Leaked key: whoever has it can sign updates every player's mod accepts; publish a new version with a new key at once
and tell players to install it by hand.

`tools/update-test.sh` runs the whole path on the developer machine: it installs the current package, serves a signed
test package one version up (`PACKAGE_VERSION=<x.y.z+1>-test tools/package-release.sh`, never published) on
127.0.0.1, lets the mod find it and press its own button, and checks that the game comes back with the new version.

## Distribution channels

- **GitHub Releases:** the only channel for now.
- **Thunderstore:** has no Dorfromantik community (checked 2026-12), so no package there. If one appears: the package
  would need the BepInEx pack as a dependency and still the core libraries, which Thunderstore mod managers cannot
  provide; the installer stays the recommended way.

DORFGEMEINSCHAFT - co-op multiplayer for Dorfromantik
=====================================================

Unofficial mod: up to four players take turns building one shared landscape,
connected through Steam. Not made by Toukana Interactive; please do not report
problems with the mod to the game's studio.

Deutsch: siehe LIESMICH.txt.


REQUIREMENTS
------------
- Windows 10 (version 1803 or later) or Windows 11
- Dorfromantik on Steam, version 1.2.3.3
- Every player installs the same version of the mod.
- Internet for the one-time setup (about 0.7 GB, see below)


INSTALL
-------
1. Close Dorfromantik.
2. Extract the whole ZIP file (right-click > "Extract All").
3. In the extracted folder, double-click "Install.cmd". The installer's window
   shows what it sets up; "Install" starts.

If Windows says "Windows protected your PC": "More info" > "Run anyway". If the
game sits in a protected folder, Windows asks for administrator rights.

The installer
- finds the game through Steam and checks that it matches the mod,
- downloads the mod loader BepInEx 5.4.23.6 from GitHub,
- downloads complete .NET libraries once, directly from Unity
  (download.unity3d.com, about 0.7 GB). The game ships them stripped, BepInEx
  needs them complete, and we are not allowed to redistribute them.
- checks every downloaded file against a SHA-256 checksum before anything in the
  game folder changes,
- creates a "Dorfromantik - Multiplayer" shortcut in the Start menu and on the
  desktop,
- adds the launch option -dorf-multiplayer in Steam (tick "Always start in
  multiplayer mode from Steam"), so Dorfromantik started from Steam as usual
  runs in multiplayer mode. Steam saves its settings only when it closes; if it
  runs, the installer closes it for a moment and starts it again.

It touches no folder other than the game folder (there only "BepInEx" and four
files of the mod loader) and %LOCALAPPDATA%\Dorfgemeinschaft; in Steam's
settings it changes only that one launch option (backing the file up first as
localconfig.vdf.dorfgemeinschaft-backup).

With the launch option the game always uses the multiplayer profile; the normal
saves stay untouched but are not shown then. To play alone in the normal
profile again, remove the launch option in Steam (Dorfromantik > Properties >
Launch options), or leave the tick out when installing and start multiplayer
with the shortcut.


PLAY
----
Host:
1. Start Dorfromantik from Steam (or with "Dorfromantik - Multiplayer").
2. In the main menu, choose "Multiplayer" on the left.
3. Click a save game (or create one with "+"), then "Invite friends"
   (Steam overlay) and pick your friends.
4. Pick the mode with the tabs at the top: Classic, Quick, Hard or Custom
   (with the game's twelve rule sliders). Everyone sees the choice at once;
   an open game keeps its mode.
5. "Start game" (or "Continue" / "New game"), also alone: friends can still
   join while the game runs, until four sit at the table.

Invited players:
- Accept the invitation in Steam while the game is closed; it then starts in
  multiplayer mode by itself. If the game is already running, it must have been
  started in multiplayer mode (from Steam with the launch option, or with the
  "Dorfromantik - Multiplayer" shortcut).

In the game:
- Whoever is on turn places a tile; the others watch it move live.
- Click a name at the top: the map moves to that player.
- Key G: briefly mark the spot under the mouse for everyone (ping).
- The stack is hidden: only the tile in hand can be seen, the others lie face
  down.
- Placed is placed: there is no undo in multiplayer.
- Whoever loses the connection can be invited again and catches up.

Save games:
Every shared landscape belongs to a save game, as in the single-player game.
A save game keeps its players (any number; up to four play at a time), its
unlocks, the open game and the history of its games. The multiplayer screen
shows the save games as cards: "+" creates a new one (with a name), a click on
a card opens its table. What you unlock takes effect at once, in the same
game, as in a game of your own. An open game can be continued on another
evening, even if someone is missing or new.

At the table, the two tabs at the top right open "Players" (everyone of the
save game) and "History" (every game with its mode, points and each player's
share). The host can remove a player there (whoever sits at the table has to
leave at once); a removed player cannot join that save game any more.

Players of a save game need no invitation: when its card says "Open at ...",
one click sits you down. Only the save game's players and the host's Steam
friends are let in, never someone who was removed.

The game begins only when the host starts it. Until then the board says so; to
play alone, leave the lobby first.

Started without the launch option, Dorfromantik stays as it was. Multiplayer
mode runs on a profile of its own: your saves, unlocks, achievements and
leaderboards stay untouched.


UPDATE
------
All players need the same version. When a new one is out, the multiplayer
screen says so; "Update now" downloads it, checks it (the project's signature
and the checksum), installs it and restarts the game. Until then no game can be
hosted or joined. By hand: extract the new version and run its "Install.cmd".
Save games are kept.

For this, the mod asks GitHub for the newest version in multiplayer mode (two
small text files). To switch it off: Check = false under [Updates] in
<game folder>\BepInEx\config\dorfgemeinschaft.cfg.


UNINSTALL
---------
Double-click "Uninstall.cmd" and choose "Uninstall". The mod, the shortcuts and
the launch option in Steam are removed; BepInEx too, if this installer set it
up and no other mod uses it. Multiplayer save games are saved to
%LOCALAPPDATA%\Dorfgemeinschaft\saved-groups and restored by the next
installation.


TROUBLESHOOTING
---------------
- "This game version uses Unity ...": the game was updated. Wait for a new
  version of the mod.
- No "Multiplayer" tab: start the game in multiplayer mode (from Steam with
  the launch option -dorf-multiplayer, or with the shortcut).
- A friend cannot join: everyone needs the same version of Dorfromantik and of
  the mod; the message in the game names the reason.
- The update does not start: download the new version from the release page
  ("What's new?") and run its Install.cmd.
- Logs: %LOCALAPPDATA%\Dorfgemeinschaft\installer.log (installer),
  update.log (update) and
  <game folder>\BepInEx\LogOutput.log (mod).
- Steam's "Verify integrity of game files" does not remove the mod; use
  Uninstall.cmd.


CHECKSUMS
---------
SHA256SUMS.txt lists the checksum of every file in this package; the installer
checks them before it starts. The checksum of the ZIP file is shown next to the
download on the release page.


LICENSE
-------
MIT, see LICENSE.txt. Third-party software: THIRD-PARTY-NOTICES.txt.
Dorfromantik is a trademark of Toukana Interactive.

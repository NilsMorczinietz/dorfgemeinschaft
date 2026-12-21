# Security

Dorfgemeinschaft exchanges data with other players, downloads files during installation and updates itself, so
security matters. Thank you for reporting problems responsibly.

## Reporting a vulnerability

Please **do not open a public issue**. Use GitHub's
[private vulnerability reporting](https://github.com/NilsMorczinietz/dorfgemeinschaft/security/advisories/new)
instead. Describe the problem, the affected version and, if you can, how to reproduce it. You will get an answer within
a few days; a fix is released as soon as possible and the report is credited if you wish.

## Supported versions

Only the latest release is supported. Everyone at a table has to use the same version anyway, and the mod asks for the
newest one before a game.

## How the mod protects players

- **Network input is untrusted.** Every message is decoded by a strict binary reader with fixed limits on sizes, list
  lengths and values; malformed packets disconnect the sender. The host checks every move against the rules and limits
  message rates. Nothing is deserialized by type and no code or assets are ever loaded from other players.
- **Steam only.** Games run through Steam lobbies (friends only) and Steam's relay; the mod switches off direct
  connections, so players do not see each other's IP addresses. The host accepts messages from lobby members only, guests from the lobby owner only.
- **Save games stay their host's.** A guest's copy brings only what was played (placements, progress, finished
  games) and only from a member; it cannot change who belongs to the save game, whose it is or its unfinished game.
  A guest's copy follows only the save game's own host.
- **Signed updates.** The update check reads a manifest signed with the project's RSA-3072 key, which is built into the
  mod; the installer verifies the package against the SHA-256 from that manifest before installing.
- **Pinned downloads.** The installer downloads BepInEx only from its GitHub release and Unity's libraries only from
  Unity, each checked against a pinned SHA-256, and stages everything before the game folder changes.
- **Own files only.** The player package contains only the project's own files, checked against `SHA256SUMS.txt`.
- **Isolated profile.** Multiplayer never writes to the normal saves, achievements or leaderboards.

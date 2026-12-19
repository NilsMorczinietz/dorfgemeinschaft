# Contributing

Thanks for helping to make Dorfgemeinschaft better! Bug reports, ideas and pull requests are all welcome.

## Reporting a bug

Please [open an issue](https://github.com/NilsMorczinietz/dorfgemeinschaft/issues/new/choose) with

- the versions of Dorfromantik and of the mod (shown in the installer and on the multiplayer screen),
- what you did, what you expected and what happened,
- the logs, if possible: `<game>\BepInEx\LogOutput.log` and, for installer problems,
  `%LOCALAPPDATA%\Dorfgemeinschaft\installer.log`.

For a game between several players, the host's log is the most helpful. Please do not report problems with the mod to
Toukana Interactive; they do not make it.

Security problems go privately to the maintainer, see [SECURITY.md](SECURITY.md).

## Proposing a change

For anything bigger than a small fix, please open an issue first, so we can agree on the approach before you spend
time on it.

1. Read the [developer guide](docs/development.md); it covers the build, the test tools and the project rules.
2. Keep changes focused. Logic without game references goes into `Dorfgemeinschaft.Core` and comes with tests.
3. Make sure `dotnet build` (including the stripping check) and `dotnet test` pass. For changes to networking, sessions
   or groups, also run `tools/net-test.sh` and, where it fits, `tools/group-test.sh`.
4. Texts for players go through `UiStrings` in English and German.
5. Describe in the pull request what changes for players and how you tested it; add a line to `CHANGELOG.md` if players
   notice the change.

## Never commit game files

The repository must not contain any file of Dorfromantik or decompiled game code, also not in issues or pull requests
(a short class or method name is fine). The `.gitignore` blocks `*.dll` and `.decompiled/`; please do not work around
it. Screenshots of the game are fine.

## Code of conduct

Be kind and constructive. See [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md).

## License

By contributing you agree that your contribution is released under the project's [MIT license](LICENSE).

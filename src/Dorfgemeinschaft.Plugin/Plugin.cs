using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using Dorfgemeinschaft.Launch;
using Dorfgemeinschaft.Plugin.Autopilot;
using Dorfgemeinschaft.Plugin.Net;
using Dorfgemeinschaft.Plugin.Patches;
using Dorfgemeinschaft.Plugin.Recording;
using Dorfgemeinschaft.Plugin.Sandbox;
using Dorfgemeinschaft.Plugin.Steam;
using Dorfgemeinschaft.Plugin.Ui;
using Dorfgemeinschaft.Plugin.Updates;
using Dorfgemeinschaft.Protocol;
using Dorfgemeinschaft.Recording;
using HarmonyLib;

namespace Dorfgemeinschaft.Plugin;

// BepInEx wants a System.Version here (digits only); the mod's own SemVer version is ModVersion.
[BepInPlugin(PluginId, Name, ThisAssembly.NumericVersion)]
[BepInProcess("Dorfromantik.exe")]
[SuppressMessage("Design", "CA1001", Justification = "Unity components clean up in Unity messages, not IDisposable.")]
public sealed class Plugin : BaseUnityPlugin
{
    public const string PluginId = "dorfgemeinschaft";
    public const string Name = "Dorfgemeinschaft";
    /// <summary>The mod's version (SemVer, may carry a pre-release tag): handshake, lobbies, update check.</summary>
    public const string ModVersion = ThisAssembly.Version;

    private GameRecorder? recorder;

    internal static ManualLogSource Log { get; private set; } = null!;

    internal static string DataDirectory => Path.Combine(Paths.BepInExRootPath, Name);

    /// <summary>The groups of the player (Steam games): progress and open games of each group of friends.</summary>
    internal static string GroupDirectory => Path.Combine(DataDirectory, "groups");

    private void Awake()
    {
        Log = Logger;
        Log.LogInfo($"{Name} {ModVersion} loaded (protocol {ProtocolVersion.Current}, game {UnityEngine.Application.version}).");

        var recordSessions = Config.Bind(
            "Debug", "RecordSessions", true,
            "Write every placed tile of each game to BepInEx/Dorfgemeinschaft/recordings (.dfrec). Observation only.");
        var sandbox = Config.Bind(
            "Sandbox", "Enabled", false,
            "Run the game on an isolated profile in BepInEx/Dorfgemeinschaft/sandbox: own save files, preference changes "
            + "only in memory, nothing written to Steam (achievements, stats, leaderboards). Always on while the autopilot runs.");
        var autopilot = new AutopilotSettings(
            Config.Bind("Autopilot", "Mode", AutopilotMode.Off,
                "Development tool. Play: new Classic game with Seed, place Moves tiles automatically. "
                + "Replay: place the tiles of ReplayFile again and compare the result.").Value,
            Config.Bind("Autopilot", "Seed", 12345, "Play: seed for the tile generator and for the choice of slots.").Value,
            Config.Bind("Autopilot", "Moves", 30, "Play: number of tiles to place.").Value,
            Config.Bind("Autopilot", "ReplayFile", string.Empty, "Replay: file name inside BepInEx/Dorfgemeinschaft/recordings.").Value,
            Config.Bind("Autopilot", "QuitWhenDone", true, "Close the game when the autopilot has finished.").Value);

        var steamProbe = Config.Bind(
            "Debug", "SteamProbe", false,
            "Development check: create a private Steam lobby, verify callbacks and lobby data, leave it, report to "
            + "BepInEx/Dorfgemeinschaft/steam-probe-result.txt and close the game. Runs in the sandbox.").Value;

        var multiplayerSetting = Config.Bind(
            "Multiplayer", "Enabled", false,
            "Start the game in multiplayer mode: play Classic games with up to four friends over Steam. Runs on a profile "
            + "of its own (your saves, achievements and leaderboards are not touched). Also switched on by the launch "
            + "option -dorf-multiplayer and by accepting an invitation while the game is closed.").Value;

        var lobbySelfTest = Config.Bind(
            "Debug", "LobbySelfTest", false,
            "Development check: start in multiplayer mode, host a Steam lobby, leave it, report to "
            + "BepInEx/Dorfgemeinschaft/lobby-selftest-result.txt and close the game.").Value;

        var checkForUpdates = Config.Bind(
            "Updates", "Check", true,
            "In multiplayer mode, look on GitHub for a newer release of the mod (two small files, signed). Everyone at a "
            + "table needs the same version, so a newer release has to be installed before hosting or joining; the "
            + "multiplayer screen offers to do it. Off: no check, games only with players of the same version.").Value;

        var updateSource = Config.Bind(
            "Debug", "UpdateSource", string.Empty,
            "Development tool: base URL for the release files instead of GitHub (https, or http on 127.0.0.1 only).").Value;

        var updateSelfTest = Config.Bind(
            "Debug", "UpdateSelfTest", false,
            "Development check: start in multiplayer mode, wait for the update check and install a newer release with "
            + "the screen's button; report to BepInEx/Dorfgemeinschaft/update-selftest-result.txt and close the game.").Value;

        var menuGallery = Config.Bind(
            "Debug", "MenuGallery", false,
            "Development tool: start in multiplayer mode, show every state of the multiplayer screen with made-up "
            + "tables (nothing is hosted or joined), save a picture of each to BepInEx/Dorfgemeinschaft/gallery/ and "
            + "close the game.").Value;

        Localizer.Setting = Config.Bind(
            "Interface", "Language", LanguageSetting.Auto,
            "Language of the mod's own texts. Auto follows the game: German when the game is set to German, otherwise English.").Value;

        NetGame.PingKey = Config.Bind(
            "Interface", "PingKey", UnityEngine.KeyCode.G,
            "Key that pings the spot under the mouse in a multiplayer game, so the others find it quickly.").Value;

        var dumpUi = Config.Bind(
            "Debug", "DumpUi", false,
            "Development tool: wait for the main menu, write the game's interface to BepInEx/Dorfgemeinschaft/ui-dump.txt "
            + "and close the game. Runs in the sandbox.").Value;

        // A mistake in the mod's command-line options starts a normal game, with everything automatic off.
        if (!LaunchOptions.TryParse(Environment.GetCommandLineArgs(), out var launch, out var launchError))
        {
            Log.LogError($"Command line ignored: {launchError}.");
        }

        // One mode per start, in this order: local test game, development tools, multiplayer.
        var netGame = launch.Role != NetRole.None;
        var runAutopilot = autopilot.Mode != AutopilotMode.Off && !netGame;
        steamProbe &= !netGame && !runAutopilot;
        lobbySelfTest &= !netGame && !runAutopilot && !steamProbe;
        updateSelfTest &= !netGame && !runAutopilot && !steamProbe && !lobbySelfTest;
        menuGallery &= !netGame && !runAutopilot && !steamProbe && !lobbySelfTest && !updateSelfTest;
        dumpUi &= !netGame && !runAutopilot && !steamProbe && !lobbySelfTest && !updateSelfTest && !menuGallery;
        var multiplayer = (launch.Multiplayer || multiplayerSetting || lobbySelfTest || updateSelfTest || menuGallery)
            && !netGame && !runAutopilot && !steamProbe && !dumpUi;

        // Automatic and network games are real games, so they must never run on the player's own profile.
        var isolated = steamProbe || runAutopilot || netGame || multiplayer || dumpUi;
        var instanceName = multiplayer ? "multiplayer" : launch.Name;
        var sandboxActive = (sandbox.Value || isolated) && EnableSandbox(isolated, instanceName);

        if (recordSessions.Value || isolated)
        {
            EnableRecording(launch.Name);
        }

        if (netGame)
        {
            StartNetGame(launch, sandboxActive);
        }
        else if (multiplayer)
        {
            StartMultiplayer(launch, sandboxActive, lobbySelfTest, (checkForUpdates || updateSelfTest) && !menuGallery, updateSource, updateSelfTest, menuGallery);
        }
        else if (runAutopilot)
        {
            StartAutopilot(autopilot, sandboxActive);
        }
        else if (dumpUi && sandboxActive)
        {
            UiDump.Launch(DataDirectory);
        }
        else if (steamProbe && sandboxActive
            && TryPatch("steam", harmony => harmony.CreateClassProcessor(typeof(SteamCallbackIdentities)).Patch()))
        {
            SteamProbe.Launch(Path.Combine(DataDirectory, SteamProbe.ResultFileName), quitWhenDone: true);
        }
    }

    /// <summary>
    /// The hooks and the recorder deliberately outlive this component: Dorfromantik destroys the
    /// BepInEx manager object on scene changes unless it is hidden (HideManagerGameObject), and
    /// the mod must keep working either way. Only the open file is flushed on application exit.
    /// </summary>
    private void OnDestroy() =>
        Logger.LogDebug("Plugin component destroyed by the game; hooks stay active.");

    private void OnApplicationQuit() => recorder?.Dispose();

    /// <summary>
    /// Applies a group of hooks as one unit. If the game changed and a hook target is gone,
    /// nothing of the group stays patched and the game runs unmodified in that respect.
    /// </summary>
    private static bool TryPatch(string feature, Action<Harmony> apply)
    {
        var harmony = new Harmony(PluginId + "." + feature);
        try
        {
            apply(harmony);
        }
#pragma warning disable CA1031 // Any failure here means an incompatible game version; fall back to doing nothing.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            harmony.UnpatchSelf();
            var cause = ex.InnerException != null ? $" Cause: {ex.InnerException.GetType().Name}: {ex.InnerException.Message}" : string.Empty;
            Log.LogError($"{feature} disabled: this game version is not compatible with its hooks. {ex.GetType().Name}: {ex.Message}{cause}");
            return false;
        }

        Log.LogInfo($"{feature} enabled ({harmony.GetPatchedMethods().Count()} game methods hooked).");
        return true;
    }

    private void EnableRecording(string instanceName)
    {
        if (!TryPatch("recording", harmony => harmony.CreateClassProcessor(typeof(RecordingPatches)).Patch()))
        {
            return;
        }

        recorder = new GameRecorder(GameRecorder.DefaultDirectory, instanceName);
        RecordingPatches.Recorder = recorder;
    }

    private static bool EnableSandbox(bool isolatedRun, string instanceName)
    {
        if (!TryPatch("sandbox", SandboxPatches.Apply))
        {
            return false;
        }

        // Automated runs each get an empty profile, so they always start a new game; instances
        // running side by side are told apart by their name.
        var runName = "run-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)
            + (instanceName.Length == 0 ? string.Empty : "-" + instanceName);
        var profile = Path.Combine(DataDirectory, "sandbox", isolatedRun ? runName : "profile");
        Directory.CreateDirectory(profile);
        SandboxState.Activate(profile);
        Log.LogWarning($"Sandbox active: profile {profile}; Steam achievements, stats and leaderboards are not written.");
        return true;
    }

    private void StartAutopilot(AutopilotSettings settings, bool sandboxActive)
    {
        var resultPath = Path.Combine(DataDirectory, AutopilotRunner.ResultFileName);
        if (!sandboxActive || recorder == null)
        {
            Log.LogError("Autopilot not started: it needs both the sandbox and the recording hooks.");
            return;
        }

        SessionRecording? expected = null;
        var seed = settings.Seed;
        if (settings.Mode == AutopilotMode.Replay)
        {
            // Only a bare file name inside the recordings directory is accepted.
            var fileName = Path.GetFileName(settings.ReplayFile);
            expected = string.IsNullOrEmpty(fileName)
                ? null
                : GameRecorder.Load(Path.Combine(GameRecorder.DefaultDirectory, fileName), out _);
            if (expected == null || expected.OtherEventCount > 0)
            {
                Log.LogError($"Autopilot not started: '{settings.ReplayFile}' is missing, unreadable or contains discards/deletions.");
                return;
            }

            seed = expected.Session.GeneratorSeed;
        }

        if (!TryPatch("seed", harmony => harmony.CreateClassProcessor(typeof(GeneratorSeedPatch)).Patch()))
        {
            return;
        }

        GeneratorSeedPatch.NewGameSeed = seed;
        BootIntoClassicGame();

        if (File.Exists(resultPath))
        {
            File.Delete(resultPath);
        }

        AutopilotRunner.Launch(settings, recorder, expected, resultPath);
    }

    private void StartNetGame(LaunchOptions options, bool sandboxActive)
    {
        var resultPath = Path.Combine(DataDirectory, NetGame.ResultFileName(options.Name));
        if (File.Exists(resultPath))
        {
            File.Delete(resultPath);
        }

        if (!sandboxActive || recorder == null)
        {
            Log.LogError("Network game not started: it needs both the sandbox and the recording hooks.");
            return;
        }

        if (!EnableNetGames())
        {
            return;
        }

        var port = options.Port;
        var isHost = options.Role == NetRole.Host;
        var setup = new NetGameSetup(isHost, options.Name, $"{options.Role} '{options.Name}' on 127.0.0.1:{port}",
            () => isHost ? TcpTransport.Listen(port) : TcpTransport.Connect(port))
        {
            MaxPlayers = options.Players,
            AutoStartPlayers = options.Players,
            Seed = options.Seed,
            Moves = options.Moves,
            Bot = options.Bot,
            Fault = options.Fault,
            FaultAt = options.FaultAt,
            ResultPath = options.Bot ? resultPath : null,

            // Each local instance is another player with groups of its own.
            GroupDirectory = Path.Combine(DataDirectory, "test-groups", options.Name),
            Group = options.Group,
            Unlocks = options.Unlocks,
            Settings = options.Settings,
        };

        BootIntoClassicGame();
        TurnDisplay.Launch();
        NetGame.Launch(setup, recorder);
    }

    private void StartMultiplayer(
        LaunchOptions options, bool sandboxActive, bool selfTest, bool checkForUpdates, string updateSource, bool updateSelfTest, bool menuGallery)
    {
        if (!sandboxActive || recorder == null)
        {
            Log.LogError("Multiplayer not started: it needs both the sandbox and the recording hooks.");
            return;
        }

        if (!EnableNetGames()
            || !TryPatch("steam", harmony => harmony.CreateClassProcessor(typeof(SteamCallbackIdentities)).Patch()))
        {
            return;
        }

        // Only looks; the menu works without it.
        _ = TryPatch("start screen", harmony => harmony.CreateClassProcessor(typeof(MultiplayerMenuPatches)).Patch());
        BootIntoClassicGame();
        var selfTestResult = selfTest ? Path.Combine(DataDirectory, SteamLobby.SelfTestResultFileName) : null;
        if (selfTestResult != null && File.Exists(selfTestResult))
        {
            File.Delete(selfTestResult);
        }

        if (checkForUpdates)
        {
            UpdateService.Launch(updateSource);
        }
        else
        {
            Log.LogInfo(menuGallery ? "Updates: no check for the menu gallery." : "Updates: check switched off ([Updates] Check = false).");
        }

        TurnDisplay.Launch();
        var lobby = SteamLobby.Launch(recorder, options.JoinLobby, selfTestResult, menuGallery ? Path.Combine(DataDirectory, "gallery") : null);
        if (updateSelfTest)
        {
            UpdateSelfTest.Launch(lobby.Menu, Path.Combine(DataDirectory, UpdateSelfTest.ResultFileName));
        }
    }

    /// <summary>The hooks every network game needs, whatever carries its packets.</summary>
    private static bool EnableNetGames() =>
        TryPatch("progress freeze", harmony =>
        {
            harmony.CreateClassProcessor(typeof(ProgressFreezePatches)).Patch();
            harmony.CreateClassProcessor(typeof(RewardFreezePatch)).Patch();
        })
        && FreezeProgress()
        && TryPatch("group progress", harmony =>
        {
            harmony.CreateClassProcessor(typeof(ProgressBaselinePatch)).Patch();
            harmony.CreateClassProcessor(typeof(RotationCountPatch)).Patch();
            harmony.CreateClassProcessor(typeof(DealtRotationPatch)).Patch();
        })
        && TryPatch("seed", harmony =>
        {
            harmony.CreateClassProcessor(typeof(GeneratorSeedPatch)).Patch();
            harmony.CreateClassProcessor(typeof(GameModeSetup)).Patch();
        })
        && TryPatch("net", harmony =>
        {
            harmony.CreateClassProcessor(typeof(NetPatches)).Patch();
            harmony.CreateClassProcessor(typeof(TurnLockPatches)).Patch();
            harmony.CreateClassProcessor(typeof(SharedGamePatches)).Patch();
        });

    private static bool FreezeProgress()
    {
        SandboxState.FreezeProgress();
        Log.LogInfo("Challenges and rewards are frozen outside group games: multiplayer never uses or changes your own progress.");
        return true;
    }

    /// <summary>Skips the tutorial and boots straight into a Classic game (the game loads the last played mode behind the menu).</summary>
    private static void BootIntoClassicGame()
    {
        SandboxState.SetPreference("TutorialPlayed", 1);
        SandboxState.SetPreference("LastPlayedGameMode", (int)GameModeId.Classic);
    }
}

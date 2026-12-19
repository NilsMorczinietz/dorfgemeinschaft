using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Localization;
using Dorfgemeinschaft.Net;
using Dorfgemeinschaft.Plugin.Groups;
using Dorfgemeinschaft.Plugin.Net;
using Dorfgemeinschaft.Plugin.Ui;
using Dorfgemeinschaft.Plugin.Updates;
using Dorfgemeinschaft.Session;
using Dorfgemeinschaft.Settings;
using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Steam;

/// <summary>What the update lines of the screen show: from <see cref="UpdateService"/>, or made up by the gallery.</summary>
internal sealed class UpdateNotice
{
    public UpdateNotice(string version, bool starting, bool failed, Action begin, Action open)
    {
        Version = version;
        Starting = starting;
        Failed = failed;
        Begin = begin;
        Open = open;
    }

    public string Version { get; }

    public bool Starting { get; }

    public bool Failed { get; }

    public Action Begin { get; }

    public Action Open { get; }

    /// <summary>The notice while an update blocks play; null otherwise.</summary>
    public static UpdateNotice? Of(UpdateService? updates) =>
        updates != null && (updates.Result.BlocksPlay || updates.Starting) && updates.Result.Latest != null
            ? new UpdateNotice(updates.Result.Latest.Version.ToString(), updates.Starting, updates.Failed, updates.BeginUpdate, updates.OpenReleasePage)
            : null;
}

/// <summary>
/// Development tool ([Debug] MenuGallery): walks the multiplayer screen through every state it can
/// show (update, hosting, joining, groups, the running game, how games end) with made-up tables, and
/// saves a picture of each. Nothing is hosted or joined; the buttons of a made-up table do nothing.
/// </summary>
internal sealed partial class SteamLobby
{
    private const float GallerySettleSeconds = 1.2f;
    private const float GalleryCaptureGapSeconds = 0.4f;

    private static readonly string[] GalleryNewcomers = { "Tim" };

    private string? galleryFolder;
    private GalleryState? gallery;
    private List<GalleryScene>? galleryScenes;
    private int galleryStep = -2;
    private float galleryStepSince = -1f;
    private bool galleryCaptured;

    private void RunGallery()
    {
        var now = Time.realtimeSinceStartup;
        if (galleryStepSince < 0f)
        {
            galleryStepSince = now;
            galleryScenes = GalleryScenes();
            Directory.CreateDirectory(galleryFolder!);
            foreach (var old in Directory.GetFiles(galleryFolder!, "*.png"))
            {
                File.Delete(old);
            }
        }

        var waited = now - galleryStepSince;
        if (menu.GaveUp)
        {
            FinishGallery("FAILED", "the multiplayer menu could not be built from the game's interface");
            return;
        }

        switch (galleryStep)
        {
            case -2 when menu.IsBuilt && waited > 4f:
                // The start screen with the multiplayer tab at its right edge, before anything is set.
                gallery = new GalleryState();
                stage = Stage.Idle;
                message = null;
                Capture("00-startbildschirm");
                NextGalleryStep();
                break;
            case -1 when waited > GalleryCaptureGapSeconds:
                menu.Open();
                NextGalleryStep();
                ShowScene(galleryScenes![0]);
                break;
            case >= 0 when galleryStep < galleryScenes!.Count:
                var scene = galleryScenes[galleryStep];
                var settle = scene.Place == GalleryPlace.Menu ? GallerySettleSeconds : 2f * GallerySettleSeconds;
                if (!galleryCaptured && waited > settle)
                {
                    if (scene.Place == GalleryPlace.Menu && !menu.IsOpen)
                    {
                        FinishGallery("FAILED", $"the screen closed before '{scene.Name}'");
                        return;
                    }

                    Capture((galleryStep + 1).ToString("00", CultureInfo.InvariantCulture) + "-" + scene.Name);
                    galleryCaptured = true;
                }
                else if (galleryCaptured && waited > settle + GalleryCaptureGapSeconds)
                {
                    NextGalleryStep();
                    if (galleryStep < galleryScenes.Count)
                    {
                        ShowScene(galleryScenes[galleryStep]);
                    }
                }

                break;
            case >= 0:
                FinishGallery("OK", $"{galleryScenes!.Count + 1} pictures");
                return;
        }

        if (waited > 60f)
        {
            FinishGallery("FAILED", $"stuck in step {galleryStep}");
        }
    }

    private void ShowScene(GalleryScene scene)
    {
        gallery = new GalleryState();
        stage = Stage.Idle;
        message = null;
        ResetLobbyPages();
        joinAfterCheck = 0;
        groupNameDraft = null;
        groupToDelete = null;
        openTables.Clear();
        gallery.Groups = GalleryGroups(NetGame.NewPlayerProgress);
        groupPictures = new Dictionary<Guid, Texture2D?> { [gallery.Groups[0].Id] = GalleryPicture() };
        scene.Apply(this, gallery);

        // Where the scene is seen: the multiplayer screen, the start screen, the board or the rewards screen.
        TurnDisplay.StandIn = scene.Place == GalleryPlace.Board ? gallery.Table : null;
        var mainMenu = MainMenuUi.Instance;
        switch (scene.Place)
        {
            case GalleryPlace.Menu:
                menu.Open();
                break;
            case GalleryPlace.Start when mainMenu != null:
                mainMenu.SwitchToScreen(MainMenuScreenType.NavigationBar);
                break;
            case GalleryPlace.Board when mainMenu != null:
                mainMenu.SwitchToScreen(MainMenuScreenType.None);
                break;
            case GalleryPlace.Game when mainMenu != null:
                mainMenu.SwitchToScreen(scene.Screen);
                if (scene.Confirmation != Dorfromantik.UI.MainMenu.ConfirmationScreenType.None)
                {
                    mainMenu.ShowConfirmationScreen(scene.Confirmation);
                }

                break;
            case GalleryPlace.Rewards:
                var shown = gallery.Table?.LobbyGroup?.Progress ?? GroupProgress.Empty;
                // Made-up counters may be raised by the game to the level's start; that is all the check would find.
                var problem = ProgressBridge.Apply(shown);
                ProgressBridge.RefreshRewardsScreen();
                if (problem != null)
                {
                    Plugin.Log.LogInfo($"Menu gallery: made-up progress adjusted by the game ({problem}).");
                }

                if (!menu.OpenRewards())
                {
                    Plugin.Log.LogWarning("Menu gallery: the rewards screen cannot be opened.");
                }

                break;
        }
    }

    private void NextGalleryStep()
    {
        galleryStep++;
        galleryStepSince = Time.realtimeSinceStartup;
        galleryCaptured = false;
    }

    private void Capture(string name) =>
        ScreenCapture.CaptureScreenshot(Path.Combine(galleryFolder!, name + ".png"), 1);

    private void FinishGallery(string result, string text)
    {
        try
        {
            File.WriteAllLines(Path.Combine(galleryFolder!, "result.txt"), new[] { result, "message: " + text });
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            Plugin.Log.LogError($"Menu gallery: could not write the result: {ex.Message}");
        }

        Plugin.Log.LogInfo($"Menu gallery {result}: {text}");
        galleryFolder = null;
        gallery = null;
        TurnDisplay.StandIn = null;
        Application.Quit();
    }

    /// <summary>Every state, in the order a player meets them.</summary>
    private static List<GalleryScene> GalleryScenes()
    {
        var everything = NetGame.NewPlayerProgress;
        var friends = GalleryGroup(everything, "Mara", "Jonas", "Lea");
        var withOpenGame = GalleryGroup(everything, "Mara", "Jonas", "Lea", open: true);
        var hostLobby = new[] { Seat(0, "Mara"), Seat(1, "Jonas"), Seat(2, "Lea") };

        return new List<GalleryScene>
        {
            // Before a table: the update check comes first.
            new("bereit", (_, _) => { }),
            new("gruppe-gruenden", (l, g) => l.groupNameDraft = Localizer.F(UiText.NewGroupDefault, g.Groups.Count + 1)),
            new("gruppe-loeschen", (l, g) => l.groupToDelete = g.Groups[0]),
            new("offene-gruppe-bei-freund", (l, g) => l.openTables[g.Groups[1].Id] = new SeenTable(1, "Tim", 2, 0f)),
            new("update-wird-geprueft", (_, g) => g.Checking = true),
            new("einladung-wartet-auf-pruefung", (l, g) =>
            {
                g.Checking = true;
                l.joinAfterCheck = 1;
            }),
            new("update-noetig", (_, g) => g.Update = GalleryUpdate(starting: false, failed: false)),
            new("update-fehlgeschlagen", (_, g) => g.Update = GalleryUpdate(starting: false, failed: true)),
            new("update-startet", (_, g) => g.Update = GalleryUpdate(starting: true, failed: false)),
            new("spiel-wird-eroeffnet", (l, _) => l.stage = Stage.Creating),
            new("beitreten", (l, _) => l.stage = Stage.Joining),

            // The host's lobby: which group plays, and what the host can choose.
            new("host-allein-neue-gruppe", (l, g) => l.AtTable(g, Table.Host(new[] { Seat(0, "Mara") }, GroupPlan.NewGroup, null, everything))),
            new("host-neue-gruppe-mit-freunden", (l, g) => l.AtTable(g, Table.Host(hostLobby, GroupPlan.NewGroup, null, everything))),
            new("host-bekannte-gruppe-neue-partie", (l, g) => l.AtTable(g, Table.Host(hostLobby, GroupPlan.NewGame, friends, everything))),
            new("host-bekannte-gruppe-offene-partie", (l, g) => l.AtTable(g, Table.Host(hostLobby, GroupPlan.Continue, withOpenGame, everything))),
            new("host-neue-partie-bestaetigen", (l, g) =>
            {
                l.AtTable(g, Table.Host(hostLobby, GroupPlan.Continue, withOpenGame, everything));
                l.askNewGame = true;
            }),
            new("host-offene-partie-zurueckgestellt", (l, g) => l.AtTable(g, Table.Host(hostLobby, GroupPlan.NewGame, withOpenGame, everything, setAside: true))),

            // The host chooses how the next game is played; everyone sees it.
            new("host-modus-schnell", (l, g) => l.AtTable(g, Table.Host(hostLobby, GroupPlan.NewGame, friends, everything, settings: GameSettings.ForMode(SharedMode.Quick)))),
            new("host-modus-schwierig", (l, g) => l.AtTable(g, Table.Host(hostLobby, GroupPlan.NewGame, friends, everything, settings: GameSettings.ForMode(SharedMode.Hard)))),
            new("host-eigener-modus", (l, g) => l.AtTable(g, Table.Host(hostLobby, GroupPlan.NewGame, friends, everything, settings: GalleryRules))),
            new("host-regeln-anpassen", (l, g) =>
            {
                l.AtTable(g, Table.Host(hostLobby, GroupPlan.NewGame, friends, everything, settings: GalleryRules));
                l.lobbyPage = LobbyPage.Rules;
            }),
            new("gast-eigener-modus", (l, g) => l.AtTable(g, Table.Guest(hostLobby, 1, GroupPlan.NewGame, friends, everything, GalleryRules))),
            new("gast-regeln-ansehen", (l, g) =>
            {
                l.AtTable(g, Table.Guest(hostLobby, 1, GroupPlan.NewGame, friends, everything, GalleryRules));
                l.lobbyPage = LobbyPage.Rules;
            }),

            // The group's history, for everyone at the table.
            new("verlauf", (l, g) =>
            {
                l.AtTable(g, Table.Host(hostLobby, GroupPlan.NewGame, friends, everything));
                l.lobbyPage = LobbyPage.History;
            }),
            new("verlauf-seite-2", (l, g) =>
            {
                l.AtTable(g, Table.Guest(hostLobby, 1, GroupPlan.NewGame, friends, everything));
                l.lobbyPage = LobbyPage.History;
                l.historyPage = 1;
            }),
            new("verlauf-partie-details", (l, g) =>
            {
                l.AtTable(g, Table.Host(hostLobby, GroupPlan.NewGame, friends, everything));
                l.lobbyPage = LobbyPage.History;
                l.shownGame = friends.History[friends.History.Count - 2];
            }),
            new("host-neuling-in-der-gruppe", (l, g) => l.AtTable(g, Table.Host(
                hostLobby.Append(Seat(3, "Tim")).ToArray(), GroupPlan.NewGame, friends, everything, newcomers: GalleryNewcomers))),
            new("host-mitglieder-fehlen", (l, g) => l.AtTable(g, Table.Host(new[] { Seat(0, "Mara") }, GroupPlan.NewGame, friends, everything))),
            new("host-gruppenstand-wird-abgeglichen", (l, g) => l.AtTable(g, Table.Host(hostLobby, GroupPlan.NewGame, friends, everything, waiting: true))),

            // A guest's view of the same lobby.
            new("gast-verbindet", (l, g) => l.AtTable(g, Table.Guest(Array.Empty<PlayerSeat>(), 1, null, null, everything))),
            new("gast-wartet-auf-angebot", (l, g) => l.AtTable(g, Table.Guest(hostLobby, 1, null, null, everything))),
            new("gast-neue-gruppe", (l, g) => l.AtTable(g, Table.Guest(hostLobby, 1, GroupPlan.NewGroup, null, everything))),
            new("gast-bekannte-gruppe", (l, g) => l.AtTable(g, Table.Guest(hostLobby, 1, GroupPlan.NewGame, friends, everything))),
            new("gast-offene-partie", (l, g) => l.AtTable(g, Table.Guest(hostLobby, 1, GroupPlan.Continue, withOpenGame, everything))),

            // The game itself (the screen in the main menu while the board runs behind it).
            new("partie-wird-vorbereitet", (l, g) => l.AtTable(g, Table.Playing(hostLobby, 0, isHost: true, playing: false, everything))),
            new("partie-wird-fortgesetzt", (l, g) => l.AtTable(g, Table.Playing(hostLobby, 0, isHost: true, playing: true, everything, restoring: (41, 64)))),
            new("host-im-spiel", (l, g) => l.AtTable(g, Table.Playing(
                new[] { Seat(0, "Mara"), Seat(1, "Jonas"), Seat(2, "Lea", SeatStatus.CatchingUp), Seat(3, "Tim", SeatStatus.Left) },
                0, isHost: true, playing: true, everything, current: 1))),
            new("gast-im-spiel", (l, g) => l.AtTable(g, Table.Playing(hostLobby, 1, isHost: false, playing: true, everything, current: 1))),
            new("fortgesetzt-mit-luecke", (l, g) => l.AtTable(g, Table.Playing(hostLobby, 0, isHost: true, playing: true, everything, skipped: 3))),

            // How a game ends, told on the screen afterwards.
            new("ende-landschaft-fertig", (l, _) => l.Ended(GameOutcome.GameOver(120, 2450, new[]
            {
                new PlayerTally("Mara", 30, 640),
                new PlayerTally("Jonas", 31, 610),
                new PlayerTally("Lea", 30, 650),
                new PlayerTally("Tim", 29, 550),
            }))),
            new("ende-host-hat-beendet", (l, _) => l.Ended(GameOutcome.Of(OutcomeKind.EndedByHost).WithSavedGame())),
            new("ende-selbst-verlassen", (l, _) => l.Ended(GameOutcome.Of(OutcomeKind.Left).WithSavedGame())),
            new("ende-verbindung-weg", (l, _) => l.Ended(GameOutcome.Of(OutcomeKind.HostLost).WithSavedGame())),
            new("abgelehnt-andere-version", (l, _) => l.Says(() => GameOutcome.Rejected(RejectReason.ModVersionMismatch, "0.1.1").Describe(Localizer.Language))),
            new("abgelehnt-tisch-voll", (l, _) => l.Says(() => GameOutcome.Rejected(RejectReason.GameFull, string.Empty).Describe(Localizer.Language))),
            new("abgelehnt-laeuft-schon", (l, _) => l.Says(() => GameOutcome.Rejected(RejectReason.GameAlreadyRunning, string.Empty).Describe(Localizer.Language))),
            new("beitreten-andere-mod-version", (l, _) => l.Says(() => Localizer.F(UiText.OtherModVersion, "0.1.1", Plugin.ModVersion))),
            new("beitreten-keine-mod-lobby", (l, _) => l.Says(() => Localizer.T(UiText.NotAModGame))),
            new("abgelehnt-nicht-eingeladen", (l, _) => l.Says(() => GameOutcome.Rejected(RejectReason.NotInvited, string.Empty).Describe(Localizer.Language))),
            new("steam-overlay-aus", (l, g) =>
            {
                l.AtTable(g, Table.Host(hostLobby, GroupPlan.NewGame, friends, everything));
                l.message = () => Localizer.T(UiText.OverlayOff);
            }),
            new("steam-nicht-erreichbar", (l, _) =>
            {
                l.stage = Stage.Unavailable;
                l.message = () => Localizer.T(UiText.SteamUnavailable);
            }),

            // Outside the multiplayer screen: the start screen and the board while a table is open,
            // and the game's rewards screen with the group's unlocks.
            new("startbildschirm-in-der-lobby", (l, g) => l.AtTable(g, Table.Host(hostLobby, GroupPlan.NewGame, friends, everything)), GalleryPlace.Start),
            new("startbildschirm-neue-gruppe", (l, g) => l.AtTable(g, Table.Host(new[] { Seat(0, "Mara") }, GroupPlan.NewGroup, null, everything)), GalleryPlace.Start),
            new("startbildschirm-partie-laeuft", (l, g) => l.AtTable(g, Table.Playing(hostLobby, 0, isHost: true, playing: true, everything, group: friends)), GalleryPlace.Start),
            new("brett-host-vor-dem-start", (l, g) => l.AtTable(g, Table.Host(new[] { Seat(0, "Mara") }, GroupPlan.NewGroup, null, everything)), GalleryPlace.Board),
            new("brett-gast-vor-dem-start", (l, g) => l.AtTable(g, Table.Guest(hostLobby, 1, GroupPlan.NewGame, friends, everything)), GalleryPlace.Board),
            new("freischaltungen-der-gruppe", (l, g) => l.AtTable(g, Table.Host(hostLobby, GroupPlan.NewGame, friends, everything)), GalleryPlace.Rewards),

            // The game's own screens, for comparing texts and design.
            Original("original-spielauswahl", MainMenuScreenType.GameSelection),
            Original("original-klassisch", MainMenuScreenType.GameSelection_Classic),
            Original("original-eigene-regeln", MainMenuScreenType.GameSelection_Custom),
            Original("original-eigene-regeln-einstellen", MainMenuScreenType.CustomMode_Configuration),
            Original("original-belohnungen", MainMenuScreenType.Rewards),
            Original("original-einstellungen", MainMenuScreenType.Settings),
            Original("original-einstellungen-sonstiges", MainMenuScreenType.Settings_Other),
            Original("original-ranglisten", MainMenuScreenType.LeaderboardScreen),
            Original("original-neuigkeiten", MainMenuScreenType.NewsSection),
            Original("original-mitwirkende", MainMenuScreenType.Credits),
            Original("original-frage-neues-spiel", MainMenuScreenType.NavigationBar, Dorfromantik.UI.MainMenu.ConfirmationScreenType.StartNewOrContinuePrevious),
            Original("original-frage-spielstand-loeschen", MainMenuScreenType.NavigationBar, Dorfromantik.UI.MainMenu.ConfirmationScreenType.DeleteSaveGame),
            Original("original-frage-beenden", MainMenuScreenType.NavigationBar, Dorfromantik.UI.MainMenu.ConfirmationScreenType.QuitGame),
        };
    }

    private static GalleryScene Original(
        string name, MainMenuScreenType screen, Dorfromantik.UI.MainMenu.ConfirmationScreenType confirmation = Dorfromantik.UI.MainMenu.ConfirmationScreenType.None) =>
        new GalleryScene(name, (_, _) => { }, GalleryPlace.Game) { Screen = screen, Confirmation = confirmation };

    private void AtTable(GalleryState state, Table table)
    {
        stage = Stage.InGame;
        state.Table = table;
    }

    private void Ended(GameOutcome outcome) => ShowOutcome(outcome, "Mara");

    private void Says(Func<string> notice) => message = notice;

    private static UpdateNotice GalleryUpdate(bool starting, bool failed) =>
        new UpdateNotice("0.2.0", starting, failed, () => { }, () => { });

    private static PlayerSeat Seat(int index, string name, SeatStatus status = SeatStatus.Playing) => new PlayerSeat(index, name, status);

    /// <summary>A group of friends who have played a few evenings: a third of the rewards unlocked, every other challenge a level up.</summary>
    private static Group GalleryGroup(GroupProgress everything, string first, string second, string third, bool open = false, string? title = null)
    {
        var rewards = everything.Rewards.Keys
            .Select((id, i) => new KeyValuePair<string, int>(id, i % 3 == 0 ? GroupProgress.RewardCompleted : everything.Rewards[id]));
        var challenges = everything.Challenges
            .Select((entry, i) => new KeyValuePair<int, ChallengeProgress>(
                entry.Key, entry.Value.Level == 0 && i % 2 == 0 ? new ChallengeProgress(1, 0) : entry.Value));
        var progress = new GroupProgress(rewards, challenges);
        var members = new[] { first, second, third }
            .Select((name, i) => new GroupMember("name:" + name.ToLowerInvariant(), name, 1_766_000_000L + i));
        var openGame = open ? new OpenGame(Guid.NewGuid(), 4711, progress, 1_766_000_000L, 1_766_003_600L, 64, 1830) : null;
        var history = GalleryHistory(first, second, third);
        return new Group(Guid.NewGuid(), 1_765_000_000L, 1_766_003_600L, members, progress, openGame, Array.Empty<Guid>(),
            history.Count(r => r.Ending == GameEnding.Finished), history.Max(r => r.Score), title, history);
    }

    /// <summary>Custom rules as a group might play them: more water, no trains, a bigger stack.</summary>
    private static GameSettings GalleryRules => GameSettings.ForMode(SharedMode.Custom)
        .WithRule(CustomRule.Water, 8).WithRule(CustomRule.TrainTracks, 1).WithRule(CustomRule.TileStackHeight, 6);

    /// <summary>Nine evenings of a group, two weeks apart from each other at most: every mode, one game dropped.</summary>
    private static List<GameRecord> GalleryHistory(string first, string second, string third)
    {
        var games = new (SharedMode Mode, bool Finished, int Tiles, int Score, int Unlocked)[]
        {
            (SharedMode.Classic, true, 118, 2410, 3), (SharedMode.Classic, true, 131, 2890, 2), (SharedMode.Quick, true, 40, 980, 0),
            (SharedMode.Classic, false, 37, 610, 1), (SharedMode.Hard, true, 76, 1450, 0), (SharedMode.Classic, true, 142, 3120, 2),
            (SharedMode.Quick, true, 40, 1130, 0), (SharedMode.Custom, true, 96, 2260, 0), (SharedMode.Classic, true, 125, 2740, 1),
        };
        var names = new[] { first, second, third };
        var start = new DateTimeOffset(2026, 11, 20, 19, 30, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        return games.Select((game, i) =>
        {
            var began = start + (i * 3L * 86_400_000L) + (i % 2 * 3_600_000L);
            var players = names.Select((name, n) => new PlayerTally(name, (game.Tiles / 3) + (n < game.Tiles % 3 ? 1 : 0), (game.Score / 3) + ((n - 1) * 37 * (i % 3)))).ToArray();
            var settings = game.Mode == SharedMode.Custom ? GalleryRules : GameSettings.ForMode(game.Mode);
            return new GameRecord(new Guid(i + 1, 0, 0, new byte[8]), began, began + (game.Tiles * 25_000L), settings,
                game.Finished ? GameEnding.Finished : GameEnding.Abandoned, game.Score, game.Tiles, game.Unlocked, players);
        }).ToList();
    }

    /// <summary>A board picture from an earlier test run (tools/group-test.sh), so the first card shows one; else the game's default picture.</summary>
    private static Texture2D? GalleryPicture()
    {
        var runs = Path.Combine(Plugin.DataDirectory, "test-groups");
        if (!Directory.Exists(runs))
        {
            return null;
        }

        foreach (var file in Directory.GetFiles(runs, "*.picture", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
        {
            if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out var id)
                && GroupPictures.Texture(new GroupStore(Path.GetDirectoryName(file)!), id) is { } picture)
            {
                return picture;
            }
        }

        return null;
    }

    /// <summary>The cards of a player with a few groups: a named one with an open game, one named after its players, a new one.</summary>
    private static List<Group> GalleryGroups(GroupProgress everything) => new List<Group>
    {
        GalleryGroup(everything, "Mara", "Jonas", "Lea", open: true, title: "Abendrunde"),
        GalleryGroup(everything, "Tim", "Anna", "Ben"),
        Group.New(Guid.NewGuid(), 1_766_000_000L, GroupProgress.Empty, "Wochenende"),
    };

    private enum GalleryPlace
    {
        Menu,
        Start,
        Board,
        Rewards,
        Game,
    }

    private sealed class GalleryScene
    {
        public GalleryScene(string name, Action<SteamLobby, GalleryState> apply, GalleryPlace place = GalleryPlace.Menu)
        {
            Name = name;
            Apply = apply;
            Place = place;
        }

        public string Name { get; }

        public GalleryPlace Place { get; }

        /// <summary>For <see cref="GalleryPlace.Game"/>: the game's screen, and a question on top of it.</summary>
        public MainMenuScreenType Screen { get; set; }

        public Dorfromantik.UI.MainMenu.ConfirmationScreenType Confirmation { get; set; }

        public Action<SteamLobby, GalleryState> Apply { get; }
    }

    /// <summary>What the gallery puts in place of the real game and update check.</summary>
    private sealed class GalleryState
    {
        public Table? Table { get; set; }

        public bool Checking { get; set; }

        public UpdateNotice? Update { get; set; }

        /// <summary>The group cards shown instead of this computer's groups.</summary>
        public List<Group> Groups { get; set; } = new List<Group>();
    }

    /// <summary>A made-up table; its buttons do nothing.</summary>
    private sealed class Table : ILobbyView
    {
        private Table(IReadOnlyList<PlayerSeat> seats, int localPlayer, bool isHost, GroupProgress everything)
        {
            Seats = seats;
            LocalPlayer = localPlayer;
            IsHost = isHost;
            Everything = everything;
        }

        public IReadOnlyList<PlayerSeat> Seats { get; }

        public int LocalPlayer { get; }

        public int CurrentPlayer { get; private set; }

        public bool IsHost { get; }

        public bool InLobby { get; private set; }

        public bool IsPlaying { get; private set; }

        public int PlayerCount => Seats.Count(s => s.Present);

        public bool CanStartGame => IsHost && InLobby && PlayerCount >= 2;

        public bool HasFreeSeat => Seats.Any(s => !s.Present);

        public GroupPlan? LobbyPlan { get; private set; }

        public Group? LobbyGroup { get; private set; }

        public bool WaitingForGroups { get; private set; }

        public IReadOnlyList<string> Newcomers { get; private set; } = Array.Empty<string>();

        public (int Done, int Total)? Restoring { get; private set; }

        public int RestoreSkipped { get; private set; }

        public GroupProgress Everything { get; }

        public GameSettings LobbySettings { get; private set; } = GameSettings.Classic;

        public bool CanChooseSettings => IsHost && InLobby && LobbyPlan != GroupPlan.Continue && !WaitingForGroups;

        public GameSettings? RememberedRules { get; private set; }

        public bool OpenGameSetAside { get; private set; }

        public static Table Host(
            IReadOnlyList<PlayerSeat> seats, GroupPlan plan, Group? group, GroupProgress everything, IReadOnlyList<string>? newcomers = null, bool waiting = false,
            GameSettings? settings = null, bool setAside = false) =>
            new Table(seats, 0, isHost: true, everything)
            {
                InLobby = true,
                LobbyPlan = plan,
                LobbyGroup = group,
                Newcomers = newcomers ?? Array.Empty<string>(),
                WaitingForGroups = waiting,
                LobbySettings = settings ?? (plan == GroupPlan.Continue && group?.Open is { } open ? open.Settings : GameSettings.Classic),
                OpenGameSetAside = setAside,
            };

        public static Table Guest(IReadOnlyList<PlayerSeat> seats, int localPlayer, GroupPlan? plan, Group? group, GroupProgress everything, GameSettings? settings = null) =>
            new Table(seats, localPlayer, isHost: false, everything)
            {
                InLobby = true,
                LobbyPlan = plan,
                LobbyGroup = group,
                LobbySettings = settings ?? GameSettings.Classic,
            };

        public static Table Playing(
            IReadOnlyList<PlayerSeat> seats, int localPlayer, bool isHost, bool playing, GroupProgress everything,
            int current = 0, (int, int)? restoring = null, int skipped = 0, Group? group = null) =>
            new Table(seats, localPlayer, isHost, everything)
            {
                LobbyGroup = group,
                IsPlaying = playing,
                CurrentPlayer = current,
                Restoring = restoring,
                RestoreSkipped = skipped,
            };

        public void Leave()
        {
        }

        public void ChangeGroup()
        {
        }

        // The gallery's table follows the host's choices, so that its screens can be tried by hand too.
        public void ChooseSettings(GameSettings settings)
        {
            if (CanChooseSettings && settings != null)
            {
                LobbySettings = settings;
                RememberedRules = settings.Mode == SharedMode.Custom ? settings : RememberedRules;
            }
        }

        public void PlanNewGame()
        {
            if (IsHost && LobbyPlan == GroupPlan.Continue)
            {
                LobbyPlan = GroupPlan.NewGame;
                OpenGameSetAside = true;
            }
        }

        public void KeepOpenGame()
        {
            if (OpenGameSetAside && LobbyGroup?.Open is { } open)
            {
                LobbyPlan = GroupPlan.Continue;
                OpenGameSetAside = false;
                LobbySettings = open.Settings;
            }
        }

        public void StartGame()
        {
        }
    }
}

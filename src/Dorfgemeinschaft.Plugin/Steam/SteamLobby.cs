using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Localization;
using Dorfgemeinschaft.Plugin.Net;
using Dorfgemeinschaft.Plugin.Recording;
using Dorfgemeinschaft.Plugin.Ui;
using Dorfgemeinschaft.Plugin.Updates;
using Dorfgemeinschaft.Session;
using Steamworks;
using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Steam;

/// <summary>
/// Multiplayer over Steam: hosts a friends-only lobby for a group, lets the player invite friends
/// through the Steam overlay, joins a lobby after an accepted invitation or from a friend's open
/// table (<c>SteamLobby.Friends.cs</c>), and hands the lobby to a
/// <see cref="NetGame"/>. What the player sees and clicks is described by <see cref="BuildContent"/>
/// and shown as a screen of the game's main menu (<see cref="MultiplayerMenu"/>); a simple panel
/// (F8 hides it) stands in if the game's interface cannot be used.
/// </summary>
[SuppressMessage("Design", "CA1001", Justification = "Unity component; Steam handlers are disposed in OnDestroy.")]
internal sealed partial class SteamLobby : MonoBehaviour
{
    /// <summary>Lobby data key that marks a lobby of this mod; the value is the mod version.</summary>
    private const string LobbyMarker = "dorfgemeinschaft";

    private const int MaxPlayers = 4;
    private const float SteamTimeoutSeconds = 30f;
    private const float PanelWidth = 340f;

    private static readonly Color Hint = new Color(1f, 1f, 1f, 0.6f);
    private static readonly Color Notice = new Color(1f, 0.85f, 0.55f);

    private int memberCount;
    private GameRecorder recorder = null!;
    private MultiplayerMenu menu = null!;
    private ulong joinAfterStart;

    /// <summary>An invitation accepted while the update check was still running.</summary>
    private ulong joinAfterCheck;
    private CallResult<LobbyCreated>? created;
    private CallResult<LobbyEnter>? joined;
    private Callback<GameLobbyJoinRequested>? joinRequested;
    private Stage stage = Stage.WaitingForSteam;
    private ulong lobbyId;
    private ulong selfId;
    /// <summary>Last notice for the player; a function, so it follows a change of language.</summary>
    private Func<string>? message;

    // How the last game ended and what each player added; the rows show while that is the message.
    private Func<string>? outcomeMessage;
    private IReadOnlyList<PlayerTally> outcomeTally = Array.Empty<PlayerTally>();
    private string outcomeSelf = string.Empty;
    private bool resultAbove;
    private float nextMemberRefresh;
    private bool hidden;

    /// <summary>The host asked for a new game although the group has an open one: confirm first.</summary>
    private bool confirmDiscard;
    private GUIStyle? title;
    private GUIStyle? text;
    private GUIStyle? small;
    private string? selfTestResultPath;
    private float selfTestStepSince = -1f;
    private int selfTestStep;

    private enum Stage
    {
        WaitingForSteam,
        Unavailable,
        Idle,
        Creating,
        Joining,
        InGame,
    }

    public static string SelfTestResultFileName => "lobby-selftest-result.txt";

    public MultiplayerMenu Menu => menu;

    /// <param name="recorder">Recorder of the running game.</param>
    /// <param name="joinAfterStart">Lobby from an invitation accepted while the game was closed.</param>
    /// <param name="selfTestResultPath">Development check: host a lobby, look at it, leave, report to this file and quit.</param>
    /// <param name="galleryFolder">Development tool: show every state of the screen with made-up tables, save a picture of each here and quit.</param>
    public static SteamLobby Launch(GameRecorder recorder, ulong? joinAfterStart, string? selfTestResultPath = null, string? galleryFolder = null)
    {
        var holder = new GameObject(Plugin.Name + ".SteamLobby") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(holder);
        var lobby = holder.AddComponent<SteamLobby>();
        lobby.recorder = recorder;
        lobby.joinAfterStart = joinAfterStart ?? 0;
        lobby.selfTestResultPath = selfTestResultPath;
        lobby.galleryFolder = galleryFolder;
        lobby.menu = MultiplayerMenu.Launch(lobby.BuildContent, lobby.BuildStatus, lobby.BuildBoardNotice);
        return lobby;
    }

    private void Update()
    {
        if (selfTestResultPath != null)
        {
            RunSelfTest();
        }

        if (galleryFolder != null && stage != Stage.WaitingForSteam)
        {
            // The gallery sets the stage itself; nothing real may change it underneath.
            RunGallery();
            return;
        }

        switch (stage)
        {
            case Stage.WaitingForSteam when SteamManager.Initialized:
                ConnectToSteam();
                break;
            case Stage.WaitingForSteam when Time.realtimeSinceStartup > SteamTimeoutSeconds:
                stage = Stage.Unavailable;
                message = () => Localizer.T(UiText.SteamUnavailable);
                break;
            case Stage.InGame when NetGame.Active == null:
                // The game ended or was left; its transport has left the lobby. The game saved its group.
                stage = Stage.Idle;
                lobbyId = 0;
                groupList = null;
                // Who left on their own knows it; only an end that happened to them is worth a line.
                var outcome = NetGame.LastOutcome;
                if (outcome.Kind == OutcomeKind.Left || outcome.Kind == OutcomeKind.None)
                {
                    message = null;
                }
                else
                {
                    ShowOutcome(outcome, OwnName());
                }

                break;
            case Stage.InGame when Time.realtimeSinceStartup >= nextMemberRefresh:
                RefreshMembers();
                break;
            case Stage.Idle when joinAfterCheck != 0 && !UpdateService.IsChecking:
                var lobby = joinAfterCheck;
                joinAfterCheck = 0;
                Join(lobby);
                break;
            case Stage.Idle when menu.IsOpen && Time.realtimeSinceStartup >= nextFriendScan:
                ScanFriends();
                break;
        }
    }

    /// <summary>Walks through what the buttons do, without a second player: host, check the lobby, leave.</summary>
    private void RunSelfTest()
    {
        var now = Time.realtimeSinceStartup;
        if (selfTestStepSince < 0f)
        {
            selfTestStepSince = now;
        }

        var waited = now - selfTestStepSince;
        var net = NetGame.Active;
        string? failure = null;
        switch (selfTestStep)
        {
            case 0 when menu.GaveUp:
                failure = "the multiplayer menu could not be built from the game's interface";
                break;
            case 0 when stage == Stage.Idle && menu.IsBuilt && waited > 3f:
                // The start screen with the multiplayer tab at its right edge.
                ScreenCapture.CaptureScreenshot(System.IO.Path.ChangeExtension(selfTestResultPath, null) + "-home.png", 1);
                NextSelfTestStep();
                break;
            case 1 when waited > 1f:
                menu.Open();
                NextSelfTestStep();
                break;
            case 2 when menu.IsOpen && waited > 1.5f:
                // The screen as it first appears, and then (step 2) with a hosted lobby.
                ScreenCapture.CaptureScreenshot(System.IO.Path.ChangeExtension(selfTestResultPath, null) + "-menu.png", 1);
                NextSelfTestStep();
                break;
            case 3 when waited > 1f:
                Host();
                NextSelfTestStep();
                break;
            case 4 when stage == Stage.InGame && net != null && memberCount == 1 && net.Seats.Count == 1 && waited > 3f:
                failure = menu.IsOpen ? null : "the multiplayer screen closed while hosting";
                ScreenCapture.CaptureScreenshot(System.IO.Path.ChangeExtension(selfTestResultPath, ".png"), 1);
                NextSelfTestStep();
                break;
            case 5 when net != null && waited > 1f:
                failure = !net.IsHost || !net.InLobby || net.CanStartGame || net.PlayerCount != 1
                    ? $"unexpected lobby state: {net.Status}"
                    : SteamNative.GetLobbyOwner(SteamNative.Matchmaking(), lobbyId) != selfId ? "the lobby has another owner" : null;
                net.Leave();
                NextSelfTestStep();
                break;
            case 6 when stage == Stage.Idle && NetGame.Active == null && waited > 1f:
                FinishSelfTest(true, "menu entry and screen built, lobby hosted from it, shown with one member and left");
                return;
        }

        if (stage == Stage.Unavailable || failure != null || waited > 60f)
        {
            FinishSelfTest(false, failure ?? $"stuck in step {selfTestStep}, stage {stage}: {message?.Invoke()}");
        }
    }

    private void NextSelfTestStep()
    {
        selfTestStep++;
        selfTestStepSince = Time.realtimeSinceStartup;
    }

    private void FinishSelfTest(bool success, string text)
    {
        try
        {
            System.IO.File.WriteAllLines(selfTestResultPath!, new[] { success ? "OK" : "FAILED", "message: " + text });
        }
        catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException)
        {
            Plugin.Log.LogError($"Multiplayer: could not write the self-test result: {ex.Message}");
        }

        Plugin.Log.LogInfo($"Multiplayer self-test {(success ? "OK" : "FAILED")}: {text}");
        selfTestResultPath = null;
        Application.Quit();
    }

    private void ConnectToSteam()
    {
        if (!SteamTransport.IsAvailable || SteamNative.Friends() == IntPtr.Zero)
        {
            stage = Stage.Unavailable;
            message = () => Localizer.T(UiText.SteamInterfacesMissing);
            return;
        }

        selfId = SteamUser.GetSteamID().m_SteamID;
        created = new CallResult<LobbyCreated>(OnLobbyCreated);
        joined = new CallResult<LobbyEnter>(OnLobbyJoined);
        joinRequested = Callback<GameLobbyJoinRequested>.Create(request => Join(request.LobbyId));
        lobbyDataUpdated = Callback<LobbyDataUpdate>.Create(OnLobbyData);
        SteamNative.InitRelayNetworkAccess(SteamNative.NetworkingUtils());
        stage = Stage.Idle;
        Plugin.Log.LogInfo("Multiplayer: connected to Steam.");

        if (joinAfterStart != 0)
        {
            Join(joinAfterStart);
        }
    }

    private void Host()
    {
        if (UpdateService.IsChecking || UpdateService.BlocksPlay)
        {
            return;
        }

        stage = Stage.Creating;
        message = null;
        groupNameDraft = null;
        groupToDelete = null;

        // Friends-only: the group's members see it in their friends' games and sit down without an invitation.
        created!.Set(new SteamAPICall_t(SteamNative.CreateLobby(SteamNative.Matchmaking(), SteamNative.LobbyTypeFriendsOnly, MaxPlayers)));
    }

    private void OnLobbyCreated(LobbyCreated result, bool ioFailure)
    {
        if (stage != Stage.Creating)
        {
            return;
        }

        if (ioFailure || result.Result != LobbyCreated.ResultOk)
        {
            stage = Stage.Idle;
            var code = result.Result;
            Plugin.Log.LogWarning($"Multiplayer: Steam could not create a lobby (code {code}).");
            message = () => Localizer.F(UiText.LobbyCreateFailed, code);
            return;
        }

        var lobby = result.LobbyId;
        SteamNative.SetLobbyData(SteamNative.Matchmaking(), lobby, LobbyMarker, Plugin.ModVersion);
        SteamNative.SetLobbyData(SteamNative.Matchmaking(), lobby, OpenTable.HostKey, selfId.ToString(CultureInfo.InvariantCulture));
        Begin(lobby, new NetGameSetup(isHost: true, OwnName(), "host of a Steam lobby", () => SteamTransport.Host(lobby, selfId))
        {
            MaxPlayers = MaxPlayers,
            GroupDirectory = Plugin.GroupDirectory,
            GroupId = hostGroup,
            PlayerKey = SteamTransport.KeyFor(selfId),
            IsHostsFriend = IsFriend,
        });
        hostGroup = null;
    }

    /// <summary>From an accepted invitation, in the running game or on its command line.</summary>
    private void Join(ulong lobby)
    {
        if (stage != Stage.Idle || NetGame.Active != null)
        {
            message = () => Localizer.T(UiText.InvitationIgnored);
            return;
        }

        // The player accepted an invitation and should see what happens with it.
        menu.Open();
        message = null;
        if (UpdateService.IsChecking)
        {
            joinAfterCheck = lobby;
            return;
        }

        if (UpdateService.BlocksPlay)
        {
            // The screen says which version is needed and offers the update.
            Plugin.Log.LogInfo("Multiplayer: invitation not followed, an update is needed first.");
            return;
        }

        stage = Stage.Joining;
        joined!.Set(new SteamAPICall_t(SteamNative.JoinLobby(SteamNative.Matchmaking(), lobby)));
    }

    private void OnLobbyJoined(LobbyEnter result, bool ioFailure)
    {
        if (stage != Stage.Joining)
        {
            return;
        }

        var matchmaking = SteamNative.Matchmaking();
        if (ioFailure || result.EnterResponse != LobbyEnter.ResponseSuccess)
        {
            stage = Stage.Idle;
            var code = result.EnterResponse;
            Plugin.Log.LogWarning($"Multiplayer: could not join the lobby (code {code}).");
            message = () => Localizer.F(UiText.JoinFailed, code);
            return;
        }

        // Lobby data is written by the lobby's owner; anything else is not a game of this mod.
        var lobby = result.LobbyId;
        var hostVersion = SteamNative.GetLobbyData(matchmaking, lobby, LobbyMarker);
        var hostId = SteamNative.GetLobbyOwner(matchmaking, lobby);
        var shownVersion = PlayerName.Sanitize(hostVersion);
        Func<string>? problem =
            hostVersion.Length == 0 ? () => Localizer.T(UiText.NotAModGame)
            : hostVersion != Plugin.ModVersion ? () => Localizer.F(UiText.OtherModVersion, shownVersion, Plugin.ModVersion)
            : hostId == 0 || hostId == selfId ? () => Localizer.T(UiText.HostGone)
            : null;
        if (problem != null)
        {
            SteamNative.LeaveLobby(matchmaking, lobby);
            stage = Stage.Idle;
            message = problem;
            Plugin.Log.LogWarning($"Multiplayer: left the lobby again (mod version '{shownVersion}', host present: {hostId != 0 && hostId != selfId}).");
            return;
        }

        Begin(lobby, new NetGameSetup(isHost: false, OwnName(), "guest in a Steam lobby", () => SteamTransport.Client(lobby, hostId))
        {
            GroupDirectory = Plugin.GroupDirectory,
            PlayerKey = SteamTransport.KeyFor(selfId),
        });
    }

    private void Begin(ulong lobby, NetGameSetup setup)
    {
        if (!NetGame.Launch(setup, recorder))
        {
            // No transport took the lobby over, so it is left here.
            SteamNative.LeaveLobby(SteamNative.Matchmaking(), lobby);
            stage = Stage.Idle;
            var outcome = NetGame.LastOutcome;
            message = () => outcome.Describe(Localizer.Language);
            return;
        }

        lobbyId = lobby;
        stage = Stage.InGame;
        nextMemberRefresh = 0f;
        writtenGroup = writtenPlayers = null;
    }

    /// <summary>
    /// The lobby stays open during the game: somebody who left can come back, a member of the group
    /// can sit down, and a friend can be invited to an empty seat. The host takes newcomers only on
    /// free seats, and they catch up with the game from the host's record.
    /// </summary>
    private void Invite()
    {
        if (SteamNative.IsOverlayEnabled(SteamNative.Utils()))
        {
            SteamNative.ActivateGameOverlayInviteDialog(SteamNative.Friends(), lobbyId);
            message = null;
        }
        else
        {
            message = () => Localizer.T(UiText.OverlayOff);
        }
    }

    /// <summary>Steam's own view of the lobby, for the self-test; the names on the panel come from the host.</summary>
    private void RefreshMembers()
    {
        nextMemberRefresh = Time.realtimeSinceStartup + 1f;
        memberCount = SteamNative.GetNumLobbyMembers(SteamNative.Matchmaking(), lobbyId);
        WriteTableData();
    }

    private static string OwnName() => PlayerName.Sanitize(SteamNative.GetPersonaName(SteamNative.Friends()));

    /// <summary>Says how the last game ended; a finished one also lists what each player added (<paramref name="self"/> is this player's name).</summary>
    private void ShowOutcome(GameOutcome outcome, string self)
    {
        message = () => Localizer.T(UiText.OutcomeTitle) + ": " + outcome.Describe(Localizer.Language);
        outcomeMessage = message;
        outcomeTally = outcome.Kind == OutcomeKind.GameOver ? outcome.Tally : Array.Empty<PlayerTally>();
        outcomeSelf = self;
    }

    /// <summary>One row per player under the end of a game, like the seats: name, then tiles and points.</summary>
    private void AddTally(MenuContent content)
    {
        foreach (var entry in outcomeTally)
        {
            var self = entry.Name == outcomeSelf;
            var tiles = entry.Tiles.ToString(CultureInfo.InvariantCulture);
            var points = entry.Points.ToString(CultureInfo.InvariantCulture);
            content.Seat(new MenuSeat(
                -1,
                self ? entry.Name + " (" + Localizer.T(UiText.You) + ")" : entry.Name,
                entry.Tiles == 1 ? Localizer.F(UiText.TallyOneTile, points) : Localizer.F(UiText.TallyTiles, tiles, points),
                self,
                present: true));
        }
    }

    /// <summary>What the multiplayer menu shows right now.</summary>
    private MenuContent BuildContent()
    {
        var content = new MenuContent();
        resultAbove = false;
        ILobbyView? net = gallery != null ? gallery.Table : NetGame.Active;
        var checking = gallery?.Checking ?? UpdateService.IsChecking;
        var update = gallery != null ? gallery.Update : UpdateNotice.Of(UpdateService.Current);

        // One title strip; at the table it names the group and counts the players ("Abendrunde · 2/4").
        var title = Localizer.T(UiText.MenuEntry);
        if (stage == Stage.InGame && net != null && net.Seats.Count > 0)
        {
            title = TableTitle(net) + " · " + net.PlayerCount.ToString(CultureInfo.InvariantCulture) + "/" + MaxPlayers.ToString(CultureInfo.InvariantCulture);
        }

        content.Title(title);
        switch (stage)
        {
            case Stage.WaitingForSteam:
                content.Text(Localizer.T(UiText.WaitingForSteam));
                break;
            case Stage.Idle when update != null:
                AddUpdate(content, update);
                break;
            case Stage.Idle when checking:
                content.Buttons(new PanelButton(Localizer.T(UiText.HostGame), Host, enabled: false));
                content.Text(Localizer.T(joinAfterCheck != 0 ? UiText.Joining : UiText.UpdateChecking));
                break;
            case Stage.Idle:
                AddGroupCards(content);
                break;
            case Stage.Creating:
                content.Text(Localizer.T(UiText.OpeningGame));
                break;
            case Stage.Joining:
                content.Text(Localizer.T(UiText.Joining));
                break;
            case Stage.InGame when net != null:
                AddGame(content, net);
                break;
        }

        var notice = message?.Invoke();
        if (!string.IsNullOrEmpty(notice) && !resultAbove)
        {
            content.Text(notice!, MenuTextKind.Notice);
        }

        // A question asked on the screen goes when the screen does.
        if (!menu.IsOpen && !menu.GaveUp && gallery == null)
        {
            groupNameDraft = null;
            groupToDelete = null;
            content.Dialog = null;
        }

        return content;
    }

    /// <summary>The lines above the tab on the start screen: at which table one sits, and with which group.</summary>
    private string? BuildStatus()
    {
        ILobbyView? net = gallery != null ? gallery.Table : NetGame.Active;
        if (stage != Stage.InGame || net == null || net.Seats.Count == 0)
        {
            return null;
        }

        var players = net.PlayerCount.ToString(CultureInfo.InvariantCulture);
        var line = Localizer.F(net.InLobby ? UiText.HomeInLobby : UiText.HomeInGame, players, MaxPlayers.ToString(CultureInfo.InvariantCulture));
        var group = net.LobbyGroup;
        if (group != null)
        {
            line += "\n" + Localizer.F(UiText.GroupName, group.Name(3));
        }
        else if (net.InLobby && net.LobbyPlan == GroupPlan.NewGroup)
        {
            line += "\n" + Localizer.T(UiText.GroupNew);
        }

        return line;
    }

    /// <summary>
    /// The note on the board while a lobby is open but its game has not begun: placing a tile
    /// would do nothing then, so it says why and offers the menu or the way out to play alone.
    /// </summary>
    private PopupContent? BuildBoardNotice()
    {
        ILobbyView? net = gallery != null ? gallery.Table : NetGame.Active;
        if (net == null || net.IsPlaying || (gallery == null && NetGame.Active!.IsCatchingUp))
        {
            return null;
        }

        var leave = new PanelButton(Localizer.T(UiText.BoardLeaveLobby), net.Leave);
        if (net.Seats.Count == 0)
        {
            return new PopupContent(Localizer.T(UiText.Connecting), string.Empty, leave);
        }

        if (!net.InLobby)
        {
            return new PopupContent(Localizer.T(UiText.SettingUpGame), string.Empty) { Seated = net.PlayerCount, Places = MaxPlayers };
        }

        var hint = net.IsHost ? Localizer.T(UiText.BoardNotStartedHost) : Localizer.F(UiText.BoardNotStartedGuest, net.Seats[0].Name);
        return new PopupContent(
            Localizer.T(UiText.BoardNotStarted),
            hint,
            new PanelButton(Localizer.T(UiText.BoardOpenMenu), () => menu?.Open()),
            leave)
        {
            Seated = net.PlayerCount,
            Places = MaxPlayers,
        };
    }

    /// <summary>A newer release is out: instead of hosting, the update.</summary>
    private static void AddUpdate(MenuContent content, UpdateNotice update)
    {
        if (update.Starting)
        {
            content.Text(Localizer.T(UiText.UpdateStarting));
            return;
        }

        content.Text(Localizer.F(UiText.UpdateRequired, update.Version), MenuTextKind.Notice);
        content.Buttons(
            new PanelButton(Localizer.T(UiText.UpdateNow), update.Begin),
            new PanelButton(Localizer.T(UiText.UpdateWhatsNew), update.Open));
        if (update.Failed)
        {
            content.Text(Localizer.T(UiText.UpdateFailed), MenuTextKind.Notice);
        }
    }

    private void AddGame(MenuContent content, ILobbyView net)
    {
        var seats = net.Seats;
        if (seats.Count == 0)
        {
            // A guest before the host has answered.
            content.Text(Localizer.T(UiText.Connecting));
            content.Buttons(new PanelButton(Localizer.T(UiText.Leave), net.Leave));
            return;
        }

        foreach (var seat in seats)
        {
            content.Seat(new MenuSeat(
                seat.Index,
                seat.Index == net.LocalPlayer ? seat.Name + " (" + Localizer.T(UiText.You) + ")" : seat.Name,
                SeatStatusText(seat, net),
                seat.Index == net.LocalPlayer,
                seat.Present));
        }

        if (net.InLobby)
        {
            AddAbsentMembers(content, net);
            AddGroup(content, net);
            if (net.IsHost)
            {
                AddHostChoices(content, net);
            }
            else
            {
                content.Text(Localizer.T(UiText.WaitingForHost));
            }

            // The game's rewards screen shows the group's state while in the lobby (NetGame.ShowLobbyProgress).
            if (net.LobbyPlan != null && !menu.GaveUp)
            {
                content.Buttons(
                    new PanelButton(Localizer.T(UiText.ShowUnlocks), () => menu.OpenRewards()),
                    new PanelButton(Localizer.T(UiText.Leave), net.Leave));
            }
            else
            {
                content.Buttons(new PanelButton(Localizer.T(UiText.Leave), net.Leave));
            }

            return;
        }

        confirmDiscard = false;
        if (!net.IsPlaying)
        {
            content.Text(Localizer.T(UiText.SettingUpGame));
        }
        else if (net.Restoring is { } restoring)
        {
            content.Text(Localizer.F(UiText.GroupRestoring, restoring.Done, restoring.Total));
        }

        if (net.RestoreSkipped > 0)
        {
            content.Text(Localizer.F(UiText.GroupRestoreSkipped, net.RestoreSkipped), MenuTextKind.Notice);
        }

        if (net.IsHost && net.IsPlaying && net.HasFreeSeat)
        {
            content.Buttons(new PanelButton(Localizer.T(UiText.InviteToFreeSeat), Invite));
        }

        content.Buttons(new PanelButton(Localizer.T(net.IsHost ? UiText.EndGame : UiText.Leave), net.Leave));
    }

    /// <summary>The title strip at a table: the group's name ("New group" before its first game), else just "Multiplayer".</summary>
    private static string TableTitle(ILobbyView net)
    {
        if (net.LobbyGroup is { } group)
        {
            return GroupTitle(group);
        }

        return net.LobbyPlan == GroupPlan.NewGroup ? Localizer.T(UiText.GroupNew) : Localizer.T(UiText.MenuEntry);
    }

    /// <summary>What the group has, in one line (its name is in the title strip): the same for host and guests.</summary>
    private static void AddGroup(MenuContent content, ILobbyView net)
    {
        var group = net.LobbyGroup;
        if (net.LobbyPlan == null || group == null)
        {
            return;
        }

        var everything = net.Everything;
        content.Text(net.LobbyPlan == GroupPlan.Continue && group.Open != null
            ? Localizer.F(UiText.GroupOpenGame, group.Open.Length, group.Open.Score)
            : Localizer.F(UiText.GroupInfo, group.Progress.CompletedFrom(everything).UnlockedRewards, everything.Rewards.Count, group.GamesFinished));
    }

    private void AddHostChoices(MenuContent content, ILobbyView net)
    {
        var waiting = net.WaitingForGroups;
        if (confirmDiscard && net.LobbyPlan == GroupPlan.Continue)
        {
            content.Text(Localizer.T(UiText.DiscardQuestion));
            content.Buttons(
                new PanelButton(Localizer.T(UiText.Back), () => confirmDiscard = false),
                new PanelButton(Localizer.T(UiText.DiscardAndStart), () =>
                {
                    confirmDiscard = false;
                    net.StartNewGameInstead();
                }, net.CanStartGame));
            return;
        }

        confirmDiscard = false;

        // The group was chosen on its card; only groups beyond the cards need the lobby's switch.
        var invite = new PanelButton(Localizer.T(UiText.InviteFriends), Invite, net.PlayerCount < MaxPlayers);
        content.Buttons((gallery?.Groups ?? Groups()).Count > MaxGroupCards
            ? new[] { invite, new PanelButton(Localizer.T(UiText.ChangeGroup), net.ChangeGroup, !waiting) }
            : new[] { invite });
        if (net.LobbyPlan == GroupPlan.Continue)
        {
            content.Buttons(
                new PanelButton(Localizer.T(UiText.ContinueGame), net.StartGame, net.CanStartGame && !waiting),
                new PanelButton(Localizer.T(UiText.NewGame), () => confirmDiscard = true, net.CanStartGame && !waiting));
        }
        else
        {
            content.Buttons(new PanelButton(Localizer.T(UiText.StartGame), net.StartGame, net.CanStartGame && !waiting));
        }

        if (waiting)
        {
            content.Text(Localizer.T(UiText.GroupsSyncing));
        }
    }

    private static string SeatStatusText(PlayerSeat seat, ILobbyView net) => seat.Status switch
    {
        Dorfgemeinschaft.Net.SeatStatus.Left => Localizer.T(UiText.SeatLeft),
        Dorfgemeinschaft.Net.SeatStatus.CatchingUp => Localizer.T(UiText.SeatCatchingUp),
        _ when net.IsPlaying && seat.Index == net.CurrentPlayer => Localizer.T(UiText.SeatOnTurn),
        // Players who join the group with this game (it has played without them); in a group's first game nobody is.
        _ when net.InLobby && net.LobbyGroup is { Members.Count: > 0 } && System.Linq.Enumerable.Contains(net.Newcomers, seat.Name) => Localizer.T(UiText.SeatNew),
        _ => string.Empty,
    };

    /// <summary>The simple panel, only when the game's interface could not be used for the menu.</summary>
    private void OnGUI()
    {
        if (!menu.GaveUp)
        {
            TurnDisplay.OutcomeShownElsewhere = menu.IsOpen;
            return;
        }

        if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.F8)
        {
            hidden = !hidden;
            Event.current.Use();
        }

        // While the panel is up it tells how the last game ended; hidden, the turn display does.
        TurnDisplay.OutcomeShownElsewhere = !hidden;
        if (hidden)
        {
            return;
        }

        title ??= new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold, wordWrap = true };
        text ??= new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true };
        small ??= new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true };
        ModPanel.Begin();

        var rows = new PanelRows();
        var first = true;
        foreach (var item in BuildContent().Items)
        {
            switch (item)
            {
                case MenuHeading heading:
                    rows.Text(first ? "Dorfgemeinschaft · " + heading.Text : heading.Text, title, Color.white);
                    if (first)
                    {
                        rows.Text(Localizer.T(UiText.PanelHint), small, Hint);
                    }

                    break;
                case MenuText line:
                    rows.Text(line.Text, text, line.Kind == MenuTextKind.Notice ? Notice : Color.white);
                    break;
                case MenuSeat seat:
                    var status = seat.Status.Length > 0 ? " – " + seat.Status : string.Empty;
                    rows.Text(seat.Name + status, text, seat.Present ? Color.white : Hint);
                    break;
                case MenuCard[] cards:
                    // A button per card, the "+" named, the details left out.
                    foreach (var card in cards)
                    {
                        rows.Buttons(new PanelButton(card.IsNew ? Localizer.T(UiText.GroupNew) : card.Title, card.Click));
                    }

                    break;
                case PanelButton[] buttons:
                    rows.Buttons(buttons);
                    break;
            }

            first = false;
        }

        // The panel has no text field: a new group takes the suggested name.
        if (groupNameDraft != null)
        {
            CreateGroup();
        }

        ModPanel.Track(rows.Draw(new Vector2(12f, 12f), PanelWidth));
    }

    private void OnDestroy()
    {
        created?.Dispose();
        joined?.Dispose();
        joinRequested?.Dispose();
        lobbyDataUpdated?.Dispose();
    }
}

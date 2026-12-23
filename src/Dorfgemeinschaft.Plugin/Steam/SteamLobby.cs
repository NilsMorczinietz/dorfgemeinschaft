using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Hearts;
using Dorfgemeinschaft.Localization;
using Dorfgemeinschaft.Plugin.Net;
using Dorfgemeinschaft.Plugin.Patches;
using Dorfgemeinschaft.Plugin.Recording;
using Dorfgemeinschaft.Plugin.Ui;
using Dorfgemeinschaft.Plugin.Updates;
using Dorfgemeinschaft.Session;
using Dorfgemeinschaft.Settings;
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

    /// <summary>Often enough that a guest shows as joining before they sit.</summary>
    private const float MemberRefreshSeconds = 0.5f;

    private static readonly Color Hint = new Color(1f, 1f, 1f, 0.6f);
    private static readonly Color Notice = new Color(1f, 0.85f, 0.55f);

    private int memberCount;
    private GameRecorder recorder = null!;
    private MultiplayerMenu menu = null!;
    private ulong joinAfterStart;

    /// <summary>An invitation accepted while the update check was still running.</summary>
    private ulong joinAfterCheck;

    /// <summary>The table last tried, and its host's name (empty if not known), for "Try again".</summary>
    private ulong triedLobby;
    private string triedHost = string.Empty;

    /// <summary>Why the last try to sit down failed, until the player closes it.</summary>
    private JoinProblem? joinProblem;
    private bool joinProblemSeen;

    /// <summary>Host: who is in the lobby but has no seat yet.</summary>
    private readonly JoiningPlayers joining = new JoiningPlayers();
    private IReadOnlyList<string> joiningNames = Array.Empty<string>();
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
    /// <param name="selfTestResultPath">Development check: host a lobby, look at it, leave, host again, report to this file and quit with the lobby open.</param>
    public static SteamLobby Launch(GameRecorder recorder, ulong? joinAfterStart, string? selfTestResultPath = null)
    {
        var holder = new GameObject(Plugin.Name + ".SteamLobby") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(holder);
        var lobby = holder.AddComponent<SteamLobby>();
        lobby.recorder = recorder;
        lobby.joinAfterStart = joinAfterStart ?? 0;
        lobby.selfTestResultPath = selfTestResultPath;
        lobby.menu = MultiplayerMenu.Launch(lobby.BuildContent, lobby.BuildStatus, lobby.BuildBoardNotice);
        return lobby;
    }

    private void Update()
    {
        SharedBoard.Tick();
        if (selfTestResultPath != null)
        {
            RunSelfTest();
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
                else if (JoinProblem.FromOutcome(outcome, triedHost, Plugin.ModVersion, Application.version) is { } problem)
                {
                    // No game has ended: the player did not get to the table.
                    ShowJoinProblem(problem);
                }
                else
                {
                    ShowOutcome(outcome, OwnName());
                    // The board belongs to the group and is locked now. Out of the shared game the menu says
                    // why, and the player's own game comes back behind it; at game over the game's own end
                    // screen comes first.
                    if (SharedBoard.IsShared && outcome.Kind != OutcomeKind.GameOver)
                    {
                        menu?.Open();
                    }
                }

                break;
            case Stage.InGame when Time.realtimeSinceStartup >= nextMemberRefresh:
                RefreshMembers();
                break;
            case Stage.Idle when joinAfterCheck != 0 && !UpdateService.IsChecking:
                var lobby = joinAfterCheck;
                joinAfterCheck = 0;
                Join(lobby, triedHost);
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
                // The start screen with the Multiplayer entry in its menu on the left, the own game's mode at the top right.
                failure = LabelledMultiplayer() ? "the start screen says Multiplayer without a table" : null;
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
                // What a guest reads: a host with a newer mod, then a save game whose host is not there.
                ShowJoinProblem(JoinProblem.ModVersion("Mara", "99.0.0", Plugin.ModVersion));
                NextSelfTestStep();
                break;
            case 4 when waited > 1f:
                failure = joinProblem == null ? "the reason for not joining is not shown" : null;
                ScreenCapture.CaptureScreenshot(System.IO.Path.ChangeExtension(selfTestResultPath, null) + "-join-problem.png", 1);
                NextSelfTestStep();
                break;
            case 5 when waited > 0.5f:
                joinProblem = null;
                othersGroupShown = Group.New(Guid.NewGuid(), 0, GroupProgress.Empty, "Mara", SteamTransport.KeyFor(1));
                Plugin.Log.LogInfo($"Multiplayer self-test: own Steam state {SteamNative.GetFriendPersonaState(SteamNative.Friends(), selfId)}, host {Whereabouts(othersGroupShown)}.");
                NextSelfTestStep();
                break;
            case 6 when waited > 1f:
                ScreenCapture.CaptureScreenshot(System.IO.Path.ChangeExtension(selfTestResultPath, null) + "-host-away.png", 1);
                NextSelfTestStep();
                break;
            case 7 when waited > 1f:
                Host();
                NextSelfTestStep();
                break;
            case 8 when stage == Stage.InGame && net != null && memberCount == 1 && net.Seats.Count == 1 && waited > 3f:
                failure = menu.IsOpen ? null : "the multiplayer screen closed while hosting";
                ScreenCapture.CaptureScreenshot(System.IO.Path.ChangeExtension(selfTestResultPath, ".png"), 1);
                NextSelfTestStep();
                break;
            case 9 when waited > 0.5f:
                // Someone on the way, as the host sees them for a moment.
                joiningNames = new[] { "Mara" };
                nextMemberRefresh = now + 3f;
                NextSelfTestStep();
                break;
            case 10 when waited > 1f:
                ScreenCapture.CaptureScreenshot(System.IO.Path.ChangeExtension(selfTestResultPath, null) + "-joining.png", 1);
                NextSelfTestStep();
                break;
            case 11 when net != null && waited > 1f:
                lobbyPage = LobbyPage.Settings;
                failure = net.LobbySettings.HidesStack ? null : "a new table does not hide the stack";
                NextSelfTestStep();
                break;
            case 12 when net != null && waited > 1.5f:
                // The settings tab, then its switch turned off with a click.
                ScreenCapture.CaptureScreenshot(System.IO.Path.ChangeExtension(selfTestResultPath, null) + "-settings.png", 1);
                NextSelfTestStep();
                break;
            case 13 when net != null && waited > 0.5f:
                failure = menu.PressFirstSwitch() ? null : "the settings page has no switch to press";
                NextSelfTestStep();
                break;
            case 14 when net != null && waited > 1f:
                failure = net.LobbySettings.HidesStack ? "the switch did not show the stack" : null;
                ScreenCapture.CaptureScreenshot(System.IO.Path.ChangeExtension(selfTestResultPath, null) + "-settings-off.png", 1);
                NextSelfTestStep();
                break;
            case 15 when waited > 1f:
                ResetLobbyPages();
                MainMenuUi.Instance.SwitchToScreen(MainMenuScreenType.NavigationBar);
                NextSelfTestStep();
                break;
            case 16 when waited > 1.5f:
                // The start screen again, now with a table: its corner says Multiplayer instead of the mode.
                failure = LabelledMultiplayer() ? null : $"with a table the start screen says '{MultiplayerMenuPatches.ModeLabelText}'";
                ScreenCapture.CaptureScreenshot(System.IO.Path.ChangeExtension(selfTestResultPath, null) + "-home-table.png", 1);
                NextSelfTestStep();
                break;
            case 17 when net != null && waited > 1f:
                // Alone at the table and already able to begin: a game can start with the host alone.
                failure = !net.IsHost || !net.InLobby || !net.CanStartGame || net.PlayerCount != 1
                    ? $"unexpected lobby state: {net.Status}"
                    : SteamNative.GetLobbyOwner(SteamNative.Matchmaking(), lobbyId) != selfId ? "the lobby has another owner" : null;
                net.Leave();
                NextSelfTestStep();
                break;
            case 18 when stage == Stage.Idle && NetGame.Active == null && waited > 1f:
                failure = LabelledMultiplayer() ? "the start screen still says Multiplayer after leaving" : null;

                // Hosted again: the game window is then closed with the lobby open, as a player may do.
                Host();
                NextSelfTestStep();
                break;
            case 19 when stage == Stage.InGame && net != null && memberCount == 1 && waited > 2f:
                FinishSelfTest(true, "menu entry and screen built, lobby hosted from it, shown with one member and left; hosted again and the game closed");
                return;
        }

        if (stage == Stage.Unavailable || failure != null || waited > 60f)
        {
            FinishSelfTest(false, failure ?? $"stuck in step {selfTestStep}, stage {stage}: {message?.Invoke()}");
        }
    }

    private static bool LabelledMultiplayer() => MultiplayerMenuPatches.ModeLabelText == Localizer.T(UiText.MenuEntry);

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
        joinRequested = Callback<GameLobbyJoinRequested>.Create(request => Join(request.LobbyId, PlayerName.Sanitize(SteamNative.GetFriendPersonaName(SteamNative.Friends(), request.FriendId))));
        lobbyDataUpdated = Callback<LobbyDataUpdate>.Create(OnLobbyData);
        // Relays only: a direct route (ICE) would show the players each other's IP address, depending on each one's Steam
        // settings. Set before anything is sent or accepted; the game itself has no other networking.
        var networkingUtils = SteamNative.NetworkingUtils();
        if (SteamNative.SetGlobalConfigValueInt32(networkingUtils, SteamNative.ConfigP2PTransportIceEnable, SteamNative.IceDisable))
        {
            Plugin.Log.LogInfo("Multiplayer: direct connections are off, messages go through Steam's relays only.");
        }
        else
        {
            Plugin.Log.LogWarning("Multiplayer: Steam refused to switch off direct connections; IP addresses may be visible to other players.");
        }

        SteamNative.InitRelayNetworkAccess(networkingUtils);
        stage = Stage.Idle;
        Plugin.Log.LogInfo("Multiplayer: connected to Steam.");

        if (joinAfterStart != 0)
        {
            Join(joinAfterStart, string.Empty);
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
        joinProblem = null;
        othersGroupShown = null;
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
            message = () => Localizer.T(UiText.LobbyCreateFailed);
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

    /// <summary>The player could not sit down: the screen says why, and what helps.</summary>
    private void ShowJoinProblem(JoinProblem problem)
    {
        message = null;
        joinProblem = problem;
        joinProblemSeen = false;
        menu.Open();
    }

    /// <summary>From a click on an open table, or an accepted invitation in the running game or on its command line.</summary>
    /// <param name="host">The host's name (of an invitation: of who sent it, usually the host); empty if not known.</param>
    private void Join(ulong lobby, string host)
    {
        if (stage != Stage.Idle || NetGame.Active != null)
        {
            message = () => Localizer.T(UiText.InvitationIgnored);
            return;
        }

        // The player accepted an invitation and should see what happens with it.
        menu.Open();
        message = null;
        joinProblem = null;
        othersGroupShown = null;
        triedLobby = lobby;
        triedHost = host;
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
            var code = ioFailure ? 0 : result.EnterResponse;
            Plugin.Log.LogWarning($"Multiplayer: could not join the lobby (code {code}).");
            ShowJoinProblem(JoinProblem.FromSteam(code, triedHost));
            return;
        }

        // Lobby data is written by the lobby's owner; anything else is not a game of this mod.
        var lobby = result.LobbyId;
        var hostVersion = SteamNative.GetLobbyData(matchmaking, lobby, LobbyMarker);
        var hostId = SteamNative.GetLobbyOwner(matchmaking, lobby);
        var shownVersion = PlayerName.Sanitize(hostVersion);
        if (hostId != 0 && hostId != selfId)
        {
            // An invitation can come from another guest; now the host is known.
            triedHost = PlayerName.Sanitize(SteamNative.GetFriendPersonaName(SteamNative.Friends(), hostId));
        }

        var problem =
            hostVersion.Length == 0 ? JoinProblem.Of(JoinProblemKind.NotAModGame, triedHost)
            : hostVersion != Plugin.ModVersion ? JoinProblem.ModVersion(triedHost, shownVersion, Plugin.ModVersion)
            : hostId == 0 || hostId == selfId ? JoinProblem.Of(JoinProblemKind.TableClosed, triedHost)
            : null;
        if (problem != null)
        {
            SteamNative.LeaveLobby(matchmaking, lobby);
            stage = Stage.Idle;
            ShowJoinProblem(problem);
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
        joining.Clear();
        joiningNames = Array.Empty<string>();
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

    /// <summary>
    /// Steam's own view of the lobby: for the self-test, and for the host to see who is about to sit down. The names of
    /// those at the table come from the session.
    /// </summary>
    private void RefreshMembers()
    {
        nextMemberRefresh = Time.realtimeSinceStartup + MemberRefreshSeconds;
        var matchmaking = SteamNative.Matchmaking();
        memberCount = SteamNative.GetNumLobbyMembers(matchmaking, lobbyId);
        WriteTableData();
        if (NetGame.Active is not { IsHost: true } net)
        {
            return;
        }

        var guests = new List<ulong>();
        for (var i = 0; i < Math.Min(memberCount, MaxPlayers); i++)
        {
            var member = SteamNative.GetLobbyMemberByIndex(matchmaking, lobbyId, i);
            if (member != 0 && member != selfId)
            {
                guests.Add(member);
            }
        }

        joiningNames = joining.Update(guests, id => net.HasSeat(SteamTransport.KeyFor(id)), (long)(Time.realtimeSinceStartup * 1000f))
            .Select(id => PlayerName.Sanitize(SteamNative.GetFriendPersonaName(SteamNative.Friends(), id)))
            .ToList();
    }

    private static string OwnName() => PlayerName.Sanitize(SteamNative.GetPersonaName(SteamNative.Friends()));

    /// <summary>Says how the last game ended; a finished one also lists what each player added (<paramref name="self"/> is this player's name).</summary>
    private void ShowOutcome(GameOutcome outcome, string self)
    {
        message = () => outcome.Announce(Localizer.Language);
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
        var net = NetGame.Active;
        var checking = UpdateService.IsChecking;
        var update = UpdateNotice.Of(UpdateService.Current);

        // One title strip; at the table it names the save game (the free places show as empty rows below it).
        var title = Localizer.T(UiText.MenuEntry);
        if (stage == Stage.InGame && net != null && net.Seats.Count > 0)
        {
            title = TableTitle(net);
        }

        // At the table the page draws its own title (the lobby's tabs stand above it).
        if (stage != Stage.InGame || net == null)
        {
            content.Title(title);
            ResetLobbyPages();
        }

        switch (stage)
        {
            case Stage.WaitingForSteam:
                content.Text(Localizer.T(UiText.WaitingForSteam));
                break;
            case Stage.Idle when update != null:
                AddUpdate(content, update);
                break;
            case Stage.Idle when checking:
                // Nothing to choose until the check has answered: the introduction, then what is going on.
                content.Text(Localizer.T(UiText.GroupsIntro), MenuTextKind.Description);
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
                AddGame(content, net, title);
                break;
        }

        var notice = message?.Invoke();
        if (!string.IsNullOrEmpty(notice) && !resultAbove)
        {
            content.Text(notice!, MenuTextKind.Notice);
        }

        // A question asked on the screen goes when the screen does; a failed join opens the screen first.
        joinProblemSeen |= menu.IsOpen && joinProblem != null;
        if (!menu.IsOpen && !menu.GaveUp)
        {
            if (joinProblemSeen)
            {
                joinProblem = null;
                joinProblemSeen = false;
            }

            groupNameDraft = null;
            groupToDelete = null;
            removedGroupShown = null;
            othersGroupShown = null;
            askNewGame = false;
            shownGame = null;
            memberToChange = null;
            content.Dialog = null;
        }

        return content;
    }

    /// <summary>The lines above the tab on the start screen: at which table one sits, and with which group.</summary>
    private string? BuildStatus()
    {
        var net = NetGame.Active;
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
        var net = NetGame.Active;
        if (net == null || net.IsPlaying || net.IsCatchingUp)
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

    private void AddGame(MenuContent content, NetGame net, string title)
    {
        if (net.Seats.Count == 0)
        {
            // A guest before the host has answered.
            content.Title(title);
            content.Text(Localizer.T(UiText.Connecting));
            content.Buttons(new PanelButton(Localizer.T(UiText.Leave), net.Leave));
            return;
        }

        if (net.InLobby)
        {
            AddLobby(content, net, title);
            return;
        }

        // During the game the table's pages stay reachable (to see who belongs, for the host to remove someone).
        if (lobbyPage == LobbyPage.Members)
        {
            AddMembersPage(content, net);
            return;
        }

        if (lobbyPage == LobbyPage.Settings)
        {
            AddSettingsPage(content, net);
            return;
        }

        if (lobbyPage == LobbyPage.History && net.LobbyGroup is { } group)
        {
            AddHistoryPage(content, net, group);
            return;
        }

        ResetLobbyPages();
        content.Tabs(TableTabs(net));
        content.Title(title);
        AddSeats(content, net);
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

        // As at the table before the game: friends can still sit down while there is room.
        if (net.IsHost)
        {
            content.Buttons(
                new PanelButton(Localizer.T(UiText.InviteFriends), Invite, net.IsPlaying && net.HasFreeSeat),
                new PanelButton(Localizer.T(UiText.EndGame), net.Leave));
        }
        else
        {
            content.Buttons(new PanelButton(Localizer.T(UiText.Leave), net.Leave));
        }
    }

    /// <summary>The players at the table, the local one marked; then the free places as empty, pale rows (four rows in all).</summary>
    private void AddSeats(MenuContent content, NetGame net)
    {
        foreach (var seat in net.Seats)
        {
            content.Seat(new MenuSeat(
                seat.Index,
                seat.Index == net.LocalPlayer ? seat.Name + " (" + Localizer.T(UiText.You) + ")" : seat.Name,
                SeatStatusText(seat, net),
                seat.Index == net.LocalPlayer,
                seat.Present));
        }

        // Who is on the way stands, pale, on the next free places.
        var coming = net.IsHost ? joiningNames.Take(Math.Max(0, MaxPlayers - net.Seats.Count)).ToList() : new List<string>();
        foreach (var name in coming)
        {
            content.Seat(new MenuSeat(-1, name, Localizer.T(UiText.SeatJoining), isLocal: false, present: false));
        }

        for (var free = net.Seats.Count + coming.Count; free < MaxPlayers; free++)
        {
            content.Seat(new MenuSeat(-1, string.Empty, string.Empty, isLocal: false, present: false));
        }
    }

    /// <summary>The title strip at a table: the group's name ("New group" before its first game), else just "Multiplayer".</summary>
    private static string TableTitle(NetGame net)
    {
        if (net.LobbyGroup is { } group)
        {
            return GroupTitle(group);
        }

        return net.LobbyPlan == GroupPlan.NewGroup ? Localizer.T(UiText.GroupNew) : Localizer.T(UiText.MenuEntry);
    }

    private static string SeatStatusText(PlayerSeat seat, NetGame net) => seat.Status switch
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
        var shown = BuildContent();
        foreach (var item in shown.Items)
        {
            switch (item)
            {
                case MenuHeading heading:
                    rows.Text(first ? "Dorfgemeinschaft · " + heading.Text : heading.Text, title, Color.white);
                    if (first)
                    {
                        rows.Text(Localizer.T(UiText.PanelHint), small, Hint);
                    }

                    first = false;
                    break;
                case MenuTabs tabs:
                    var tabButtons = tabs.Modes.Select(t => new PanelButton((t.Selected ? "• " : string.Empty) + t.Name, t.Click ?? (() => { }), t.Click != null))
                        .Concat(tabs.Pages.Select(p => new PanelButton((p.Selected ? "• " : string.Empty) + p.Name,
                            p.Click ?? (() => { }), p.Click != null)))
                        .ToArray();
                    if (tabButtons.Length > 0)
                    {
                        rows.Buttons(tabButtons);
                    }

                    break;
                case MenuRuleColumn[] columns:
                    foreach (var column in columns)
                    {
                        rows.Text(column.Title, text, Hint);
                        AddFallbackRules(rows, column.Rules, text);
                    }

                    break;
                case MenuToggle toggle when toggle.Change is { } change:
                    rows.Buttons(new PanelButton((toggle.On ? "[x] " : "[  ] ") + toggle.Text, () => change(!toggle.On)));
                    break;
                case MenuToggle toggle:
                    rows.Text((toggle.On ? "[x] " : "[  ] ") + toggle.Text, text, Hint);
                    break;
                case MenuHeartPath path:
                    rows.Text($"{path.Steps} ({string.Join(", ", HeartPath.Stages.Select(stage => stage.Steps))})", text, Color.white);
                    break;
                case MenuRow row when row.Click != null:
                    rows.Buttons(new PanelButton(row.Text + " – " + row.Details, row.Click));
                    break;
                case MenuRow row:
                    rows.Text(row.Text + " – " + row.Details, text, row.Faded ? Hint : Color.white);
                    break;
                case MenuText line:
                    rows.Text(line.Text, text, line.Kind == MenuTextKind.Notice ? Notice : Color.white);
                    break;
                case MenuSeat seat when seat.Click != null:
                    rows.Buttons(new PanelButton(seat.Name + (seat.Status.Length > 0 ? " – " + seat.Status : string.Empty), seat.Click));
                    break;
                case MenuSeat seat when seat.Name.Length == 0:
                    // A free place: the simple panel shows none.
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
        }

        // A question of the screen (a game's details, a new game instead of the open one) below the rest.
        if (shown.Dialog is { Input: null } dialog && groupNameDraft == null)
        {
            rows.Text(dialog.Title, title, Notice);
            if (dialog.Text.Length > 0)
            {
                rows.Text(dialog.Text, text, Color.white);
            }

            if (dialog.Buttons.Length > 0)
            {
                rows.Buttons(dialog.Buttons);
            }
        }

        // The panel has no text field: a new group takes the suggested name.
        if (groupNameDraft != null)
        {
            CreateGroup();
        }

        ModPanel.Track(rows.Draw(new Vector2(12f, 12f), PanelWidth));
    }

    /// <summary>The fallback panel's rules: a line each, with − and + for the host.</summary>
    private static void AddFallbackRules(PanelRows rows, MenuRule[] rules, GUIStyle style)
    {
        foreach (var rule in rules)
        {
            rows.Text(rule.Name + ": " + rule.Value, style, Color.white);
            if (rule.Change is { } change)
            {
                var level = rule.Level;
                rows.Buttons(
                    new PanelButton("−", () => change(level - 1), level > SettingsCatalog.MinRuleLevel),
                    new PanelButton("+", () => change(level + 1), level < SettingsCatalog.MaxRuleLevel));
            }
        }
    }

    private void OnDestroy()
    {
        created?.Dispose();
        joined?.Dispose();
        joinRequested?.Dispose();
        lobbyDataUpdated?.Dispose();
    }
}

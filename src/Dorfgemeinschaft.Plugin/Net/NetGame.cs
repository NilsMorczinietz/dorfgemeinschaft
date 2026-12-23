using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Hearts;
using Dorfgemeinschaft.Launch;
using Dorfgemeinschaft.Localization;
using Dorfgemeinschaft.Net;
using Dorfgemeinschaft.Plugin.Patches;
using Dorfgemeinschaft.Plugin.Recording;
using Dorfgemeinschaft.Plugin.Sandbox;
using Dorfgemeinschaft.Plugin.Ui;
using Dorfgemeinschaft.Session;
using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Net;

/// <summary>
/// Runs one network game inside the game process: owns the transport, the session and the game
/// adapter and drives them once per frame. For unattended tests it can also play this instance's
/// turns and report the outcome to a result file. One game at a time; the object removes itself
/// when the game has ended.
/// </summary>
internal sealed partial class NetGame : MonoBehaviour
{
    /// <summary>A bot run that makes no progress for this long has failed.</summary>
    private const float StallTimeoutSeconds = 180f;

    /// <summary>Time the host keeps listening after the end, so late reports of a client still arrive.</summary>
    private const float ClosingSeconds = 2f;

    private const int ScreenshotAfterPlacements = 6;

    /// <summary>The picture waits this many placements at most for another player's tile to show up in it.</summary>
    private const int ScreenshotLatestAfter = ScreenshotAfterPlacements + 8;

    /// <summary>Clicks on the rules icon before a test run gives up, 0.7 s apart.</summary>
    private const int ScoringProbeMaxTries = 15;

    /// <summary>Shortest time between two messages about where the local player holds the tile.</summary>
    private const float PreviewIntervalSeconds = 0.1f;

    /// <summary>How long a bot points at one spot before it picks another.</summary>
    private const float BotPointerSeconds = 0.8f;

    /// <summary>How often a bot pings a spot.</summary>
    private const float BotBeaconSeconds = 5f;
    private const float BotFocusSeconds = 2.5f;

    private static readonly IReadOnlyList<PlayerPointer> NoPointers = Array.Empty<PlayerPointer>();

    /// <summary>Bots hold the tile over the board this long before they place it, so the others see it.</summary>
    private const float BotHoverSeconds = 0.6f;

    private NetGameSetup setup = null!;
    private GameRecorder recorder = null!;
#pragma warning disable CA1859 // Deliberately the interface: the Steam transport will take the same place.
    private INetTransport? transport;
#pragma warning restore CA1859
    private UnityGameAdapter adapter = null!;
    private FaultInjectingAdapter? fault;
    private bool? runInBackgroundBefore;
    private HostSession? host;
    private ClientSession? client;
    private System.Random? botRandom;
    private int rejectedMoves;
    private int progressMark = -1;
    private float lastProgress;

    /// <summary>When this client last had several confirmed placements waiting (the host restoring a game, say).</summary>
    private float lastBacklog = float.NegativeInfinity;

    /// <summary>How long a client keeps hurrying after its backlog: the host's restored placements come in bursts.</summary>
    private const float BacklogHurrySeconds = 1f;
    private float closingSince = -1f;
    private int playersAtStart;
    private int playersAtEnd;
    private string status = string.Empty;
    private bool finished;

    /// <summary>Test runs: the player on seat 1 was removed on purpose (<see cref="InjectedFault.Remove"/>).</summary>
    private bool removedOnPurpose;
    private bool screenshotTaken;
    private int scoringProbeStep;
    private int scoringProbeTries;
    private float scoringProbeAt;
    private string scoringCard = "not checked";
    private string turnLock = "not checked";
    private (bool Visible, int Q, int R, int Rotation, HeartKind Heart) sentPreview;
    private float previewSentAt = -1f;
    private PlayerPreview? mirrored;
    private float mirroredSince;
    private int previewsShown;
    private int previewsHidden;
    private int botHolds;
    private bool botLetsGo;
    private BotHold? botHold;
    private (bool Visible, int Q, int R) sentPointer;
    private (bool Visible, int Q, int R) pointer;
    private float pointerSentAt = -1f;
    private float botPointerAt;
    private System.Random? pointerRandom;
    private string seenPointers = string.Empty;
    private int pointersShown;
    private int beaconSeen;
    private int beaconsShown;
    private float botBeaconAt;
    private float botFocusAt;
    private float botFocusCheckAt = -1f;
    private Vector3 botFocusFrom;
    private int focusMoves;
    private int placementSeen;
    private readonly Dictionary<int, (int Q, int R)> lastSpot = new Dictionary<int, (int Q, int R)>();

    /// <summary>The key that pings the spot under the mouse (setting <c>[Interface] PingKey</c>).</summary>
    public static KeyCode PingKey { get; set; } = KeyCode.G;

    /// <summary>The running network game, or null. Read by the input hooks.</summary>
    public static NetGame? Active { get; private set; }

    /// <summary>How the most recent game ended, for whoever shows it to the player.</summary>
    public static GameOutcome LastOutcome { get; private set; }

    /// <summary>When <see cref="LastOutcome"/> was set, in <see cref="Time.realtimeSinceStartup"/>.</summary>
    public static float LastOutcomeTime { get; private set; }

    public bool IsHost => host != null;

    /// <summary>What the game rewards, for the rules shown in a game; null while no game is ready.</summary>
    public RewardSystem? Rewards => adapter.Rewards;

    /// <summary>One line describing the state of the game, for display.</summary>
    public string Status => status;

    /// <summary>Players in the game including this one; 0 on a client that has not been told yet.</summary>
    public int PlayerCount => host?.PlayerCount ?? client?.PlayerCount ?? 0;

    /// <summary>True while the host is still collecting players.</summary>
    public bool InLobby => host != null ? host.State == HostState.Lobby : client != null && client.State <= ClientState.Lobby;

    /// <summary>True while tiles are being placed in turn.</summary>
    public bool IsPlaying => host != null ? host.State == HostState.Playing : client != null && client.State == ClientState.Playing;

    /// <summary>True while this player's game is being rebuilt from the host's record.</summary>
    public bool IsCatchingUp => client != null && client.IsCatchingUp;

    /// <summary>True when the local player may move and place the tile: it is their turn and no request is under way.</summary>
    public bool IsLocalTurn => host != null ? host.IsLocalTurn : client != null && client.IsLocalTurn;

    public int LocalPlayer => host != null ? HostSession.LocalPlayer : client?.PlayerIndex ?? -1;

    public int CurrentPlayer => host?.CurrentPlayer ?? client?.CurrentPlayer ?? 0;

    /// <summary>Everyone at the table in turn order.</summary>
    public IReadOnlyList<PlayerSeat> Seats => host?.Seats ?? client?.Seats ?? Array.Empty<PlayerSeat>();

    /// <summary>True when someone can still sit down in the running game: on a seat somebody left, or on a new one while the table has room.</summary>
    public bool HasFreeSeat => Seats.Count < setup.MaxPlayers || Seats.Any(s => !s.Present);

    /// <summary>Host in the lobby: a game may begin with the host alone; friends can join it later.</summary>
    public bool CanStartGame => host != null && host.State == HostState.Lobby && host.PlayerCount >= 1;

    /// <summary>Where the player on turn, if it is someone else, holds the tile.</summary>
    public PlayerPreview? RemotePreview => IsCatchingUp ? null : host?.RemotePreview ?? client?.RemotePreview;

    /// <summary>Which free spots the other players not on turn point at, in seat order.</summary>
    public IReadOnlyList<PlayerPointer> RemotePointers =>
        IsCatchingUp ? NoPointers : host?.RemotePointers ?? client?.RemotePointers ?? NoPointers;

    /// <summary>The latest pings, the own ones included, oldest first.</summary>
    public IReadOnlyList<PlayerBeacon> RecentBeacons =>
        IsCatchingUp ? Array.Empty<PlayerBeacon>() : host?.RecentBeacons ?? client?.RecentBeacons ?? Array.Empty<PlayerBeacon>();

    /// <summary>The tile placed last, and by whom.</summary>
    public PlacementMark? LastPlacement => IsCatchingUp ? null : host?.LastPlacement ?? client?.LastPlacement;

    /// <summary>Brings the spot where the player was last seen into view (held tile, pointer, ping or last placement).</summary>
    public void FocusOnPlayer(int seat)
    {
        if (lastSpot.TryGetValue(seat, out var spot) && adapter.TryGetWorldPosition(spot.Q, spot.R, out var world))
        {
            adapter.MoveCameraTo(world);
        }
    }

    /// <summary>Brings a point of the board into view.</summary>
    public void FocusOn(Vector3 world) => adapter.MoveCameraTo(world);

    /// <summary>Position of a board cell in the world, for drawing on top of it.</summary>
    public bool TryGetWorldPosition(int q, int r, out Vector3 position) => adapter.TryGetWorldPosition(q, r, out position);

    public static string ResultFileName(string instanceName) => "net-result-" + instanceName + ".txt";

    /// <summary>Starts a network game. Returns false (see <see cref="LastOutcome"/>) if one is running or the connection cannot be opened.</summary>
    public static bool Launch(NetGameSetup setup, GameRecorder recorder)
    {
        if (Active != null)
        {
            return false;
        }

        // Hidden and unsaved, so the game's scene handling leaves the object alone.
        var holder = new GameObject(Plugin.Name + ".Net") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(holder);
        var net = holder.AddComponent<NetGame>();
        net.setup = setup;
        net.recorder = recorder;
        net.adapter = new UnityGameAdapter(recorder);
        net.Open();
        return Active == net;
    }

    /// <summary>
    /// Host: closes the lobby and begins the game with everyone who is there, as soon as the
    /// guests' copies of the group are in (see <see cref="WaitingForGroups"/>).
    /// </summary>
    public void StartGame()
    {
        if (host == null || !CanStartGame)
        {
            return;
        }

        startRequested = true;
    }

    /// <summary>The local player leaves; for the host this ends the game for everyone.</summary>
    public void Leave()
    {
        if (finished)
        {
            return;
        }

        // The player's own decision, not a failure.
        host?.EndGame(adapter.Score, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        Finish(true, "left the game", GameOutcome.Of(OutcomeKind.Left));
    }

    /// <summary>Called by the input hook instead of the game's own placement.</summary>
    public void OnLocalPlaceRequested(TilePlacer placer, TileSlot slot)
    {
        if (placer == null || slot == null || placer.CurrentTile == null)
        {
            return;
        }

        var rotation = placer.CurrentTile.RotationIndex;
        var accepted = host != null
            ? host.RequestLocalPlace(slot.GridPos.x, slot.GridPos.y, rotation, heartInHand)
            : client != null && client.RequestLocalPlace(slot.GridPos.x, slot.GridPos.y, rotation, heartInHand);
        if (!accepted)
        {
            Plugin.Log.LogDebug("Placement ignored: it is not this player's turn.");
        }
    }

    private void Open()
    {
        var identity = new SessionIdentity(Plugin.ModVersion, Application.version, PlayerName.Sanitize(setup.PlayerName), setup.PlayerKey);
        Action<string> log = message => Plugin.Log.LogInfo("Net: " + message);
        try
        {
            transport = setup.OpenTransport();
            Application.quitting += CloseOnQuit;
        }
        catch (System.Net.Sockets.SocketException ex)
        {
            Finish(false, $"the connection cannot be opened: {ex.Message}", GameOutcome.Failed(ex.Message));
            return;
        }

        IGameAdapter game = adapter;
        if (setup.Fault == InjectedFault.Desync)
        {
            game = fault = new FaultInjectingAdapter(adapter, setup.FaultAt);
        }

        if (setup.IsHost)
        {
            // Over Steam a player is known by their Steam ID; locally by their name.
            Func<int, string?>? peerKey = transport is Steam.SteamTransport steam ? steam.KeyOf : null;
            host = new HostSession(transport, game, identity, log, setup.MaxPlayers, peerKey: peerKey);
            // Asked at every hello: the group is chosen (and its members known) only once the lobby is open.
            // Direct games (tests) let everyone in, except who a host removed from the group.
            var isHostsFriend = setup.IsHostsFriend ?? (_ => true);
            host.Admits = key => OpenTable.Admits(key, desk.Current ?? LobbyGroup, isHostsFriend);
        }
        else
        {
            // Over Steam the host is the lobby owner, known by Steam ID; locally by its name (the session's default).
            var hostKey = transport is Steam.SteamTransport steamClient ? steamClient.HostKey : null;
            client = new ClientSession(transport, game, identity, log, hostKey: hostKey);
        }

        OpenGroups(identity);

        Active = this;
        LastOutcome = GameOutcome.None;
        lastProgress = Time.realtimeSinceStartup;
        Plugin.Log.LogInfo($"Net: {setup.Description}{(setup.Bot ? ", bot" : string.Empty)}.");
    }

    private void Update()
    {
        // Also after the end: at game over the game offers undo once more.
        UndoButton.Hide();
        if (finished)
        {
            return;
        }

        try
        {
            if (!IsLocalTurn)
            {
                // A held tile belongs to one turn.
                botHold = null;
            }

            KeepRunningInBackground();
            // Known placements in a row: the host restoring a continued game, a client following it or catching up.
            var queued = client?.QueuedPlacements ?? 0;
            if (queued > 1)
            {
                lastBacklog = Time.realtimeSinceStartup;
            }

            adapter.Hurry = host?.IsRestoring == true
                || (client != null && (client.IsCatchingUp || (queued > 0 && Time.realtimeSinceStartup - lastBacklog < BacklogHurrySeconds)));
            adapter.Tick();
            if (host != null)
            {
                UpdateHost(host);
            }
            else if (client != null)
            {
                UpdateClient(client);
            }

            ShowLobbyProgress();
            if (!finished && adapter.Failure != null)
            {
                // The others must not wait for a game that no longer exists here.
                host?.EndGame(0);
                Finish(false, adapter.Failure, GameOutcome.Failed(adapter.Failure));
            }
        }
#pragma warning disable CA1031 // A fault in the session must end the session, not disturb the game loop.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Finish(false, "internal error: " + ex, GameOutcome.Failed(ex.Message));
        }
    }

    /// <summary>
    /// The others wait for this game, so it must not pause when its window loses focus (the game
    /// has a setting for that). The player's setting comes back when the network game ends.
    /// </summary>
    private void KeepRunningInBackground()
    {
        runInBackgroundBefore ??= Application.runInBackground;
        if (!Application.runInBackground)
        {
            Application.runInBackground = true;
        }
    }

    private void RestoreRunInBackground()
    {
        if (runInBackgroundBefore.HasValue)
        {
            var settings = FindObjectOfType<SettingsRouter>();
            Application.runInBackground = settings != null ? settings.RunInBackground : runInBackgroundBefore.Value;
            runInBackgroundBefore = null;
        }
    }

    /// <summary>Test runs, host: removes the player on seat 1 from the group once enough placements are on the board.</summary>
    private void RemoveOnPurpose(int placements)
    {
        if (setup.Fault != InjectedFault.Remove || removedOnPurpose || placements < setup.FaultAt || !IsPlaying || host?.KeyOf(1) is not { } key)
        {
            return;
        }

        removedOnPurpose = true;
        Plugin.Log.LogWarning($"Net: test fault, removing player 2 from the group after {placements} placements.");
        RemoveMember(key);
    }

    /// <summary>Test runs: leaves on purpose once enough placements are on the board.</summary>
    private bool LeaveOnPurpose(int placements)
    {
        if (setup.Fault != InjectedFault.Leave || placements < setup.FaultAt || !IsPlaying)
        {
            return false;
        }

        Plugin.Log.LogWarning($"Net: test fault, leaving the game after {placements} placements.");
        Leave();
        return true;
    }

    private void UpdateHost(HostSession session)
    {
        session.Update();
        UpdateHeartInHand();
        status = session.State == HostState.Playing
            ? $"{Players(session.PlayerCount)} · {Turn(session.IsLocalTurn, session.CurrentPlayer)}"
            : $"host · {session.State} · {Players(session.PlayerCount)}";

        RemoveOnPurpose(session.PlacementsConfirmed);
        if (LeaveOnPurpose(session.PlacementsConfirmed))
        {
            return;
        }

        if (session.State == HostState.Lobby)
        {
            UpdateGroupLobby(session);
        }

        switch (session.State)
        {
            case HostState.Lobby when setup.AutoStartPlayers > 0 && session.PlayerCount >= setup.AutoStartPlayers:
                StartGame();
                break;
            case HostState.Playing when adapter.IsGameOver || (setup.Moves > 0 && session.PlacementsConfirmed >= setup.Moves):
                // Who is still there counts now; after the end everyone is free to leave.
                playersAtEnd = session.PlayerCount;
                session.EndGame(adapter.Score, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                break;
            case HostState.Playing when setup.Bot && session.IsLocalTurn && !SomeoneIsCatchingUp:
                PlayBotMove(HostSession.LocalPlayer);
                break;
            case HostState.Over:
                if (closingSince < 0f)
                {
                    closingSince = Time.realtimeSinceStartup;
                }
                else if (Time.realtimeSinceStartup - closingSince >= ClosingSeconds)
                {
                    // Who left, drifted or caught up is in the result lines; the test decides what was expected.
                    Finish(
                        true,
                        $"game over after {session.PlacementsConfirmed} placements, score {adapter.Score}",
                        GameOutcome.GameOver(session.PlacementsConfirmed, adapter.Score, session.Tally, session.HeartPoints));
                }

                return;
        }

        SharePreview();
        MirrorRemotePreview();
        SharePointer();
        CountPointers();
        SendBeacons();
        TrackSpots();
        TrackGroupGame();

        TakeScreenshot(session.PlacementsConfirmed);
        ProbeScoringCard(session.PlacementsConfirmed);
        ProbeTurnLock(session.PlacementsConfirmed);
        WatchProgress((int)session.State * 1_000_000 + session.PlacementsConfirmed);
    }

    private void UpdateClient(ClientSession session)
    {
        session.Update();
        UpdateHeartInHand();
        status = session.IsCatchingUp
            ? $"player {session.PlayerIndex + 1} · catching up"
            : session.State == ClientState.Playing
            ? $"player {session.PlayerIndex + 1} · {Turn(session.CurrentPlayer == session.PlayerIndex, session.CurrentPlayer)}"
            : $"player {session.PlayerIndex + 1} · {session.State}";

        if (LeaveOnPurpose(session.PlacementsApplied))
        {
            return;
        }

        if (session.LastPlaceRejection.HasValue && session.IsLocalTurn)
        {
            // Counted once: the next request clears it.
            rejectedMoves++;
        }

        switch (session.State)
        {
            case ClientState.Playing when setup.Bot && session.IsLocalTurn && !SomeoneIsCatchingUp:
                PlayBotMove(session.PlayerIndex);
                break;
            case ClientState.Over:
                // The host ends a game early by leaving; only a finished landscape is a game over here.
                Finish(
                    true,
                    $"game over after {session.PlacementsApplied} placements, score {adapter.Score}",
                    adapter.IsGameOver ? GameOutcome.GameOver(session.PlacementsApplied, adapter.Score, session.FinalTally, session.HeartPoints) : GameOutcome.Of(OutcomeKind.EndedByHost));
                return;
            case ClientState.Rejected when session.Rejection?.Reason == RejectReason.GameKeepsDiverging:
                Finish(false, "this game kept drifting from the host's and was removed", GameOutcome.Of(OutcomeKind.KeptDrifting));
                return;
            case ClientState.Rejected when session.Rejection?.Reason == RejectReason.Removed && session.PlayerIndex >= 0:
                Finish(false, "removed from the save game by the host", GameOutcome.Of(OutcomeKind.Removed));
                return;
            case ClientState.Rejected:
                var reason = session.Rejection?.Reason ?? default;
                var expected = PlayerName.Sanitize(session.Rejection?.Expected ?? string.Empty);
                Finish(false, $"the host refused the connection: {reason} (host has {expected})", GameOutcome.Rejected(reason, expected));
                return;
            case ClientState.Disconnected when session.PlayerIndex < 0:
                Finish(false, "the host did not answer", GameOutcome.Of(OutcomeKind.NoAnswer));
                return;
            case ClientState.Disconnected:
                Finish(false, "connection to the host lost", GameOutcome.Of(OutcomeKind.HostLost));
                return;
        }

        SharePreview();
        MirrorRemotePreview();
        SharePointer();
        CountPointers();
        SendBeacons();
        TrackSpots();
        TrackGroupGame();

        TakeScreenshot(session.PlacementsApplied);
        ProbeScoringCard(session.PlacementsApplied);
        ProbeTurnLock(session.PlacementsApplied);
        WatchProgress((int)session.State * 1_000_000 + session.PlacementsApplied);
    }

    /// <summary>
    /// The others see where the player on turn holds the tile. Sent when it changes, at most ten
    /// times a second; the last position always goes out.
    /// </summary>
    private void SharePreview()
    {
        if (!IsPlaying || IsCatchingUp || !IsLocalTurn)
        {
            // A new turn starts with nothing shown.
            sentPreview = default;
            return;
        }

        var visible = adapter.TryGetLocalPreview(out var q, out var r, out var rotation);
        var preview = (visible, q, r, rotation, heartInHand);
        var now = Time.realtimeSinceStartup;
        if (preview == sentPreview || now - previewSentAt < PreviewIntervalSeconds)
        {
            return;
        }

        var sent = host != null ? host.ShowLocalPreview(visible, q, r, rotation, heartInHand) : client!.ShowLocalPreview(visible, q, r, rotation, heartInHand);
        if (sent)
        {
            sentPreview = preview;
            previewSentAt = now;
        }
    }

    /// <summary>
    /// While someone else is on turn, the others see which free spot this player points at with
    /// the mouse. Moving over a placed tile keeps the last spot (no flicker while crossing the
    /// board); off the board, over the interface or with the window in the background, it goes.
    /// Sent when it changes, at most ten times a second.
    /// </summary>
    private void SharePointer()
    {
        if (!IsPlaying || IsCatchingUp || IsLocalTurn)
        {
            sentPointer = default;
            pointer = default;
            return;
        }

        var now = Time.realtimeSinceStartup;
        if (setup.Bot)
        {
            // Bots point somewhere now and then, so the test runs cover it.
            if (now >= botPointerAt)
            {
                pointerRandom ??= new System.Random(LocalPlayer + 1);
                pointer = adapter.TryPickFreeSlot(pointerRandom, out var bq, out var br) ? (true, bq, br) : default;
                botPointerAt = now + BotPointerSeconds;
            }
        }
        else
        {
            pointer = LocalPointer(pointer);
        }

        if (pointer == sentPointer || now - pointerSentAt < PreviewIntervalSeconds)
        {
            return;
        }

        var sent = host != null ? host.ShowLocalPointer(pointer.Visible, pointer.Q, pointer.R) : client!.ShowLocalPointer(pointer.Visible, pointer.Q, pointer.R);
        if (sent)
        {
            sentPointer = pointer;
            pointerSentAt = now;
        }
    }

    private (bool Visible, int Q, int R) LocalPointer((bool Visible, int Q, int R) last)
    {
        var mouse = Input.mousePosition;
        var outside = mouse.x < 0f || mouse.y < 0f || mouse.x > Screen.width || mouse.y > Screen.height;
        var events = UnityEngine.EventSystems.EventSystem.current;
        if (!Application.isFocused || outside || (events != null && events.IsPointerOverGameObject()))
        {
            return default;
        }

        return adapter.PointAt(mouse, out var q, out var r) switch
        {
            PointedAt.Slot => (true, q, r),
            PointedAt.Tile => last,
            _ => default,
        };
    }

    /// <summary>
    /// The ping key sends the spot under the mouse (or, during the own turn with the mouse off the
    /// board, the held tile's spot) to everyone; the sessions allow one ping per second. Bots ping
    /// a random free spot now and then, so the test runs cover it.
    /// </summary>
    private void SendBeacons()
    {
        if (!IsPlaying || IsCatchingUp)
        {
            return;
        }

        int q;
        int r;
        var now = Time.realtimeSinceStartup;
        if (setup.Bot)
        {
            CheckBotFocus(now);
            if (now < botBeaconAt)
            {
                return;
            }

            botBeaconAt = now + BotBeaconSeconds;
            pointerRandom ??= new System.Random(LocalPlayer + 1);
            if (!adapter.TryPickFreeSlot(pointerRandom, out q, out r))
            {
                return;
            }
        }
        else if (!Application.isFocused || !Input.GetKeyDown(PingKey))
        {
            return;
        }
        else if (adapter.PointAt(Input.mousePosition, out q, out r) == PointedAt.Nothing
            && !(IsLocalTurn && adapter.TryGetLocalPreview(out q, out r, out _)))
        {
            return;
        }

        _ = host != null ? host.SendLocalBeacon(q, r) : client!.SendLocalBeacon(q, r);
    }

    /// <summary>
    /// Bots also do what a click on a name in the top row does, then check a moment later that the
    /// camera moved; the test report counts these as <c>focus-moves</c>.
    /// </summary>
    private void CheckBotFocus(float now)
    {
        if (botFocusCheckAt >= 0f)
        {
            if (now >= botFocusCheckAt)
            {
                botFocusCheckAt = -1f;
                if (adapter.TryGetCameraPosition(out var position) && (position - botFocusFrom).sqrMagnitude > 0.01f)
                {
                    focusMoves++;
                }
            }

            return;
        }

        if (now < botFocusAt || IsLocalTurn)
        {
            return;
        }

        botFocusAt = now + BotFocusSeconds;

        foreach (var seen in lastSpot)
        {
            // Only a spot away from the middle of the view shows that the view moved.
            if (seen.Key != LocalPlayer
                && adapter.TryGetCameraPosition(out botFocusFrom)
                && adapter.TryGetWorldPosition(seen.Value.Q, seen.Value.R, out var target)
                && new Vector2(target.x - botFocusFrom.x, target.z - botFocusFrom.z).sqrMagnitude > 0.25f)
            {
                FocusOnPlayer(seen.Key);
                botFocusCheckAt = now + 1.5f;
                return;
            }
        }
    }

    /// <summary>Remembers where each player was seen last, for a click on their name; counts others' pings for the test report.</summary>
    private void TrackSpots()
    {
        if (RemotePreview is { Visible: true } preview)
        {
            lastSpot[preview.PlayerIndex] = (preview.Q, preview.R);
        }

        foreach (var shown in RemotePointers)
        {
            lastSpot[shown.PlayerIndex] = (shown.Q, shown.R);
        }

        foreach (var beacon in RecentBeacons)
        {
            if (beacon.Number > beaconSeen)
            {
                beaconSeen = beacon.Number;
                lastSpot[beacon.PlayerIndex] = (beacon.Q, beacon.R);
                if (beacon.PlayerIndex != LocalPlayer)
                {
                    beaconsShown++;
                }
            }
        }

        if (LastPlacement is { } placed && placed.Number != placementSeen)
        {
            placementSeen = placed.Number;
            lastSpot[placed.PlayerIndex] = (placed.Q, placed.R);
        }

        // The own spot: the held tile during the own turn, the pointer otherwise.
        if (IsLocalTurn && adapter.TryGetLocalPreview(out var q, out var r, out _))
        {
            lastSpot[LocalPlayer] = (q, r);
        }
        else if (pointer.Visible)
        {
            lastSpot[LocalPlayer] = (pointer.Q, pointer.R);
        }
    }

    /// <summary>Counts how often other players' pointers changed here, for the test report.</summary>
    private void CountPointers()
    {
        var text = new System.Text.StringBuilder();
        foreach (var shown in RemotePointers)
        {
            text.Append(shown.PlayerIndex).Append(':').Append(shown.Q).Append(',').Append(shown.R).Append(';');
        }

        var signature = text.ToString();
        if (signature != seenPointers)
        {
            if (signature.Length > 0)
            {
                pointersShown++;
            }

            seenPointers = signature;
        }
    }

    /// <summary>
    /// Moves this game's preview tile to where the player on turn holds theirs, and takes it off the
    /// board again when they no longer hold it over a free spot (as their own game does), so it never
    /// looks placed where it was only tried.
    /// </summary>
    private void MirrorRemotePreview()
    {
        var preview = RemotePreview;
        if (preview is not { Visible: true } shown || !IsPlaying || IsLocalTurn)
        {
            if (mirrored != null && IsPlaying && !IsLocalTurn && adapter.TakeTileOffBoard())
            {
                previewsHidden++;
            }

            mirrored = null;
            return;
        }

        if (mirrored is { } last && last.PlayerIndex == shown.PlayerIndex && last.Q == shown.Q && last.R == shown.R
            && last.Rotation == shown.Rotation)
        {
            return;
        }

        if (adapter.TryMirrorPreview(shown.Q, shown.R, shown.Rotation))
        {
            if (mirrored == null)
            {
                mirroredSince = Time.realtimeSinceStartup;
            }

            mirrored = shown;
            previewsShown++;
        }
    }

    /// <summary>Unattended runs keep one picture of the screen, so the display can be checked afterwards.</summary>
    private void TakeScreenshot(int placements)
    {
        // Preferably with another player's tile on the board, to check its marker.
        var showsPreview = mirrored != null && Time.realtimeSinceStartup - mirroredSince > 0.3f;
        if (setup.ResultPath != null && !screenshotTaken && !ScoringCard.IsOpen && placements >= ScreenshotAfterPlacements && IsPlaying
            && (showsPreview || IsCatchingUp || placements >= ScreenshotLatestAfter))
        {
            screenshotTaken = true;
            // The game ships a reduced Unity: only this overload of the call exists.
            ScreenCapture.CaptureScreenshot(Path.ChangeExtension(setup.ResultPath, ".png"), 1);
        }
    }

    /// <summary>
    /// Unattended runs click the rules icon once, through the game's own pointer handling: the card must open, is
    /// pictured (<c>net-result-NAME-rules.png</c>) and must close with the second click.
    /// </summary>
    private void ProbeScoringCard(int placements)
    {
        var now = Time.realtimeSinceStartup;
        if (setup.ResultPath == null || scoringProbeStep > 2 || placements < 1 || !IsPlaying || IsCatchingUp || now < scoringProbeAt)
        {
            return;
        }

        scoringProbeAt = now + 0.7f;
        switch (scoringProbeStep++)
        {
            case 0 when !ScoringCard.ClickIcon():
                // A continued game counts its placements while they are still made again, with the board not shown yet.
                scoringCard = "icon not under the pointer";
                scoringProbeStep = ++scoringProbeTries < ScoringProbeMaxTries ? 0 : 3;
                break;
            case 0:
                scoringCard = ScoringCard.IsOpen ? "opened" : "did not open";
                break;
            case 1:
                ScreenCapture.CaptureScreenshot(Path.ChangeExtension(setup.ResultPath, null) + "-rules.png", 1);
                break;
            default:
                if (scoringCard == "opened")
                {
                    scoringCard = ScoringCard.ClickIcon() && !ScoringCard.IsOpen ? "ok" : "did not close";
                }

                break;
        }
    }

    /// <summary>Unattended runs check once that the local player is locked out during someone else's turn.</summary>
    private void ProbeTurnLock(int placements)
    {
        if (setup.ResultPath != null && turnLock == "not checked" && placements >= 2 && IsPlaying && CurrentPlayer != LocalPlayer)
        {
            turnLock = adapter.ProbeTurnLock() ?? turnLock;
        }
    }

    /// <summary>Bots give a player who rebuilds the game the time to do so, as people at a table would.</summary>
    private bool SomeoneIsCatchingUp
    {
        get
        {
            foreach (var seat in Seats)
            {
                if (seat.Status == SeatStatus.CatchingUp)
                {
                    return true;
                }
            }

            return false;
        }
    }

    private static string Players(int count) => count == 1 ? "1 player" : count.ToString(CultureInfo.InvariantCulture) + " players";

    private static string Turn(bool mine, int currentPlayer) => mine ? "your turn" : $"player {currentPlayer + 1} is placing";

    /// <summary>A tile a bot holds over the board before placing it.</summary>
    private readonly struct BotHold
    {
        public BotHold(int tileSeed, int q, int r, int rotation, float since)
        {
            TileSeed = tileSeed;
            Q = q;
            R = r;
            Rotation = rotation;
            Since = since;
        }

        public int TileSeed { get; }

        public int Q { get; }

        public int R { get; }

        public int Rotation { get; }

        public float Since { get; }
    }

    private void PlayBotMove(int playerIndex)
    {
        if (botRandom == null)
        {
            if (!adapter.TryGetGenerator(out var seed, out _, out _))
            {
                return;
            }

            // Each seat makes its own choices, repeatable for a given game seed.
            botRandom = new System.Random(unchecked((seed * 31) + playerIndex));
        }

        var now = Time.realtimeSinceStartup;
        if (botHold is not { } hold || !adapter.TryGetCurrentTile(out var tileSeed) || tileSeed != hold.TileSeed)
        {
            botHold = adapter.TryGetCurrentTile(out tileSeed) && adapter.TryPreviewRandomMove(botRandom, out var q, out var r, out var rotation)
                ? new BotHold(tileSeed, q, r, rotation, now)
                : null;
            // Every third tile the bot first takes it off the board for a while, like a player moving the mouse
            // away, so the runs check that the others stop showing it (the moves themselves stay the same).
            botLetsGo = botHold != null && ++botHolds % 3 == 2;
            if (botHold != null && heartInHand == HeartKind.None)
            {
                PickBotHeart(playerIndex);
            }

            return;
        }

        PictureHeldHeart(now - hold.Since);
        if (botLetsGo && now - hold.Since >= BotHoverSeconds)
        {
            botLetsGo = false;
            adapter.TakeTileOffBoard();
            botHold = new BotHold(hold.TileSeed, hold.Q, hold.R, hold.Rotation, now);
            return;
        }

        if (now - hold.Since >= BotHoverSeconds)
        {
            botHold = null;
            adapter.TryPlacePreviewedMove(hold.Q, hold.R, hold.Rotation);
        }
    }

    /// <summary>Unattended runs must end by themselves, also when the other side never shows up.</summary>
    private void WatchProgress(int mark)
    {
        var now = Time.realtimeSinceStartup;
        if (mark != progressMark)
        {
            progressMark = mark;
            lastProgress = now;
        }
        else if (setup.ResultPath != null && now - lastProgress > StallTimeoutSeconds)
        {
            var waiting = adapter.WaitingFor.Length > 0 ? ", game start waiting for " + adapter.WaitingFor : string.Empty;
            var stalled = $"no progress for {StallTimeoutSeconds:0} seconds ({status}{waiting})";
            Finish(false, stalled, GameOutcome.Failed(stalled));
        }
    }

    /// <param name="success">Whether the run did what it should (for test runs).</param>
    /// <param name="message">English, for the log and the result file the test scripts read.</param>
    /// <param name="outcome">The same for the player, in their language.</param>
    private void Finish(bool success, string message, GameOutcome outcome)
    {
        finished = true;
        if (Active == this)
        {
            Active = null;
        }

        // Read before the group's game is closed: showing the group's progress afterwards clears what was noted.
        var deferredRewards = SandboxState.DeferredRewards.Count;
        var unlockedInGame = SandboxState.UnlockedInGame.ToList();
        outcome = FinishGroupGame(outcome);
        transport?.Dispose();
        transport = null;
        RestoreRunInBackground();
        adapter.EndHurry();

        var placements = host?.PlacementsConfirmed ?? client?.PlacementsApplied ?? 0;
        var recordingPath = recorder.CurrentPath;
        // Unattended runs check that the board left over cannot be played on alone (it belongs to the group).
        // After a real game over there is no tile left to try.
        var leftOverLock = setup.ResultPath == null || !SharedBoard.IsLeftOver ? "not checked"
            : adapter.IsGameOver ? "game over"
            : adapter.ProbeTurnLock() ?? "not checked";

        // A lock that let input through fails the run, whatever else happened.
        if (success && turnLock.StartsWith("FAILED", StringComparison.Ordinal))
        {
            success = false;
            message = "turn lock " + turnLock;
            outcome = GameOutcome.Failed(message);
        }
        else if (success && leftOverLock.StartsWith("FAILED", StringComparison.Ordinal))
        {
            success = false;
            message = "left-over board " + leftOverLock;
            outcome = GameOutcome.Failed(message);
        }

        var lines = new List<string>
        {
            success ? "OK" : "FAILED",
            $"role: {(setup.IsHost ? "Host" : "Client")}",
            $"message: {message}",
            "placements: " + placements.ToString(CultureInfo.InvariantCulture),
            "rejected-moves: " + rejectedMoves.ToString(CultureInfo.InvariantCulture),
            "turn-lock: " + turnLock,
            "left-over-lock: " + leftOverLock,
            "scoring-card: " + scoringCard,
            "players: " + (host != null ? $"{playersAtStart} at the start, {playersAtEnd} at the end" : "-"),
            "desync-reports: " + (host?.DesyncReports ?? 0).ToString(CultureInfo.InvariantCulture),
            "longest-silence: " + (host != null ? (host.LongestSilenceMs / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " s" : "-"),
            "previews-shown: " + previewsShown.ToString(CultureInfo.InvariantCulture),
            "previews-hidden: " + previewsHidden.ToString(CultureInfo.InvariantCulture),
            "pointers-shown: " + pointersShown.ToString(CultureInfo.InvariantCulture),
            "beacons-shown: " + beaconsShown.ToString(CultureInfo.InvariantCulture),
            "focus-moves: " + focusMoves.ToString(CultureInfo.InvariantCulture),
            "tiles-shown-turned-wrong: " + (adapter.TilesShownTurnedWrong()?.ToString(CultureInfo.InvariantCulture) ?? "-"),
            "catch-ups: " + (host?.CatchUps ?? client?.Resyncs ?? 0).ToString(CultureInfo.InvariantCulture),
            "fault: " + (setup.Fault == InjectedFault.None ? "none"
                : $"{setup.Fault.ToString().ToLowerInvariant()}@{setup.FaultAt}{(fault != null && !fault.Injected ? " (not reached)" : string.Empty)}"),
            "steam-writes-blocked: " + SandboxState.BlockedSteamWrites.ToString(CultureInfo.InvariantCulture),
            "direct-preference-writes-kept: " + SandboxState.DirectPreferenceWrites.ToString(CultureInfo.InvariantCulture),
            "progress-frozen-outside-games: " + SandboxState.SkippedProgressChanges.ToString(CultureInfo.InvariantCulture) + " changes skipped",
            "unlocks-for-next-game: " + deferredRewards.ToString(CultureInfo.InvariantCulture),
            "unlocks-in-game: " + unlockedInGame.Count.ToString(CultureInfo.InvariantCulture)
                + (unlockedInGame.Count > 0 ? " (" + string.Join(", ", unlockedInGame) + ")" : string.Empty),
            $"recording: {(recordingPath == null ? "-" : Path.GetFileName(recordingPath))}",
            "tally: " + TallyLine(host?.Tally ?? client?.FinalTally),
            "hearts: " + HeartsLine(),
            "heart-clicks: " + heartClicks.ToString(CultureInfo.InvariantCulture) + " ok, " + heartClicksMissed.ToString(CultureInfo.InvariantCulture) + " missed",
            "heart-blocks: " + HeartPieces.Shown.ToString(CultureInfo.InvariantCulture),
        };
        lines.AddRange(GroupResultLines());

        if (success)
        {
            Plugin.Log.LogInfo($"Net: finished, {message}.");
        }
        else
        {
            Plugin.Log.LogError($"Net: failed, {message}.");
        }

        LastOutcome = outcome;
        LastOutcomeTime = Time.realtimeSinceStartup;
        status = string.Empty;
        if (setup.ResultPath == null)
        {
            // A game between people: the board stays, and the player decides what happens next.
            Destroy(gameObject);
            return;
        }

        try
        {
            File.WriteAllLines(setup.ResultPath, lines);
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            Plugin.Log.LogError($"Net: could not write the result file: {ex.Message}");
        }

        Application.Quit();
    }

    /// <summary>"anna 6 120, ben 6 90" (name, tiles, points), for the test scripts; "-" without a count.</summary>
    private static string TallyLine(IReadOnlyList<PlayerTally>? tally) =>
        tally == null || tally.Count == 0 ? "-" : string.Join(", ", tally.Select(t => t.ToString()));

    /// <summary>
    /// The game window is being closed: the connection ends now, while Steam is still running. The game shuts Steam
    /// down when its own <c>SteamManager</c> is destroyed, and in which order Unity destroys the objects is not defined.
    /// </summary>
    private void CloseOnQuit()
    {
        Application.quitting -= CloseOnQuit;
        Plugin.Log.LogInfo("Net: the game is closing; the connection is closed first.");
        transport?.Dispose();
        transport = null;
    }

    private void OnDestroy()
    {
        Application.quitting -= CloseOnQuit;
        if (Active == this)
        {
            Active = null;
        }

        if (!finished && desk != null)
        {
            // The game window was closed during the game: what was played stays.
            FinishGroupGame(GameOutcome.None);
        }

        RestoreRunInBackground();
        adapter?.EndHurry();
        UndoButton.Restore();
        Ui.TileBacks.RemoveAll();
        transport?.Dispose();
    }
}

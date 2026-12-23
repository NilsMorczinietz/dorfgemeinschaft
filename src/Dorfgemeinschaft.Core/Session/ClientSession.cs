using System;
using System.Collections.Generic;
using System.Globalization;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Hearts;
using Dorfgemeinschaft.Net;
using Dorfgemeinschaft.Protocol;
using Dorfgemeinschaft.Recording;
using Dorfgemeinschaft.Settings;

namespace Dorfgemeinschaft.Session;

public enum ClientState
{
    Connecting,

    /// <summary>Hello sent, waiting for the host's answer.</summary>
    Joining,
    Lobby,

    /// <summary>Setting up the game with the host's seed (at the start, or to catch up).</summary>
    Starting,
    Playing,

    /// <summary>The local game drifted from the host's; waiting for the host to send the game again.</summary>
    Resyncing,
    Over,
    Rejected,
    Disconnected,
}

/// <summary>
/// A player who is not the host. Sends requests and applies exactly what the host records, in the
/// host's order, comparing its own game against the host's control values after every placement.
/// If they differ, it asks for the game again and rebuilds it from the host's record.
/// </summary>
public sealed class ClientSession
{
    private const int HostPeer = 0;

    /// <summary>Document parts sent to the host per second at most, well inside its packet budget.</summary>
    public const int PartsPerSecond = 12;

    private readonly INetTransport transport;
    private readonly IGameAdapter game;
    private readonly SessionIdentity identity;
    private readonly Action<string> log;
    private readonly Func<long> clock;

    /// <summary>The host's record as received: placements and seat changes, applied strictly in this order.</summary>
    private readonly Queue<NetMessage> pendingEvents = new Queue<NetMessage>();
    private readonly string?[] names = new string?[MessageCodec.MaxPlayers];
    private readonly SeatStatus[] seats = new SeatStatus[MessageCodec.MaxPlayers];
    private bool readySent;
    private bool awaitingAnswer;
    private bool gameOverReceived;
    private bool catchingUp;
    private int recordedEventsToApply;
    private int currentPlayer;
    private readonly PointerTable pointers = new PointerTable();
    private readonly BeaconLog beacons = new BeaconLog();
    private long lastHeard;
    private long lastPing;
    private readonly DocumentAssembler documents = new DocumentAssembler();
    private readonly Queue<byte[]> outgoingParts = new Queue<byte[]>();
    private readonly HashSet<Guid> copiesSent = new HashSet<Guid>();
    private readonly List<PlacementRecord> placements = new List<PlacementRecord>();
    private readonly List<string> placers = new List<string>();
    private readonly HeartTable hearts = new HeartTable();
    private GroupStart? pendingStart;
    private readonly string? hostKey;
    private double partTokens = PartsPerSecond;
    private long partsRefilledAt;

    /// <param name="hostKey">
    /// The host's key in groups as the connection knows it (Steam: the lobby owner's Steam ID); null: taken from the
    /// host's name, as the host keys players in direct games.
    /// </param>
    public ClientSession(INetTransport transport, IGameAdapter game, SessionIdentity identity, Action<string>? log = null, Func<long>? clock = null, string? hostKey = null)
    {
        this.hostKey = hostKey != null && Group.IsPlayerKey(hostKey) ? hostKey : null;
        this.transport = transport ?? throw new ArgumentNullException(nameof(transport));
        this.game = game ?? throw new ArgumentNullException(nameof(game));
        this.identity = identity ?? throw new ArgumentNullException(nameof(identity));
        this.log = log ?? (_ => { });
        this.clock = clock ?? SessionClock.Default;
        lastHeard = lastPing = this.clock();
        for (var i = 0; i < seats.Length; i++)
        {
            seats[i] = SeatStatus.Playing;
        }
    }

    public ClientState State { get; private set; } = ClientState.Connecting;

    public int PlayerIndex { get; private set; } = -1;

    /// <summary>Whose turn it is. A change ends the previous player's preview.</summary>
    public int CurrentPlayer
    {
        get => currentPlayer;
        private set
        {
            if (value != currentPlayer)
            {
                currentPlayer = value;
                RemotePreview = null;

                // The player now on turn holds a tile instead of pointing.
                pointers.Clear(value);
            }
        }
    }

    /// <summary>Where the other player on turn holds the tile, for display; null when unknown.</summary>
    public PlayerPreview? RemotePreview { get; private set; }

    /// <summary>Where the other players not on turn point, for display.</summary>
    public IReadOnlyList<PlayerPointer> RemotePointers => pointers.Visible;

    /// <summary>The latest pings, this player's own included, oldest first; for display.</summary>
    public IReadOnlyList<PlayerBeacon> RecentBeacons => beacons.Recent;

    /// <summary>The latest placement applied here and who made it, for display.</summary>
    public PlacementMark? LastPlacement { get; private set; }

    /// <summary>
    /// The host's key in groups: from the connection, or (direct games) from the host's name; null until known. A group
    /// copy follows only its own host (<see cref="GroupDesk.BeginAsGuest"/>).
    /// </summary>
    public string? HostKey => hostKey ?? (names[HostSession.LocalPlayer] is { } name ? SessionIdentity.KeyForName(name) : null);

    /// <summary>Seats at the table, including empty ones; 0 until the host has sent the first seat list.</summary>
    public int PlayerCount { get; private set; }

    /// <summary>Placements applied to the current game (after catching up: all of them, counted again).</summary>
    public int PlacementsApplied { get; private set; }

    /// <summary>Times this client found its game different from the host's and asked for it again.</summary>
    public int Resyncs { get; private set; }

    /// <summary>True while the game is being rebuilt from the host's record (after drifting, or when joining late).</summary>
    public bool IsCatchingUp => catchingUp && (State == ClientState.Resyncing || State == ClientState.Starting || State == ClientState.Playing);

    /// <summary>
    /// Placements the host confirmed that wait to be made in this game. More than one means this game is
    /// behind, as while the host restores a continued game: the waiting ones can follow without pause.
    /// </summary>
    public int QueuedPlacements
    {
        get
        {
            var count = 0;
            foreach (var message in pendingEvents)
            {
                if (message is PlaceConfirmedMessage)
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>Everyone at the table in turn order, as announced by the host (already in the lobby).</summary>
    public IReadOnlyList<PlayerSeat> Seats
    {
        get
        {
            var list = new PlayerSeat[Math.Min(PlayerCount, MessageCodec.MaxPlayers)];
            for (var i = 0; i < list.Length; i++)
            {
                list[i] = new PlayerSeat(i, names[i] ?? PlayerName.Fallback, seats[i]);
            }

            return list;
        }
    }

    /// <summary>Why the host refused or removed this player, when <see cref="State"/> is Rejected.</summary>
    public RejectMessage? Rejection { get; private set; }

    public PlaceRejectReason? LastPlaceRejection { get; private set; }

    public bool IsLocalTurn =>
        State == ClientState.Playing && CurrentPlayer == PlayerIndex && !awaitingAnswer && pendingEvents.Count == 0;

    /// <summary>The group the host offers in the lobby; null before the host chose (or outside group games).</summary>
    public GroupOffer? Offer { get; private set; }

    /// <summary>What the current game was set up with; null outside group games. The member list follows changes.</summary>
    public GroupStart? Start { get; private set; }

    /// <summary>How the current game is played, as the host's start said (Classic before the first start).</summary>
    public GameSettings Settings { get; private set; } = GameSettings.Classic;

    /// <summary>What the host shows for the next game while in the lobby; null until the host has said.</summary>
    public GameSettings? LobbySettings { get; private set; }

    /// <summary>Every placement applied to the current game, in order: what the group saves.</summary>
    public IReadOnlyList<PlacementRecord> Placements => placements;

    /// <summary>
    /// Who placed each of <see cref="Placements"/>, by seat name. The host places the saved part of
    /// a continued game itself, so who placed those is unknown here (""); the own group copy may know.
    /// </summary>
    public IReadOnlyList<string> Placers => placers;

    /// <summary>The hearts of the current game: the stock it began with, what is left, where the others lie.</summary>
    public HeartTable Hearts => hearts;

    /// <summary>What the hearts on the board are worth now; after the end what they brought, as the host counted.</summary>
    public int HeartPoints => gameOverReceived ? finalHeartPoints : hearts.Points(game.MatchingEdges);

    private int finalHeartPoints;

    /// <summary>Tiles and points per player as the host counted them, once the game is over; empty before.</summary>
    public IReadOnlyList<PlayerTally> FinalTally { get; private set; } = Array.Empty<PlayerTally>();

    /// <summary>When the host ended the game (Unix milliseconds); 0 before the end or when the host did not say.</summary>
    public long FinalEnded { get; private set; }

    /// <summary>
    /// Asked once per offered group: this player's full copy of it, if this player is a member and
    /// the copy holds something the host's does not; otherwise null.
    /// </summary>
    public Func<GroupOffer, Group?>? CopyProvider { get; set; }

    /// <summary>
    /// Shows the others where this player holds the tile during its turn. Returns false when it is
    /// not this player's turn. Call on change only; the caller limits how often.
    /// </summary>
    public bool ShowLocalPreview(bool visible, int q, int r, int rotation, HeartKind heart = HeartKind.None)
    {
        if (!IsLocalTurn)
        {
            return false;
        }

        Send(new PreviewMessage(PlayerIndex, visible, q, r, rotation, heart));
        return true;
    }

    /// <summary>
    /// Shows the others which free spot this player points at while it is someone else's turn.
    /// Returns false during this player's own turn or outside a game. Call on change only; the
    /// caller limits how often.
    /// </summary>
    public bool ShowLocalPointer(bool visible, int q, int r)
    {
        if (State != ClientState.Playing || IsLocalTurn)
        {
            return false;
        }

        Send(new PointerMessage(PlayerIndex, visible, q, r));
        return true;
    }

    /// <summary>Pings a spot for everyone. Returns false outside a game or within a second of the last ping.</summary>
    public bool SendLocalBeacon(int q, int r)
    {
        if (State != ClientState.Playing || !beacons.TryAdd(PlayerIndex, q, r, clock()))
        {
            return false;
        }

        Send(new BeaconMessage(PlayerIndex, q, r));
        return true;
    }

    /// <summary>Asks the host to place the current tile. Returns false if it is not this player's turn.</summary>
    public bool RequestLocalPlace(int q, int r, int rotation, HeartKind heart = HeartKind.None)
    {
        if (!IsLocalTurn || !game.TryGetCurrentTile(out var tileSeed))
        {
            return false;
        }

        awaitingAnswer = true;
        LastPlaceRejection = null;
        Send(new PlaceRequestMessage(q, r, rotation, tileSeed, heart));
        return true;
    }

    public void Update()
    {
        var now = clock();
        for (var handled = 0; handled < HostSession.MaxEventsPerUpdate && IsConnected && transport.TryDequeue(out var transportEvent); handled++)
        {
            switch (transportEvent.Kind)
            {
                case TransportEventKind.Connected:
                    State = ClientState.Joining;
                    lastHeard = now;
                    Send(new HelloMessage(ProtocolVersion.Current, identity.ModVersion, identity.GameVersion, identity.PlayerName));
                    break;
                case TransportEventKind.Disconnected:
                    if (State != ClientState.Over)
                    {
                        State = ClientState.Disconnected;
                        log("Connection to the host lost.");
                    }

                    break;
                case TransportEventKind.Packet:
                    lastHeard = now;
                    OnPacket(transportEvent.Packet);
                    break;
            }
        }

        if (IsConnected && State != ClientState.Connecting)
        {
            KeepAlive(now);
            SendParts(now);
        }

        if (State == ClientState.Starting && !readySent && game.TryGetGenerator(out var seed, out var step, out var content))
        {
            readySent = true;
            Send(new ReadyMessage(seed, step, content));
        }

        ApplyPendingEvents();

        // The end of the game must not overtake events that are recorded but not applied yet.
        if (gameOverReceived && pendingEvents.Count == 0
            && (State == ClientState.Playing || State == ClientState.Starting || State == ClientState.Resyncing))
        {
            State = ClientState.Over;
        }
    }

    private bool IsConnected =>
        State != ClientState.Rejected && State != ClientState.Disconnected && State != ClientState.Over;

    /// <summary>Tells the host this client is there, and notices a host that went silent.</summary>
    private void KeepAlive(long now)
    {
        if (now - lastHeard > HostSession.SilenceTimeoutMs)
        {
            Abort("The host has not been heard from in " + Int((int)(HostSession.SilenceTimeoutMs / 1000)) + " seconds.");
            return;
        }

        // Only a player the host knows may ping; before the welcome the hello is enough.
        if (State != ClientState.Joining && now - lastPing >= HostSession.PingIntervalMs)
        {
            lastPing = now;
            Send(PingMessage.Instance);
        }
    }

    /// <summary>Sends queued document parts at a steady pace, so the host's packet budget is never exceeded.</summary>
    private void SendParts(long now)
    {
        if (now > partsRefilledAt)
        {
            partTokens = Math.Min(PartsPerSecond, partTokens + ((now - partsRefilledAt) * PartsPerSecond / 1000.0));
            partsRefilledAt = now;
        }

        while (outgoingParts.Count > 0 && partTokens >= 1)
        {
            partTokens--;
            transport.Send(HostPeer, outgoingParts.Dequeue());
        }
    }

    private void OnDocument(DocumentKind kind, byte[] document)
    {
        switch (kind)
        {
            case DocumentKind.GroupOffer when State == ClientState.Lobby:
                if (!GroupCodec.TryDecodeOffer(document, out var offer))
                {
                    Abort("The host sent a malformed group offer.");
                    return;
                }

                Offer = offer;
                AnswerOffer(offer!);
                break;
            case DocumentKind.GroupStart when State == ClientState.Lobby || State == ClientState.Resyncing:
                if (!GroupCodec.TryDecodeStart(document, out pendingStart))
                {
                    Abort("The host sent malformed group data.");
                }
                else if (State == ClientState.Resyncing && Start != null && (pendingStart!.Group.Id != Start.Group.Id || pendingStart.GameId != Start.GameId))
                {
                    // Catching up is the same game again: a host that sends another one is not playing it.
                    pendingStart = null;
                    Abort("The host sent another group's game while catching up.");
                }

                break;
            case DocumentKind.GroupMembers when Start != null && (State == ClientState.Starting || State == ClientState.Playing || State == ClientState.Resyncing):
                if (!GroupCodec.TryDecodeMembers(document, out var members))
                {
                    Abort("The host sent a malformed member list.");
                    return;
                }

                Start = Start.WithGroup(Start.Group.WithMembers(members!));
                break;
            case DocumentKind.GroupCopy:
                Abort("The host sent a group copy.");
                break;
            default:
                // Crossed a change of state (an offer just before the start): moot now.
                break;
        }
    }

    /// <summary>Tells the host whether a copy follows; a copy goes out at most once per group.</summary>
    private void AnswerOffer(GroupOffer offer)
    {
        var copy = offer.Group != null && !copiesSent.Contains(offer.Group.Id) ? CopyProvider?.Invoke(offer) : null;
        if (copy == null || copy.Id != offer.Group!.Id || (copy.Open != null && !copy.Open.HasMoves))
        {
            Send(new GroupReplyMessage(offer.Number, copyFollows: false));
            return;
        }

        copiesSent.Add(copy.Id);
        Send(new GroupReplyMessage(offer.Number, copyFollows: true));
        foreach (var part in DocumentAssembler.Split(DocumentKind.GroupCopy, GroupCodec.EncodeCopy(offer.Number, copy)))
        {
            outgoingParts.Enqueue(MessageCodec.Encode(part));
        }

        log("Sending this player's copy of the group (" + Int(outgoingParts.Count) + " parts).");
    }

    private void ApplyPendingEvents()
    {
        while (State == ClientState.Playing && pendingEvents.Count > 0)
        {
            switch (pendingEvents.Peek())
            {
                case SeatChangedMessage seat:
                    pendingEvents.Dequeue();
                    ApplySeat(seat);
                    break;
                case PlaceConfirmedMessage placed when game.TryGetCurrentTile(out var tileSeed):
                    pendingEvents.Dequeue();
                    Apply(placed, tileSeed);
                    break;
                default:
                    // The next placement waits until the game shows its tile.
                    return;
            }

            if (State == ClientState.Playing && recordedEventsToApply > 0 && --recordedEventsToApply == 0)
            {
                // The whole record is applied: this game is the host's again.
                catchingUp = false;
            }
        }
    }

    private void OnPacket(byte[]? packet)
    {
        if (!MessageCodec.TryDecode(packet, out var message))
        {
            Abort("The host sent a malformed packet.");
            return;
        }

        switch (message)
        {
            case PingMessage:
                break;
            case DocumentPartMessage part:
                if (!documents.TryAdd(part, out var document))
                {
                    Abort("The host sent group data out of order.");
                }
                else if (document != null)
                {
                    OnDocument(part.Kind, document);
                }

                break;
            case WelcomeMessage welcome when State == ClientState.Joining || State == ClientState.Lobby:
                PlayerIndex = welcome.PlayerIndex;
                State = ClientState.Lobby;
                log("Joined as player " + Int(PlayerIndex) + ".");
                break;
            case RejectMessage reject when State != ClientState.Connecting:
                Rejection = reject;
                State = ClientState.Rejected;
                log("The host refused or removed this player: " + reject.Reason + ".");
                break;
            case PlayerInfoMessage info when State == ClientState.Lobby:
                names[info.PlayerIndex] = PlayerName.Sanitize(info.Name);
                PlayerCount = info.SeatCount;
                break;
            case PreviewMessage preview when State == ClientState.Playing:
                // Only the player on turn, and only once this game has caught up with the board.
                if (pendingEvents.Count == 0 && preview.PlayerIndex == CurrentPlayer && preview.PlayerIndex != PlayerIndex)
                {
                    RemotePreview = new PlayerPreview(preview.PlayerIndex, preview.Visible, preview.Q, preview.R, preview.Rotation, preview.Heart);
                }

                break;
            case PreviewMessage when State == ClientState.Starting || State == ClientState.Resyncing:
                break;
            case PointerMessage pointer when State == ClientState.Playing:
                if (pendingEvents.Count == 0 && pointer.PlayerIndex != PlayerIndex && pointer.PlayerIndex != CurrentPlayer)
                {
                    pointers.Apply(pointer.PlayerIndex, pointer.Visible, pointer.Q, pointer.R);
                }

                break;
            case PointerMessage when State == ClientState.Starting || State == ClientState.Resyncing:
                break;
            case BeaconMessage beacon when State == ClientState.Playing:
                if (pendingEvents.Count == 0 && beacon.PlayerIndex != PlayerIndex)
                {
                    // The host has limited the rate already.
                    beacons.Add(beacon.PlayerIndex, beacon.Q, beacon.R);
                }

                break;
            case BeaconMessage when State == ClientState.Starting || State == ClientState.Resyncing:
                break;
            case StartGameMessage start when State == ClientState.Lobby || State == ClientState.Resyncing:
                StartGame(start);
                break;
            case LobbySettingsMessage shown when State == ClientState.Lobby:
                LobbySettings = shown.Settings;
                break;
            case LobbySettingsMessage:
                // Sent just before the host started; the start says what counts.
                break;
            case BeginMessage begin when State == ClientState.Starting && readySent:
                State = ClientState.Playing;
                CurrentPlayer = begin.FirstPlayer;
                recordedEventsToApply = begin.RecordedEvents;
                catchingUp &= recordedEventsToApply > 0;
                break;
            case PlaceConfirmedMessage or SeatChangedMessage when State == ClientState.Playing:
                pendingEvents.Enqueue(message);
                break;
            case SeatChangedMessage seat when State == ClientState.Starting:
                // Someone left before the first tile; nothing to order it against.
                ApplySeat(seat);
                break;
            case PlaceConfirmedMessage or SeatChangedMessage or PlaceRejectedMessage when State == ClientState.Resyncing:
                // Sent before the host learned that this game drifted; the game will be sent again anyway.
                break;
            case PlaceRejectedMessage rejected when State == ClientState.Playing && awaitingAnswer:
                awaitingAnswer = false;
                LastPlaceRejection = rejected.Reason;
                break;
            case GameOverMessage over when (State == ClientState.Playing || State == ClientState.Starting || State == ClientState.Resyncing) && !gameOverReceived:
                gameOverReceived = true;
                FinalTally = over.Tally;
                FinalEnded = over.Ended;
                finalHeartPoints = over.HeartPoints;
                break;
            default:
                Abort("The host sent an unexpected " + message!.Type + ".");
                break;
        }
    }

    /// <summary>Sets up a new game with the host's seed: at the start, when joining late or to catch up after drifting.</summary>
    private void StartGame(StartGameMessage start)
    {
        State = ClientState.Starting;
        PlayerCount = start.PlayerCount;
        catchingUp = start.CatchUp;
        PlacementsApplied = 0;
        readySent = false;
        awaitingAnswer = false;
        pendingEvents.Clear();
        pointers.ClearAll();
        for (var i = 0; i < seats.Length; i++)
        {
            seats[i] = SeatStatus.Playing;
        }

        recordedEventsToApply = 0;
        placements.Clear();
        placers.Clear();
        hearts.Begin(start.Hearts);
        Start = pendingStart;
        pendingStart = null;
        Settings = start.Settings;
        game.StartNewGame(start.Seed, start.Settings, Start);
    }

    private void ApplySeat(SeatChangedMessage seat)
    {
        // A seat added to the running game (someone joined a game that began with fewer players).
        PlayerCount = Math.Max(PlayerCount, seat.PlayerIndex + 1);
        seats[seat.PlayerIndex] = seat.Status;
        pointers.Clear(seat.PlayerIndex);
        names[seat.PlayerIndex] = PlayerName.Sanitize(seat.Name);
        CurrentPlayer = seat.NextPlayer;
        if (seat.PlayerIndex != PlayerIndex)
        {
            log("Player " + Int(seat.PlayerIndex) + " is now " + seat.Status + ".");
        }
    }

    private void Apply(PlaceConfirmedMessage message, int tileSeed)
    {
        var expected = message.Placement;
        var same = tileSeed == expected.TileSeed
            && game.TryPlace(expected.Q, expected.R, expected.Rotation, out var actual)
            && actual.WithHeart(expected.Heart) == expected;
        if (!same)
        {
            // Playing on would build a different landscape; the host sends the game again.
            State = ClientState.Resyncing;
            catchingUp = true;
            Resyncs++;
            pendingEvents.Clear();
            awaitingAnswer = false;
            Send(new DesyncMessage(expected.Index));
            log("Local game differs from the host's after placement " + Int(expected.Index) + "; asking for the game again.");
            return;
        }

        if (!hearts.TryTake(expected))
        {
            // Not drift, which building the game again would mend: the host keeps no count of its hearts.
            Abort("The host placed a heart that was not in the stock.");
            return;
        }

        placers.Add(PlacementsApplied < (Start?.MovesToRestore ?? 0) ? string.Empty : names[message.PlayerIndex] ?? string.Empty);
        PlacementsApplied++;
        placements.Add(expected);
        LastPlacement = new PlacementMark(message.PlayerIndex, expected.Q, expected.R, PlacementsApplied);
        RemotePreview = null;
        CurrentPlayer = message.NextPlayer;
        if (message.PlayerIndex == PlayerIndex)
        {
            awaitingAnswer = false;
        }
    }

    private void Abort(string reason)
    {
        log(reason);
        State = ClientState.Disconnected;
        transport.Disconnect(HostPeer);
    }

    private void Send(NetMessage message) => transport.Send(HostPeer, MessageCodec.Encode(message));

    private static string Int(int value) => value.ToString(CultureInfo.InvariantCulture);
}

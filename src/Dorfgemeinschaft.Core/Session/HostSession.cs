using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Hearts;
using Dorfgemeinschaft.Net;
using Dorfgemeinschaft.Protocol;
using Dorfgemeinschaft.Recording;
using Dorfgemeinschaft.Settings;

namespace Dorfgemeinschaft.Session;

public enum HostState
{
    /// <summary>Accepting players.</summary>
    Lobby,

    /// <summary>Everyone is setting up the game with the shared seed.</summary>
    Starting,

    Playing,
    Over,
}

/// <summary>
/// The authoritative side of a game. Clients only send requests; the host checks each one against
/// its own game, applies it and tells everyone what happened. Driven by <see cref="Update"/> from
/// the game's main thread.
/// </summary>
/// <remarks>
/// Everything that changes the game or the turn order after the start (placements, seats changing)
/// goes into one ordered record. A player whose game drifted from the host's, or who comes back
/// after leaving, sets up the game anew and is sent that record; the game being deterministic,
/// replaying it rebuilds exactly the host's game. Such a player is skipped in the turn order
/// until done.
/// </remarks>
public sealed class HostSession
{
    public const int LocalPlayer = 0;

    /// <summary>How often one player may have to catch up after drifting before they are turned away.</summary>
    public const int MaxResyncsPerPlayer = 2;

    /// <summary>Transport events handled per <see cref="Update"/>, so a flood cannot stall a frame; the rest waits.</summary>
    public const int MaxEventsPerUpdate = 256;

    public const long PingIntervalMs = 2_000;

    /// <summary>A player not heard from for this long is treated as gone (crashed, frozen or cut off).</summary>
    public const long SilenceTimeoutMs = 30_000;

    /// <summary>
    /// A connection that does not introduce itself within this time is closed. Generous, because a
    /// game that is still starting may be connected for a while before it runs its first frame.
    /// </summary>
    public const long HelloTimeoutMs = 60_000;

    /// <summary>Beyond this many events nobody can join or catch up any more (about 20 000 placements).</summary>
    public const int MaxRecordedEvents = MessageCodec.MaxRecordedEvents;

    /// <summary>A guest that has not answered the group offer after this long no longer holds up the start.</summary>
    public const long GroupReplyTimeoutMs = 20_000;

    private readonly INetTransport transport;
    private readonly IGameAdapter game;
    private readonly SessionIdentity identity;
    private readonly Action<string> log;
    private readonly Func<long> clock;
    private readonly int maxPlayers;
    private readonly List<Player> players = new List<Player>();
    private readonly Dictionary<int, Player> playersByPeer = new Dictionary<int, Player>();
    private readonly Dictionary<int, long> unintroducedPeers = new Dictionary<int, long>();
    private readonly List<byte[]> record = new List<byte[]>();
    private readonly HeartTable hearts = new HeartTable();
    private PendingMove? pending;
    private int gameSeed;
    private GameSettings gameSettings = GameSettings.Classic;
    private GameSettings? lobbySettings;
    private int generatorSeed;
    private int generatorStep;
    private int contentHash;
    private bool generatorKnown;
    private long lastPing;
    private int currentPlayer;
    private readonly PointerTable pointers = new PointerTable();
    private readonly BeaconLog beacons = new BeaconLog();
    private readonly Func<int, string?> peerKey;
    private readonly List<PlacementRecord> placements = new List<PlacementRecord>();
    private readonly List<string> placers = new List<string>();
    private readonly Queue<PlacementRecord> toRestore = new Queue<PlacementRecord>();
    private readonly Queue<string> toRestorePlacers = new Queue<string>();
    private readonly Queue<ReceivedCopy> copies = new Queue<ReceivedCopy>();
    private int nextOfferNumber;
    private byte[]? offerDocument;
    private GroupStart? start;
    private byte[]? startDocument;

    public HostSession(
        INetTransport transport,
        IGameAdapter game,
        SessionIdentity identity,
        Action<string>? log = null,
        int maxPlayers = 4,
        Func<long>? clock = null,
        Func<int, string?>? peerKey = null)
    {
        this.transport = transport ?? throw new ArgumentNullException(nameof(transport));
        this.game = game ?? throw new ArgumentNullException(nameof(game));
        this.identity = identity ?? throw new ArgumentNullException(nameof(identity));
        this.log = log ?? (_ => { });
        this.clock = clock ?? SessionClock.Default;
        this.maxPlayers = Math.Max(1, Math.Min(maxPlayers, MessageCodec.MaxPlayers));
        this.peerKey = peerKey ?? (_ => null);
        players.Add(new Player(LocalPlayer, peer: -1, PlayerName.Sanitize(identity.PlayerName), this.clock()) { Ready = true, Synced = true, Key = identity.PlayerKey });
        lastPing = this.clock();
    }

    public HostState State { get; private set; } = HostState.Lobby;

    /// <summary>
    /// Who may sit down at the table, by player key (the group's members and the host's friends, not who a host
    /// removed); null admits everyone (direct games, tests). Whoever already had a seat here may come back, unless
    /// they were removed. Asked for every hello, so it may change while the table is open.
    /// </summary>
    public Func<string, Admission>? Admits { get; set; }

    /// <summary>Players still connected, including the host and anyone catching up.</summary>
    public int PlayerCount
    {
        get
        {
            var count = 0;
            foreach (var player in players)
            {
                count += player.Active ? 1 : 0;
            }

            return count;
        }
    }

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

    /// <summary>Where the client on turn holds its tile, for display; null when it is the host's turn or nothing was shown.</summary>
    public PlayerPreview? RemotePreview { get; private set; }

    /// <summary>Where the clients not on turn point, for display; never the host's own pointer.</summary>
    public IReadOnlyList<PlayerPointer> RemotePointers => pointers.Visible;

    /// <summary>The latest pings, the host's own included, oldest first; for display.</summary>
    public IReadOnlyList<PlayerBeacon> RecentBeacons => beacons.Recent;

    /// <summary>The latest placement and who made it, for display.</summary>
    public PlacementMark? LastPlacement { get; private set; }

    /// <summary>Everyone at the table in turn order, including seats of players who left a running game.</summary>
    public IReadOnlyList<PlayerSeat> Seats
    {
        get
        {
            var seats = new PlayerSeat[players.Count];
            for (var i = 0; i < seats.Length; i++)
            {
                seats[i] = new PlayerSeat(players[i].Index, players[i].Name, players[i].Status);
            }

            return seats;
        }
    }

    public int PlacementsConfirmed { get; private set; }

    /// <summary>Number of times a client reported a state different from the host's.</summary>
    public int DesyncReports { get; private set; }

    /// <summary>Times a player rebuilt the game from the record: after drifting or when coming back.</summary>
    public int CatchUps { get; private set; }

    public bool IsLocalTurn => State == HostState.Playing && CurrentPlayer == LocalPlayer && pending == null && toRestore.Count == 0;

    /// <summary>Longest time any player went unheard since the game started, in milliseconds; shows the margin to the timeout.</summary>
    public long LongestSilenceMs { get; private set; }

    /// <summary>The group offer everyone sees in the lobby; null before the host chose.</summary>
    public GroupOffer? CurrentOffer { get; private set; }

    /// <summary>What the current game was set up with; null outside group games.</summary>
    public GroupStart? Start => start;

    /// <summary>How the current game is played (Classic before the first start).</summary>
    public GameSettings Settings => gameSettings;

    /// <summary>What the host has shown the lobby for the next game (<see cref="ShowSettings"/>); null before.</summary>
    public GameSettings? LobbySettings => lobbySettings;

    /// <summary>
    /// True when every guest has answered the current group offer (or has taken too long): copies
    /// that differ from the host's are in, so the game may start.
    /// </summary>
    public bool GroupsSettled
    {
        get
        {
            if (CurrentOffer == null)
            {
                return true;
            }

            var now = clock();
            foreach (var player in players)
            {
                if (player.Active && player.Index != LocalPlayer && player.AnsweredOffer != CurrentOffer.Number
                    && now - player.OfferSentAt < GroupReplyTimeoutMs)
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>True while the placements of a continued game are being placed again; nobody is on turn meanwhile.</summary>
    public bool IsRestoring => State == HostState.Playing && toRestore.Count > 0;

    /// <summary>Saved placements placed again so far in this game.</summary>
    public int RestoredMoves { get; private set; }

    /// <summary>Saved placements that could not be placed the same way again: the game went on from there.</summary>
    public int RestoreSkipped { get; private set; }

    /// <summary>Every placement of the current game, in order: what the group saves.</summary>
    public IReadOnlyList<PlacementRecord> Placements => placements;

    /// <summary>Who placed each of <see cref="Placements"/> (the name of the seat; a restored placement keeps its saved player, "" if unknown).</summary>
    public IReadOnlyList<string> Placers => placers;

    /// <summary>Tiles and points per player so far; sent to everyone with the end of the game.</summary>
    public IReadOnlyList<PlayerTally> Tally => GameTally.Count(placements, placers);

    /// <summary>The hearts of the current game: the stock it began with, what is left, where the others lie.</summary>
    public HeartTable Hearts => hearts;

    /// <summary>What the hearts on the board are worth now; after the end what they brought.</summary>
    public int HeartPoints => State == HostState.Over ? finalHeartPoints : hearts.Points(game.MatchingEdges);

    private int finalHeartPoints;

    /// <summary>When the game ended (Unix milliseconds, as given to <see cref="EndGame"/>); 0 before.</summary>
    public long Ended { get; private set; }

    /// <summary>The group key of a seat: from the transport where it knows one (Steam ID), else from the name.</summary>
    public string? KeyOf(int seat) => seat >= 0 && seat < players.Count ? players[seat].Key : null;

    /// <summary>
    /// Offers a group to everyone in the lobby (and to whoever joins later). Guests answer, and
    /// members whose copy holds something the host's does not send it (<see cref="TryTakeCopy"/>).
    /// Returns the offer's number.
    /// </summary>
    public int OfferGroup(GroupPlan plan, Group? summary)
    {
        if (State != HostState.Lobby)
        {
            return CurrentOffer?.Number ?? -1;
        }

        CurrentOffer = new GroupOffer(nextOfferNumber++, plan, summary?.Summary());
        offerDocument = GroupCodec.EncodeOffer(CurrentOffer);
        var now = clock();
        foreach (var player in players)
        {
            if (player.Active && player.Index != LocalPlayer)
            {
                SendOffer(player, now);
            }
        }

        return CurrentOffer.Number;
    }

    /// <summary>A copy of the offered group a guest sent; the caller checks membership and merges.</summary>
    public bool TryTakeCopy(out ReceivedCopy copy)
    {
        if (copies.Count > 0)
        {
            copy = copies.Dequeue();
            return true;
        }

        copy = default;
        return false;
    }

    /// <summary>Closes the lobby and has everyone set up a new Classic game with this seed.</summary>
    public void StartGame(int seed) => StartGame(seed, GameSettings.Classic, null, null);

    /// <summary>
    /// Shows everyone in the lobby (and whoever joins it later) how the next game will be played.
    /// Only shown: the game is set up with the settings given to <see cref="StartGame(int, GameSettings, GroupStart, IReadOnlyList{PlacementRecord}, IReadOnlyList{string}, HeartStock)"/>.
    /// </summary>
    public void ShowSettings(GameSettings settings)
    {
        if (settings == null || State != HostState.Lobby || settings.Equals(lobbySettings))
        {
            return;
        }

        lobbySettings = settings;
        var packet = MessageCodec.Encode(new LobbySettingsMessage(settings));
        foreach (var player in players)
        {
            if (player.Active && player.Index != LocalPlayer)
            {
                transport.Send(player.Peer, packet);
            }
        }
    }

    /// <summary>
    /// Closes the lobby and has everyone set up a new game with this seed and, in a group game,
    /// with the group's progress. The placements of a continued game in <paramref name="restore"/>
    /// are placed again before anyone's turn; each is checked against its saved control values.
    /// </summary>
    /// <param name="settings">How the game is played; a continued game keeps the settings it was begun with.</param>
    /// <param name="restorePlacers">Who placed each of <paramref name="restore"/> ("" if unknown); missing entries count as unknown.</param>
    /// <param name="stock">The hearts the game begins with; a continued game has those it was begun with.</param>
    public void StartGame(int seed, GameSettings settings, GroupStart? groupStart, IReadOnlyList<PlacementRecord>? restore, IReadOnlyList<string>? restorePlacers = null, HeartStock stock = default)
    {
        if (settings == null)
        {
            throw new ArgumentNullException(nameof(settings));
        }

        if (State != HostState.Lobby)
        {
            return;
        }

        State = HostState.Starting;
        gameSeed = seed;
        gameSettings = settings;
        hearts.Begin(stock);
        generatorKnown = false;
        start = groupStart;
        startDocument = groupStart != null ? GroupCodec.EncodeStart(groupStart) : null;
        toRestore.Clear();
        toRestorePlacers.Clear();
        var saved = restore ?? Array.Empty<PlacementRecord>();
        for (var i = 0; i < saved.Count; i++)
        {
            toRestore.Enqueue(saved[i]);
            toRestorePlacers.Enqueue(restorePlacers != null && i < restorePlacers.Count ? restorePlacers[i] ?? string.Empty : string.Empty);
        }

        BroadcastSeats();

        foreach (var player in players)
        {
            // From now on everyone receives the game's record as it happens.
            player.Synced = player.Active;
            player.AwaitingReady = player.Active && player.Index != LocalPlayer;
            if (player.Synced && player.Index != LocalPlayer)
            {
                SendStart(player);
            }
        }

        Broadcast(new StartGameMessage(seed, players.Count, settings, hearts: stock));
        game.StartNewGame(seed, settings, groupStart);
        log("Starting a game (" + settings.Describe() + ") for " + Int(PlayerCount) + " players" + (toRestore.Count > 0 ? ", continuing after " + Int(toRestore.Count) + " placements." : "."));
    }

    /// <summary>The group's members changed during the game (somebody new took a seat): everyone gets the new list.</summary>
    public void UpdateMembers(IReadOnlyList<GroupMember> members)
    {
        if (start == null || members == null || State == HostState.Over)
        {
            return;
        }

        var group = start.Group.WithMembers(members);
        start = start.WithGroup(group);
        startDocument = GroupCodec.EncodeStart(start);
        foreach (var player in players)
        {
            if (player.Active && player.Synced && player.Index != LocalPlayer)
            {
                SendMembers(player);
            }
        }
    }

    /// <summary>The group's members as the host knows them now (whoever was catching up missed the changes meanwhile).</summary>
    private void SendMembers(Player player)
    {
        if (start == null)
        {
            return;
        }

        foreach (var part in DocumentAssembler.Split(DocumentKind.GroupMembers, GroupCodec.EncodeMembers(start.Group.Members)))
        {
            transport.Send(player.Peer, MessageCodec.Encode(part));
        }
    }

    /// <summary>
    /// Shows the others where the host holds the tile during its turn. Returns false when it is not
    /// the host's turn. Call on change only; the caller limits how often.
    /// </summary>
    public bool ShowLocalPreview(bool visible, int q, int r, int rotation, HeartKind heart = HeartKind.None)
    {
        if (!IsLocalTurn)
        {
            return false;
        }

        SendToSynced(new PreviewMessage(LocalPlayer, visible, q, r, rotation, heart), except: LocalPlayer);
        return true;
    }

    /// <summary>
    /// Shows the others which free spot the host points at while it is someone else's turn. Returns
    /// false during the host's own turn. Call on change only; the caller limits how often.
    /// </summary>
    public bool ShowLocalPointer(bool visible, int q, int r)
    {
        if (State != HostState.Playing || IsLocalTurn)
        {
            return false;
        }

        SendToSynced(new PointerMessage(LocalPlayer, visible, q, r), except: LocalPlayer);
        return true;
    }

    /// <summary>Pings a spot for everyone. Returns false outside a game or within a second of the last ping.</summary>
    public bool SendLocalBeacon(int q, int r)
    {
        if (State != HostState.Playing || !beacons.TryAdd(LocalPlayer, q, r, clock()))
        {
            return false;
        }

        SendToSynced(new BeaconMessage(LocalPlayer, q, r), except: LocalPlayer);
        return true;
    }

    /// <summary>The host player's own move. Returns false if it is not the host's turn.</summary>
    public bool RequestLocalPlace(int q, int r, int rotation, HeartKind heart = HeartKind.None)
    {
        if (!IsLocalTurn)
        {
            return false;
        }

        pending = new PendingMove(players[LocalPlayer], q, r, rotation, tileSeed: null, heart);
        return true;
    }

    /// <summary>The game is over: everyone gets the score, the tally and <paramref name="ended"/> (Unix milliseconds, for the group history).</summary>
    public void EndGame(int score, long ended = 0)
    {
        if (State != HostState.Playing && State != HostState.Starting)
        {
            return;
        }

        finalHeartPoints = hearts.Points(game.MatchingEdges);
        State = HostState.Over;
        pending = null;
        Broadcast(new GameOverMessage(score, Tally, Math.Max(0L, ended), finalHeartPoints));
        Ended = Math.Max(0L, ended);
        log("Game over.");
    }

    public void Update()
    {
        var now = clock();
        for (var handled = 0; handled < MaxEventsPerUpdate && transport.TryDequeue(out var transportEvent); handled++)
        {
            switch (transportEvent.Kind)
            {
                case TransportEventKind.Connected:
                    if (!playersByPeer.ContainsKey(transportEvent.Peer))
                    {
                        unintroducedPeers[transportEvent.Peer] = now;
                    }

                    break;
                case TransportEventKind.Disconnected:
                    unintroducedPeers.Remove(transportEvent.Peer);
                    OnDisconnected(transportEvent.Peer);
                    break;
                case TransportEventKind.Packet:
                    OnPacket(transportEvent.Peer, transportEvent.Packet, now);
                    break;
            }
        }

        CheckTimeouts(now);
        if (now - lastPing >= PingIntervalMs)
        {
            lastPing = now;
            Broadcast(PingMessage.Instance);
        }

        if (State == HostState.Starting)
        {
            TryBegin();
        }

        // As many saved placements as the game offers tiles for (it limits them per frame).
        var restored = false;
        while (State == HostState.Playing && pending == null && toRestore.Count > 0 && game.TryGetCurrentTile(out var nextSeed))
        {
            RestoreNext(nextSeed);
            restored = true;
        }

        if (!restored && State == HostState.Playing && pending != null && game.TryGetCurrentTile(out var tileSeed))
        {
            Resolve(pending, tileSeed);
        }
    }

    /// <summary>Places the next saved placement of a continued game again; stops at the first that comes out differently.</summary>
    private void RestoreNext(int tileSeed)
    {
        var saved = toRestore.Dequeue();
        var placer = toRestorePlacers.Dequeue();
        var placed = tileSeed == saved.TileSeed && game.TryPlace(saved.Q, saved.R, saved.Rotation, out var actual)
            ? actual
            : (PlacementRecord?)null;
        if (placed.HasValue)
        {
            // The game places the tile, the heart comes with the saved placement.
            var carried = placed.Value.WithHeart(saved.Heart);
            placed = hearts.TryTake(carried) ? carried : placed;

            // On the board now, whatever happens next: everyone gets it.
            PlacementsConfirmed++;
            placements.Add(placed.Value);
            placers.Add(placer);
            RecordEvent(new PlaceConfirmedMessage(LocalPlayer, LocalPlayer, placed.Value));
        }

        if (placed.HasValue && Group.SameMove(placed.Value, saved))
        {
            RestoredMoves++;
            if (toRestore.Count == 0)
            {
                log("Continued game restored: " + Int(RestoredMoves) + " placements.");
            }

            return;
        }

        RestoreSkipped = toRestore.Count + 1;
        toRestore.Clear();
        toRestorePlacers.Clear();
        log("Restoring stopped at saved placement " + Int(RestoredMoves) + " (" + (placed.HasValue ? "different outcome" : "not possible")
            + "); the game goes on from here, " + Int(RestoreSkipped) + " saved placements dropped. Saved: "
            + RecordingFormat.FormatPlacement(saved) + (placed.HasValue ? "; placed: " + RecordingFormat.FormatPlacement(placed.Value) : string.Empty));
    }

    private void OnPacket(int peer, byte[]? packet, long now)
    {
        unintroducedPeers.Remove(peer);
        playersByPeer.TryGetValue(peer, out var player);
        if (player != null)
        {
            if (State == HostState.Playing || State == HostState.Starting)
            {
                LongestSilenceMs = Math.Max(LongestSilenceMs, now - player.LastHeard);
            }

            player.LastHeard = now;
            if (!player.Budget.TrySpend(now))
            {
                log("Player " + Int(player.Index) + " sent too many packets and was disconnected.");
                Drop(peer);
                return;
            }
        }

        if (!MessageCodec.TryDecode(packet, out var message))
        {
            log("Peer " + Int(peer) + " sent a malformed packet and was disconnected.");
            Drop(peer);
            return;
        }

        if (State == HostState.Over && player != null)
        {
            // After the end only late reports matter; whatever else crossed the end is moot.
            if (message is DesyncMessage late)
            {
                DesyncReports++;
                log("Player " + Int(player.Index) + " reports a different state after placement " + Int(late.PlacementIndex) + ".");
            }

            return;
        }

        switch (message)
        {
            case HelloMessage hello when player == null:
                OnHello(peer, hello, now);
                break;
            case PingMessage when player != null:
                break;
            case ReadyMessage ready when player != null && player.AwaitingReady:
                OnReady(player, ready);
                break;
            case PlaceRequestMessage request when player != null && player.Synced && State == HostState.Playing:
                OnPlaceRequest(player, request);
                break;
            case DesyncMessage desync when player != null && player.Synced && State == HostState.Playing:
                OnDesync(player, desync);
                break;
            case PreviewMessage preview when player != null && State == HostState.Playing:
                OnPreview(player, preview);
                break;
            case PointerMessage pointer when player != null && State == HostState.Playing:
                OnPointer(player, pointer);
                break;
            case GroupReplyMessage reply when player != null:
                OnGroupReply(player, reply);
                break;
            case DocumentPartMessage part when player != null:
                OnDocumentPart(player, part);
                break;
            case BeaconMessage beacon when player != null && State == HostState.Playing:
                // Too many pings are dropped, not punished: a held key can repeat.
                if (player.Synced && beacons.TryAdd(player.Index, beacon.Q, beacon.R, now))
                {
                    SendToSynced(new BeaconMessage(player.Index, beacon.Q, beacon.R), except: player.Index);
                }

                break;
            default:
                // Valid encoding, but not something this peer may send now.
                log("Peer " + Int(peer) + " sent an unexpected " + message!.Type + " and was disconnected.");
                Drop(peer);
                break;
        }
    }

    /// <summary>A guest answers the group offer. Answers to an older offer, or after the start, change nothing.</summary>
    private void OnGroupReply(Player player, GroupReplyMessage reply)
    {
        if (State != HostState.Lobby || CurrentOffer == null || reply.OfferNumber != CurrentOffer.Number)
        {
            return;
        }

        if (reply.CopyFollows)
        {
            player.CopyFor = reply.OfferNumber;
        }
        else
        {
            player.AnsweredOffer = reply.OfferNumber;
        }
    }

    /// <summary>Guests send only one kind of document: their copy of the offered group.</summary>
    private void OnDocumentPart(Player player, DocumentPartMessage part)
    {
        if (part.Kind != DocumentKind.GroupCopy || !player.Documents.TryAdd(part, out var document))
        {
            log("Player " + Int(player.Index) + " sent group data out of order and was disconnected.");
            Drop(player.Peer);
            return;
        }

        if (document == null)
        {
            return;
        }

        if (!GroupCodec.TryDecodeCopy(document, out var number, out var group))
        {
            log("Player " + Int(player.Index) + " sent a malformed group copy and was disconnected.");
            Drop(player.Peer);
            return;
        }

        // A copy that crossed a new offer or the start is simply late.
        if (State != HostState.Lobby || CurrentOffer?.Group == null || number != CurrentOffer.Number || player.CopyFor != number
            || group!.Id != CurrentOffer.Group.Id)
        {
            return;
        }

        player.AnsweredOffer = number;

        // One copy per group and player: a guest sends its copy once anyway, and each copy taken in makes a new offer.
        if (!player.CopiesSent.Add(group.Id))
        {
            log("Player " + Int(player.Index) + " sent another copy of the group; ignored.");
            return;
        }

        copies.Enqueue(new ReceivedCopy(player.Index, player.Key, group));
        log("Player " + Int(player.Index) + " sent a copy of the group.");
    }

    private void SendOffer(Player player, long now)
    {
        if (offerDocument == null)
        {
            return;
        }

        player.OfferSentAt = now;
        foreach (var part in DocumentAssembler.Split(DocumentKind.GroupOffer, offerDocument))
        {
            transport.Send(player.Peer, MessageCodec.Encode(part));
        }
    }

    /// <summary>What the game is set up with goes right before the start message (also when catching up).</summary>
    private void SendStart(Player player)
    {
        if (startDocument == null)
        {
            return;
        }

        foreach (var part in DocumentAssembler.Split(DocumentKind.GroupStart, startDocument))
        {
            transport.Send(player.Peer, MessageCodec.Encode(part));
        }
    }

    private void OnHello(int peer, HelloMessage hello, long now)
    {
        RejectMessage? reject = null;
        Player? freeSeat = null;
        if (!ProtocolVersion.IsCompatible(hello.Protocol))
        {
            reject = new RejectMessage(RejectReason.ProtocolMismatch, Int(ProtocolVersion.Current));
        }
        else if (hello.ModVersion != identity.ModVersion)
        {
            reject = new RejectMessage(RejectReason.ModVersionMismatch, identity.ModVersion);
        }
        else if (hello.GameVersion != identity.GameVersion)
        {
            reject = new RejectMessage(RejectReason.GameVersionMismatch, identity.GameVersion);
        }
        else if (MayJoin(KeyFor(peer, PlayerName.Sanitize(hello.PlayerName))) is var admission && admission != Admission.Admitted)
        {
            reject = new RejectMessage(admission == Admission.Removed ? RejectReason.Removed : RejectReason.NotInvited, string.Empty);
        }
        else if (State == HostState.Lobby)
        {
            if (players.Count >= maxPlayers)
            {
                reject = new RejectMessage(RejectReason.GameFull, string.Empty);
            }
        }
        else
        {
            // A running game takes newcomers on the seat of someone who left, else on a new seat while the table has room
            // (a game may begin with the host alone).
            freeSeat = State == HostState.Playing && record.Count < MaxRecordedEvents
                ? FreeSeat(PlayerName.Sanitize(hello.PlayerName)) ?? NewSeat(peer, PlayerName.Sanitize(hello.PlayerName), now)
                : null;
            if (freeSeat == null)
            {
                reject = new RejectMessage(RejectReason.GameAlreadyRunning, string.Empty);
            }
        }

        if (reject != null)
        {
            log("Peer " + Int(peer) + " rejected: " + reject.Reason + ".");
            transport.Send(peer, MessageCodec.Encode(reject));
            transport.Disconnect(peer);
            return;
        }

        if (freeSeat != null)
        {
            TakeSeat(freeSeat, peer, PlayerName.Sanitize(hello.PlayerName), now);
            return;
        }

        var name = PlayerName.Sanitize(hello.PlayerName);
        var player = new Player(players.Count, peer, name, now) { Key = KeyFor(peer, name) };
        players.Add(player);
        playersByPeer.Add(peer, player);
        transport.Send(peer, MessageCodec.Encode(new WelcomeMessage(player.Index)));
        BroadcastSeats();
        SendOffer(player, now);
        if (lobbySettings != null)
        {
            transport.Send(peer, MessageCodec.Encode(new LobbySettingsMessage(lobbySettings)));
        }

        log("Player " + Int(player.Index) + " joined.");
    }

    private Admission MayJoin(string key)
    {
        if (Admits == null)
        {
            return Admission.Admitted;
        }

        var admission = Admits(key);
        if (admission == Admission.NotInvited && players.Any(p => p.Key == key))
        {
            // Whoever had a seat here comes back (a friend who became a member only with this game).
            return Admission.Admitted;
        }

        return admission;
    }

    /// <summary>
    /// Host: sends the player on this seat away from the table (the group has removed them): they are told why and
    /// disconnected; in a running game their seat stays free like a player's who left. False for the host's own
    /// seat and for a seat nobody sits on.
    /// </summary>
    public bool SendAway(int playerIndex)
    {
        var player = players.FirstOrDefault(p => p.Index == playerIndex);
        if (player == null || player.Index == LocalPlayer || !player.Active || !playersByPeer.ContainsKey(player.Peer))
        {
            return false;
        }

        log("Player " + Int(player.Index) + " sent away: removed from the group.");
        transport.Send(player.Peer, MessageCodec.Encode(new RejectMessage(RejectReason.Removed, string.Empty)));
        Drop(player.Peer);
        return true;
    }

    /// <summary>The seat of the player with this key at the table, if they sit there (null for the host's key and everyone else).</summary>
    public int? SeatOf(string key) => players.FirstOrDefault(p => p.Key == key && p.Active && p.Index != LocalPlayer)?.Index;

    /// <summary>A seat left empty in the running game; the one this name sat on comes first.</summary>
    private Player? FreeSeat(string name)
    {
        Player? any = null;
        foreach (var player in players)
        {
            if (player.Active)
            {
                continue;
            }

            if (player.Name == name)
            {
                return player;
            }

            any ??= player;
        }

        return any;
    }

    /// <summary>A seat added to the running game, at the end of the turn order; null when the table is full.</summary>
    private Player? NewSeat(int peer, string name, long now)
    {
        if (players.Count >= maxPlayers)
        {
            return null;
        }

        // Empty until taken (TakeSeat): it is announced to everyone with the newcomer catching up on it.
        var seat = new Player(players.Count, peer, name, now);
        seat.Leave();
        players.Add(seat);
        log("Player " + Int(seat.Index) + " gets a new seat in the running game.");
        return seat;
    }

    /// <summary>Somebody joins the running game on an empty seat: they set up the game, then catch up.</summary>
    private void TakeSeat(Player seat, int peer, string name, long now)
    {
        seat.Rejoin(peer, name, now);
        seat.Key = KeyFor(peer, name);
        playersByPeer.Add(peer, seat);
        transport.Send(peer, MessageCodec.Encode(new WelcomeMessage(seat.Index)));
        foreach (var player in players)
        {
            transport.Send(peer, MessageCodec.Encode(new PlayerInfoMessage(player.Index, player.Name, players.Count)));
        }

        SendStart(seat);
        transport.Send(peer, MessageCodec.Encode(new StartGameMessage(gameSeed, players.Count, gameSettings, catchUp: true, hearts.Stock)));
        RecordEvent(new SeatChangedMessage(seat.Index, SeatStatus.CatchingUp, CurrentPlayer, seat.Name));
        log("Player " + Int(seat.Index) + " joined the running game and is catching up.");
    }

    private void OnReady(Player player, ReadyMessage ready)
    {
        player.Ready = true;
        player.ReadySeed = ready.GeneratorSeed;
        player.ReadyStep = ready.GeneratorStep;
        player.ReadyContent = ready.ContentHash;
        if (State == HostState.Playing && SetUpTheSameGame(player))
        {
            CatchUp(player);
        }

        // While starting, TryBegin checks everyone at once.
    }

    /// <summary>Checks a player's set-up game against the host's; removes the player if it differs.</summary>
    private bool SetUpTheSameGame(Player player)
    {
        if (player.ReadyContent != contentHash)
        {
            // Same seed, other content: the games would drift apart. The player is told why.
            log("Player " + Int(player.Index) + " has different game content (unlocks or challenges) and was removed.");
            transport.Send(player.Peer, MessageCodec.Encode(new RejectMessage(RejectReason.GameContentMismatch, string.Empty)));
            Drop(player.Peer);
            return false;
        }

        if (player.ReadySeed != generatorSeed || player.ReadyStep != generatorStep)
        {
            log("Player " + Int(player.Index) + " set up a different game and was disconnected.");
            Drop(player.Peer);
            return false;
        }

        return true;
    }

    /// <summary>Sends the whole record to a player whose game is set up; from then on they play along.</summary>
    private void CatchUp(Player player)
    {
        var events = record.Count;
        transport.Send(player.Peer, MessageCodec.Encode(new BeginMessage(LocalPlayer, events)));
        foreach (var packet in record)
        {
            transport.Send(player.Peer, packet);
        }

        player.FinishCatchingUp();
        SendMembers(player);
        CatchUps++;
        RecordEvent(new SeatChangedMessage(player.Index, SeatStatus.Playing, CurrentPlayer, player.Name));
        log("Player " + Int(player.Index) + " was sent " + Int(events) + " events to catch up.");
    }

    private void OnPlaceRequest(Player player, PlaceRequestMessage request)
    {
        if (player.Index != CurrentPlayer || pending != null)
        {
            transport.Send(player.Peer, MessageCodec.Encode(new PlaceRejectedMessage(PlaceRejectReason.NotYourTurn)));
            return;
        }

        pending = new PendingMove(player, request.Q, request.R, request.Rotation, request.TileSeed, request.Heart);
    }

    /// <summary>Passes on where the player on turn holds the tile. Anything else (late, out of turn) is ignored: previews may cross a turn change.</summary>
    private void OnPreview(Player player, PreviewMessage preview)
    {
        if (!player.Synced || player.Index != CurrentPlayer || pending != null)
        {
            return;
        }

        // Nobody is shown a heart that cannot be placed.
        var heart = hearts.Left.Has(preview.Heart) ? preview.Heart : HeartKind.None;
        RemotePreview = new PlayerPreview(player.Index, preview.Visible, preview.Q, preview.R, preview.Rotation, heart);
        SendToSynced(new PreviewMessage(player.Index, preview.Visible, preview.Q, preview.R, preview.Rotation, heart), except: player.Index);
    }

    /// <summary>Passes on where a player not on turn points. From the player on turn it is ignored (it may cross a turn change).</summary>
    private void OnPointer(Player player, PointerMessage pointer)
    {
        if (!player.Synced || player.Index == CurrentPlayer)
        {
            return;
        }

        pointers.Apply(player.Index, pointer.Visible, pointer.Q, pointer.R);
        SendToSynced(new PointerMessage(player.Index, pointer.Visible, pointer.Q, pointer.R), except: player.Index);
    }

    /// <summary>A player's game differs from the host's: they rebuild it from the record, a limited number of times.</summary>
    private void OnDesync(Player player, DesyncMessage desync)
    {
        DesyncReports++;
        player.Resyncs++;
        log("Player " + Int(player.Index) + " reports a different state after placement " + Int(desync.PlacementIndex) + ".");
        if (player.Resyncs > MaxResyncsPerPlayer || record.Count >= MaxRecordedEvents)
        {
            log("Player " + Int(player.Index) + " keeps drifting from the host's game and was removed.");
            transport.Send(player.Peer, MessageCodec.Encode(new RejectMessage(RejectReason.GameKeepsDiverging, string.Empty)));
            Drop(player.Peer);
            return;
        }

        player.StartCatchingUp();
        if (pending != null && pending.Player == player)
        {
            pending = null;
        }

        if (CurrentPlayer == player.Index)
        {
            CurrentPlayer = NextActiveAfter(CurrentPlayer);
        }

        SendStart(player);
        transport.Send(player.Peer, MessageCodec.Encode(new StartGameMessage(gameSeed, players.Count, gameSettings, catchUp: true, hearts.Stock)));
        RecordEvent(new SeatChangedMessage(player.Index, SeatStatus.CatchingUp, CurrentPlayer, player.Name));
    }

    /// <summary>Carries out the pending move now that the host's game has a tile to place.</summary>
    private void Resolve(PendingMove move, int tileSeed)
    {
        pending = null;
        PlaceRejectReason? rejected = null;
        if (move.TileSeed.HasValue && move.TileSeed.Value != tileSeed)
        {
            rejected = PlaceRejectReason.StaleTile;
        }
        else if (move.Heart != HeartKind.None && (!hearts.Left.Has(move.Heart) || !game.CurrentTileTakesHeart))
        {
            rejected = PlaceRejectReason.HeartNotAllowed;
        }
        else if (!game.TryPlace(move.Q, move.R, move.Rotation, out var placement))
        {
            rejected = PlaceRejectReason.InvalidPlacement;
        }
        else
        {
            placement = placement.WithHeart(move.Heart);
            hearts.TryTake(placement);
            PlacementsConfirmed++;
            placements.Add(placement);
            placers.Add(move.Player.Name);
            LastPlacement = new PlacementMark(move.Player.Index, move.Q, move.R, PlacementsConfirmed);
            RemotePreview = null;
            CurrentPlayer = NextActiveAfter(CurrentPlayer);
            RecordEvent(new PlaceConfirmedMessage(move.Player.Index, CurrentPlayer, placement));
        }

        if (rejected.HasValue && move.Player.Index != LocalPlayer)
        {
            transport.Send(move.Player.Peer, MessageCodec.Encode(new PlaceRejectedMessage(rejected.Value)));
        }
    }

    private void TryBegin()
    {
        if (!generatorKnown)
        {
            generatorKnown = game.TryGetGenerator(out generatorSeed, out generatorStep, out contentHash);
            if (!generatorKnown)
            {
                return;
            }
        }

        foreach (var player in players)
        {
            if (!player.Active || player.Index == LocalPlayer)
            {
                continue;
            }

            if (!player.Ready)
            {
                return;
            }

            if (!SetUpTheSameGame(player))
            {
                // The list changed; look again next time.
                return;
            }
        }

        foreach (var player in players)
        {
            player.AwaitingReady = false;
        }

        State = HostState.Playing;
        CurrentPlayer = LocalPlayer;
        Broadcast(new BeginMessage(CurrentPlayer));
        log("All players ready, game begins.");
    }

    private void CheckTimeouts(long now)
    {
        List<int>? silent = null;
        foreach (var entry in unintroducedPeers)
        {
            if (now - entry.Value > HelloTimeoutMs)
            {
                (silent ??= new List<int>()).Add(entry.Key);
            }
        }

        foreach (var player in players)
        {
            if (player.Active && player.Index != LocalPlayer && now - player.LastHeard > SilenceTimeoutMs)
            {
                (silent ??= new List<int>()).Add(player.Peer);
            }
        }

        if (silent == null)
        {
            return;
        }

        foreach (var peer in silent)
        {
            log("Peer " + Int(peer) + " has not been heard from in time and was disconnected.");
            unintroducedPeers.Remove(peer);
            Drop(peer);
        }
    }

    private void OnDisconnected(int peer)
    {
        if (!playersByPeer.TryGetValue(peer, out var player))
        {
            return;
        }

        playersByPeer.Remove(peer);
        player.Leave();
        log("Player " + Int(player.Index) + " left.");

        if (State == HostState.Lobby)
        {
            // Seats are only fixed once the game starts; close the gap.
            players.Remove(player);
            for (var i = 0; i < players.Count; i++)
            {
                if (players[i].Index != i)
                {
                    players[i].Index = i;
                    transport.Send(players[i].Peer, MessageCodec.Encode(new WelcomeMessage(i)));
                }
            }

            BroadcastSeats();
            return;
        }

        if (pending != null && pending.Player == player)
        {
            pending = null;
        }

        if (State == HostState.Over)
        {
            return;
        }

        if (State == HostState.Playing && CurrentPlayer == player.Index)
        {
            CurrentPlayer = NextActiveAfter(CurrentPlayer);
        }

        RecordEvent(new SeatChangedMessage(player.Index, SeatStatus.Left, CurrentPlayer, player.Name));
    }

    private void Drop(int peer)
    {
        transport.Disconnect(peer);
        OnDisconnected(peer);
    }

    /// <summary>Next seat in turn order whose player is there and has the current game.</summary>
    private int NextActiveAfter(int index)
    {
        for (var step = 1; step <= players.Count; step++)
        {
            var candidate = (index + step) % players.Count;
            if (players[candidate].Active && players[candidate].Synced)
            {
                return candidate;
            }
        }

        return LocalPlayer;
    }

    /// <summary>Adds an event to the game's record and sends it to everyone who has the current game.</summary>
    private void RecordEvent(NetMessage message)
    {
        if (message is SeatChangedMessage seat)
        {
            pointers.Clear(seat.PlayerIndex);
        }

        var packet = MessageCodec.Encode(message);
        record.Add(packet);
        foreach (var player in players)
        {
            if (player.Active && player.Synced && player.Index != LocalPlayer)
            {
                transport.Send(player.Peer, packet);
            }
        }
    }

    /// <summary>Tells every connected player who sits where (before the game; afterwards seats change through the record).</summary>
    private void BroadcastSeats()
    {
        foreach (var player in players)
        {
            Broadcast(new PlayerInfoMessage(player.Index, player.Name, players.Count));
        }
    }

    /// <summary>Sends a message outside the record to the players who have the current game.</summary>
    private void SendToSynced(NetMessage message, int except)
    {
        var packet = MessageCodec.Encode(message);
        foreach (var player in players)
        {
            if (player.Active && player.Synced && player.Index != LocalPlayer && player.Index != except)
            {
                transport.Send(player.Peer, packet);
            }
        }
    }

    /// <summary>Sends a message outside the record to every connected player.</summary>
    private void Broadcast(NetMessage message)
    {
        var packet = MessageCodec.Encode(message);
        foreach (var player in players)
        {
            if (player.Active && player.Index != LocalPlayer)
            {
                transport.Send(player.Peer, packet);
            }
        }
    }

    private static string Int(int value) => value.ToString(CultureInfo.InvariantCulture);

    private string KeyFor(int peer, string name)
    {
        var key = peerKey(peer);
        return key != null && Group.IsPlayerKey(key) ? key : SessionIdentity.KeyForName(name);
    }

    private sealed class Player
    {
        public Player(int index, int peer, string name, long now)
        {
            Index = index;
            Peer = peer;
            Name = name;
            LastHeard = now;
            Budget = new MessageBudget(now);
        }

        public int Index { get; set; }

        public int Peer { get; private set; }

        public string Name { get; private set; }

        /// <summary>Connected.</summary>
        public bool Active { get; private set; } = true;

        /// <summary>Has the current game and receives the record as it happens; only such players take turns.</summary>
        public bool Synced { get; set; }

        /// <summary>Has been sent the seed and is expected to report its set-up game.</summary>
        public bool AwaitingReady { get; set; }

        /// <summary>Rebuilding the running game from the record; skipped in the turn order until done.</summary>
        public bool CatchingUp { get; private set; }

        public bool Ready { get; set; }

        public int ReadySeed { get; set; }

        public int ReadyStep { get; set; }

        public int ReadyContent { get; set; }

        public int Resyncs { get; set; }

        public long LastHeard { get; set; }

        public MessageBudget Budget { get; private set; }

        /// <summary>Who the player is for groups (see <see cref="SessionIdentity.PlayerKey"/>).</summary>
        public string Key { get; set; } = string.Empty;

        /// <summary>Number of the last group offer this player answered completely; -1 for none.</summary>
        public int AnsweredOffer { get; set; } = -1;

        /// <summary>Number of the offer this player is sending a copy for; -1 for none.</summary>
        public int CopyFor { get; set; } = -1;

        /// <summary>Groups this player has sent a copy of (at most one each).</summary>
        public HashSet<Guid> CopiesSent { get; } = new HashSet<Guid>();

        public long OfferSentAt { get; set; }

        public DocumentAssembler Documents { get; } = new DocumentAssembler();

        public SeatStatus Status => !Active ? SeatStatus.Left : CatchingUp ? SeatStatus.CatchingUp : SeatStatus.Playing;

        public void Leave()
        {
            Active = false;
            Synced = false;
            AwaitingReady = false;
            CatchingUp = false;
        }

        public void StartCatchingUp()
        {
            Synced = false;
            Ready = false;
            AwaitingReady = true;
            CatchingUp = true;
        }

        public void FinishCatchingUp()
        {
            AwaitingReady = false;
            CatchingUp = false;
            Synced = true;
        }

        public void Rejoin(int peer, string name, long now)
        {
            Peer = peer;
            Name = name;
            Active = true;
            LastHeard = now;
            Budget = new MessageBudget(now);
            Documents.Clear();
            StartCatchingUp();
        }
    }

    private sealed class PendingMove
    {
        public PendingMove(Player player, int q, int r, int rotation, int? tileSeed, HeartKind heart)
        {
            Player = player;
            Q = q;
            R = r;
            Rotation = rotation;
            TileSeed = tileSeed;
            Heart = heart;
        }

        public Player Player { get; }

        public int Q { get; }

        public int R { get; }

        public int Rotation { get; }

        public int? TileSeed { get; }

        public HeartKind Heart { get; }
    }
}

/// <summary>A guest's copy of the offered group, as it arrived: not yet checked for membership.</summary>
public readonly struct ReceivedCopy
{
    public ReceivedCopy(int seat, string key, Group group)
    {
        Seat = seat;
        Key = key;
        Group = group;
    }

    public int Seat { get; }

    /// <summary>The sender's key, from the transport (or the name).</summary>
    public string Key { get; }

    public Group Group { get; }
}

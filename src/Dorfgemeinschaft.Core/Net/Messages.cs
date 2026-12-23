using System;
using System.Collections.Generic;
using Dorfgemeinschaft.Hearts;
using Dorfgemeinschaft.Recording;
using Dorfgemeinschaft.Session;
using Dorfgemeinschaft.Settings;

namespace Dorfgemeinschaft.Net;

public enum MessageType
{
    Hello = 1,
    Welcome = 2,
    Reject = 3,
    StartGame = 4,
    Ready = 5,
    Begin = 6,
    PlaceRequest = 7,
    PlaceConfirmed = 8,
    PlaceRejected = 9,
    Desync = 10,
    GameOver = 11,
    SeatChanged = 12,
    PlayerInfo = 13,
    Ping = 14,
    Preview = 15,
    PointAt = 16,
    Beacon = 17,
    DocumentPart = 18,
    GroupReply = 19,
    LobbySettings = 20,
}

/// <summary>What a document sent in parts (<see cref="DocumentPartMessage"/>) contains.</summary>
public enum DocumentKind
{
    /// <summary>Host → guests: the group chosen in the lobby (<c>GroupCodec.EncodeOffer</c>).</summary>
    GroupOffer = 1,

    /// <summary>Guest → host: the guest's full copy of the offered group (<c>GroupCodec.EncodeCopy</c>).</summary>
    GroupCopy = 2,

    /// <summary>Host → guest, right before <see cref="StartGameMessage"/>: what the game is set up with (<c>GroupCodec.EncodeStart</c>).</summary>
    GroupStart = 3,

    /// <summary>Host → guests: the group's members after somebody new took a seat (<c>GroupCodec.EncodeMembers</c>).</summary>
    GroupMembers = 4,
}

/// <summary>Where a seat stands in a running game.</summary>
public enum SeatStatus
{
    /// <summary>The player is gone; the seat is skipped until somebody takes it again.</summary>
    Left = 0,
    Playing = 1,

    /// <summary>The player is (re)building the game from the host's record and is skipped until done.</summary>
    CatchingUp = 2,
}

public enum RejectReason
{
    ProtocolMismatch = 1,
    ModVersionMismatch = 2,
    GameVersionMismatch = 3,
    GameFull = 4,
    GameAlreadyRunning = 5,

    /// <summary>The game's content (unlocked rewards, challenges) differs, so the same seed would not give the same game.</summary>
    GameContentMismatch = 6,

    /// <summary>This player's game drifted from the host's again and again; catching up did not help.</summary>
    GameKeepsDiverging = 7,

    /// <summary>The table is for the members of its group and the host's friends; this player is neither.</summary>
    NotInvited = 8,

    /// <summary>A host removed this player from the group: they may not sit down (also sent to a player sent away from the table).</summary>
    Removed = 9,
}

public enum PlaceRejectReason
{
    NotYourTurn = 1,
    StaleTile = 2,
    InvalidPlacement = 3,

    /// <summary>No such heart is left, or the tile in hand takes none.</summary>
    HeartNotAllowed = 4,
}

/// <summary>Base of everything that travels between host and clients.</summary>
public abstract class NetMessage
{
    public abstract MessageType Type { get; }
}

/// <summary>Client → host, first message after connecting.</summary>
public sealed class HelloMessage : NetMessage
{
    public HelloMessage(int protocol, string modVersion, string gameVersion, string playerName)
    {
        Protocol = protocol;
        ModVersion = modVersion;
        GameVersion = gameVersion;
        PlayerName = playerName;
    }

    public override MessageType Type => MessageType.Hello;

    public int Protocol { get; }

    public string ModVersion { get; }

    public string GameVersion { get; }

    public string PlayerName { get; }
}

/// <summary>Host → client: accepted, this is your seat.</summary>
public sealed class WelcomeMessage : NetMessage
{
    public WelcomeMessage(int playerIndex) => PlayerIndex = playerIndex;

    public override MessageType Type => MessageType.Welcome;

    public int PlayerIndex { get; }
}

/// <summary>Host → client: not accepted; the connection is closed afterwards.</summary>
public sealed class RejectMessage : NetMessage
{
    public RejectMessage(RejectReason reason, string expected)
    {
        Reason = reason;
        Expected = expected;
    }

    public override MessageType Type => MessageType.Reject;

    public RejectReason Reason { get; }

    /// <summary>What the host expected (a version), for the message shown to the player.</summary>
    public string Expected { get; }
}

/// <summary>Host → all: start a new game with this tile generator seed.</summary>
public sealed class StartGameMessage : NetMessage
{
    public StartGameMessage(int seed, int playerCount, GameSettings settings, bool catchUp = false, HeartStock hearts = default)
    {
        Seed = seed;
        PlayerCount = playerCount;
        Settings = settings ?? throw new System.ArgumentNullException(nameof(settings));
        CatchUp = catchUp;
        Hearts = hearts;
    }

    public override MessageType Type => MessageType.StartGame;

    public int Seed { get; }

    /// <summary>How the game is played (mode, rules); everyone sets it up exactly so.</summary>
    public GameSettings Settings { get; }

    public int PlayerCount { get; }

    /// <summary>The game is already running: the record of what happened so far follows once the game is set up.</summary>
    public bool CatchUp { get; }

    /// <summary>The hearts the game begins with, all of them (when catching up too: the record says which were placed).</summary>
    public HeartStock Hearts { get; }
}

/// <summary>
/// Host → guests, in the lobby only: the settings the host has chosen for the next game so far,
/// for everyone to see while they wait. Shown, never applied: the game starts with what
/// <see cref="StartGameMessage"/> says.
/// </summary>
public sealed class LobbySettingsMessage : NetMessage
{
    public LobbySettingsMessage(GameSettings settings) => Settings = settings ?? throw new System.ArgumentNullException(nameof(settings));

    public override MessageType Type => MessageType.LobbySettings;

    public GameSettings Settings { get; }
}

/// <summary>Client → host: my game is set up; these are the generator values it ended up with.</summary>
public sealed class ReadyMessage : NetMessage
{
    public ReadyMessage(int generatorSeed, int generatorStep, int contentHash)
    {
        GeneratorSeed = generatorSeed;
        GeneratorStep = generatorStep;
        ContentHash = contentHash;
    }

    public override MessageType Type => MessageType.Ready;

    public int GeneratorSeed { get; }

    public int GeneratorStep { get; }

    /// <summary>Checksum of the game content that decides which tiles can come up (see <see cref="Session.IGameAdapter"/>).</summary>
    public int ContentHash { get; }
}

/// <summary>Host → all: everyone is ready, this player moves first.</summary>
public sealed class BeginMessage : NetMessage
{
    public BeginMessage(int firstPlayer, int recordedEvents = 0)
    {
        FirstPlayer = firstPlayer;
        RecordedEvents = recordedEvents;
    }

    public override MessageType Type => MessageType.Begin;

    public int FirstPlayer { get; }

    /// <summary>When catching up: how many events of the game's record follow right after this message.</summary>
    public int RecordedEvents { get; }
}

/// <summary>Client → host: I want to place the current tile here.</summary>
public sealed class PlaceRequestMessage : NetMessage
{
    public PlaceRequestMessage(int q, int r, int rotation, int tileSeed, HeartKind heart = HeartKind.None)
    {
        Q = q;
        R = r;
        Rotation = rotation;
        TileSeed = tileSeed;
        Heart = heart;
    }

    public override MessageType Type => MessageType.PlaceRequest;

    public int Q { get; }

    public int R { get; }

    public int Rotation { get; }

    /// <summary>The tile the client believes is current; guards against acting on an outdated state.</summary>
    public int TileSeed { get; }

    /// <summary>The heart to put on the tile.</summary>
    public HeartKind Heart { get; }
}

/// <summary>Host → all: this placement happened; apply it and check your state against the control values.</summary>
public sealed class PlaceConfirmedMessage : NetMessage
{
    public PlaceConfirmedMessage(int playerIndex, int nextPlayer, PlacementRecord placement)
    {
        PlayerIndex = playerIndex;
        NextPlayer = nextPlayer;
        Placement = placement;
    }

    public override MessageType Type => MessageType.PlaceConfirmed;

    public int PlayerIndex { get; }

    public int NextPlayer { get; }

    /// <summary>Position, rotation and the host's state right after the placement.</summary>
    public PlacementRecord Placement { get; }
}

/// <summary>Host → requesting client: your request was not carried out.</summary>
public sealed class PlaceRejectedMessage : NetMessage
{
    public PlaceRejectedMessage(PlaceRejectReason reason) => Reason = reason;

    public override MessageType Type => MessageType.PlaceRejected;

    public PlaceRejectReason Reason { get; }
}

/// <summary>Client → host: my state differs from yours after this placement; please send the game again.</summary>
public sealed class DesyncMessage : NetMessage
{
    public DesyncMessage(int placementIndex) => PlacementIndex = placementIndex;

    public override MessageType Type => MessageType.Desync;

    public int PlacementIndex { get; }
}

/// <summary>Host → all: the game has ended, with what each player added to it (the host knows every placement's player).</summary>
public sealed class GameOverMessage : NetMessage
{
    public GameOverMessage(int score)
        : this(score, Array.Empty<PlayerTally>())
    {
    }

    public GameOverMessage(int score, IReadOnlyList<PlayerTally> tally, long ended = 0, int heartPoints = 0)
    {
        Score = score;
        Tally = tally ?? throw new ArgumentNullException(nameof(tally));
        Ended = ended >= 0 ? ended : throw new ArgumentOutOfRangeException(nameof(ended));
        HeartPoints = heartPoints >= 0 && heartPoints <= HeartValue.MaxTotal ? heartPoints : throw new ArgumentOutOfRangeException(nameof(heartPoints));
    }

    public override MessageType Type => MessageType.GameOver;

    /// <summary>The game's own score, without the hearts.</summary>
    public int Score { get; }

    /// <summary>What the hearts on the board brought, on top of <see cref="Score"/>.</summary>
    public int HeartPoints { get; }

    /// <summary>Tiles and points per player, at most <see cref="GameTally.MaxEntries"/>.</summary>
    public IReadOnlyList<PlayerTally> Tally { get; }

    /// <summary>When the game ended on the host (Unix milliseconds; 0: not told), so that every group history records the same moment.</summary>
    public long Ended { get; }
}

/// <summary>
/// Host → all: a seat changed hands or status (left, back, catching up). Part of the game's
/// ordered record like a placement, so every client sees the turn order change at the same point.
/// </summary>
public sealed class SeatChangedMessage : NetMessage
{
    public SeatChangedMessage(int playerIndex, SeatStatus status, int nextPlayer, string name)
    {
        PlayerIndex = playerIndex;
        Status = status;
        NextPlayer = nextPlayer;
        Name = name;
    }

    public override MessageType Type => MessageType.SeatChanged;

    public int PlayerIndex { get; }

    public SeatStatus Status { get; }

    /// <summary>Whose turn it is from this point on.</summary>
    public int NextPlayer { get; }

    /// <summary>Who sits there now (a returning player may use another name).</summary>
    public string Name { get; }
}

/// <summary>Both directions, every few seconds: shows the other side is still there.</summary>
public sealed class PingMessage : NetMessage
{
    public static readonly PingMessage Instance = new PingMessage();

    private PingMessage()
    {
    }

    public override MessageType Type => MessageType.Ping;
}

/// <summary>Host → all, for every seat whenever the table changes before the game: who sits where.</summary>
public sealed class PlayerInfoMessage : NetMessage
{
    public PlayerInfoMessage(int playerIndex, string name, int seatCount)
    {
        PlayerIndex = playerIndex;
        Name = name;
        SeatCount = seatCount;
    }

    public override MessageType Type => MessageType.PlayerInfo;

    public int PlayerIndex { get; }

    public string Name { get; }

    /// <summary>Seats at the table right now; seats beyond this are gone.</summary>
    public int SeatCount { get; }
}

/// <summary>
/// Where the player on turn holds the tile before placing it: client → host while on turn, host →
/// the others. Display only, never part of the game's record; a newer one replaces the older.
/// </summary>
public sealed class PreviewMessage : NetMessage
{
    public PreviewMessage(int playerIndex, bool visible, int q, int r, int rotation, HeartKind heart = HeartKind.None)
    {
        PlayerIndex = playerIndex;
        Visible = visible;
        Q = q;
        R = r;
        Rotation = rotation;
        Heart = heart;
    }

    public override MessageType Type => MessageType.Preview;

    /// <summary>Whose preview; the host fills this in, whatever a client sends.</summary>
    public int PlayerIndex { get; }

    /// <summary>False when the tile is not over the board (the pointer is elsewhere).</summary>
    public bool Visible { get; }

    public int Q { get; }

    public int R { get; }

    public int Rotation { get; }

    /// <summary>The heart on the held tile.</summary>
    public HeartKind Heart { get; }
}

/// <summary>
/// The free spot a player who is not on turn points at with the mouse, as a hint to the others:
/// client → host, host → everyone else. Display only, never part of the game's record; a newer one
/// replaces the older.
/// </summary>
public sealed class PointerMessage : NetMessage
{
    public PointerMessage(int playerIndex, bool visible, int q, int r)
    {
        PlayerIndex = playerIndex;
        Visible = visible;
        Q = q;
        R = r;
    }

    public override MessageType Type => MessageType.PointAt;

    /// <summary>Who points; the host fills this in, whatever a client sends.</summary>
    public int PlayerIndex { get; }

    /// <summary>False when the player points at nothing on the board.</summary>
    public bool Visible { get; }

    public int Q { get; }

    public int R { get; }
}

/// <summary>
/// A player pings a spot on the board so the others find it quickly: client → host, host →
/// everyone else. Display only; the host passes on at most one per player and second.
/// </summary>
public sealed class BeaconMessage : NetMessage
{
    public BeaconMessage(int playerIndex, int q, int r)
    {
        PlayerIndex = playerIndex;
        Q = q;
        R = r;
    }

    public override MessageType Type => MessageType.Beacon;

    /// <summary>Who pings; the host fills this in, whatever a client sends.</summary>
    public int PlayerIndex { get; }

    public int Q { get; }

    public int R { get; }
}

/// <summary>
/// One part of a document too big for a single packet. Parts of one document arrive in order (the
/// transports are reliable and ordered); the receiver puts them together with fixed limits
/// (<see cref="DocumentAssembler"/>).
/// </summary>
public sealed class DocumentPartMessage : NetMessage
{
    public DocumentPartMessage(DocumentKind kind, int part, int parts, byte[] data)
    {
        Kind = kind;
        Part = part;
        Parts = parts;
        Data = data ?? System.Array.Empty<byte>();
    }

    public override MessageType Type => MessageType.DocumentPart;

    public DocumentKind Kind { get; }

    /// <summary>Number of this part, from 0.</summary>
    public int Part { get; }

    /// <summary>Parts of the whole document.</summary>
    public int Parts { get; }

    public byte[] Data { get; }
}

/// <summary>
/// A guest's answer to the host's group offer: whether a copy of the group follows. The host
/// waits for every answer before the game can start, so copies are merged in time.
/// </summary>
public sealed class GroupReplyMessage : NetMessage
{
    public GroupReplyMessage(int offerNumber, bool copyFollows)
    {
        OfferNumber = offerNumber;
        CopyFollows = copyFollows;
    }

    public override MessageType Type => MessageType.GroupReply;

    public int OfferNumber { get; }

    public bool CopyFollows { get; }
}

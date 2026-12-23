using System;
using System.Collections.Generic;
using Dorfgemeinschaft.Hearts;
using Dorfgemeinschaft.Recording;
using Dorfgemeinschaft.Session;
using Dorfgemeinschaft.Settings;

namespace Dorfgemeinschaft.Net;

/// <summary>
/// Binary wire format: one byte message type, then the fields in declaration order.
/// Decoding validates every value range and requires the packet to be consumed exactly.
/// </summary>
public static class MessageCodec
{
    public const int MaxPacketSize = 512;
    public const int MaxStringBytes = 64;
    public const int MaxPlayers = 8;

    /// <summary>Upper bound of a game's record the host keeps for players who catch up.</summary>
    public const int MaxRecordedEvents = 20_000;

    /// <summary>Grid coordinates beyond this are not a real board position.</summary>
    public const int MaxCoordinate = 100_000;

    /// <summary>Payload of one document part: what fits into a packet next to its header.</summary>
    public const int MaxPartBytes = 480;

    /// <summary>Parts of the largest document (group copies with a long open game).</summary>
    public const int MaxParts = (Groups.GroupCodec.MaxDocumentBytes + MaxPartBytes - 1) / MaxPartBytes;

    public static byte[] Encode(NetMessage message)
    {
        if (message is null)
        {
            throw new ArgumentNullException(nameof(message));
        }

        var w = new PacketWriter();
        w.WriteByte((byte)message.Type);
        switch (message)
        {
            case HelloMessage m:
                w.WriteInt32(m.Protocol);
                w.WriteString(m.ModVersion);
                w.WriteString(m.GameVersion);
                w.WriteString(m.PlayerName);
                break;
            case WelcomeMessage m:
                w.WriteByte((byte)m.PlayerIndex);
                break;
            case PlayerInfoMessage m:
                w.WriteByte((byte)m.PlayerIndex);
                w.WriteString(m.Name);
                w.WriteByte((byte)m.SeatCount);
                break;
            case PreviewMessage m:
                w.WriteByte((byte)m.PlayerIndex);
                w.WriteBool(m.Visible);
                w.WriteInt32(m.Q);
                w.WriteInt32(m.R);
                w.WriteByte((byte)m.Rotation);
                w.WriteByte((byte)m.Heart);
                break;
            case PointerMessage m:
                w.WriteByte((byte)m.PlayerIndex);
                w.WriteBool(m.Visible);
                w.WriteInt32(m.Q);
                w.WriteInt32(m.R);
                break;
            case BeaconMessage m:
                w.WriteByte((byte)m.PlayerIndex);
                w.WriteInt32(m.Q);
                w.WriteInt32(m.R);
                break;
            case RejectMessage m:
                w.WriteByte((byte)m.Reason);
                w.WriteString(m.Expected);
                break;
            case StartGameMessage m:
                w.WriteInt32(m.Seed);
                w.WriteByte((byte)m.PlayerCount);
                w.WriteBool(m.CatchUp);
                m.Settings.Write(w);
                w.WriteByte((byte)m.Hearts.Red);
                w.WriteByte((byte)m.Hearts.Gold);
                break;
            case LobbySettingsMessage m:
                m.Settings.Write(w);
                break;
            case ReadyMessage m:
                w.WriteInt32(m.GeneratorSeed);
                w.WriteInt32(m.GeneratorStep);
                w.WriteInt32(m.ContentHash);
                break;
            case BeginMessage m:
                w.WriteByte((byte)m.FirstPlayer);
                w.WriteInt32(m.RecordedEvents);
                break;
            case PlaceRequestMessage m:
                w.WriteInt32(m.Q);
                w.WriteInt32(m.R);
                w.WriteByte((byte)m.Rotation);
                w.WriteInt32(m.TileSeed);
                w.WriteByte((byte)m.Heart);
                break;
            case PlaceConfirmedMessage m:
                w.WriteByte((byte)m.PlayerIndex);
                w.WriteByte((byte)m.NextPlayer);
                w.WriteInt32(m.Placement.Index);
                w.WriteInt32(m.Placement.Q);
                w.WriteInt32(m.Placement.R);
                w.WriteByte((byte)m.Placement.Rotation);
                w.WriteInt32(m.Placement.TileSeed);
                w.WriteBool(m.Placement.IsQuestTile);
                w.WriteBool(m.Placement.PlacedByPlayer);
                w.WriteInt32(m.Placement.Score);
                w.WriteInt32(m.Placement.StackHeight);
                w.WriteInt32(m.Placement.GeneratedTiles);
                w.WriteInt32(m.Placement.QuestState);
                w.WriteByte((byte)m.Placement.Heart);
                break;
            case PlaceRejectedMessage m:
                w.WriteByte((byte)m.Reason);
                break;
            case DesyncMessage m:
                w.WriteInt32(m.PlacementIndex);
                break;
            case GameOverMessage m:
                w.WriteInt32(m.Score);
                w.WriteByte((byte)Math.Min(m.Tally.Count, GameTally.MaxEntries));
                for (var i = 0; i < m.Tally.Count && i < GameTally.MaxEntries; i++)
                {
                    w.WriteString(m.Tally[i].Name);
                    w.WriteInt32(m.Tally[i].Tiles);
                    w.WriteInt32(m.Tally[i].Points);
                }

                w.WriteInt64(m.Ended);
                w.WriteInt32(m.HeartPoints);

                break;
            case SeatChangedMessage m:
                w.WriteByte((byte)m.PlayerIndex);
                w.WriteByte((byte)m.Status);
                w.WriteByte((byte)m.NextPlayer);
                w.WriteString(m.Name);
                break;
            case PingMessage:
                break;
            case DocumentPartMessage m:
                w.WriteByte((byte)m.Kind);
                w.WriteInt32(m.Part);
                w.WriteInt32(m.Parts);
                w.WriteBytes(m.Data);
                break;
            case GroupReplyMessage m:
                w.WriteInt32(m.OfferNumber);
                w.WriteBool(m.CopyFollows);
                break;
            default:
                throw new ArgumentException("Unknown message type.", nameof(message));
        }

        return w.ToArray();
    }

    /// <summary>Decodes a packet. Returns false for anything malformed; never throws.</summary>
    public static bool TryDecode(byte[]? packet, out NetMessage? message)
    {
        message = null;
        if (packet is null || packet.Length == 0 || packet.Length > MaxPacketSize)
        {
            return false;
        }

        var r = new PacketReader(packet);
        if (!r.TryReadByte(out var type))
        {
            return false;
        }

        message = (MessageType)type switch
        {
            MessageType.Hello => ReadHello(r),
            MessageType.Welcome => r.TryReadByte(out var seat) && IsPlayer(seat) ? new WelcomeMessage(seat) : null,
            MessageType.Reject => ReadReject(r),
            MessageType.StartGame => r.TryReadInt32(out var seed) && r.TryReadByte(out var count) && count >= 1 && count <= MaxPlayers
                && r.TryReadBool(out var catchUp) && GameSettings.TryRead(r, out var startSettings)
                && r.TryReadByte(out var red) && r.TryReadByte(out var gold) && HeartStock.IsValid(red, gold)
                ? new StartGameMessage(seed, count, startSettings!, catchUp, new HeartStock(red, gold)) : null,
            MessageType.LobbySettings => GameSettings.TryRead(r, out var lobbySettings) ? new LobbySettingsMessage(lobbySettings!) : null,
            MessageType.Ready => r.TryReadInt32(out var seed) && r.TryReadInt32(out var step) && r.TryReadInt32(out var content)
                ? new ReadyMessage(seed, step, content) : null,
            MessageType.Begin => r.TryReadByte(out var first) && IsPlayer(first)
                && r.TryReadInt32(out var events) && events >= 0 && events <= MaxRecordedEvents
                ? new BeginMessage(first, events) : null,
            MessageType.PlaceRequest => ReadPlaceRequest(r),
            MessageType.PlaceConfirmed => ReadPlaceConfirmed(r),
            MessageType.PlaceRejected => r.TryReadByte(out var reason) && Enum.IsDefined(typeof(PlaceRejectReason), (int)reason)
                ? new PlaceRejectedMessage((PlaceRejectReason)reason) : null,
            MessageType.Desync => r.TryReadInt32(out var index) && index >= 0 ? new DesyncMessage(index) : null,
            MessageType.GameOver => ReadGameOver(r),
            MessageType.SeatChanged => ReadSeatChanged(r),
            MessageType.Ping => PingMessage.Instance,
            MessageType.PlayerInfo => r.TryReadByte(out var who) && IsPlayer(who) && r.TryReadString(out var name)
                && r.TryReadByte(out var seats) && seats > who && seats <= MaxPlayers
                ? new PlayerInfoMessage(who, name, seats) : null,
            MessageType.Preview => ReadPreview(r),
            MessageType.PointAt => r.TryReadByte(out var pointing) && IsPlayer(pointing) && r.TryReadBool(out var shown)
                && r.TryReadInt32(out var pq) && IsCoordinate(pq) && r.TryReadInt32(out var pr) && IsCoordinate(pr)
                ? new PointerMessage(pointing, shown, pq, pr) : null,
            MessageType.Beacon => r.TryReadByte(out var pinging) && IsPlayer(pinging)
                && r.TryReadInt32(out var bq) && IsCoordinate(bq) && r.TryReadInt32(out var br) && IsCoordinate(br)
                ? new BeaconMessage(pinging, bq, br) : null,
            MessageType.DocumentPart => ReadDocumentPart(r),
            MessageType.GroupReply => r.TryReadInt32(out var offer) && offer >= 0 && r.TryReadBool(out var follows)
                ? new GroupReplyMessage(offer, follows) : null,
            _ => null,
        };

        if (message != null && !r.AtEnd)
        {
            message = null;
        }

        return message != null;
    }

    private static bool IsPlayer(int index) => index >= 0 && index < MaxPlayers;

    private static bool TryReadHeart(PacketReader r, out HeartKind heart)
    {
        var known = r.TryReadByte(out var value) && HeartValue.IsDefined((HeartKind)value);
        heart = known ? (HeartKind)value : HeartKind.None;
        return known;
    }

    private static bool IsCoordinate(int value) => value >= -MaxCoordinate && value <= MaxCoordinate;

    private static HelloMessage? ReadHello(PacketReader r) =>
        r.TryReadInt32(out var protocol) && r.TryReadString(out var mod) && r.TryReadString(out var game) && r.TryReadString(out var name)
            ? new HelloMessage(protocol, mod, game, name) : null;

    private static RejectMessage? ReadReject(PacketReader r) =>
        r.TryReadByte(out var reason) && Enum.IsDefined(typeof(RejectReason), (int)reason) && r.TryReadString(out var expected)
            ? new RejectMessage((RejectReason)reason, expected) : null;

    private static PreviewMessage? ReadPreview(PacketReader r) =>
        r.TryReadByte(out var player) && IsPlayer(player) && r.TryReadBool(out var visible)
        && r.TryReadInt32(out var q) && IsCoordinate(q) && r.TryReadInt32(out var row) && IsCoordinate(row)
        && r.TryReadByte(out var rotation) && rotation <= RecordingFormat.MaxRotation && TryReadHeart(r, out var heart)
            ? new PreviewMessage(player, visible, q, row, rotation, heart) : null;

    private static DocumentPartMessage? ReadDocumentPart(PacketReader r) =>
        r.TryReadByte(out var kind) && Enum.IsDefined(typeof(DocumentKind), (int)kind)
        && r.TryReadInt32(out var part) && r.TryReadInt32(out var parts) && parts >= 1 && parts <= MaxParts && part >= 0 && part < parts
        && r.TryReadBytes(MaxPartBytes, out var data) && data.Length > 0
            ? new DocumentPartMessage((DocumentKind)kind, part, parts, data) : null;

    private static SeatChangedMessage? ReadSeatChanged(PacketReader r) =>
        r.TryReadByte(out var seat) && IsPlayer(seat)
        && r.TryReadByte(out var status) && Enum.IsDefined(typeof(SeatStatus), (int)status)
        && r.TryReadByte(out var next) && IsPlayer(next) && r.TryReadString(out var name)
            ? new SeatChangedMessage(seat, (SeatStatus)status, next, name) : null;

    private static GameOverMessage? ReadGameOver(PacketReader r)
    {
        if (!r.TryReadInt32(out var score) || !r.TryReadByte(out var count) || count > GameTally.MaxEntries)
        {
            return null;
        }

        var tally = new List<PlayerTally>(count);
        for (var i = 0; i < count; i++)
        {
            // Names as the host's seats have them: already clean, never empty, each once.
            if (!r.TryReadString(out var name) || name.Length == 0 || PlayerName.Clean(name) != name
                || tally.Exists(t => t.Name == name)
                || !r.TryReadInt32(out var tiles) || tiles < 0 || tiles > MaxRecordedEvents
                || !r.TryReadInt32(out var points) || points < 0)
            {
                return null;
            }

            tally.Add(new PlayerTally(name, tiles, points));
        }

        if (!r.TryReadInt64(out var ended) || ended < 0
            || !r.TryReadInt32(out var heartPoints) || heartPoints < 0 || heartPoints > HeartValue.MaxTotal)
        {
            return null;
        }

        return new GameOverMessage(score, tally, ended, heartPoints);
    }

    private static PlaceRequestMessage? ReadPlaceRequest(PacketReader r) =>
        r.TryReadInt32(out var q) && IsCoordinate(q) && r.TryReadInt32(out var row) && IsCoordinate(row)
        && r.TryReadByte(out var rotation) && rotation <= RecordingFormat.MaxRotation && r.TryReadInt32(out var tileSeed) && TryReadHeart(r, out var heart)
            ? new PlaceRequestMessage(q, row, rotation, tileSeed, heart) : null;

    private static PlaceConfirmedMessage? ReadPlaceConfirmed(PacketReader r)
    {
        if (!r.TryReadByte(out var player) || !IsPlayer(player) || !r.TryReadByte(out var next) || !IsPlayer(next)
            || !r.TryReadInt32(out var index) || index < 0
            || !r.TryReadInt32(out var q) || !IsCoordinate(q) || !r.TryReadInt32(out var row) || !IsCoordinate(row)
            || !r.TryReadByte(out var rotation) || rotation > RecordingFormat.MaxRotation
            || !r.TryReadInt32(out var tileSeed) || !r.TryReadBool(out var quest) || !r.TryReadBool(out var byPlayer)
            || !r.TryReadInt32(out var score) || !r.TryReadInt32(out var stack) || stack < 0
            || !r.TryReadInt32(out var generated) || generated < 0
            || !r.TryReadInt32(out var questState) || !TryReadHeart(r, out var heart))
        {
            return null;
        }

        return new PlaceConfirmedMessage(player, next, new PlacementRecord(index, q, row, rotation, tileSeed, quest, byPlayer, score, stack, generated, questState, heart));
    }
}

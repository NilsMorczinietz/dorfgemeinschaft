using System;
using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Hearts;
using Dorfgemeinschaft.Net;
using Dorfgemeinschaft.Recording;
using Dorfgemeinschaft.Session;
using Dorfgemeinschaft.Settings;

namespace Dorfgemeinschaft.Core.Tests.Support;

/// <summary>Messages for codec and fuzz tests: one of each type, and random valid ones.</summary>
internal static class MessageSamples
{
    /// <summary>Packets sent at once to count as a flood: well beyond the host's burst allowance.</summary>
    public const int FloodSize = 200;

    public static readonly PlacementRecord Placement = new(12, -4, 9, 5, -77, true, true, 340, 17, 40, -1234567, HeartKind.Gold);

    /// <summary>One message of every type, with values at the edges of their ranges.</summary>
    public static IReadOnlyList<NetMessage> OneOfEach { get; } = new NetMessage[]
    {
        new HelloMessage(1, "0.1.0", "1.2.3.3", "Jörg 🌲"),
        new WelcomeMessage(3),
        new RejectMessage(RejectReason.GameKeepsDiverging, "1.2.3.3"),
        new StartGameMessage(int.MinValue, 4, GameSettings.ForMode(SharedMode.Custom).WithRule(CustomRule.Water, 9), catchUp: true, new HeartStock(HeartStock.MaxRed, HeartStock.MaxGold)),
        new ReadyMessage(123, -456, 789),
        new BeginMessage(0, MessageCodec.MaxRecordedEvents),
        new PlaceRequestMessage(-100_000, 100_000, 5, int.MaxValue, HeartKind.Gold),
        new PlaceConfirmedMessage(2, 3, Placement),
        new PlaceRejectedMessage(PlaceRejectReason.HeartNotAllowed),
        new DesyncMessage(41),
        new GameOverMessage(9999, Enumerable.Range(0, GameTally.MaxEntries)
            .Select(i => new PlayerTally((char)('a' + i) + new string('€', 20), MessageCodec.MaxRecordedEvents - i, int.MaxValue - i))
            .ToArray(), long.MaxValue, HeartValue.MaxTotal),
        new SeatChangedMessage(1, SeatStatus.CatchingUp, 2, "Jörg 🌲"),
        new PlayerInfoMessage(3, "Jörg 🌲", 4),
        new PreviewMessage(2, true, -100_000, 100_000, 5, HeartKind.Red),
        new PointerMessage(3, false, 100_000, -100_000),
        new BeaconMessage(1, -7, 12),
        new DocumentPartMessage(DocumentKind.GroupMembers, MessageCodec.MaxParts - 1, MessageCodec.MaxParts, new byte[MessageCodec.MaxPartBytes]),
        new GroupReplyMessage(int.MaxValue, copyFollows: true),
        new LobbySettingsMessage(GameSettings.ForMode(SharedMode.Custom).WithRule(CustomRule.WorldBorder, 9).WithRule(CustomRule.Village, 1)),
        PingMessage.Instance,
    };

    private static PlayerInfoMessage PlayerInfo(Random random, string name)
    {
        var seat = random.Next(MessageCodec.MaxPlayers);
        return new PlayerInfoMessage(seat, name, random.Next(seat + 1, MessageCodec.MaxPlayers + 1));
    }

    private static DocumentPartMessage Part(Random random)
    {
        var parts = random.Next(1, 4);
        var data = new byte[random.Next(1, MessageCodec.MaxPartBytes + 1)];
        random.NextBytes(data);
        return new DocumentPartMessage((DocumentKind)random.Next(1, 5), random.Next(parts), parts, data);
    }

    /// <summary>A well-formed message of a random type with random field values in their valid ranges.</summary>
    public static NetMessage Random(Random random)
    {
        int Seat() => random.Next(MessageCodec.MaxPlayers);
        int Small() => random.Next(-3, 30);
        int Any() => random.Next(4) == 0 ? random.Next(int.MinValue, int.MaxValue) : Small();
        string Text() => random.Next(3) == 0 ? "0.1.0" : new string('a', random.Next(0, 10));
        GameSettings RandomSettings()
        {
            var settings = GameSettings.ForMode((SharedMode)random.Next(4));
            if (settings.Mode == SharedMode.Custom)
            {
                foreach (var rule in SettingsCatalog.Rules)
                {
                    settings = settings.WithRule(rule, random.Next(SettingsCatalog.MinRuleLevel, SettingsCatalog.MaxRuleLevel + 1));
                }
            }

            return settings.WithHearts(random.Next(2) == 0).WithHiddenStack(random.Next(2) == 0);
        }

        HeartKind Heart() => (HeartKind)random.Next(3);

        return random.Next(20) switch
        {
            0 => new HelloMessage(random.Next(4), Text(), Text(), Text()),
            1 => new WelcomeMessage(Seat()),
            2 => new RejectMessage((RejectReason)random.Next(1, 8), Text()),
            3 => new StartGameMessage(Any(), random.Next(1, MessageCodec.MaxPlayers + 1), RandomSettings(), random.Next(2) == 0,
                new HeartStock(random.Next(HeartStock.MaxRed + 1), random.Next(HeartStock.MaxGold + 1))),
            4 => new ReadyMessage(Any(), Any(), Any()),
            5 => new BeginMessage(Seat(), random.Next(3) == 0 ? random.Next(0, 50) : 0),
            6 => new PlaceRequestMessage(Small(), Small(), random.Next(6), Any(), Heart()),
            7 => new PlaceConfirmedMessage(Seat(), Seat(), new PlacementRecord(
                random.Next(0, 40), Small(), Small(), random.Next(6), Any(), random.Next(2) == 0, random.Next(2) == 0,
                Any(), random.Next(0, 30), random.Next(0, 60), Any(), Heart())),
            8 => new PlaceRejectedMessage((PlaceRejectReason)random.Next(1, 5)),
            9 => new DesyncMessage(random.Next(0, 40)),
            10 => new GameOverMessage(Any(), Enumerable.Range(0, random.Next(GameTally.MaxEntries + 1))
                .Select(i => new PlayerTally("p" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), random.Next(100), random.Next(5000)))
                .ToArray(), random.Next(2) == 0 ? 0 : 1_700_000_000_000L + random.Next(), random.Next(HeartValue.MaxTotal + 1)),
            11 => new SeatChangedMessage(Seat(), (SeatStatus)random.Next(3), Seat(), Text()),
            12 => PlayerInfo(random, Text()),
            13 => new PreviewMessage(Seat(), random.Next(2) == 0, Small(), Small(), random.Next(6), Heart()),
            14 => new PointerMessage(Seat(), random.Next(2) == 0, Small(), Small()),
            15 => new BeaconMessage(Seat(), Small(), Small()),
            16 => Part(random),
            17 => new GroupReplyMessage(random.Next(0, 5), random.Next(2) == 0),
            18 => new LobbySettingsMessage(RandomSettings()),
            _ => PingMessage.Instance,
        };
    }
}

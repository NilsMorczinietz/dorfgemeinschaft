using System;
using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Core.Tests.Support;
using Dorfgemeinschaft.Net;
using Dorfgemeinschaft.Recording;
using Dorfgemeinschaft.Settings;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

public class MessageCodecTests
{
    private static readonly PlacementRecord Placement = MessageSamples.Placement;

    public static TheoryData<NetMessage> AllMessages()
    {
        var data = new TheoryData<NetMessage>();
        foreach (var message in MessageSamples.OneOfEach)
        {
            data.Add(message);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(AllMessages))]
    public void EveryMessageSurvivesRoundTrip(NetMessage message)
    {
        var packet = MessageCodec.Encode(message);

        Assert.True(MessageCodec.TryDecode(packet, out var decoded));
        Assert.Equal(message.GetType(), decoded!.GetType());
        Assert.Equal(packet, MessageCodec.Encode(decoded));
    }

    [Fact]
    public void EveryMessageTypeIsCovered() =>
        Assert.Equal(
            Enum.GetValues<MessageType>().OrderBy(t => t),
            AllMessages().Select(row => row.Data.Type).OrderBy(t => t));

    [Fact]
    public void FieldsArePreserved()
    {
        Assert.True(MessageCodec.TryDecode(MessageCodec.Encode(new PlaceConfirmedMessage(2, 3, Placement)), out var decoded));
        var confirmed = Assert.IsType<PlaceConfirmedMessage>(decoded);
        Assert.Equal(2, confirmed.PlayerIndex);
        Assert.Equal(3, confirmed.NextPlayer);
        Assert.Equal(Placement, confirmed.Placement);

        Assert.True(MessageCodec.TryDecode(MessageCodec.Encode(new HelloMessage(1, "0.1.0", "1.2.3.3", "Jörg 🌲")), out decoded));
        Assert.Equal("Jörg 🌲", Assert.IsType<HelloMessage>(decoded).PlayerName);
    }

    [Theory]
    [MemberData(nameof(AllMessages))]
    public void TruncatedAndPaddedPacketsAreRejected(NetMessage message)
    {
        var packet = MessageCodec.Encode(message);

        for (var length = 0; length < packet.Length; length++)
        {
            Assert.False(MessageCodec.TryDecode(packet.Take(length).ToArray(), out _), $"accepted {length} of {packet.Length} bytes");
        }

        Assert.False(MessageCodec.TryDecode(packet.Append((byte)0).ToArray(), out _));
    }

    [Fact]
    public void GarbageIsRejectedWithoutThrowing()
    {
        Assert.False(MessageCodec.TryDecode(null, out _));
        Assert.False(MessageCodec.TryDecode(Array.Empty<byte>(), out _));
        Assert.False(MessageCodec.TryDecode(new byte[MessageCodec.MaxPacketSize + 1], out _));
        Assert.False(MessageCodec.TryDecode(new byte[] { 0 }, out _));
        Assert.False(MessageCodec.TryDecode(new byte[] { 200, 1, 2, 3 }, out _));

        var random = new Random(4711);
        for (var i = 0; i < 20_000; i++)
        {
            var packet = new byte[random.Next(1, 80)];
            random.NextBytes(packet);
            packet[0] = (byte)random.Next(0, 16);
            if (MessageCodec.TryDecode(packet, out var message))
            {
                // Whatever is accepted must be a well-formed message that encodes back to the same bytes.
                Assert.Equal(packet, MessageCodec.Encode(message!));
            }
        }
    }

    public static TheoryData<byte[]> OutOfRangeValues()
    {
        byte[] Patch(NetMessage message, int offset, byte value)
        {
            var packet = MessageCodec.Encode(message);
            packet[offset] = value;
            return packet;
        }

        return new TheoryData<byte[]>
        {
            Patch(new WelcomeMessage(1), 1, 8),                                         // seat beyond MaxPlayers
            Patch(new StartGameMessage(1, 2, GameSettings.Classic), 5, 0),                                    // zero players
            Patch(new StartGameMessage(1, 2, GameSettings.Classic), 5, 9),                                    // too many players
            Patch(new RejectMessage(RejectReason.GameFull, ""), 1, 99),                 // unknown reason
            Patch(new PlaceRejectedMessage(PlaceRejectReason.StaleTile), 1, 0),         // unknown reason
            Patch(new PlaceRequestMessage(0, 0, 0, 0), 9, 6),                           // rotation 6
            Patch(new PlaceRequestMessage(0, 0, 0, 0), 4, 0x7f),                        // q far outside the board
            Patch(new PlaceConfirmedMessage(0, 0, default), 20, 2),                     // bool neither 0 nor 1
            Patch(new HelloMessage(1, "a", "b", "c"), 5, 200),                          // string longer than packet
            Patch(new HelloMessage(1, "a", "b", "c"), 6, 0xff),                         // invalid UTF-8
            Patch(new HelloMessage(1, "a", "b", "c"), 6, 0x07),                         // control character
        };
    }

    [Theory]
    [MemberData(nameof(OutOfRangeValues))]
    public void OutOfRangeValuesAreRejected(byte[] packet) =>
        Assert.False(MessageCodec.TryDecode(packet, out _));

    [Fact]
    public void LongStringsAreCutAtCharacterBoundaries()
    {
        var name = string.Concat(Enumerable.Repeat("🌲", 40));

        Assert.True(MessageCodec.TryDecode(MessageCodec.Encode(new HelloMessage(1, "m", "g", name)), out var decoded));
        var received = Assert.IsType<HelloMessage>(decoded).PlayerName;
        Assert.Equal(string.Concat(Enumerable.Repeat("🌲", 16)), received);
    }
}

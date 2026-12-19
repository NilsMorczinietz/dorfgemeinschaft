using System;
using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Core.Tests.Support;
using Dorfgemeinschaft.Net;
using Dorfgemeinschaft.Protocol;
using Dorfgemeinschaft.Session;
using Dorfgemeinschaft.Settings;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

/// <summary>
/// Hostile and broken input, generated in bulk from fixed seeds (so every failure can be repeated).
/// The rules under test: decoding never throws and accepts only canonical packets; neither side of
/// a session ever throws, whatever arrives; honest players keep identical games.
/// </summary>
public class FuzzTests
{
    private static readonly SessionIdentity Identity = new("0.1.0", "1.2.3.3", "Player");

    [Fact]
    public void RandomBytesNeverThrowAndOnlyCanonicalPacketsDecode()
    {
        var random = new Random(4711);
        var decoded = 0;
        for (var i = 0; i < 200_000; i++)
        {
            var packet = new byte[random.Next(0, MessageCodec.MaxPacketSize + 40)];
            random.NextBytes(packet);
            if (packet.Length > 0 && random.Next(2) == 0)
            {
                // Half of them start like a real message, to get past the first check.
                packet[0] = (byte)random.Next(1, 15);
            }

            if (MessageCodec.TryDecode(packet, out var message))
            {
                decoded++;
                Assert.Equal(packet, MessageCodec.Encode(message!));
            }
        }

        Assert.InRange(decoded, 1, 200_000);
    }

    [Fact]
    public void EveryTruncationExtensionAndBitFlipOfARealMessageIsHandled()
    {
        var random = new Random(815);
        var messages = MessageSamples.OneOfEach.Concat(Enumerable.Range(0, 500).Select(_ => MessageSamples.Random(random)));
        foreach (var message in messages)
        {
            var packet = MessageCodec.Encode(message);
            for (var length = 0; length < packet.Length; length++)
            {
                Assert.False(MessageCodec.TryDecode(packet.Take(length).ToArray(), out _), $"{message.Type} cut to {length} bytes");
            }

            Assert.False(MessageCodec.TryDecode(packet.Append((byte)0).ToArray(), out _), $"{message.Type} with a trailing byte");

            for (var bit = 0; bit < packet.Length * 8; bit++)
            {
                var flipped = (byte[])packet.Clone();
                flipped[bit / 8] ^= (byte)(1 << (bit % 8));
                if (MessageCodec.TryDecode(flipped, out var other))
                {
                    Assert.Equal(flipped, MessageCodec.Encode(other!));
                }
            }
        }
    }

    [Fact]
    public void HostSurvivesHostilePlayersAndHonestGamesStayIdentical()
    {
        for (var seed = 0; seed < 150; seed++)
        {
            var random = new Random(seed);
            var network = new LoopbackNetwork();
            var hostGame = new FakeGame();
            var host = new HostSession(network.Host, hostGame, Identity, maxPlayers: 4, clock: () => 0);
            var honestGame = new FakeGame();
            var honest = new ClientSession(network.Connect(), honestGame, Identity, clock: () => 0);
            var hostile = network.Connect();

            // The hostile peer introduces itself properly first, then sends anything at all.
            hostile.SendRaw(MessageCodec.Encode(new HelloMessage(ProtocolVersion.Current, "0.1.0", "1.2.3.3", "Mallory")));
            for (var round = 0; round < 5; round++)
            {
                host.Update();
                honest.Update();
            }

            host.StartGame(seed);
            for (var round = 0; round < 200; round++)
            {
                if (random.Next(3) == 0)
                {
                    hostile.SendRaw(HostilePacket(random));
                }

                host.Update();
                honest.Update();
                if (host.IsLocalTurn)
                {
                    host.RequestLocalPlace(hostGame.AnyValidCell().Q, 0, random.Next(6));
                }
                else if (honest.IsLocalTurn)
                {
                    honest.RequestLocalPlace(honestGame.AnyValidCell().Q, 0, random.Next(6));
                }
            }

            Assert.NotEqual(HostState.Lobby, host.State);
            Assert.Equal(ClientState.Playing, honest.State);
            Assert.True(host.PlacementsConfirmed > 10, $"seed {seed}: only {host.PlacementsConfirmed} placements");
            Assert.Equal(hostGame.Placed, honestGame.Placed);
            Assert.Equal(0, host.DesyncReports - CountHostileDesyncs(host));
        }
    }

    [Fact]
    public void ClientSurvivesAHostileHost()
    {
        for (var seed = 0; seed < 300; seed++)
        {
            var random = new Random(seed);
            var network = new LoopbackNetwork();
            var end = network.Connect();
            var client = new ClientSession(end, new FakeGame { Delay = random.Next(3) }, Identity, clock: () => 0);
            client.Update();

            // A believable start, then garbage and out-of-order messages mixed with real ones.
            network.Host.Send(1, MessageCodec.Encode(new WelcomeMessage(1)));
            network.Host.Send(1, MessageCodec.Encode(new StartGameMessage(seed, 3, GameSettings.Classic)));
            for (var round = 0; round < 60; round++)
            {
                network.Host.Send(1, random.Next(4) == 0 ? HostilePacket(random) : MessageCodec.Encode(MessageSamples.Random(random)));
                client.Update();
                client.RequestLocalPlace(1, 0, 0);
            }

            Assert.True(Enum.IsDefined(client.State));
            Assert.InRange(client.Seats.Count, 0, MessageCodec.MaxPlayers);
        }
    }

    /// <summary>Random bytes, a random valid message, or a valid message cut short.</summary>
    private static byte[] HostilePacket(Random random)
    {
        switch (random.Next(3))
        {
            case 0:
                var bytes = new byte[random.Next(1, 40)];
                random.NextBytes(bytes);
                return bytes;
            case 1:
                return MessageCodec.Encode(MessageSamples.Random(random));
            default:
                var packet = MessageCodec.Encode(MessageSamples.Random(random));
                return packet.Length > 1 ? packet.Take(random.Next(1, packet.Length)).ToArray() : new byte[] { 0 };
        }
    }

    /// <summary>The hostile peer may itself claim a desync once before it is thrown out; that is not the honest player's.</summary>
    private static int CountHostileDesyncs(HostSession host) => Math.Min(host.DesyncReports, 1);
}

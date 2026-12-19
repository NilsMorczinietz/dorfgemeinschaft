using System;
using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Launch;
using Dorfgemeinschaft.Net;
using Dorfgemeinschaft.Settings;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

/// <summary>How a game is played: the settings catalog, its canonical form on the wire and in files, and the launch option.</summary>
public class GameSettingsTests
{
    private static readonly GameSettings Custom = GameSettings.ForMode(SharedMode.Custom)
        .WithRule(CustomRule.Village, 9).WithRule(CustomRule.TrainTracks, 1).WithRule(CustomRule.WorldBorder, 6);

    /// <summary>
    /// The body of the group's file as version 4 wrote it: without the open game's settings
    /// (Classic: right after the rule for its unlocks) and without the history (empty: the last byte).
    /// </summary>
    internal static byte[] AsVersion4(Group group)
    {
        Assert.Empty(group.History);
        Assert.Equal(GameSettings.Classic, group.Open!.Settings);
        var body = GroupTitleTests.BodyOf(GroupCodec.EncodeFile(group));
        Assert.Equal(0, body[body.Length - 1]);
        var settingsAt = UnlockTimingTests.UnlockRuleAt(group) + 1;
        var classic = Encode(GameSettings.Classic);
        Assert.Equal(classic, body.Skip(settingsAt).Take(classic.Length));
        return body.Take(settingsAt).Concat(body.Skip(settingsAt + classic.Length)).Take(body.Length - classic.Length - 1).ToArray();
    }

    private static byte[] Encode(GameSettings settings)
    {
        var writer = new PacketWriter();
        settings.Write(writer);
        return writer.ToArray();
    }

    private static GameSettings? Decode(byte[] data)
    {
        var reader = new PacketReader(data);
        return GameSettings.TryRead(reader, out var settings) && reader.AtEnd ? settings : null;
    }

    private static byte[] Raw(params (int Id, int Value)[] entries)
    {
        var writer = new PacketWriter();
        writer.WriteByte((byte)entries.Length);
        foreach (var (id, value) in entries)
        {
            writer.WriteInt32(id);
            writer.WriteInt32(value);
        }

        return writer.ToArray();
    }

    [Fact]
    public void TheCatalogHasEachIdOnceInOrderAndEveryRuleOfTheGame()
    {
        var ids = SettingsCatalog.All.Select(d => d.Id).ToList();
        Assert.Equal(ids.Distinct().OrderBy(i => i), ids);
        Assert.Equal(12, SettingsCatalog.Rules.Count);
        Assert.All(SettingsCatalog.Rules, r => Assert.NotNull(SettingsCatalog.Find(SettingsCatalog.RuleId(r))));
        Assert.All(SettingsCatalog.All, d => Assert.True(d.Allows(d.Default)));
        Assert.All(SettingsCatalog.All, d => Assert.True(d.Id < SettingsCatalog.FeatureIdBase)); // no feature of the mod yet
        Assert.True(SettingsCatalog.All.Count <= SettingsCatalog.MaxEntries);
    }

    [Fact]
    public void EachModeHasExactlyTheSettingsThatApplyToIt()
    {
        Assert.Single(GameSettings.Classic.Entries);
        Assert.Single(GameSettings.ForMode(SharedMode.Quick).Entries);
        Assert.Single(GameSettings.ForMode(SharedMode.Hard).Entries);
        Assert.Equal(13, GameSettings.ForMode(SharedMode.Custom).Entries.Count);
        Assert.True(GameSettings.ForMode(SharedMode.Custom).HasDefaultRules);
        Assert.False(Custom.HasDefaultRules);
        Assert.Equal(SharedMode.Classic, GameSettings.Classic.Mode);
        Assert.Equal(9, Custom.RuleLevel(CustomRule.Village));
        Assert.Equal(SettingsCatalog.DefaultLevel(CustomRule.Forest), Custom.RuleLevel(CustomRule.Forest));
        Assert.Throws<ArgumentException>(() => GameSettings.Classic.WithRule(CustomRule.Water, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => GameSettings.ForMode(SharedMode.Custom).WithRule(CustomRule.Water, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => GameSettings.ForMode(SharedMode.Custom).WithRule(CustomRule.Water, 10));
        Assert.Throws<ArgumentException>(() => GameSettings.ForMode(SharedMode.Custom).With(SettingsCatalog.ModeId, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => GameSettings.ForMode((SharedMode)4));
    }

    [Fact]
    public void SwitchingModesRemembersTheHostsCustomRules()
    {
        var classic = Custom.WithMode(SharedMode.Classic);
        Assert.Equal(GameSettings.Classic, classic);

        // Back to Custom: without a memory the defaults, with one the remembered rules.
        Assert.True(classic.WithMode(SharedMode.Custom).HasDefaultRules);
        Assert.Equal(Custom, classic.WithMode(SharedMode.Custom, Custom));
        Assert.Equal(Custom, Custom.WithMode(SharedMode.Custom, GameSettings.ForMode(SharedMode.Custom)));
        Assert.Equal(GameSettings.ForMode(SharedMode.Hard), Custom.WithMode(SharedMode.Hard, Custom));
    }

    [Fact]
    public void SettingsRoundTripAndAreEqualByValue()
    {
        foreach (var settings in new[] { GameSettings.Classic, GameSettings.ForMode(SharedMode.Quick), GameSettings.ForMode(SharedMode.Hard), GameSettings.ForMode(SharedMode.Custom), Custom })
        {
            var read = Decode(Encode(settings));
            Assert.Equal(settings, read);
            Assert.Equal(settings.GetHashCode(), read!.GetHashCode());
            Assert.Equal(Encode(settings), Encode(read));
        }

        Assert.NotEqual(GameSettings.ForMode(SharedMode.Custom), Custom);
        Assert.NotEqual(GameSettings.ForMode(SharedMode.Quick), GameSettings.ForMode(SharedMode.Hard));
    }

    [Fact]
    public void OnlyTheCanonicalFormIsRead()
    {
        Assert.NotNull(Decode(Raw((1, 0))));
        Assert.NotNull(Decode(Raw((1, 2))));
        Assert.Null(Decode(Raw()));                                // nothing
        Assert.Null(Decode(Raw((1, 4))));                          // no such mode
        Assert.Null(Decode(Raw((1, -1))));
        Assert.Null(Decode(Raw((2, 0))));                          // no mode
        Assert.Null(Decode(Raw((1, 0), (101, 5))));                // a rule in Classic
        Assert.Null(Decode(Raw((1, 0), (1, 0))));                  // twice
        Assert.Null(Decode(Raw((1, 0), (201, 1))));                // a feature that does not exist
        Assert.Null(Decode(Raw((1, 3))));                          // Custom without its rules

        var custom = GameSettings.ForMode(SharedMode.Custom).Entries.Select(e => (e.Key, e.Value)).ToArray();
        Assert.NotNull(Decode(Raw(custom)));
        Assert.Null(Decode(Raw(custom.Take(12).ToArray())));                                      // one rule missing
        Assert.Null(Decode(Raw(custom.Reverse().ToArray())));                                     // out of order
        Assert.Null(Decode(Raw(custom.Select((e, i) => i == 5 ? (e.Key, 0) : e).ToArray())));    // level 0
        Assert.Null(Decode(Raw(custom.Select((e, i) => i == 5 ? (e.Key, 10) : e).ToArray())));   // level 10
        Assert.Null(Decode(Raw(custom.Select((e, i) => i == 5 ? (106, e.Value) : e).ToArray()))); // a rule the game does not have

        var tooMany = new PacketWriter();
        tooMany.WriteByte(SettingsCatalog.MaxEntries + 1);
        Assert.False(GameSettings.TryRead(new PacketReader(tooMany.ToArray()), out _));
    }

    [Fact]
    public void EveryCutOrFlippedBitIsRefusedOrReadsAsValidSettings()
    {
        var data = Encode(Custom);
        for (var length = 0; length < data.Length; length++)
        {
            Assert.Null(Decode(data.Take(length).ToArray()));
        }

        for (var bit = 0; bit < data.Length * 8; bit++)
        {
            var flipped = (byte[])data.Clone();
            flipped[bit / 8] ^= (byte)(1 << (bit % 8));
            var read = Decode(flipped);
            if (read != null)
            {
                // Whatever is read is canonical again: it writes back to the same bytes.
                Assert.Equal(flipped, Encode(read));
            }
        }
    }

    [Theory]
    [InlineData("classic", SharedMode.Classic)]
    [InlineData("quick", SharedMode.Quick)]
    [InlineData("hard", SharedMode.Hard)]
    [InlineData("custom", SharedMode.Custom)]
    [InlineData("CUSTOM:955415159156", SharedMode.Custom)]
    public void TheShortFormNamesEveryMode(string text, SharedMode mode)
    {
        var settings = GameSettings.Parse(text);
        Assert.Equal(mode, settings!.Mode);
        Assert.Equal(settings, GameSettings.Parse(settings.Describe().Replace(' ', ':')));
    }

    [Theory]
    [InlineData("")]
    [InlineData("creative")]
    [InlineData("monthly")]
    [InlineData("custom:")]
    [InlineData("custom:55541515915")]
    [InlineData("custom:5554151591566")]
    [InlineData("custom:055415159156")]
    [InlineData("custom:a55415159156")]
    [InlineData("classic:555415159156")]
    [InlineData("custom:555415159156:1")]
    public void AnythingElseIsNoSettings(string text) => Assert.Null(GameSettings.Parse(text));

    [Fact]
    public void TheShortFormListsTheRulesInTheGamesOrder()
    {
        Assert.Equal("classic", GameSettings.Classic.Describe());
        Assert.Equal("custom 955413155446", Custom.Describe());
        Assert.Equal("955413155446", Custom.RuleDigits());
    }

    [Fact]
    public void TheLaunchOptionSetsTheModeOnlyForAnUnattendedHost()
    {
        Assert.True(LaunchOptions.TryParse(new[] { "-dorf-net", "host", "-dorf-bot", "-dorf-mode", "custom:955413155446" }, out var options, out var error), error);
        Assert.Equal(Custom, options.Settings);
        Assert.True(LaunchOptions.TryParse(new[] { "-dorf-net", "host", "-dorf-bot" }, out var plain, out _));
        Assert.Equal(GameSettings.Classic, plain.Settings);

        foreach (var args in new[]
        {
            new[] { "-dorf-net", "host", "-dorf-mode", "hard" },
            new[] { "-dorf-net", "client", "-dorf-bot", "-dorf-mode", "hard" },
            new[] { "-dorf-net", "host", "-dorf-bot", "-dorf-mode", "creative" },
            new[] { "-dorf-multiplayer", "-dorf-mode", "quick" },
        })
        {
            Assert.False(LaunchOptions.TryParse(args, out var refused, out error));
            Assert.False(string.IsNullOrEmpty(error));
            Assert.Equal(GameSettings.Classic, refused.Settings);
        }
    }
}

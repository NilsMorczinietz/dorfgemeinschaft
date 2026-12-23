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
        var body = GroupTitleTests.Version9BodyOf(group);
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
        Assert.Equal(new[] { SettingsCatalog.HeartsId, SettingsCatalog.HiddenStackId }, ids.Where(i => i >= SettingsCatalog.FeatureIdBase));
        Assert.Equal(new[] { SettingsCatalog.HiddenStackId }, SettingsCatalog.All.Where(d => d.IsDisplayOnly).Select(d => d.Id));
        Assert.True(SettingsCatalog.All.Count <= SettingsCatalog.MaxEntries);
    }

    [Fact]
    public void EachModeHasExactlyTheSettingsThatApplyToIt()
    {
        // The mode, the hearts and the hidden stack; Custom has its twelve rules too.
        Assert.Equal(3, GameSettings.Classic.Entries.Count);
        Assert.Equal(3, GameSettings.ForMode(SharedMode.Quick).Entries.Count);
        Assert.Equal(3, GameSettings.ForMode(SharedMode.Hard).Entries.Count);
        Assert.Equal(15, GameSettings.ForMode(SharedMode.Custom).Entries.Count);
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
        Assert.NotNull(Decode(Raw((1, 0), (201, 1), (202, 1))));
        Assert.NotNull(Decode(Raw((1, 2), (201, 0), (202, 0))));
        Assert.Null(Decode(Raw((1, 0), (201, 1))));                          // without the stack
        Assert.Null(Decode(Raw((1, 0), (202, 1))));                          // without the hearts
        Assert.Null(Decode(Raw((1, 0), (201, 1), (202, 2))));                // neither on nor off
        Assert.Null(Decode(Raw((1, 0), (201, 2), (202, 1))));
        Assert.Null(Decode(Raw((1, 0), (202, 1), (201, 1))));                // out of order
        Assert.Null(Decode(Raw()));                                          // nothing
        Assert.Null(Decode(Raw((1, 4), (201, 1), (202, 1))));                // no such mode
        Assert.Null(Decode(Raw((1, -1), (201, 1), (202, 1))));
        Assert.Null(Decode(Raw((2, 0), (201, 1), (202, 1))));                // no mode
        Assert.Null(Decode(Raw((1, 0), (101, 5), (201, 1), (202, 1))));      // a rule in Classic
        Assert.Null(Decode(Raw((1, 0), (1, 0), (201, 1), (202, 1))));        // twice
        Assert.Null(Decode(Raw((1, 0), (201, 1), (202, 1), (203, 1))));      // a feature that does not exist
        Assert.Null(Decode(Raw((1, 3), (201, 1), (202, 1))));                // Custom without its rules

        var custom = GameSettings.ForMode(SharedMode.Custom).Entries.Select(e => (e.Key, e.Value)).ToArray();
        Assert.NotNull(Decode(Raw(custom)));
        Assert.Null(Decode(Raw(custom.Where(e => e.Key != 116).ToArray())));                       // one rule missing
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
    [InlineData("quick:202=0", SharedMode.Quick)]
    [InlineData("quick:201=0", SharedMode.Quick)]
    [InlineData("classic:201=0:202=0", SharedMode.Classic)]
    [InlineData("custom:955415159156:202=0", SharedMode.Custom)]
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
    [InlineData("classic:202=2")]
    [InlineData("classic:202=")]
    [InlineData("classic:202=0=1")]
    [InlineData("classic:203=0")]
    [InlineData("classic:1=2")]
    [InlineData("custom:101=5")]
    [InlineData("custom:202=0:555415159156")]
    public void AnythingElseIsNoSettings(string text) => Assert.Null(GameSettings.Parse(text));

    [Fact]
    public void TheShortFormListsTheRulesInTheGamesOrder()
    {
        Assert.Equal("classic", GameSettings.Classic.Describe());
        Assert.Equal("custom 955413155446", Custom.Describe());
        Assert.Equal("955413155446", Custom.RuleDigits());

        // A feature is named only where the host changed it.
        Assert.Equal("classic 202=0", GameSettings.Classic.WithHiddenStack(false).Describe());
        Assert.False(GameSettings.Parse("custom:202=0")!.HidesStack);
    }

    [Fact]
    public void TheStackIsHiddenUnlessTheHostShowsItAndStaysSoThroughModesAndRules()
    {
        Assert.True(GameSettings.Classic.HidesStack);
        var shown = GameSettings.Classic.WithHiddenStack(false);
        Assert.False(shown.HidesStack);
        Assert.NotEqual(GameSettings.Classic, shown);
        Assert.Equal(shown, Decode(Encode(shown)));

        // The remembered rules still had the stack hidden: the choice made since counts.
        var custom = shown.WithMode(SharedMode.Custom, Custom);
        Assert.False(custom.HidesStack);
        Assert.Equal(Custom.RuleDigits(), custom.RuleDigits());
        var standard = custom.WithDefaultRules();
        Assert.True(standard.HasDefaultRules);
        Assert.False(standard.HidesStack);

        // Another game's look changes nothing of how this one is played.
        Assert.Equal(custom.WithHiddenStack(true), custom.WithDisplayOf(GameSettings.Classic));
    }

    [Fact]
    public void GroupFilesFromBeforeTheHiddenStackAreStillRead()
    {
        // A finished and an open game, both in the file with their settings.
        var group = GroupTests.Sample(moves: 3).StartGame(Guid.NewGuid(), 7, GroupProgress.Empty, 5_000, settings: Custom);
        Assert.Single(group.History);
        var version9 = GroupTitleTests.Version9BodyOf(group);
        var withoutHearts = WithOlderSettings(version9, Without(201), out var removed);
        Assert.Equal(2, removed);
        var old = WithOlderSettings(version9, Without(201, 202), out removed);
        Assert.Equal(2, removed);

        // Version 9 knew the hidden stack, but no hearts yet.
        Assert.True(GroupCodec.TryDecodeFile(GroupTitleTests.RawFile(9, withoutHearts), out var nine));
        Assert.Equal(GroupCodec.EncodeFile(group), GroupCodec.EncodeFile(nine!));
        Assert.False(GroupCodec.TryDecodeFile(GroupTitleTests.RawFile(GroupCodec.FileVersion, withoutHearts), out _));

        Assert.True(GroupCodec.TryDecodeFile(GroupTitleTests.RawFile(8, old), out var read));
        Assert.Equal(Custom, read!.Open!.Settings);
        Assert.Equal(GroupCodec.EncodeFile(group), GroupCodec.EncodeFile(read));

        // Only older files may lack it.
        Assert.False(GroupCodec.TryDecodeFile(GroupTitleTests.RawFile(GroupCodec.FileVersion, old), out _));

        // A file of today keeps a shown stack.
        var shown = group.StartGame(group.Open!.Id, 7, GroupProgress.Empty, 6_000, settings: Custom.WithHiddenStack(false));
        Assert.True(GroupCodec.TryDecodeFile(GroupCodec.EncodeFile(shown), out read));
        Assert.Equal(Custom.WithHiddenStack(false), read!.Open!.Settings);
    }

    [Fact]
    public void AContinuedGameKeepsItsRulesAndTakesOverHowTheStackIsShown()
    {
        var desk = new GroupDesk(new[] { GroupTests.Sample(moves: 3) }, "steam:1");
        desk.Suggest(new[] { "steam:1", "steam:2" });
        Assert.Equal(GroupPlan.Continue, desk.Plan);
        var players = new[] { new GroupMember("steam:1", "Nils", 2_000) };
        var begun = desk.BeginAsHost(31, players, 2_000, newSettings: GameSettings.ForMode(SharedMode.Hard).WithHiddenStack(false));

        Assert.Equal(GameSettings.Classic.WithHiddenStack(false), begun.Settings);
        Assert.Equal(3, begun.Restore.Count);
        Assert.Equal(begun.Settings, desk.Current!.Open!.Settings);
        Assert.Equal(begun.Settings, begun.Start.Group.Open!.Settings);
    }

    /// <summary>The settings as a version wrote them that did not know these features yet.</summary>
    private static Func<GameSettings, byte[]> Without(params int[] features) =>
        settings => Raw(settings.Entries.Where(e => !features.Contains(e.Key)).Select(e => (e.Key, e.Value)).ToArray());

    /// <summary>The body with every list of settings as an older version wrote it.</summary>
    private static byte[] WithOlderSettings(byte[] body, Func<GameSettings, byte[]> older, out int removed)
    {
        removed = 0;
        var result = body.ToList();
        foreach (var settings in new[] { GameSettings.Classic, Custom })
        {
            var now = Encode(settings);
            var before = older(settings);
            for (var at = 0; at + now.Length <= result.Count; at++)
            {
                if (result.Skip(at).Take(now.Length).SequenceEqual(now))
                {
                    result.RemoveRange(at, now.Length);
                    result.InsertRange(at, before);
                    removed++;
                }
            }
        }

        return result.ToArray();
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

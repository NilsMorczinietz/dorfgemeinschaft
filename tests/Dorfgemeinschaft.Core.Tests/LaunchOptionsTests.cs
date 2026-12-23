using Dorfgemeinschaft.Launch;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

public class LaunchOptionsTests
{
    [Fact]
    public void NoModOptionsMeansSinglePlayer()
    {
        Assert.True(LaunchOptions.TryParse(new[] { "Dorfromantik.exe", "-screen-width", "960" }, out var options, out var error));
        Assert.Null(error);
        Assert.Equal(NetRole.None, options.Role);
        Assert.False(options.Bot);
    }

    [Fact]
    public void HostWithAllOptions()
    {
        var args = new[]
        {
            "game.exe", "-dorf-net", "host", "-screen-fullscreen", "0", "-dorf-port", "5000", "-dorf-players", "3",
            "-dorf-seed", "-42", "-dorf-moves", "20", "-dorf-bot", "-dorf-name", "a-1", "-dorf-group", "latest",
        };
        Assert.True(LaunchOptions.TryParse(args, out var options, out _));
        Assert.Equal(NetRole.Host, options.Role);
        Assert.Equal(5000, options.Port);
        Assert.Equal(3, options.Players);
        Assert.Equal(-42, options.Seed);
        Assert.Equal(20, options.Moves);
        Assert.True(options.Bot);
        Assert.Equal("a-1", options.Name);
        Assert.Equal(GroupChoice.Latest, options.Group);
    }

    [Fact]
    public void MultiplayerFromTheLaunchOptionAndTheShortcutAtOnce()
    {
        // Steam puts its launch option and the shortcut's argument both on the command line.
        Assert.True(LaunchOptions.TryParse(new[] { "game.exe", "-dorf-multiplayer", "-dorf-multiplayer", "+connect_lobby", "109775241000000001" }, out var options, out var error));
        Assert.Null(error);
        Assert.True(options.Multiplayer);
        Assert.Equal(109775241000000001UL, options.JoinLobby);
    }

    [Fact]
    public void DefaultsDependOnTheRole()
    {
        Assert.True(LaunchOptions.TryParse(new[] { "-dorf-net", "client" }, out var client, out _));
        Assert.Equal(LaunchOptions.DefaultPort, client.Port);
        Assert.Equal("client", client.Name);
        Assert.Null(client.Seed);

        Assert.True(LaunchOptions.TryParse(new[] { "-dorf-net", "host" }, out var host, out _));
        Assert.Equal("host", host.Name);
        Assert.Equal(2, host.Players);
        Assert.Equal(0, host.Moves);
        Assert.Equal(GroupChoice.Auto, host.Group);
    }

    [Theory]
    [InlineData("auto", GroupChoice.Auto)]
    [InlineData("new", GroupChoice.New)]
    [InlineData("latest", GroupChoice.Latest)]
    [InlineData("founded", GroupChoice.Founded)]
    public void EveryGroupChoiceIsUnderstood(string value, GroupChoice expected)
    {
        Assert.True(LaunchOptions.TryParse(new[] { "-dorf-net", "host", "-dorf-group", value }, out var host, out _));
        Assert.Equal(expected, host.Group);
    }

    [Theory]
    [InlineData("-dorf-net")]
    [InlineData("-dorf-net", "server")]
    [InlineData("-dorf-net", "host", "-dorf-port", "80")]
    [InlineData("-dorf-net", "host", "-dorf-port", "70000")]
    [InlineData("-dorf-net", "host", "-dorf-port", "5000x")]
    [InlineData("-dorf-net", "host", "-dorf-port", " 5000")]
    [InlineData("-dorf-net", "host", "-dorf-players", "0")]
    [InlineData("-dorf-net", "host", "-dorf-players", "5")]
    [InlineData("-dorf-net", "host", "-dorf-seed", "-1")]
    [InlineData("-dorf-net", "host", "-dorf-seed", "99999999999")]
    [InlineData("-dorf-net", "host", "-dorf-moves", "-3")]
    [InlineData("-dorf-net", "host", "-dorf-name", "")]
    [InlineData("-dorf-net", "host", "-dorf-name", "../x")]
    [InlineData("-dorf-net", "host", "-dorf-name", "Host")]
    [InlineData("-dorf-net", "host", "-dorf-name", "a-name-that-is-too-long")]
    [InlineData("-dorf-net", "host", "-dorf-net", "host")]
    [InlineData("-dorf-net", "host", "-dorf-unknown", "1")]
    [InlineData("-dorf-net", "client", "-dorf-seed", "5")]
    [InlineData("-dorf-net", "client", "-dorf-moves", "5")]
    [InlineData("-dorf-net", "client", "-dorf-players", "2")]
    [InlineData("-dorf-net", "client", "-dorf-group", "new")]
    [InlineData("-dorf-net", "host", "-dorf-group", "best")]
    [InlineData("-dorf-net", "host", "-dorf-group", "-1")]
    [InlineData("-dorf-net", "host", "-dorf-heart-steps", "50")]
    [InlineData("-dorf-net", "host", "-dorf-bot", "-dorf-heart-steps", "-1")]
    [InlineData("-dorf-net", "client", "-dorf-bot", "-dorf-heart-steps", "50")]
    [InlineData("-dorf-bot")]
    [InlineData("-dorf-port", "5000")]
    [InlineData("-dorf-multiplayer", "-dorf-net", "host")]
    [InlineData("-dorf-multiplayer", "-dorf-bot")]
    [InlineData("+connect_lobby")]
    [InlineData("+connect_lobby", "0")]
    [InlineData("+connect_lobby", "-5")]
    [InlineData("+connect_lobby", "abc")]
    [InlineData("+connect_lobby", "99999999999999999999999")]
    [InlineData("+connect_lobby", "1", "+connect_lobby", "2")]
    [InlineData("+connect_lobby", "109775241234567890", "-dorf-net", "client")]
    public void MistakesAreErrorsAndStartNothing(params string[] args)
    {
        Assert.False(LaunchOptions.TryParse(args, out var options, out var error));
        Assert.False(string.IsNullOrEmpty(error));
        Assert.Equal(NetRole.None, options.Role);
        Assert.False(options.Bot);
        Assert.False(options.Multiplayer);
        Assert.Null(options.JoinLobby);
    }

    [Fact]
    public void MultiplayerModeByOptionOrByInvitation()
    {
        Assert.True(LaunchOptions.TryParse(new[] { "game.exe", "-dorf-multiplayer" }, out var plain, out _));
        Assert.True(plain.Multiplayer);
        Assert.Null(plain.JoinLobby);
        Assert.Equal(NetRole.None, plain.Role);

        Assert.True(LaunchOptions.TryParse(new[] { "game.exe", "+connect_lobby", "109775241234567890" }, out var invited, out _));
        Assert.True(invited.Multiplayer);
        Assert.Equal(109775241234567890UL, invited.JoinLobby);

        Assert.True(LaunchOptions.TryParse(new[] { "-dorf-multiplayer", "+connect_lobby", "7" }, out var both, out _));
        Assert.Equal(7UL, both.JoinLobby);
    }

    [Theory]
    [InlineData("desync@6", InjectedFault.Desync, 6)]
    [InlineData("leave@1", InjectedFault.Leave, 1)]
    [InlineData("leave@10000", InjectedFault.Leave, 10000)]
    public void FaultsForTestRunsAreRead(string value, InjectedFault fault, int at)
    {
        Assert.True(LaunchOptions.TryParse(new[] { "-dorf-net", "client", "-dorf-bot", "-dorf-fault", value }, out var options, out var error), error);
        Assert.Equal(fault, options.Fault);
        Assert.Equal(at, options.FaultAt);
    }

    [Theory]
    [InlineData("client", "desync@0")]
    [InlineData("client", "desync@10001")]
    [InlineData("client", "desync")]
    [InlineData("client", "desync@6@7")]
    [InlineData("client", "crash@3")]
    [InlineData("client", "desync@+6")]
    [InlineData("host", "desync@6")]
    [InlineData("client", "remove@6")]
    public void WrongFaultsAreErrors(string role, string value) =>
        Assert.False(LaunchOptions.TryParse(new[] { "-dorf-net", role, "-dorf-bot", "-dorf-fault", value }, out _, out _));

    [Fact]
    public void TheHostRemovesAPlayerOnPurpose()
    {
        Assert.True(LaunchOptions.TryParse(new[] { "-dorf-net", "host", "-dorf-bot", "-dorf-fault", "remove@6" }, out var options, out var error), error);
        Assert.Equal((InjectedFault.Remove, 6), (options.Fault, options.FaultAt));
    }

    [Fact]
    public void FaultsNeedAnUnattendedRun() =>
        Assert.False(LaunchOptions.TryParse(new[] { "-dorf-net", "client", "-dorf-fault", "leave@3" }, out _, out var error) || error == null);
}

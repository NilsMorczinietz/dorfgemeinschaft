using System;
using System.Collections.Generic;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Launch;
using Dorfgemeinschaft.Net;
using Dorfgemeinschaft.Settings;

namespace Dorfgemeinschaft.Plugin.Net;

/// <summary>Everything that distinguishes one network game from another: who hosts, over what, and how much runs by itself.</summary>
internal sealed class NetGameSetup
{
    public NetGameSetup(bool isHost, string playerName, string description, Func<INetTransport> openTransport)
    {
        IsHost = isHost;
        PlayerName = playerName;
        Description = description;
        OpenTransport = openTransport;
    }

    public bool IsHost { get; }

    public string PlayerName { get; }

    /// <summary>For the log, e.g. "host on 127.0.0.1:47800".</summary>
    public string Description { get; }

    /// <summary>Opens the connection; may throw <see cref="System.Net.Sockets.SocketException"/>.</summary>
    public Func<INetTransport> OpenTransport { get; }

    public int MaxPlayers { get; set; } = 4;

    /// <summary>Host: start as soon as this many players are there; 0 waits for <see cref="NetGame.StartGame"/>.</summary>
    public int AutoStartPlayers { get; set; }

    /// <summary>Host: tile generator seed; null picks one.</summary>
    public int? Seed { get; set; }

    /// <summary>Host: end the game after this many placements; 0 plays until the game is over.</summary>
    public int Moves { get; set; }

    /// <summary>Play this instance's turns automatically.</summary>
    public bool Bot { get; set; }

    /// <summary>Test runs only: a fault to inject on purpose (see <see cref="InjectedFault"/>).</summary>
    public InjectedFault Fault { get; set; }

    /// <summary>The placement after which <see cref="Fault"/> happens.</summary>
    public int FaultAt { get; set; }

    /// <summary>Where this computer's groups are kept (one folder per player name in local tests).</summary>
    public string GroupDirectory { get; set; } = string.Empty;

    /// <summary>Host, unattended runs: which group to play with; people choose in the lobby.</summary>
    public GroupChoice Group { get; set; }

    /// <summary>Host, test runs only: the rule for unlocks of a new group game (see <see cref="LaunchOptions.Unlocks"/>).</summary>
    public UnlockTiming Unlocks { get; set; }

    /// <summary>Host, test runs only: how new games are played (see <see cref="LaunchOptions.Settings"/>); in the menu the host chooses.</summary>
    public GameSettings Settings { get; set; } = GameSettings.Classic;

    /// <summary>Host, test runs only: the group is at least this far on the path to its hearts (see <see cref="LaunchOptions.HeartSteps"/>).</summary>
    public int HeartSteps { get; set; }

    /// <summary>Host: plays with this group from the start (chosen on its card in the menu); null leaves it to <see cref="Group"/>.</summary>
    public Guid? GroupId { get; set; }

    /// <summary>
    /// Host of a Steam table: whether a player key is one of the host's Steam friends. With it, only
    /// they and the members of the table's group may sit down (<see cref="OpenTable.Admits"/>); null lets
    /// everyone in (direct games, tests), except a player removed from the group.
    /// </summary>
    public Func<string, bool>? IsHostsFriend { get; set; }

    /// <summary>The player's key in groups (Steam ID); null takes it from the name (local tests).</summary>
    public string? PlayerKey { get; set; }

    /// <summary>Unattended run: write the outcome to this file and close the game. Null for games played by people.</summary>
    public string? ResultPath { get; set; }
}

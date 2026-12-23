using System;
using System.Collections.Generic;
using System.Globalization;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Settings;

namespace Dorfgemeinschaft.Launch;

public enum NetRole
{
    /// <summary>Normal single-player game.</summary>
    None,
    Host,
    Client,
}

/// <summary>Faults an unattended test run can inject on purpose, to check that the game recovers.</summary>
public enum InjectedFault
{
    None,

    /// <summary>Client: report a wrong state after the given placement, as a drifting game would.</summary>
    Desync,

    /// <summary>Leave the game on purpose after the given placement.</summary>
    Leave,

    /// <summary>Host: remove the player on seat 1 from the group after the given placement (sent away from the table).</summary>
    Remove,
}

/// <summary>Which group an unattended host plays with (people choose in the lobby).</summary>
public enum GroupChoice
{
    /// <summary>The group the lobby suggests for the players present, continuing its open game.</summary>
    Auto,

    /// <summary>A new group.</summary>
    New,

    /// <summary>The most recently played group, whoever is present.</summary>
    Latest,

    /// <summary>A group founded with a name just before the lobby, as with the "+" card of the menu.</summary>
    Founded,
}

/// <summary>
/// Options given on the game's command line (<c>-dorf-…</c>). Used for local network games during
/// development, where several instances run from one installation and therefore share one
/// configuration file.
/// </summary>
public sealed class LaunchOptions
{
    public const string Prefix = "-dorf-";

    /// <summary>What Steam passes when the player accepts an invitation while the game is not running.</summary>
    public const string ConnectLobby = "+connect_lobby";
    public const int DefaultPort = 47800;
    public const int MaxNameLength = 16;

    private LaunchOptions()
    {
    }

    public NetRole Role { get; private set; }

    /// <summary>TCP port on the local machine.</summary>
    public int Port { get; private set; } = DefaultPort;

    /// <summary>Host: number of players (including the host) to wait for before the game starts; 1 begins alone (others may join the running game).</summary>
    public int Players { get; private set; } = 2;

    /// <summary>Host: tile generator seed; null lets the host pick one.</summary>
    public int? Seed { get; private set; }

    /// <summary>Play this instance's turns automatically and close the game when the session ends.</summary>
    public bool Bot { get; private set; }

    /// <summary>Host: end the game after this many placements; 0 plays until the game is over.</summary>
    public int Moves { get; private set; }

    /// <summary>Start in multiplayer mode: games with friends over Steam, on a profile of their own.</summary>
    public bool Multiplayer { get; private set; }

    /// <summary>Steam lobby to join right after start (from an accepted invitation); implies <see cref="Multiplayer"/>.</summary>
    public ulong? JoinLobby { get; private set; }

    /// <summary>Test runs only (with <c>-dorf-bot</c>): a fault to inject, see <see cref="FaultAt"/>.</summary>
    public InjectedFault Fault { get; private set; }

    /// <summary>The placement after which <see cref="Fault"/> happens (1 = after the first).</summary>
    public int FaultAt { get; private set; }

    /// <summary>Host: the group to play with (see <see cref="GroupChoice"/>).</summary>
    public GroupChoice Group { get; private set; }

    /// <summary>
    /// Host, test runs only (with <c>-dorf-bot</c>): the rule for unlocks of a new game. The old rule
    /// (<see cref="UnlockTiming.NextGame"/>) checks how games begun before 0.3.0 are continued.
    /// </summary>
    public UnlockTiming Unlocks { get; private set; }

    /// <summary>
    /// Host, test runs only (with <c>-dorf-bot</c>): how a new game is played, in the short form of
    /// <see cref="GameSettings.Parse"/> ("classic", "quick", "hard", "custom" or "custom:" and twelve rule levels).
    /// </summary>
    public GameSettings Settings { get; private set; } = GameSettings.Classic;

    /// <summary>
    /// Host, test runs only (with <c>-dorf-bot</c>): the group is at least this many steps along the path to its hearts,
    /// so that a new group has some to play with.
    /// </summary>
    public int HeartSteps { get; private set; }

    /// <summary>Distinguishes the instances of one machine in file names. Lower-case letters, digits and '-'.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>
    /// Reads the <c>-dorf-…</c> options out of a command line and ignores everything else (the
    /// game's and Unity's own arguments). Any mistake in one of the mod's options is an error:
    /// a half-understood command line must not start a game.
    /// </summary>
    public static bool TryParse(IReadOnlyList<string> args, out LaunchOptions options, out string? error)
    {
        if (args == null)
        {
            throw new ArgumentNullException(nameof(args));
        }

        options = new LaunchOptions();
        error = null;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < args.Count && error == null; i++)
        {
            var key = args[i];
            if (key == null || (key != ConnectLobby && !key.StartsWith(Prefix, StringComparison.Ordinal)))
            {
                continue;
            }

            if (key == "-dorf-multiplayer")
            {
                // Harmless twice: from the Steam launch option and from the shortcut, which both set it.
                seen.Add(key);
                options.Multiplayer = true;
            }
            else if (!seen.Add(key))
            {
                error = key + " is given twice";
            }
            else if (key == "-dorf-bot")
            {
                options.Bot = true;
            }
            else
            {
                var value = i + 1 < args.Count ? args[i + 1] : null;
                error = value == null ? key + " needs a value" : options.Apply(key, value);
                i++;
            }
        }

        error ??= options.Validate(seen);
        if (error != null)
        {
            options = new LaunchOptions();
            return false;
        }

        if (options.Name.Length == 0)
        {
            options.Name = options.Role == NetRole.Host ? "host" : options.Role == NetRole.Client ? "client" : string.Empty;
        }

        return true;
    }

    private string? Apply(string key, string value)
    {
        switch (key)
        {
            case "-dorf-net":
                Role = value == "host" ? NetRole.Host : value == "client" ? NetRole.Client : NetRole.None;
                return Role == NetRole.None ? "-dorf-net must be 'host' or 'client'" : null;
            case ConnectLobby:
                if (!ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var lobby) || lobby == 0)
                {
                    return ConnectLobby + " must be a lobby id";
                }

                JoinLobby = lobby;
                Multiplayer = true;
                return null;
            case "-dorf-port":
                return Number(key, value, 1024, 65535, v => Port = v);
            case "-dorf-players":
                return Number(key, value, 1, 4, v => Players = v);
            case "-dorf-seed":
                // -1 is the game's own marker for "no fixed seed".
                return Number(key, value, int.MinValue, int.MaxValue, v => Seed = v) ?? (Seed == -1 ? "-dorf-seed must not be -1" : null);
            case "-dorf-moves":
                return Number(key, value, 0, 100_000, v => Moves = v);
            case "-dorf-fault":
                return ApplyFault(value);
            case "-dorf-group":
                switch (value)
                {
                    case "auto":
                        Group = GroupChoice.Auto;
                        return null;
                    case "new":
                        Group = GroupChoice.New;
                        return null;
                    case "latest":
                        Group = GroupChoice.Latest;
                        return null;
                    case "founded":
                        Group = GroupChoice.Founded;
                        return null;
                    default:
                        return "-dorf-group must be auto, new, latest or founded";
                }
            case "-dorf-unlocks":
                switch (value)
                {
                    case "at-once":
                        Unlocks = UnlockTiming.AtOnce;
                        return null;
                    case "next-game":
                        Unlocks = UnlockTiming.NextGame;
                        return null;
                    default:
                        return "-dorf-unlocks must be at-once or next-game";
                }
            case "-dorf-mode":
                var settings = GameSettings.Parse(value);
                if (settings == null)
                {
                    return "-dorf-mode must be classic, quick, hard, custom or custom: and 12 levels 1-9; :id=value sets a feature";
                }

                Settings = settings;
                return null;
            case "-dorf-heart-steps":
                return Number(key, value, 0, 100_000, v => HeartSteps = v);
            case "-dorf-name":
                Name = value;
                return IsValidName(value) ? null : "-dorf-name must be 1 to 16 characters of a-z, 0-9 and '-'";
            default:
                return "unknown option " + key;
        }
    }

    /// <summary>Format <c>kind@placement</c>, e.g. <c>desync@6</c>.</summary>
    private string? ApplyFault(string value)
    {
        const string Error = "-dorf-fault must be desync@<n>, leave@<n> or remove@<n> with n from 1 to 10000";
        var parts = value.Split('@');
        if (parts.Length != 2)
        {
            return Error;
        }

        Fault = parts[0] switch
        {
            "desync" => InjectedFault.Desync,
            "leave" => InjectedFault.Leave,
            "remove" => InjectedFault.Remove,
            _ => InjectedFault.None,
        };
        if (Fault == InjectedFault.None
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var placement)
            || placement < 1 || placement > 10_000)
        {
            return Error;
        }

        FaultAt = placement;
        return null;
    }

    private string? Validate(HashSet<string> seen)
    {
        if (Multiplayer)
        {
            // Steam games are set up in the game itself; the remaining options belong to the local test transport.
            seen.Remove("-dorf-multiplayer");
            seen.Remove(ConnectLobby);
            return seen.Count > 0 ? "-dorf-multiplayer and " + ConnectLobby + " cannot be combined with other options" : null;
        }

        if (Role == NetRole.None)
        {
            return seen.Count > 0 ? "options need -dorf-net host|client" : null;
        }

        if (seen.Contains("-dorf-fault") && !Bot)
        {
            return "-dorf-fault is only for unattended runs with -dorf-bot";
        }

        if (seen.Contains("-dorf-unlocks") && !Bot)
        {
            return "-dorf-unlocks is only for unattended runs with -dorf-bot";
        }

        if (seen.Contains("-dorf-mode") && !Bot)
        {
            return "-dorf-mode is only for unattended runs with -dorf-bot";
        }

        if (seen.Contains("-dorf-heart-steps") && !Bot)
        {
            return "-dorf-heart-steps is only for unattended runs with -dorf-bot";
        }

        if (Fault == InjectedFault.Desync && Role != NetRole.Client)
        {
            return "-dorf-fault desync is only valid for a client";
        }

        if (Fault == InjectedFault.Remove && Role != NetRole.Host)
        {
            return "-dorf-fault remove is only valid for the host";
        }

        if (Role == NetRole.Client)
        {
            foreach (var hostOnly in new[] { "-dorf-players", "-dorf-seed", "-dorf-moves", "-dorf-group", "-dorf-unlocks", "-dorf-mode", "-dorf-heart-steps" })
            {
                if (seen.Contains(hostOnly))
                {
                    return hostOnly + " is only valid for the host";
                }
            }
        }

        return null;
    }

    private static string? Number(string key, string value, int min, int max, Action<int> assign)
    {
        if (!int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
            || number < min || number > max)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0} must be a number from {1} to {2}", key, min, max);
        }

        assign(number);
        return null;
    }

    private static bool IsValidName(string value)
    {
        if (value.Length == 0 || value.Length > MaxNameLength)
        {
            return false;
        }

        foreach (var c in value)
        {
            if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-'))
            {
                return false;
            }
        }

        return true;
    }
}

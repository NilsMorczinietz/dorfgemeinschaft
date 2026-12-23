using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Localization;
using Dorfgemeinschaft.Plugin.Net;
using Dorfgemeinschaft.Plugin.Ui;
using Dorfgemeinschaft.Session;
using Steamworks;
using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Steam;

/// <summary>
/// Open groups. A table is a friends-only lobby that names its group in the lobby's data; a member
/// of that group sees "Open at Mara" on their own card of it and sits down with one click, without
/// an invitation. Others are invited through the Steam overlay as before; the host lets in only the
/// group's members and the host's own Steam friends (<see cref="OpenTable.Admits"/>), whoever else
/// got into the lobby is turned away.
/// </summary>
internal sealed partial class SteamLobby
{
    private const uint DorfromantikAppId = 1455840;

    /// <summary>How often the friends' games are looked at while the screen is open.</summary>
    private const float FriendScanSeconds = 5f;

    /// <summary>A table not seen in three scans has closed.</summary>
    private const float OpenTableLifetimeSeconds = 16f;
    private const int MaxFriends = 500;
    private const int MaxLobbiesAsked = 32;

    /// <summary>Friends' tables by the group they play with.</summary>
    private readonly Dictionary<Guid, SeenTable> openTables = new Dictionary<Guid, SeenTable>();

    /// <summary>Lobbies whose data was asked for, with the friend sitting in each.</summary>
    private readonly Dictionary<ulong, ulong> askedLobbies = new Dictionary<ulong, ulong>();
    private Callback<LobbyDataUpdate>? lobbyDataUpdated;
    private float nextFriendScan;

    private string? writtenGroup;
    private string? writtenPlayers;

    /// <summary>The lobby data of a table this game hosts: what members need to find it.</summary>
    private void WriteTableData()
    {
        if (NetGame.Active is not { IsHost: true } net || lobbyId == 0)
        {
            return;
        }

        var matchmaking = SteamNative.Matchmaking();
        var group = net.TableGroup is { } chosen ? OpenTable.GroupValue(chosen.Id) : string.Empty;
        if (group != writtenGroup && SteamNative.SetLobbyData(matchmaking, lobbyId, OpenTable.GroupKey, group))
        {
            writtenGroup = group;
        }

        var players = OpenTable.PlayersValue(Math.Max(1, net.PlayerCount));
        if (players != writtenPlayers && SteamNative.SetLobbyData(matchmaking, lobbyId, OpenTable.PlayersKey, players))
        {
            writtenPlayers = players;
        }
    }

    /// <summary>Asks for the data of every lobby a friend sits in while playing Dorfromantik; the answers arrive in <see cref="OnLobbyData"/>.</summary>
    private void ScanFriends()
    {
        var now = Time.realtimeSinceStartup;
        nextFriendScan = now + FriendScanSeconds;
        foreach (var gone in openTables.Where(t => now - t.Value.SeenAt > OpenTableLifetimeSeconds).Select(t => t.Key).ToList())
        {
            openTables.Remove(gone);
        }

        askedLobbies.Clear();
        if (Groups().Count == 0)
        {
            return;
        }

        var friends = SteamNative.Friends();
        var matchmaking = SteamNative.Matchmaking();
        var count = Math.Min(SteamNative.GetFriendCount(friends, SteamNative.FriendFlagImmediate), MaxFriends);
        for (var i = 0; i < count && askedLobbies.Count < MaxLobbiesAsked; i++)
        {
            var friend = SteamNative.GetFriendByIndex(friends, i, SteamNative.FriendFlagImmediate);
            if (friend == 0 || !SteamNative.GetFriendGamePlayed(friends, friend, out var game)
                || game.AppId != DorfromantikAppId || game.LobbyId == 0 || askedLobbies.ContainsKey(game.LobbyId))
            {
                continue;
            }

            askedLobbies[game.LobbyId] = friend;
            if (!SteamNative.RequestLobbyData(matchmaking, game.LobbyId))
            {
                askedLobbies.Remove(game.LobbyId);
            }
        }
    }

    /// <summary>
    /// A friend's lobby answered. It counts as an open table only if it is a lobby of this mod, the friend in it is
    /// its host, and it names a group; its data is checked like any message. A table of another version shows too: a
    /// click says why nobody can sit down there.
    /// </summary>
    private void OnLobbyData(LobbyDataUpdate update)
    {
        if (update.LobbyId != update.MemberId || !askedLobbies.TryGetValue(update.LobbyId, out var friend))
        {
            return;
        }

        var lobby = update.LobbyId;
        askedLobbies.Remove(lobby);
        foreach (var closed in openTables.Where(t => t.Value.Lobby == lobby).Select(t => t.Key).ToList())
        {
            openTables.Remove(closed);
        }

        var matchmaking = SteamNative.Matchmaking();
        var version = SteamNative.GetLobbyData(matchmaking, lobby, LobbyMarker);
        if (update.Success == 0
            || SteamNative.GetLobbyData(matchmaking, lobby, OpenTable.HostKey) != friend.ToString(CultureInfo.InvariantCulture)
            || !OpenTable.TryRead(
                version,
                SteamNative.GetLobbyData(matchmaking, lobby, OpenTable.GroupKey),
                SteamNative.GetLobbyData(matchmaking, lobby, OpenTable.PlayersKey),
                MaxPlayers,
                out var group,
                out var players))
        {
            return;
        }

        var host = PlayerName.Sanitize(SteamNative.GetFriendPersonaName(SteamNative.Friends(), friend));
        openTables[group] = new SeenTable(lobby, host, SteamTransport.KeyFor(friend), version, players, Time.realtimeSinceStartup);
    }

    /// <summary>The card of a group a friend has a table open for: the line says where, and a click sits down there.</summary>
    private MenuCard? OpenTableCard(Group group, UnityEngine.Texture2D? picture)
    {
        if (TableOf(group) is not { } table)
        {
            return null;
        }

        // Who sits at the table is shown in the lobby; the card only says where it is.
        return new MenuCard(GroupTitle(group), Localizer.F(UiText.OpenAt, table.Host), () => JoinTable(table))
        {
            Picture = picture,
            Announced = true,
        };
    }

    /// <summary>The table a friend has open for the group. Only its host opens one; another member's table for it does not count.</summary>
    private SeenTable? TableOf(Group group) =>
        openTables.TryGetValue(group.Id, out var table) && (group.Host.Length == 0 || group.Host == table.HostKey) ? table : null;

    private void JoinTable(SeenTable table)
    {
        othersGroupShown = null;
        if (table.Version != Plugin.ModVersion)
        {
            Plugin.Log.LogInfo($"Multiplayer: the friend's table has mod version {table.Version}; not joined.");
            ShowJoinProblem(JoinProblem.ModVersion(table.Host, table.Version, Plugin.ModVersion));
            return;
        }

        Plugin.Log.LogInfo("Multiplayer: joining a friend's open table.");
        Join(table.Lobby, table.Host);
    }

    /// <summary>Where the host of a save game is right now, as Steam shows it to their friends.</summary>
    private HostWhereabouts Whereabouts(Group group)
    {
        if (TableOf(group) != null)
        {
            return HostWhereabouts.TableOpen;
        }

        if (!TryGetSteamId(group.Host, out var host))
        {
            return HostWhereabouts.Unknown;
        }

        var friends = SteamNative.Friends();
        return !SteamNative.HasFriend(friends, host, SteamNative.FriendFlagImmediate) ? HostWhereabouts.NotAFriend
            : SteamNative.GetFriendGamePlayed(friends, host, out var game) && game.AppId == DorfromantikAppId ? HostWhereabouts.Playing
            : SteamNative.GetFriendPersonaState(friends, host) == SteamNative.PersonaStateOffline ? HostWhereabouts.Offline
            : HostWhereabouts.NotPlaying;
    }

    /// <summary>For the host session: whether a player key (a Steam ID) is one of this player's friends.</summary>
    private static bool IsFriend(string key) =>
        TryGetSteamId(key, out var id) && SteamNative.HasFriend(SteamNative.Friends(), id, SteamNative.FriendFlagImmediate);

    /// <summary>The Steam ID in a player key; false for a key of another kind.</summary>
    private static bool TryGetSteamId(string key, out ulong id)
    {
        const string Prefix = "steam:";
        id = 0;
        return key.StartsWith(Prefix, StringComparison.Ordinal)
            && ulong.TryParse(key.Substring(Prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out id)
            && id != 0;
    }

    private sealed class SeenTable
    {
        public SeenTable(ulong lobby, string host, string hostKey, string version, int players, float seenAt)
        {
            Lobby = lobby;
            Host = host;
            HostKey = hostKey;
            Version = version;
            Players = players;
            SeenAt = seenAt;
        }

        public ulong Lobby { get; }

        public string Host { get; }

        /// <summary>The host's player key, as save games name their host.</summary>
        public string HostKey { get; }

        /// <summary>The host's version of the mod.</summary>
        public string Version { get; }

        public int Players { get; }

        public float SeenAt { get; }
    }
}

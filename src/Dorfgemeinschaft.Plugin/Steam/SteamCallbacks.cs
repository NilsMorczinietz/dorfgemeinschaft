using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using HarmonyLib;
using Steamworks;

namespace Dorfgemeinschaft.Plugin.Steam;

/// <summary>Result of <c>ISteamMatchmaking::CreateLobby</c> (call result 513).</summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct LobbyCreated
{
    public const int Identity = 513;
    public const int ResultOk = 1;

    public int Result;
    public ulong LobbyId;
}

/// <summary>Sent when the local user has entered a lobby (callback 504); also the call result of <c>JoinLobby</c>.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct LobbyEnter
{
    public const int Identity = 504;

    /// <summary>k_EChatRoomEnterResponseSuccess.</summary>
    public const uint ResponseSuccess = 1;

    public ulong LobbyId;
    public uint ChatPermissions;
    [MarshalAs(UnmanagedType.I1)]
    public bool Locked;
    public uint EnterResponse;
}

/// <summary>Someone entered or left a lobby the local user is in (callback 506).</summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct LobbyChatUpdate
{
    public const int Identity = 506;

    /// <summary>k_EChatMemberStateChangeEntered.</summary>
    public const uint Entered = 0x01;

    public ulong LobbyId;
    public ulong UserChanged;
    public ulong MakingChange;

    /// <summary>Bit flags; anything other than <see cref="Entered"/> means the user is gone (left, disconnected, kicked, banned).</summary>
    public uint StateChange;
}

/// <summary>The data of a lobby changed or arrived after <c>RequestLobbyData</c> (callback 505).</summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct LobbyDataUpdate
{
    public const int Identity = 505;

    public ulong LobbyId;

    /// <summary>The lobby itself when the lobby's data changed, else the member whose data did.</summary>
    public ulong MemberId;

    /// <summary>Zero when the lobby no longer exists.</summary>
    public byte Success;
}

/// <summary>The local user accepted an invitation or chose "join game" in the friends list (callback 333).</summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct GameLobbyJoinRequested
{
    public const int Identity = 333;

    public ulong LobbyId;
    public ulong FriendId;
}

/// <summary>
/// Another user wants to send messages to us (callback 1251). The payload is one
/// SteamNetworkingIdentity; only its type and Steam id are read.
/// </summary>
[StructLayout(LayoutKind.Explicit, Size = SteamNative.IdentitySize)]
internal struct NetworkingSessionRequest
{
    public const int Identity = 1251;

    [FieldOffset(SteamNative.IdentityTypeOffset)]
    public int IdentityType;

    [FieldOffset(SteamNative.IdentitySteamIdOffset)]
    public ulong SteamId;
}

/// <summary>
/// A message session broke down or could not be established (callback 1252). The payload is a
/// SteamNetConnectionInfo_t, which begins with the remote identity; the rest is not read.
/// </summary>
[StructLayout(LayoutKind.Explicit, Size = SteamNative.IdentitySize)]
internal struct NetworkingSessionFailed
{
    public const int Identity = 1252;

    [FieldOffset(SteamNative.IdentityTypeOffset)]
    public int IdentityType;

    [FieldOffset(SteamNative.IdentitySteamIdOffset)]
    public ulong SteamId;
}

/// <summary>
/// Lets the mod use the callback dispatcher of the game's Steamworks.NET for callback types the
/// stripped library does not define. Steam delivers each callback to exactly one reader; the game
/// already pumps them every frame, so the mod registers its handlers there (<c>Callback&lt;T&gt;</c>,
/// <c>CallResult&lt;T&gt;</c>) instead of reading the queue a second time. The only thing missing
/// is the number of each callback type, which the library looks up through an internal attribute.
/// </summary>
[HarmonyPatch]
internal static class SteamCallbackIdentities
{
    private static readonly Dictionary<Type, int> Known = new Dictionary<Type, int>
    {
        { typeof(LobbyCreated), LobbyCreated.Identity },
        { typeof(LobbyEnter), LobbyEnter.Identity },
        { typeof(LobbyChatUpdate), LobbyChatUpdate.Identity },
        { typeof(LobbyDataUpdate), LobbyDataUpdate.Identity },
        { typeof(GameLobbyJoinRequested), GameLobbyJoinRequested.Identity },
        { typeof(NetworkingSessionRequest), NetworkingSessionRequest.Identity },
        { typeof(NetworkingSessionFailed), NetworkingSessionFailed.Identity },
    };

    [HarmonyPrefix]
    [HarmonyPatch(typeof(CallbackIdentities), nameof(CallbackIdentities.GetCallbackIdentity))]
    private static bool BeforeGetCallbackIdentity(Type callbackStruct, ref int __result) =>
        !Known.TryGetValue(callbackStruct, out __result);
}

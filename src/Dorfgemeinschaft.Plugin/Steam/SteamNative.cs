using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Dorfgemeinschaft.Plugin.Steam;

/// <summary>
/// Bindings for the parts of the Steam flat API that the game's stripped Steamworks.NET does not
/// contain (lobbies, friends, networking messages). The native library is the game's own
/// <c>steam_api64.dll</c> (Steamworks SDK 1.53a), which the game has already initialised:
/// nothing here starts or shuts down Steam.
/// </summary>
internal static class SteamNative
{
    private const string Library = "steam_api64";

    /// <summary>k_ELobbyTypePrivate: joinable by invitation only, not listed anywhere.</summary>
    public const int LobbyTypePrivate = 0;

    /// <summary>k_ELobbyTypeFriendsOnly: visible to friends, not in public lobby lists.</summary>
    public const int LobbyTypeFriendsOnly = 1;

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_SteamMatchmaking_v009")]
    public static extern IntPtr Matchmaking();

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamMatchmaking_CreateLobby")]
    public static extern ulong CreateLobby(IntPtr matchmaking, int lobbyType, int maxMembers);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamMatchmaking_LeaveLobby")]
    public static extern void LeaveLobby(IntPtr matchmaking, ulong lobbyId);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamMatchmaking_GetNumLobbyMembers")]
    public static extern int GetNumLobbyMembers(IntPtr matchmaking, ulong lobbyId);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamMatchmaking_GetLobbyOwner")]
    public static extern ulong GetLobbyOwner(IntPtr matchmaking, ulong lobbyId);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamMatchmaking_SetLobbyData")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SetLobbyData(IntPtr matchmaking, ulong lobbyId, byte[] key, byte[] value);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamMatchmaking_GetLobbyData")]
    private static extern IntPtr GetLobbyData(IntPtr matchmaking, ulong lobbyId, byte[] key);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamMatchmaking_JoinLobby")]
    public static extern ulong JoinLobby(IntPtr matchmaking, ulong lobbyId);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamMatchmaking_GetLobbyMemberByIndex")]
    public static extern ulong GetLobbyMemberByIndex(IntPtr matchmaking, ulong lobbyId, int index);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamMatchmaking_SetLobbyJoinable")]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool SetLobbyJoinable(IntPtr matchmaking, ulong lobbyId, [MarshalAs(UnmanagedType.I1)] bool joinable);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_SteamFriends_v017")]
    public static extern IntPtr Friends();

    /// <summary>Opens the Steam overlay with the dialog for inviting friends to a lobby.</summary>
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamFriends_ActivateGameOverlayInviteDialog")]
    public static extern void ActivateGameOverlayInviteDialog(IntPtr friends, ulong lobbyId);

    /// <summary>k_EActivateGameOverlayToWebPageMode_Default: the overlay's browser, the player closes it like the overlay.</summary>
    public const int WebPageModeDefault = 0;

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamFriends_ActivateGameOverlayToWebPage")]
    private static extern void ActivateGameOverlayToWebPageRaw(IntPtr friends, byte[] url, int mode);

    /// <summary>Opens a web page in the Steam overlay's browser.</summary>
    public static void ActivateGameOverlayToWebPage(IntPtr friends, string url) =>
        ActivateGameOverlayToWebPageRaw(friends, ToUtf8(url), WebPageModeDefault);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamFriends_GetPersonaName")]
    private static extern IntPtr GetPersonaNameRaw(IntPtr friends);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamFriends_GetFriendPersonaName")]
    private static extern IntPtr GetFriendPersonaNameRaw(IntPtr friends, ulong steamId);

    public static string GetPersonaName(IntPtr friends) => FromUtf8(GetPersonaNameRaw(friends));

    /// <summary>k_EFriendFlagImmediate: the player's actual friends (no requests, no blocked users).</summary>
    public const int FriendFlagImmediate = 0x04;

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamFriends_GetFriendCount")]
    public static extern int GetFriendCount(IntPtr friends, int friendFlags);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamFriends_GetFriendByIndex")]
    public static extern ulong GetFriendByIndex(IntPtr friends, int index, int friendFlags);

    /// <summary>Whether a user is one of the player's friends (with <see cref="FriendFlagImmediate"/>: a real friend).</summary>
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamFriends_HasFriend")]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool HasFriend(IntPtr friends, ulong steamId, int friendFlags);

    /// <summary>k_EPersonaStateOffline; also what a friend looks like who chose to be invisible.</summary>
    public const int PersonaStateOffline = 0;

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamFriends_GetFriendPersonaState")]
    public static extern int GetFriendPersonaState(IntPtr friends, ulong steamId);

    /// <summary>Which game a friend plays and in which lobby; false when they play nothing.</summary>
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamFriends_GetFriendGamePlayed")]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool GetFriendGamePlayed(IntPtr friends, ulong steamId, out FriendGameInfo info);

    /// <summary>Asks for the data of a lobby the player is not in; the answer comes as <see cref="LobbyDataUpdate"/>.</summary>
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamMatchmaking_RequestLobbyData")]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool RequestLobbyData(IntPtr matchmaking, ulong lobbyId);

    public static string GetFriendPersonaName(IntPtr friends, ulong steamId) => FromUtf8(GetFriendPersonaNameRaw(friends, steamId));

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_SteamUtils_v010")]
    public static extern IntPtr Utils();

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamUtils_IsOverlayEnabled")]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool IsOverlayEnabled(IntPtr utils);

    // --- ISteamNetworkingMessages: reliable messages between Steam users, relayed by Steam (direct routes are switched
    // off in SteamLobby.ConnectToSteam, so no IP addresses are exchanged) ---

    /// <summary>Size of SteamNetworkingIdentity (packed, 4 + 4 + 128 bytes).</summary>
    public const int IdentitySize = 136;

    /// <summary>k_ESteamNetworkingIdentityType_SteamID.</summary>
    public const int IdentityTypeSteamId = 16;

    /// <summary>k_nSteamNetworkingSend_Reliable | k_nSteamNetworkingSend_AutoRestartBrokenSession.</summary>
    public const int SendReliable = 8 | 32;

    public const int ResultOk = 1;

    // Offsets inside SteamNetworkingMessage_t (SDK 1.53, 64-bit): data pointer, size, then the sender's identity.
    public const int MessageDataOffset = 0;
    public const int MessageSizeOffset = 8;
    public const int MessageIdentityOffset = 16;

    // Offsets inside SteamNetworkingIdentity.
    public const int IdentityTypeOffset = 0;
    public const int IdentitySteamIdOffset = 8;

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_SteamNetworkingMessages_SteamAPI_v002")]
    public static extern IntPtr NetworkingMessages();

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_SteamNetworkingUtils_SteamAPI_v004")]
    public static extern IntPtr NetworkingUtils();

    /// <summary>Starts connecting to Steam's relay network ahead of the first message, which otherwise waits for it.</summary>
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamNetworkingUtils_InitRelayNetworkAccess")]
    public static extern void InitRelayNetworkAccess(IntPtr networkingUtils);

    /// <summary>k_ESteamNetworkingConfig_P2P_Transport_ICE_Enable: whether peers may connect directly (ICE/STUN), which shows each their IP address.</summary>
    public const int ConfigP2PTransportIceEnable = 104;

    /// <summary>k_nSteamNetworkingConfig_P2P_Transport_ICE_Enable_Disable: only Steam's relays (SDR), no direct route.</summary>
    public const int IceDisable = 0;

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamNetworkingUtils_SetGlobalConfigValueInt32")]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool SetGlobalConfigValueInt32(IntPtr networkingUtils, int configValue, int value);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_SteamNetworkingIdentity_Clear")]
    public static extern void IdentityClear(IntPtr identity);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_SteamNetworkingIdentity_SetSteamID64")]
    public static extern void IdentitySetSteamId(IntPtr identity, ulong steamId);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamNetworkingMessages_SendMessageToUser")]
    public static extern int SendMessageToUser(IntPtr messages, IntPtr identity, byte[] data, uint size, int sendFlags, int channel);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamNetworkingMessages_ReceiveMessagesOnChannel")]
    public static extern int ReceiveMessagesOnChannel(IntPtr messages, int channel, [Out] IntPtr[] received, int maxMessages);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamNetworkingMessages_AcceptSessionWithUser")]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool AcceptSessionWithUser(IntPtr messages, IntPtr identity);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_ISteamNetworkingMessages_CloseSessionWithUser")]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool CloseSessionWithUser(IntPtr messages, IntPtr identity);

    /// <summary>Every received message must be handed back to Steam.</summary>
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SteamAPI_SteamNetworkingMessage_t_Release")]
    public static extern void ReleaseMessage(IntPtr message);

    public static bool SetLobbyData(IntPtr matchmaking, ulong lobbyId, string key, string value) =>
        SetLobbyData(matchmaking, lobbyId, ToUtf8(key), ToUtf8(value));

    public static string GetLobbyData(IntPtr matchmaking, ulong lobbyId, string key) =>
        FromUtf8(GetLobbyData(matchmaking, lobbyId, ToUtf8(key)));

    /// <summary>Steam strings are null-terminated UTF-8.</summary>
    private static byte[] ToUtf8(string text)
    {
        var bytes = new byte[Encoding.UTF8.GetByteCount(text) + 1];
        Encoding.UTF8.GetBytes(text, 0, text.Length, bytes, 0);
        return bytes;
    }

    private static string FromUtf8(IntPtr pointer)
    {
        if (pointer == IntPtr.Zero)
        {
            return string.Empty;
        }

        var length = 0;
        while (Marshal.ReadByte(pointer, length) != 0)
        {
            length++;
        }

        var bytes = new byte[length];
        Marshal.Copy(pointer, bytes, 0, length);
        return Encoding.UTF8.GetString(bytes);
    }
}

/// <summary>FriendGameInfo_t: the game a friend plays and its lobby (zero for none).</summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct FriendGameInfo
{
    /// <summary>For a Steam app: its app id in the low 24 bits.</summary>
    public ulong GameId;
    public uint GameIp;
    public ushort GamePort;
    public ushort QueryPort;
    public ulong LobbyId;

    public uint AppId => (uint)(GameId & 0xFFFFFF);
}

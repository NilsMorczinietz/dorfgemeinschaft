using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.InteropServices;
using Steamworks;
using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Steam;

/// <summary>
/// Development check for the Steam integration: creates a private lobby through the mod's own
/// bindings, receives the result and a callback through the game's dispatcher, reads and writes
/// lobby data, sends itself a message through Steam's networking, leaves the lobby again and
/// reports. Proves that the mod's bindings and the game's own use of Steam work side by side.
/// </summary>
[SuppressMessage("Design", "CA1001", Justification = "Unity component; handlers are disposed in Finish.")]
internal sealed class SteamProbe : MonoBehaviour
{
    private const float TimeoutSeconds = 40f;
    private const float ObserveGameSeconds = 8f;
    private const int MaxMembers = 4;
    private const int ProbeChannel = SteamTransport.Channel + 1;
    private const float MessageTimeoutSeconds = 15f;

    private readonly List<string> report = new List<string>();
    private string resultPath = string.Empty;
    private bool quitWhenDone;
    private CallResult<LobbyCreated>? created;
    private Callback<LobbyEnter>? entered;
    private Callback<NetworkingSessionRequest>? sessionRequested;
    private LobbyCreated? createdResult;
    private bool createFailed;
    private ulong enteredLobbyId;

    public static string ResultFileName => "steam-probe-result.txt";

    public static SteamProbe Launch(string resultPath, bool quitWhenDone)
    {
        var host = new GameObject(Plugin.Name + ".SteamProbe") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(host);
        var probe = host.AddComponent<SteamProbe>();
        probe.resultPath = resultPath;
        probe.quitWhenDone = quitWhenDone;
        return probe;
    }

    private IEnumerator Start()
    {
        var deadline = Time.realtimeSinceStartup + TimeoutSeconds;
        while (!SteamManager.Initialized)
        {
            if (Time.realtimeSinceStartup > deadline)
            {
                Finish(false, "the game did not initialise Steam");
                yield break;
            }

            yield return null;
        }

        var self = SteamUser.GetSteamID().m_SteamID;
        var matchmaking = SteamNative.Matchmaking();
        if (matchmaking == System.IntPtr.Zero)
        {
            Finish(false, "ISteamMatchmaking interface not available");
            yield break;
        }

        entered = Callback<LobbyEnter>.Create(message => enteredLobbyId = message.LobbyId);
        created = new CallResult<LobbyCreated>((message, ioFailure) =>
        {
            createdResult = message;
            createFailed = ioFailure;
        });
        created.Set(new SteamAPICall_t(SteamNative.CreateLobby(matchmaking, SteamNative.LobbyTypePrivate, MaxMembers)));

        deadline = Time.realtimeSinceStartup + TimeoutSeconds;
        while (createdResult == null && Time.realtimeSinceStartup < deadline)
        {
            yield return null;
        }

        if (createdResult == null || createFailed || createdResult.Value.Result != LobbyCreated.ResultOk)
        {
            Finish(false, createdResult == null
                ? "no call result arrived through the game's dispatcher"
                : $"lobby creation failed (EResult {createdResult.Value.Result}, IO failure {createFailed})");
            yield break;
        }

        var lobby = createdResult.Value.LobbyId;
        report.Add("call result LobbyCreated received: yes");

        // The LobbyEnter callback follows the call result; give it a moment.
        deadline = Time.realtimeSinceStartup + 5f;
        while (enteredLobbyId == 0 && Time.realtimeSinceStartup < deadline)
        {
            yield return null;
        }

        var dataWritten = SteamNative.SetLobbyData(matchmaking, lobby, "mod", Plugin.Name + " ä✓");
        var dataRead = SteamNative.GetLobbyData(matchmaking, lobby, "mod");
        var members = SteamNative.GetNumLobbyMembers(matchmaking, lobby);
        var owner = SteamNative.GetLobbyOwner(matchmaking, lobby);

        report.Add($"callback LobbyEnter received: {(enteredLobbyId == lobby ? "yes" : "NO")}");
        report.Add($"lobby data round trip (UTF-8): {(dataWritten && dataRead == Plugin.Name + " ä✓" ? "yes" : "NO")}");
        report.Add($"members: {members}, owner is local user: {(owner == self ? "yes" : "NO")}");

        var friends = SteamNative.Friends();
        var firstMember = SteamNative.GetLobbyMemberByIndex(matchmaking, lobby, 0);
        var nameRead = friends != System.IntPtr.Zero && SteamNative.GetPersonaName(friends).Length > 0;
        var closed = SteamNative.SetLobbyJoinable(matchmaking, lobby, joinable: false);
        report.Add($"member list names the local user: {(firstMember == self ? "yes" : "NO")}");
        report.Add($"own profile name readable: {(nameRead ? "yes" : "NO")}");
        report.Add($"lobby closed for new members: {(closed ? "yes" : "NO")}");
        report.Add($"Steam overlay enabled (needed for invitations): {(SteamNative.IsOverlayEnabled(SteamNative.Utils()) ? "yes" : "no")}");

        // A message to ourselves goes through the same calls and structures as one to a friend.
        var messages = SteamNative.NetworkingMessages();
        var selfMessage = "not attempted";
        var messageBroken = false;
        if (messages != System.IntPtr.Zero)
        {
            var identity = Marshal.AllocHGlobal(SteamNative.IdentitySize);
            SteamNative.IdentityClear(identity);
            SteamNative.IdentitySetSteamId(identity, self);
            sessionRequested = Callback<NetworkingSessionRequest>.Create(request =>
            {
                if (request.IdentityType == SteamNative.IdentityTypeSteamId && request.SteamId == self)
                {
                    SteamNative.AcceptSessionWithUser(messages, identity);
                }
            });

            var payload = new byte[] { 0xD0, 0x2F, 1, 2, 3 };
            var sendResult = SteamNative.SendMessageToUser(messages, identity, payload, (uint)payload.Length, SteamNative.SendReliable, ProbeChannel);
            var received = new System.IntPtr[4];
            selfMessage = $"not received (send result {sendResult}); Steam may not deliver messages to oneself";
            deadline = Time.realtimeSinceStartup + MessageTimeoutSeconds;
            while (sendResult == SteamNative.ResultOk && Time.realtimeSinceStartup < deadline)
            {
                if (SteamNative.ReceiveMessagesOnChannel(messages, ProbeChannel, received, received.Length) > 0)
                {
                    var message = received[0];
                    var size = Marshal.ReadInt32(message, SteamNative.MessageSizeOffset);
                    var data = Marshal.ReadIntPtr(message, SteamNative.MessageDataOffset);
                    var senderType = Marshal.ReadInt32(message, SteamNative.MessageIdentityOffset + SteamNative.IdentityTypeOffset);
                    var sender = unchecked((ulong)Marshal.ReadInt64(message, SteamNative.MessageIdentityOffset + SteamNative.IdentitySteamIdOffset));
                    var intact = size == payload.Length && data != System.IntPtr.Zero
                        && senderType == SteamNative.IdentityTypeSteamId && sender == self;
                    for (var i = 0; intact && i < payload.Length; i++)
                    {
                        intact = Marshal.ReadByte(data, i) == payload[i];
                    }

                    SteamNative.ReleaseMessage(message);
                    messageBroken = !intact;
                    selfMessage = intact ? "received, content and sender intact" : "RECEIVED BUT DIFFERENT (structure layout wrong?)";
                    break;
                }

                yield return null;
            }

            SteamNative.CloseSessionWithUser(messages, identity);
            Marshal.FreeHGlobal(identity);
        }

        report.Add("networking message to self: " + selfMessage);

        // Keep the lobby open briefly while the game keeps using Steam, then leave.
        yield return new WaitForSeconds(ObserveGameSeconds);
        SteamNative.LeaveLobby(matchmaking, lobby);
        report.Add("lobby left");

        var ok = enteredLobbyId == lobby && dataWritten && dataRead == Plugin.Name + " ä✓" && members == 1 && owner == self
            && firstMember == self && nameRead && closed && messages != System.IntPtr.Zero && !messageBroken;
        Finish(ok, ok ? "lobby created, used and left" : "see details");
    }

    private void Finish(bool success, string message)
    {
        entered?.Dispose();
        sessionRequested?.Dispose();
        created?.Dispose();

        var lines = new List<string> { success ? "OK" : "FAILED", "message: " + message };
        lines.AddRange(report);
        File.WriteAllLines(resultPath, lines);

        if (success)
        {
            Plugin.Log.LogInfo("Steam probe OK: " + string.Join("; ", report));
        }
        else
        {
            Plugin.Log.LogError("Steam probe FAILED: " + message + "; " + string.Join("; ", report));
        }

        if (quitWhenDone)
        {
            Application.Quit();
        }
    }
}

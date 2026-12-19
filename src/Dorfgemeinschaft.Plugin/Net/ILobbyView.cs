using System.Collections.Generic;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Session;

namespace Dorfgemeinschaft.Plugin.Net;

/// <summary>
/// What the multiplayer screen reads from a network game and the actions its buttons call.
/// <see cref="NetGame"/> is the real one; the menu gallery (a development tool) shows the screen with
/// made-up tables instead.
/// </summary>
internal interface ILobbyView
{
    IReadOnlyList<PlayerSeat> Seats { get; }

    int LocalPlayer { get; }

    int CurrentPlayer { get; }

    bool IsHost { get; }

    bool InLobby { get; }

    bool IsPlaying { get; }

    int PlayerCount { get; }

    bool CanStartGame { get; }

    bool HasFreeSeat { get; }

    GroupPlan? LobbyPlan { get; }

    Group? LobbyGroup { get; }

    bool WaitingForGroups { get; }

    IReadOnlyList<string> Newcomers { get; }

    (int Done, int Total)? Restoring { get; }

    int RestoreSkipped { get; }

    /// <summary>Every reward and challenge of the game in its new-player state (the "of 85" in the group line).</summary>
    GroupProgress Everything { get; }

    void Leave();

    void ChangeGroup();

    void StartNewGameInstead();

    void StartGame();
}

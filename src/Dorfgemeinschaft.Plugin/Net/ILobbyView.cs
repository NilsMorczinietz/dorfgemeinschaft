using System.Collections.Generic;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Session;
using Dorfgemeinschaft.Settings;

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

    /// <summary>How the next game is played, as everyone at the table sees it.</summary>
    GameSettings LobbySettings { get; }

    /// <summary>Host in the lobby: the settings may be changed (not for a game that is continued).</summary>
    bool CanChooseSettings { get; }

    /// <summary>Host: the custom rules chosen last, given back when the custom mode is chosen again.</summary>
    GameSettings? RememberedRules { get; }

    /// <summary>Host: a new game is set up although the group has an open one (dropped only when the new one starts).</summary>
    bool OpenGameSetAside { get; }

    void Leave();

    void ChangeGroup();

    void ChooseSettings(GameSettings settings);

    void PlanNewGame();

    void KeepOpenGame();

    void StartGame();
}

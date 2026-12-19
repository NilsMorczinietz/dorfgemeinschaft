using Dorfgemeinschaft.Net;

namespace Dorfgemeinschaft.Session;

/// <summary>One participant of a game as shown to the players.</summary>
public readonly struct PlayerSeat
{
    public PlayerSeat(int index, string name, SeatStatus status)
    {
        Index = index;
        Name = name;
        Status = status;
    }

    /// <summary>Position in the turn order, starting at 0 (the host).</summary>
    public int Index { get; }

    public string Name { get; }

    public SeatStatus Status { get; }

    /// <summary>False once the player has left; the seat is skipped until somebody takes it again.</summary>
    public bool Present => Status != SeatStatus.Left;
}

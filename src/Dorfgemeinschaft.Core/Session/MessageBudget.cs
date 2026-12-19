using System;

namespace Dorfgemeinschaft.Session;

/// <summary>
/// Limits how many packets one peer may send: a burst of <see cref="Burst"/>, refilled at
/// <see cref="PerSecond"/>. Honest players send a handful per turn; a peer that exceeds this is
/// flooding and gets disconnected before it can slow the game down.
/// </summary>
public sealed class MessageBudget
{
    public const int Burst = 64;
    public const int PerSecond = 32;

    private double tokens = Burst;
    private long refilledAt;

    public MessageBudget(long now) => refilledAt = now;

    /// <summary>Takes one packet's worth; false when the peer has used up its budget.</summary>
    public bool TrySpend(long now)
    {
        if (now > refilledAt)
        {
            tokens = Math.Min(Burst, tokens + ((now - refilledAt) * PerSecond / 1000.0));
            refilledAt = now;
        }

        if (tokens < 1)
        {
            return false;
        }

        tokens--;
        return true;
    }
}

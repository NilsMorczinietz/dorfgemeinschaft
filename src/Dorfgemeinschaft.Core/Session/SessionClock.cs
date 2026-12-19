using System;
using System.Diagnostics;

namespace Dorfgemeinschaft.Session;

/// <summary>Time for the sessions' timeouts and limits: milliseconds that only ever go forward.</summary>
public static class SessionClock
{
    private static readonly Stopwatch Uptime = Stopwatch.StartNew();

    /// <summary>The real clock; tests pass their own.</summary>
    public static Func<long> Default { get; } = () => Uptime.ElapsedMilliseconds;
}

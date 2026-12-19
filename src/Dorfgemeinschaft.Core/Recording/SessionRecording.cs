using System.Collections.Generic;
using System.Globalization;

namespace Dorfgemeinschaft.Recording;

/// <summary>A parsed <c>.dfrec</c> file.</summary>
public sealed class SessionRecording
{
    /// <summary>Upper bound for placements in one file; protects against absurd or hostile input.</summary>
    public const int MaxPlacements = 100_000;

    private SessionRecording(SessionInfo session, IReadOnlyList<PlacementRecord> placements, int otherEventCount)
    {
        Session = session;
        Placements = placements;
        OtherEventCount = otherEventCount;
    }

    public SessionInfo Session { get; }

    /// <summary>All placements in order, including those made by the game itself.</summary>
    public IReadOnlyList<PlacementRecord> Placements { get; }

    /// <summary>Number of discard, destroy and undo events. A replay only supports files where this is 0.</summary>
    public int OtherEventCount { get; }

    /// <summary>Parses the lines of a recording. Returns null and an error text for anything malformed; never throws.</summary>
    public static SessionRecording? Parse(IEnumerable<string?>? lines, out string? error)
    {
        error = null;
        if (lines is null)
        {
            error = "no input";
            return null;
        }

        SessionInfo? session = null;
        var placements = new List<PlacementRecord>();
        var otherEvents = 0;
        var lineNumber = 0;

        foreach (var raw in lines)
        {
            lineNumber++;
            var line = raw?.TrimEnd('\r');
            if (lineNumber == 1)
            {
                if (line != RecordingFormat.Header)
                {
                    error = "line 1: not a recording of format version " + RecordingFormat.Version.ToString(CultureInfo.InvariantCulture);
                    return null;
                }

                continue;
            }

            if (string.IsNullOrEmpty(line))
            {
                continue;
            }

            switch (line![0])
            {
                case 'S':
                    if (session != null || !RecordingFormat.TryParseSession(line, out session))
                    {
                        error = Malformed(lineNumber, "session line");
                        return null;
                    }

                    break;
                case 'P':
                    if (session == null || !RecordingFormat.TryParsePlacement(line, out var placement)
                        || placement.Index != placements.Count || placements.Count >= MaxPlacements)
                    {
                        error = Malformed(lineNumber, "placement");
                        return null;
                    }

                    placements.Add(placement);
                    break;
                case 'D':
                case 'X':
                case 'U':
                    otherEvents++;
                    break;
                default:
                    error = Malformed(lineNumber, "event type");
                    return null;
            }
        }

        if (session == null)
        {
            error = "no session line";
            return null;
        }

        return new SessionRecording(session, placements, otherEvents);
    }

    private static string Malformed(int lineNumber, string what) =>
        "line " + lineNumber.ToString(CultureInfo.InvariantCulture) + ": invalid or unexpected " + what;
}

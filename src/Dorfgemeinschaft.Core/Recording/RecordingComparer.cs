using System;
using System.Globalization;

namespace Dorfgemeinschaft.Recording;

/// <summary>Compares two recordings of what should be the same game.</summary>
public static class RecordingComparer
{
    /// <summary>
    /// Returns null when both recordings describe the same game (same mode, generator seed and step,
    /// and identical placements including all control values), otherwise a description of the first difference.
    /// </summary>
    public static string? FirstDifference(SessionRecording expected, SessionRecording actual)
    {
        if (expected is null)
        {
            throw new ArgumentNullException(nameof(expected));
        }

        if (actual is null)
        {
            throw new ArgumentNullException(nameof(actual));
        }

        if (expected.Session.GameMode != actual.Session.GameMode)
        {
            return "game mode: expected " + expected.Session.GameMode + ", got " + actual.Session.GameMode;
        }

        if (expected.Session.GeneratorSeed != actual.Session.GeneratorSeed
            || expected.Session.GeneratorStep != actual.Session.GeneratorStep)
        {
            return "generator: expected seed " + Int(expected.Session.GeneratorSeed) + " step " + Int(expected.Session.GeneratorStep)
                + ", got seed " + Int(actual.Session.GeneratorSeed) + " step " + Int(actual.Session.GeneratorStep);
        }

        var common = Math.Min(expected.Placements.Count, actual.Placements.Count);
        for (var i = 0; i < common; i++)
        {
            if (expected.Placements[i] != actual.Placements[i])
            {
                return "placement " + Int(i) + ": expected '" + RecordingFormat.FormatPlacement(expected.Placements[i])
                    + "', got '" + RecordingFormat.FormatPlacement(actual.Placements[i]) + "'";
            }
        }

        if (expected.Placements.Count != actual.Placements.Count)
        {
            return "placement count: expected " + Int(expected.Placements.Count) + ", got " + Int(actual.Placements.Count);
        }

        return null;
    }

    private static string Int(int value) => value.ToString(CultureInfo.InvariantCulture);
}

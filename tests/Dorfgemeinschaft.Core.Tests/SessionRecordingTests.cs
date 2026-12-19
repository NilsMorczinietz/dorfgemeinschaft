using System.Linq;
using Dorfgemeinschaft.Recording;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

public class SessionRecordingTests
{
    private static readonly string[] Valid =
    {
        "DFREC 3",
        "S Classic 17 -5 1.2.3.3 0.1.0",
        "P 0 0 0 0 0 0 0 0 50 3 0",
        "P 1 1 0 2 12 0 1 10 49 4 -8",
        "P 2 1 -1 5 -7 1 1 30 48 5 99",
    };

    private static readonly string[] OtherEvents = { "", "D 5", "X 1 0", "U 1 0" };
    private static readonly string[] HeaderOnly = { "DFREC 3" };

    [Fact]
    public void ValidFileIsParsed()
    {
        var recording = SessionRecording.Parse(Valid, out var error);

        Assert.Null(error);
        Assert.NotNull(recording);
        Assert.Equal("Classic", recording!.Session.GameMode);
        Assert.Equal(17, recording.Session.GeneratorSeed);
        Assert.Equal(-5, recording.Session.GeneratorStep);
        Assert.Equal(3, recording.Placements.Count);
        Assert.Equal(0, recording.OtherEventCount);
        Assert.True(recording.Placements[2].IsQuestTile);
    }

    [Fact]
    public void WindowsLineEndingsBlankLinesAndOtherEventsAreAccepted()
    {
        var lines = Valid.Select(l => l + "\r").Concat(OtherEvents);

        var recording = SessionRecording.Parse(lines, out var error);

        Assert.Null(error);
        Assert.Equal(3, recording!.Placements.Count);
        Assert.Equal(3, recording.OtherEventCount);
    }

    [Theory]
    [InlineData(0, "DFREC 1")]                              // older version
    [InlineData(0, "DFREC 2")]                              // older version (no challenge levels)
    [InlineData(0, "DFREC 4")]                              // unknown version
    [InlineData(1, "S Classic 17 -5 1.2.3.3")]              // session line too short
    [InlineData(1, "P 0 0 0 0 0 0 0 0 50 3 0")]             // placement before session
    [InlineData(2, "S Classic 17 -5 1.2.3.3 0.1.0")]        // second session line
    [InlineData(2, "P 5 0 0 0 0 0 0 0 50 3 0")]             // index out of sequence
    [InlineData(3, "P 1 1 0 9 12 0 1 10 49 4 0")]           // malformed placement
    [InlineData(3, "Z 1 2 3")]                              // unknown event
    public void MalformedFileIsRejectedWithLineNumber(int index, string replacement)
    {
        var lines = Valid.ToArray();
        lines[index] = replacement;

        var recording = SessionRecording.Parse(lines, out var error);

        Assert.Null(recording);
        Assert.Contains("line " + (index + 1), error);
    }

    [Fact]
    public void MissingInputAndMissingSessionAreRejected()
    {
        Assert.Null(SessionRecording.Parse(null, out var noInput));
        Assert.NotNull(noInput);
        Assert.Null(SessionRecording.Parse(HeaderOnly, out var noSession));
        Assert.Equal("no session line", noSession);
    }

    [Fact]
    public void IdenticalRecordingsHaveNoDifference()
    {
        var a = SessionRecording.Parse(Valid, out _)!;
        var b = SessionRecording.Parse(Valid, out _)!;

        Assert.Null(RecordingComparer.FirstDifference(a, b));
    }

    [Theory]
    [InlineData(1, "S Quick 17 -5 1.2.3.3 0.1.0", "game mode")]
    [InlineData(1, "S Classic 18 -5 1.2.3.3 0.1.0", "generator")]
    [InlineData(3, "P 1 1 0 2 12 0 1 11 49 4 -8", "placement 1")]   // score differs
    [InlineData(4, "P 2 1 -1 5 -8 1 1 30 48 5 99", "placement 2")]  // tile seed differs
    [InlineData(4, "P 2 1 -1 5 -7 1 1 30 48 5 98", "placement 2")]  // quest state differs
    public void DifferenceIsReported(int index, string replacement, string expectedText)
    {
        var lines = Valid.ToArray();
        lines[index] = replacement;
        var expected = SessionRecording.Parse(Valid, out _)!;
        var actual = SessionRecording.Parse(lines, out _)!;

        Assert.Contains(expectedText, RecordingComparer.FirstDifference(expected, actual));
    }

    [Fact]
    public void GameAndModVersionDoNotCountAsDifference()
    {
        var lines = Valid.ToArray();
        lines[1] = "S Classic 17 -5 9.9 9.9";

        Assert.Null(RecordingComparer.FirstDifference(SessionRecording.Parse(Valid, out _)!, SessionRecording.Parse(lines, out _)!));
    }

    [Fact]
    public void ShorterRecordingIsReported()
    {
        var expected = SessionRecording.Parse(Valid, out _)!;
        var actual = SessionRecording.Parse(Valid.Take(4), out _)!;

        Assert.Contains("placement count", RecordingComparer.FirstDifference(expected, actual));
    }
}

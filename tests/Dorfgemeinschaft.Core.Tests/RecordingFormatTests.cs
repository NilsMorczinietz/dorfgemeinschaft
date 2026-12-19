using Dorfgemeinschaft.Recording;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

public class RecordingFormatTests
{
    [Fact]
    public void PlacementSurvivesRoundTrip()
    {
        var record = new PlacementRecord(
            index: 42, q: -3, r: 7, rotation: 5, tileSeed: -123456789,
            isQuestTile: true, placedByPlayer: true, score: 1230, stackHeight: 38, generatedTiles: 91, questState: -5);

        var line = RecordingFormat.FormatPlacement(record);

        Assert.Equal("P 42 -3 7 5 -123456789 1 1 1230 38 91 -5", line);
        Assert.True(RecordingFormat.TryParsePlacement(line, out var parsed));
        Assert.Equal(record, parsed);
    }

    [Fact]
    public void ExtremeValuesSurviveRoundTrip()
    {
        var record = new PlacementRecord(int.MaxValue, int.MinValue, int.MaxValue, 0, int.MinValue, false, false, int.MinValue, 0, 0, int.MinValue);

        Assert.True(RecordingFormat.TryParsePlacement(RecordingFormat.FormatPlacement(record), out var parsed));
        Assert.Equal(record, parsed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("DFREC 3")]
    [InlineData("X 1 2")]
    [InlineData("P 1 2 3")]                                 // too few fields
    [InlineData("P 0 0 0 0 0 0 1 0 0 0")]                   // version 1 line (no quest checksum)
    [InlineData("P 0 0 0 0 0 0 1 0 0 0 0 0")]               // too many fields
    [InlineData("P 0 0 0 6 0 0 1 0 0 0 0")]                 // rotation out of range
    [InlineData("P 0 0 0 -1 0 0 1 0 0 0 0")]                // negative rotation
    [InlineData("P -1 0 0 0 0 0 1 0 0 0 0")]                // negative index
    [InlineData("P 0 0 0 0 0 2 1 0 0 0 0")]                 // flag not 0/1
    [InlineData("P 0 0 0 0 0 0 1 0 -1 0 0")]                // negative stack height
    [InlineData("P 0 0 0 0 99999999999 0 1 0 0 0 0")]       // overflow
    [InlineData("P 0 0 0 0 1.5 0 1 0 0 0 0")]               // not an integer
    [InlineData("P 0 0 0 0 0 0 1 0 0 0 x")]                 // quest checksum not a number
    [InlineData("P 0  0 0 0 0 0 1 0 0 0")]                  // double space
    public void MalformedPlacementIsRejected(string? line) =>
        Assert.False(RecordingFormat.TryParsePlacement(line, out _));

    [Fact]
    public void SessionLineKeepsFreeTextInOneField()
    {
        var line = RecordingFormat.FormatSession("Classic Mode\n", 17, -5, "1.2.3.3", "");

        Assert.Equal("S Classic_Mode_ 17 -5 1.2.3.3 -", line);
    }

    [Fact]
    public void OtherEventsAreFormatted()
    {
        Assert.Equal("DFREC 3", RecordingFormat.Header);
        Assert.Equal("D -8", RecordingFormat.FormatDiscard(-8));
        Assert.Equal("X 1 -2", RecordingFormat.FormatDestroy(1, -2));
        Assert.Equal("U 3 4", RecordingFormat.FormatUndo(3, 4));
    }
}

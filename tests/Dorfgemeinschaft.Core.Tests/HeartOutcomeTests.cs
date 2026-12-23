using Dorfgemeinschaft.Localization;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

public sealed class HeartOutcomeTests
{
    [Fact]
    public void HeartsAreAddedAtTheEnd()
    {
        var outcome = GameOutcome.GameOver(120, 8840, heartPoints: 220);

        Assert.Equal("120 Plättchen gelegt, gemeinsam 9060 Punkte (8840 + 220 durch Herzen).", outcome.Headline(UiLanguage.German));
        Assert.Equal("120 tiles placed, 9060 points together (8840 + 220 by hearts).", outcome.Describe(UiLanguage.English));
        Assert.Equal(8840, outcome.Score);
    }

    [Theory]
    [InlineData(0, 4, "4 Schritte weiter auf dem Herzpfad.")]
    [InlineData(8, 9, "1 Schritt weiter auf dem Herzpfad.")]
    [InlineData(4, 5, "1 Schritt weiter auf dem Herzpfad. Ein neues Herz ab der nächsten Partie!")]
    [InlineData(4, 16, "12 Schritte weiter auf dem Herzpfad. Neue Herzen ab der nächsten Partie!")]
    [InlineData(49, 60, "11 Schritte weiter auf dem Herzpfad. Ein neues Herz ab der nächsten Partie!")]
    public void TheStepsOnThePathFollowTheResult(int before, int after, string expected)
    {
        var outcome = GameOutcome.GameOver(10, 900).WithHeartSteps(before, after);

        Assert.Equal("10 Plättchen gelegt, gemeinsam 900 Punkte. " + expected, outcome.Describe(UiLanguage.German));

        // The line on the board has only room for the result.
        Assert.Equal("10 Plättchen gelegt, gemeinsam 900 Punkte.", outcome.Headline(UiLanguage.German));
    }

    [Theory]
    [InlineData(7, 7)]
    [InlineData(50, 58)]
    public void NoStepsAndStepsPastTheLastHeartAreNotMentioned(int before, int after) =>
        Assert.Equal(
            "10 tiles placed, 900 points together.",
            GameOutcome.GameOver(10, 900).WithHeartSteps(before, after).Describe(UiLanguage.English));

    [Fact]
    public void AGameThatIsSavedKeepsWhatItSaid()
    {
        var outcome = GameOutcome.GameOver(10, 900, heartPoints: 40).WithHeartSteps(4, 5).WithSavedGame();

        Assert.Equal(40, outcome.HeartPoints);
        Assert.Equal(4, outcome.HeartStepsBefore);
        Assert.Equal(5, outcome.HeartStepsAfter);
    }
}

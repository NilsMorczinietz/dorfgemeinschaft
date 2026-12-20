using System;
using Dorfgemeinschaft.Localization;
using Dorfgemeinschaft.Net;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

public sealed class GameOutcomeTests
{
    [Fact]
    public void NoOutcomeSaysNothing()
    {
        Assert.Equal(OutcomeKind.None, GameOutcome.None.Kind);
        Assert.Equal(string.Empty, GameOutcome.None.Describe(UiLanguage.German));
        Assert.Equal(string.Empty, GameOutcome.None.Expected);
        Assert.Equal(string.Empty, GameOutcome.None.Detail);
    }

    [Fact]
    public void TheEndOfAGameNamesTilesAndPoints()
    {
        var outcome = GameOutcome.GameOver(45, 1320);

        Assert.Equal("45 tiles placed, 1320 points together.", outcome.Describe(UiLanguage.English));
        Assert.Equal("45 Plättchen gelegt, gemeinsam 1320 Punkte.", outcome.Describe(UiLanguage.German));
    }

    [Fact]
    public void AnEndedGroupGameSaysThatItIsSaved()
    {
        var outcome = GameOutcome.Of(OutcomeKind.EndedByHost).WithSavedGame();

        Assert.True(outcome.GameSaved);
        Assert.Equal(
            "Der Host hat das Spiel beendet. Die Partie ist gespeichert und kann in diesem Spielstand fortgesetzt werden.",
            outcome.Describe(UiLanguage.German));

        // A finished game is not saved for later; the note would be wrong.
        Assert.Equal("3 tiles placed, 9 points together.", GameOutcome.GameOver(3, 9).WithSavedGame().Describe(UiLanguage.English));
    }

    [Fact]
    public void TheHeadlineForTheBoardLeavesTheSavedGameNoteOut()
    {
        var outcome = GameOutcome.Of(OutcomeKind.Left).WithSavedGame();

        Assert.Equal("Du hast das Spiel verlassen.", outcome.Headline(UiLanguage.German));
        Assert.StartsWith(outcome.Headline(UiLanguage.German) + " ", outcome.Describe(UiLanguage.German), StringComparison.Ordinal);
    }

    [Fact]
    public void ARejectionSaysWhatTheHostHas()
    {
        var outcome = GameOutcome.Rejected(RejectReason.ModVersionMismatch, "0.2.0");

        Assert.Equal("The host uses version 0.2.0 of the mod.", outcome.Describe(UiLanguage.English));
        Assert.Equal("Der Host nutzt Version 0.2.0 der Mod.", outcome.Describe(UiLanguage.German));
    }

    [Fact]
    public void EveryRejectReasonAndKindHasItsOwnText()
    {
        foreach (var language in Enum.GetValues<UiLanguage>())
        {
            foreach (var reason in Enum.GetValues<RejectReason>())
            {
                var text = GameOutcome.Rejected(reason, "4").Describe(language);
                Assert.DoesNotContain(reason.ToString(), text, StringComparison.Ordinal);
                Assert.DoesNotContain("{", text, StringComparison.Ordinal);
            }

            foreach (var kind in Enum.GetValues<OutcomeKind>())
            {
                if (kind != OutcomeKind.None && kind != OutcomeKind.GameOver && kind != OutcomeKind.Rejected && kind != OutcomeKind.Failed)
                {
                    Assert.NotEmpty(GameOutcome.Of(kind).Describe(language));
                }
            }
        }
    }

    [Fact]
    public void AnUnknownReasonFromAHostIsShownAsAFailure()
    {
        var text = GameOutcome.Rejected((RejectReason)99, string.Empty).Describe(UiLanguage.English);

        Assert.Equal("The game could not go on: 99", text);
    }

    [Fact]
    public void AFailureKeepsItsDetail()
    {
        Assert.Equal(
            "Das Spiel konnte nicht weiterlaufen: the shared game was closed on this computer",
            GameOutcome.Failed("the shared game was closed on this computer").Describe(UiLanguage.German));
    }
}

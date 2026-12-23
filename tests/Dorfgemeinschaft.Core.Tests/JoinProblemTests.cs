using System;
using System.Linq;
using Dorfgemeinschaft.Localization;
using Dorfgemeinschaft.Net;
using Dorfgemeinschaft.Session;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

/// <summary>What a player reads who could not sit down, and what the host sees of someone on the way.</summary>
public sealed class JoinProblemTests
{
    private static readonly HostWhereabouts[] Closed =
        Enum.GetValues<HostWhereabouts>().Where(where => where != HostWhereabouts.TableOpen).ToArray();

    [Fact]
    public void ANewerHostMeansUpdatingHere()
    {
        var problem = JoinProblem.ModVersion("Mara", "0.10.0", "0.9.0");

        Assert.True(problem.UpdateHelps);
        Assert.False(problem.CanRetry);
        Assert.Equal(
            "Mara spielt mit Version 0.10.0 der Mod, du hast noch 0.9.0. Aktualisiere deine, dann könnt ihr zusammen spielen.",
            problem.Describe(UiLanguage.German));
    }

    [Fact]
    public void AnOlderHostHasToUpdate()
    {
        var problem = JoinProblem.ModVersion("Mara", "0.8.0", "0.9.0");

        Assert.False(problem.UpdateHelps);
        Assert.EndsWith("Mara has to update, then you can play together.", problem.Describe(UiLanguage.English), StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutANameItIsTheHost()
    {
        var text = JoinProblem.ModVersion(null, "0.8.0", "0.9.0").Describe(UiLanguage.German);

        Assert.StartsWith("Der Host spielt noch mit Version 0.8.0 der Mod", text, StringComparison.Ordinal);
        Assert.Contains(". Der Host muss aktualisieren", text, StringComparison.Ordinal);
        Assert.StartsWith("Nur der Host kann", HostAway.Describe(UiLanguage.German, HostWhereabouts.Offline, string.Empty), StringComparison.Ordinal);

        // A player's own spelling of their name stays.
        Assert.StartsWith("mara ", JoinProblem.Of(JoinProblemKind.NoAnswer, "mara").Describe(UiLanguage.German), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0u, JoinProblemKind.SteamFailed, true)]
    [InlineData(2u, JoinProblemKind.TableClosed, false)]
    [InlineData(3u, JoinProblemKind.SteamRefused, false)]
    [InlineData(4u, JoinProblemKind.TableFull, true)]
    [InlineData(5u, JoinProblemKind.SteamFailed, true)]
    [InlineData(10u, JoinProblemKind.SteamRefused, false)]
    [InlineData(15u, JoinProblemKind.TooManyAttempts, true)]
    [InlineData(99u, JoinProblemKind.SteamFailed, true)]
    public void SteamsAnswersAreToldApart(uint answer, JoinProblemKind kind, bool retry)
    {
        var problem = JoinProblem.FromSteam(answer, "Mara");

        Assert.Equal(kind, problem.Kind);
        Assert.Equal(retry, problem.CanRetry);
    }

    [Fact]
    public void OnlyWhoHadNoSeatHasAJoinProblem()
    {
        Assert.Equal(JoinProblemKind.TableFull, From(GameOutcome.Rejected(RejectReason.GameFull, string.Empty))!.Kind);
        Assert.Equal(JoinProblemKind.NoAnswer, From(GameOutcome.Of(OutcomeKind.NoAnswer))!.Kind);
        Assert.Null(From(GameOutcome.Of(OutcomeKind.HostLost)));
        Assert.Null(From(GameOutcome.Of(OutcomeKind.Removed)));
        Assert.Null(From(GameOutcome.GameOver(3, 9)));
        Assert.Null(From(GameOutcome.Rejected((RejectReason)99, string.Empty)));

        static JoinProblem? From(GameOutcome outcome) => JoinProblem.FromOutcome(outcome, "Mara", "0.9.0", "1.2.3.3");
    }

    [Fact]
    public void EveryTextIsCompleteInBothLanguages()
    {
        foreach (var language in Enum.GetValues<UiLanguage>())
        {
            var problems = Enum.GetValues<JoinProblemKind>().Select(kind => JoinProblem.Of(kind, "Mara").Describe(language)).ToList();
            var away = Closed.Select(where => HostAway.Describe(language, where, "Mara")).ToList();

            Assert.All(problems.Concat(away), text =>
            {
                Assert.DoesNotContain("{", text, StringComparison.Ordinal);
                Assert.EndsWith(".", text, StringComparison.Ordinal);
            });
            Assert.Equal(away.Count, away.Distinct().Count());
            Assert.Single(Closed.Select(where => HostAway.Title(language, where)).Distinct());
            Assert.NotEqual(HostAway.Title(language, HostWhereabouts.TableOpen), HostAway.Title(language, HostWhereabouts.Playing));
        }
    }

    [Fact]
    public void AGuestIsJoiningUntilTheySit()
    {
        var joining = new JoiningPlayers();

        Assert.Equal(new ulong[] { 7 }, joining.Update(new ulong[] { 7 }, _ => false, 0));
        Assert.Equal(new ulong[] { 7, 8 }, joining.Update(new ulong[] { 8, 7 }, _ => false, 500));
        Assert.Equal(new ulong[] { 8 }, joining.Update(new ulong[] { 8, 7 }, id => id == 7, 1_000));

        // Whoever had a seat and lost it is leaving, until they come into the lobby again.
        Assert.Equal(new ulong[] { 8 }, joining.Update(new ulong[] { 8, 7 }, _ => false, 1_500));
        Assert.Equal(new ulong[] { 8 }, joining.Update(new ulong[] { 8 }, _ => false, 2_000));
        Assert.Equal(new ulong[] { 8, 7 }, joining.Update(new ulong[] { 8, 7 }, _ => false, 2_500));
    }

    [Fact]
    public void WhoNeverSitsDownIsNotShownForever()
    {
        var joining = new JoiningPlayers();
        joining.Update(new ulong[] { 7 }, _ => false, 0);

        Assert.Empty(joining.Update(new ulong[] { 7 }, _ => false, JoiningPlayers.PatienceMs));
    }
}

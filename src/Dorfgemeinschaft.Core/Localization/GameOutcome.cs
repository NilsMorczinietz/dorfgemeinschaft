using System;
using System.Collections.Generic;
using Dorfgemeinschaft.Hearts;
using Dorfgemeinschaft.Net;
using Dorfgemeinschaft.Session;

namespace Dorfgemeinschaft.Localization;

/// <summary>How a network game ended, from the local player's point of view.</summary>
public enum OutcomeKind
{
    /// <summary>No game has ended yet.</summary>
    None,

    /// <summary>The landscape is finished or the agreed number of tiles is placed.</summary>
    GameOver,

    /// <summary>The local player left (the host's leaving ends the game for everyone).</summary>
    Left,

    /// <summary>The host ended the game before it was over.</summary>
    EndedByHost,

    HostLost,

    /// <summary>The host removed this player because their game kept drifting.</summary>
    KeptDrifting,

    /// <summary>The host turned the connection down; see <see cref="GameOutcome.Reason"/>.</summary>
    Rejected,

    /// <summary>Something on this computer stopped the game; see <see cref="GameOutcome.Detail"/>.</summary>
    Failed,
}

/// <summary>The end of a network game, ready to be told to the player in their language.</summary>
public readonly struct GameOutcome
{
    // Null in default(GameOutcome); the properties turn that into empty text.
    private readonly string? expected;
    private readonly string? detail;
    private readonly IReadOnlyList<PlayerTally>? tally;

    private GameOutcome(
        OutcomeKind kind,
        int placements,
        int score,
        RejectReason reason,
        string expected,
        string detail,
        bool gameSaved = false,
        IReadOnlyList<PlayerTally>? tally = null,
        int heartPoints = 0,
        int heartStepsBefore = 0,
        int heartStepsAfter = 0)
    {
        this.tally = tally;
        HeartPoints = heartPoints;
        HeartStepsBefore = heartStepsBefore;
        HeartStepsAfter = heartStepsAfter;
        GameSaved = gameSaved;
        Kind = kind;
        Placements = placements;
        Score = score;
        Reason = reason;
        this.expected = expected;
        this.detail = detail;
    }

    public static GameOutcome None => default;

    public OutcomeKind Kind { get; }

    public int Placements { get; }

    /// <summary>The game's own score, without the hearts.</summary>
    public int Score { get; }

    /// <summary>What the hearts on the board added at the end.</summary>
    public int HeartPoints { get; }

    /// <summary>How far the group was on the path to its hearts before this game, and how far it is now; the same if the game did not count for it.</summary>
    public int HeartStepsBefore { get; }

    public int HeartStepsAfter { get; }

    public RejectReason Reason { get; }

    /// <summary>The game ended before its end and is saved: the group can continue it.</summary>
    public bool GameSaved { get; }

    /// <summary>What the host has where this player differs (a version, a protocol number).</summary>
    public string Expected => expected ?? string.Empty;

    /// <summary>Technical detail of a failure; English, from the log.</summary>
    public string Detail => detail ?? string.Empty;

    /// <summary>What each player added to a finished game (tiles, points), as the host counted it; empty otherwise.</summary>
    public IReadOnlyList<PlayerTally> Tally => tally ?? Array.Empty<PlayerTally>();

    public static GameOutcome GameOver(int placements, int score, IReadOnlyList<PlayerTally>? tally = null, int heartPoints = 0) =>
        new GameOutcome(OutcomeKind.GameOver, placements, score, default, string.Empty, string.Empty, tally: tally, heartPoints: heartPoints);

    public static GameOutcome Of(OutcomeKind kind) => new GameOutcome(kind, 0, 0, default, string.Empty, string.Empty);

    public static GameOutcome Rejected(RejectReason reason, string expected) =>
        new GameOutcome(OutcomeKind.Rejected, 0, 0, reason, expected, string.Empty);

    public static GameOutcome Failed(string detail) => new GameOutcome(OutcomeKind.Failed, 0, 0, default, string.Empty, detail);

    /// <summary>The same outcome, with the note that the group can continue the game.</summary>
    public GameOutcome WithSavedGame() =>
        new GameOutcome(Kind, Placements, Score, Reason, Expected, Detail, gameSaved: true, tally, HeartPoints, HeartStepsBefore, HeartStepsAfter);

    /// <summary>The same outcome, with how far the game took the group on the path to its hearts.</summary>
    public GameOutcome WithHeartSteps(int before, int after) =>
        new GameOutcome(Kind, Placements, Score, Reason, Expected, Detail, GameSaved, tally, HeartPoints, before, after);

    /// <summary>A few short sentences for the player; empty for <see cref="OutcomeKind.None"/>.</summary>
    public string Describe(UiLanguage language)
    {
        if (Kind == OutcomeKind.GameOver)
        {
            return What(language) + HeartSteps(language);
        }

        return GameSaved && Kind != OutcomeKind.None ? What(language) + " " + UiStrings.Get(language, UiText.OutcomeGameSaved) : What(language);
    }

    /// <summary>What the game brought on the path to the hearts; empty at its end, where steps lead nowhere any more.</summary>
    private string HeartSteps(UiLanguage language)
    {
        var steps = HeartStepsAfter - HeartStepsBefore;
        if (steps <= 0 || HeartPath.Next(HeartStepsBefore) == null)
        {
            return string.Empty;
        }

        var text = " " + (steps == 1 ? UiStrings.Get(language, UiText.OutcomeHeartStep) : UiStrings.Format(language, UiText.OutcomeHeartSteps, steps));
        var won = HeartPath.StockAt(HeartStepsAfter).Total - HeartPath.StockAt(HeartStepsBefore).Total;
        return won == 0 ? text : text + " " + UiStrings.Get(language, won == 1 ? UiText.OutcomeNewHeart : UiText.OutcomeNewHearts);
    }

    /// <summary>Only what happened, in one short sentence (no note on the saved game): for the line on the board.</summary>
    public string Headline(UiLanguage language) => What(language);

    private string What(UiLanguage language) => Kind switch
    {
        OutcomeKind.None => string.Empty,
        OutcomeKind.GameOver when HeartPoints > 0 =>
            UiStrings.Format(language, UiText.OutcomeGameOverHearts, Placements, Score + HeartPoints, Score, HeartPoints),
        OutcomeKind.GameOver => UiStrings.Format(language, UiText.OutcomeGameOver, Placements, Score),
        OutcomeKind.Left => UiStrings.Get(language, UiText.OutcomeLeft),
        OutcomeKind.EndedByHost => UiStrings.Get(language, UiText.OutcomeEndedByHost),
        OutcomeKind.HostLost => UiStrings.Get(language, UiText.OutcomeHostLost),
        OutcomeKind.KeptDrifting => UiStrings.Get(language, UiText.OutcomeKeptDrifting),
        OutcomeKind.Rejected => Rejection(language, Reason, Expected),
        _ => UiStrings.Format(language, UiText.OutcomeFailed, Detail),
    };

    /// <summary>Why the host turned this player away, and what the host has instead.</summary>
    public static string Rejection(UiLanguage language, RejectReason reason, string expected) => reason switch
    {
        RejectReason.ProtocolMismatch => UiStrings.Format(language, UiText.RejectProtocol, expected),
        RejectReason.ModVersionMismatch => UiStrings.Format(language, UiText.RejectModVersion, expected),
        RejectReason.GameVersionMismatch => UiStrings.Format(language, UiText.RejectGameVersion, expected),
        RejectReason.GameFull => UiStrings.Get(language, UiText.RejectFull),
        RejectReason.GameAlreadyRunning => UiStrings.Get(language, UiText.RejectRunning),
        RejectReason.GameContentMismatch => UiStrings.Get(language, UiText.RejectContent),
        RejectReason.GameKeepsDiverging => UiStrings.Get(language, UiText.OutcomeKeptDrifting),
        RejectReason.NotInvited => UiStrings.Get(language, UiText.RejectNotInvited),
        RejectReason.Removed => UiStrings.Get(language, UiText.RejectRemoved),
        _ => UiStrings.Format(language, UiText.OutcomeFailed, reason.ToString()),
    };
}

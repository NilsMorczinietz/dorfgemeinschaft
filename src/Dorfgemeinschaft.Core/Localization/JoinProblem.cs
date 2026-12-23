using Dorfgemeinschaft.Net;
using Dorfgemeinschaft.Updates;

namespace Dorfgemeinschaft.Localization;

public enum JoinProblemKind
{
    /// <summary>The table closed between the click and the answer, or the host is gone.</summary>
    TableClosed,
    TableFull,

    /// <summary>The game runs and takes nobody in at this moment.</summary>
    NoSeatNow,

    /// <summary>Steam does not let this player into the lobby (not friends, blocked, a limited account).</summary>
    SteamRefused,
    TooManyAttempts,

    /// <summary>Any other answer of Steam; <see cref="JoinProblem.Code"/> says which.</summary>
    SteamFailed,

    /// <summary>In the lobby, but the host's game never answered.</summary>
    NoAnswer,
    NotAModGame,
    OtherModVersion,
    OtherGameVersion,
    OtherContent,
    NotInvited,
    Removed,
}

/// <summary>
/// Why a player could not sit down at a table, told so that they know what to do next: what is the matter, then what
/// helps. Technical detail stays in the log.
/// </summary>
public sealed class JoinProblem
{
    private JoinProblem(JoinProblemKind kind, string? host, string theirs = "", string own = "", uint code = 0)
    {
        Kind = kind;
        Host = host ?? string.Empty;
        Theirs = theirs;
        Own = own;
        Code = code;
    }

    public JoinProblemKind Kind { get; }

    /// <summary>The host's name; empty if not known (an invitation from the command line).</summary>
    public string Host { get; }

    /// <summary>The host's version (of the mod or the game); empty if not known.</summary>
    public string Theirs { get; }

    public string Own { get; }

    /// <summary>Steam's answer (EChatRoomEnterResponse); 0 for none.</summary>
    public uint Code { get; }

    /// <summary>Whether the same click can succeed a moment later.</summary>
    public bool CanRetry => Kind is JoinProblemKind.TableFull or JoinProblemKind.NoSeatNow or JoinProblemKind.TooManyAttempts
        or JoinProblemKind.SteamFailed or JoinProblemKind.NoAnswer;

    /// <summary>The host's mod is newer than this player's: an update here helps.</summary>
    public bool UpdateHelps => Kind == JoinProblemKind.OtherModVersion && CompareVersions() > 0;

    public static JoinProblem Of(JoinProblemKind kind, string? host) => new JoinProblem(kind, host);

    public static JoinProblem ModVersion(string? host, string theirs, string own) => new JoinProblem(JoinProblemKind.OtherModVersion, host, theirs, own);

    /// <summary>Steam's answer to joining a lobby (EChatRoomEnterResponse); 0 if there was none.</summary>
    public static JoinProblem FromSteam(uint response, string? host) => response switch
    {
        2 => Of(JoinProblemKind.TableClosed, host),
        4 => Of(JoinProblemKind.TableFull, host),

        // Not allowed, banned, limited account, community ban, blocked by or blocking a member.
        3 or 6 or 7 or 9 or 10 or 11 => Of(JoinProblemKind.SteamRefused, host),
        15 => Of(JoinProblemKind.TooManyAttempts, host),
        _ => new JoinProblem(JoinProblemKind.SteamFailed, host, code: response),
    };

    /// <summary>The host's game turned the player away, or never answered; null for any other end.</summary>
    public static JoinProblem? FromOutcome(GameOutcome outcome, string? host, string ownModVersion, string ownGameVersion)
    {
        if (outcome.Kind == OutcomeKind.NoAnswer)
        {
            return Of(JoinProblemKind.NoAnswer, host);
        }

        if (outcome.Kind != OutcomeKind.Rejected)
        {
            return null;
        }

        return outcome.Reason switch
        {
            RejectReason.ProtocolMismatch => ModVersion(host, string.Empty, ownModVersion),
            RejectReason.ModVersionMismatch => ModVersion(host, outcome.Expected, ownModVersion),
            RejectReason.GameVersionMismatch => new JoinProblem(JoinProblemKind.OtherGameVersion, host, outcome.Expected, ownGameVersion),
            RejectReason.GameFull => Of(JoinProblemKind.TableFull, host),
            RejectReason.GameAlreadyRunning => Of(JoinProblemKind.NoSeatNow, host),
            RejectReason.GameContentMismatch => Of(JoinProblemKind.OtherContent, host),
            RejectReason.NotInvited => Of(JoinProblemKind.NotInvited, host),
            RejectReason.Removed => Of(JoinProblemKind.Removed, host),
            _ => null,
        };
    }

    public string Describe(UiLanguage language)
    {
        return Kind switch
        {
            JoinProblemKind.TableClosed => UiStrings.FormatHost(language, UiText.JoinTableClosed, Host),
            JoinProblemKind.TableFull => UiStrings.Get(language, UiText.JoinTableFull),
            JoinProblemKind.NoSeatNow => UiStrings.Get(language, UiText.JoinNoSeatNow),
            JoinProblemKind.SteamRefused => UiStrings.Get(language, UiText.JoinSteamRefused),
            JoinProblemKind.TooManyAttempts => UiStrings.Get(language, UiText.JoinTooManyAttempts),
            JoinProblemKind.SteamFailed => UiStrings.Get(language, UiText.JoinSteamFailed),
            JoinProblemKind.NoAnswer => UiStrings.FormatHost(language, UiText.JoinNoAnswer, Host),
            JoinProblemKind.NotAModGame => UiStrings.Get(language, UiText.JoinNotAModGame),
            JoinProblemKind.OtherModVersion => CompareVersions() switch
            {
                > 0 => UiStrings.FormatHost(language, UiText.JoinHostNewer, Host, Theirs, Own),
                < 0 => UiStrings.FormatHost(language, UiText.JoinHostOlder, Host, Theirs, Own),
                _ => UiStrings.Get(language, UiText.JoinOtherModVersion),
            },
            JoinProblemKind.OtherGameVersion when Theirs.Length > 0 && Own.Length > 0 => UiStrings.FormatHost(language, UiText.JoinOtherGameVersion, Host, Theirs, Own),
            JoinProblemKind.OtherGameVersion or JoinProblemKind.OtherContent => UiStrings.Get(language, UiText.JoinOtherContent),
            JoinProblemKind.NotInvited => UiStrings.FormatHost(language, UiText.JoinNotInvited, Host),
            _ => UiStrings.FormatHost(language, UiText.JoinRemoved, Host),
        };
    }

    /// <summary>Above 0: the host's mod is newer; below 0: older; 0: not known.</summary>
    private int CompareVersions() =>
        SemanticVersion.TryParse(Theirs, out var theirs) && SemanticVersion.TryParse(Own, out var own) ? theirs.CompareTo(own) : 0;
}

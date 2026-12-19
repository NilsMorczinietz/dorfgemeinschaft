using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Dorfgemeinschaft.Updates;

/// <summary>A version as in Semantic Versioning 2.0: MAJOR.MINOR.PATCH, optional pre-release and build parts.</summary>
public readonly struct SemanticVersion : IComparable<SemanticVersion>, IEquatable<SemanticVersion>
{
    private readonly string? preRelease;

    private static readonly Regex Pattern = new Regex(
        @"\A(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})(?:-([0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?(?:\+([0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?\z",
        RegexOptions.CultureInvariant);

    private SemanticVersion(int major, int minor, int patch, string preRelease)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        this.preRelease = preRelease;
    }

    public int Major { get; }

    public int Minor { get; }

    public int Patch { get; }

    /// <summary>Empty for a release; "beta.2" for 1.0.0-beta.2. Build metadata is not kept (it does not order).</summary>
    public string PreRelease => preRelease ?? string.Empty;

    public static bool TryParse(string? text, out SemanticVersion version)
    {
        version = default;
        if (text == null || text.Length > 64)
        {
            return false;
        }

        var match = Pattern.Match(text);
        if (!match.Success)
        {
            return false;
        }

        var preRelease = match.Groups[4].Value;
        foreach (var identifier in preRelease.Length == 0 ? Array.Empty<string>() : preRelease.Split('.'))
        {
            // Numeric identifiers must not have leading zeros (SemVer 9).
            if (identifier.Length > 1 && identifier[0] == '0' && IsNumeric(identifier))
            {
                return false;
            }
        }

        version = new SemanticVersion(
            int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
            int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture),
            int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture),
            preRelease);
        return true;
    }

    /// <summary>Precedence as in SemVer 11: numbers, then a release above its pre-releases, then identifier by identifier.</summary>
    public int CompareTo(SemanticVersion other)
    {
        var result = Major.CompareTo(other.Major);
        if (result == 0)
        {
            result = Minor.CompareTo(other.Minor);
        }

        if (result == 0)
        {
            result = Patch.CompareTo(other.Patch);
        }

        return result != 0 ? result : ComparePreRelease(PreRelease, other.PreRelease);
    }

    public bool Equals(SemanticVersion other) => CompareTo(other) == 0;

    public override bool Equals(object? obj) => obj is SemanticVersion other && Equals(other);

    public override int GetHashCode() => (Major, Minor, Patch, PreRelease).GetHashCode();

    public override string ToString() =>
        string.Format(CultureInfo.InvariantCulture, "{0}.{1}.{2}", Major, Minor, Patch) + (PreRelease.Length > 0 ? "-" + PreRelease : string.Empty);

    public static bool operator ==(SemanticVersion left, SemanticVersion right) => left.Equals(right);

    public static bool operator !=(SemanticVersion left, SemanticVersion right) => !left.Equals(right);

    public static bool operator <(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) < 0;

    public static bool operator >(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) > 0;

    public static bool operator <=(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) <= 0;

    public static bool operator >=(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) >= 0;

    private static int ComparePreRelease(string left, string right)
    {
        if (left.Length == 0 || right.Length == 0)
        {
            // A release ranks above every pre-release of the same numbers.
            return left.Length == right.Length ? 0 : left.Length == 0 ? 1 : -1;
        }

        var a = left.Split('.');
        var b = right.Split('.');
        for (var i = 0; i < Math.Min(a.Length, b.Length); i++)
        {
            var numericA = IsNumeric(a[i]);
            var numericB = IsNumeric(b[i]);
            int result;
            if (numericA && numericB)
            {
                result = a[i].Length != b[i].Length ? a[i].Length.CompareTo(b[i].Length) : string.CompareOrdinal(a[i], b[i]);
            }
            else if (numericA != numericB)
            {
                result = numericA ? -1 : 1;
            }
            else
            {
                result = string.CompareOrdinal(a[i], b[i]);
            }

            if (result != 0)
            {
                return Math.Sign(result);
            }
        }

        return a.Length.CompareTo(b.Length);
    }

    private static bool IsNumeric(string identifier)
    {
        foreach (var c in identifier)
        {
            if (c < '0' || c > '9')
            {
                return false;
            }
        }

        return identifier.Length > 0;
    }
}

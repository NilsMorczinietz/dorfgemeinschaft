using System.Text;
using Dorfgemeinschaft.Net;

namespace Dorfgemeinschaft.Session;

/// <summary>Player names come from outside (Steam profile names are free text) and end up in packets, logs and on screen.</summary>
public static class PlayerName
{
    public const int MaxCharacters = 24;
    public const string Fallback = "Player";

    /// <summary>Stands in for "&lt;", which the game's text renderer would take for a formatting tag.</summary>
    private const string TagStandIn = "\u2039";

    /// <summary>
    /// Makes any text safe to use as a player name: no control or formatting characters, no broken
    /// surrogate pairs, no "&lt;" (it would start a formatting tag on screen), at most
    /// <see cref="MaxCharacters"/> characters and never more bytes than a packet string may have.
    /// </summary>
    public static string Sanitize(string? name)
    {
        var cleaned = Clean(name);
        return cleaned.Length == 0 ? Fallback : cleaned;
    }

    /// <summary>As <see cref="Sanitize"/>, but nothing usable gives an empty text instead of the fallback.</summary>
    public static string Clean(string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return string.Empty;
        }

        var result = new StringBuilder();
        var bytes = 0;
        for (var i = 0; i < name!.Length && result.Length < MaxCharacters; i++)
        {
            var c = name[i];
            var pair = char.IsHighSurrogate(c) && i + 1 < name.Length && char.IsLowSurrogate(name[i + 1]);
            if (char.IsSurrogate(c) && !pair)
            {
                continue;
            }

            var category = pair ? char.GetUnicodeCategory(name, i) : char.GetUnicodeCategory(c);
            // The game's texts read "<" as the start of a formatting tag: a name must not restyle the screen.
            var text = pair ? name.Substring(i, 2) : c == '<' ? TagStandIn : c.ToString();
            i += pair ? 1 : 0;
            if (category == System.Globalization.UnicodeCategory.Control
                || category == System.Globalization.UnicodeCategory.Format
                || category == System.Globalization.UnicodeCategory.LineSeparator
                || category == System.Globalization.UnicodeCategory.ParagraphSeparator
                || category == System.Globalization.UnicodeCategory.PrivateUse
                || category == System.Globalization.UnicodeCategory.OtherNotAssigned)
            {
                continue;
            }

            var size = Encoding.UTF8.GetByteCount(text);
            if (bytes + size > MessageCodec.MaxStringBytes || result.Length + text.Length > MaxCharacters)
            {
                break;
            }

            result.Append(text);
            bytes += size;
        }

        return result.ToString().Trim();
    }
}

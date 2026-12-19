using System;
using System.Globalization;

namespace Dorfgemeinschaft.Recording;

/// <summary>
/// Line-based text format for recorded sessions (<c>.dfrec</c>). One event per line, fields
/// separated by a single space, numbers in invariant culture:
/// <code>
/// DFREC 3
/// S &lt;gameMode&gt; &lt;generatorSeed&gt; &lt;generatorStep&gt; &lt;gameVersion&gt; &lt;modVersion&gt;
/// P &lt;index&gt; &lt;q&gt; &lt;r&gt; &lt;rotation&gt; &lt;tileSeed&gt; &lt;quest 0|1&gt; &lt;byPlayer 0|1&gt; &lt;score&gt; &lt;stack&gt; &lt;generated&gt; &lt;questState&gt;
/// D &lt;tileSeed&gt;          current tile discarded
/// X &lt;q&gt; &lt;r&gt;            placed tile destroyed
/// U &lt;q&gt; &lt;r&gt;            last turn undone
/// </code>
/// Version 2 added the quest checksum, version 3 the challenge levels and turn counters to it;
/// older files are not read any more.
/// </summary>
public static class RecordingFormat
{
    public const int Version = 3;
    public const string FileExtension = ".dfrec";
    public const int MaxRotation = 5;

    private const int PlacementFieldCount = 12;
    private const int SessionFieldCount = 6;
    private const int MaxTokenLength = 64;

    public static string Header => "DFREC " + Version.ToString(CultureInfo.InvariantCulture);

    public static string FormatSession(string gameMode, int generatorSeed, int generatorStep, string gameVersion, string modVersion) =>
        string.Join(" ", "S", Token(gameMode), Int(generatorSeed), Int(generatorStep), Token(gameVersion), Token(modVersion));

    public static string FormatPlacement(PlacementRecord record) =>
        string.Join(" ", "P", Int(record.Index), Int(record.Q), Int(record.R), Int(record.Rotation), Int(record.TileSeed),
            Flag(record.IsQuestTile), Flag(record.PlacedByPlayer), Int(record.Score), Int(record.StackHeight), Int(record.GeneratedTiles),
            Int(record.QuestState));

    public static string FormatDiscard(int tileSeed) => "D " + Int(tileSeed);

    public static string FormatDestroy(int q, int r) => "X " + Int(q) + " " + Int(r);

    public static string FormatUndo(int q, int r) => "U " + Int(q) + " " + Int(r);

    /// <summary>Parses a <c>P</c> line. Returns false for any other or malformed line; never throws.</summary>
    public static bool TryParsePlacement(string? line, out PlacementRecord record)
    {
        record = default;
        if (line is null)
        {
            return false;
        }

        var fields = line.Split(' ');
        if (fields.Length != PlacementFieldCount || fields[0] != "P")
        {
            return false;
        }

        if (!TryInt(fields[1], out var index) || index < 0
            || !TryInt(fields[2], out var q)
            || !TryInt(fields[3], out var r)
            || !TryInt(fields[4], out var rotation) || rotation < 0 || rotation > MaxRotation
            || !TryInt(fields[5], out var tileSeed)
            || !TryFlag(fields[6], out var isQuestTile)
            || !TryFlag(fields[7], out var placedByPlayer)
            || !TryInt(fields[8], out var score)
            || !TryInt(fields[9], out var stackHeight) || stackHeight < 0
            || !TryInt(fields[10], out var generatedTiles) || generatedTiles < 0
            || !TryInt(fields[11], out var questState))
        {
            return false;
        }

        record = new PlacementRecord(index, q, r, rotation, tileSeed, isQuestTile, placedByPlayer, score, stackHeight, generatedTiles, questState);
        return true;
    }

    /// <summary>Parses an <c>S</c> line. Returns false for any other or malformed line; never throws.</summary>
    public static bool TryParseSession(string? line, out SessionInfo? session)
    {
        session = null;
        if (line is null)
        {
            return false;
        }

        var fields = line.Split(' ');
        if (fields.Length != SessionFieldCount || fields[0] != "S"
            || !IsToken(fields[1]) || !IsToken(fields[4]) || !IsToken(fields[5])
            || !TryInt(fields[2], out var seed) || !TryInt(fields[3], out var step))
        {
            return false;
        }

        session = new SessionInfo(fields[1], seed, step, fields[4], fields[5]);
        return true;
    }

    private static bool IsToken(string text) => text.Length > 0 && text.Length <= MaxTokenLength;

    private static string Int(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Flag(bool value) => value ? "1" : "0";

    /// <summary>Free text must stay a single field: whitespace and control characters become underscores.</summary>
    private static string Token(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "-";
        }

        var chars = (value!.Length > MaxTokenLength ? value.Substring(0, MaxTokenLength) : value).ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (char.IsWhiteSpace(chars[i]) || char.IsControl(chars[i]))
            {
                chars[i] = '_';
            }
        }

        return new string(chars);
    }

    private static bool TryInt(string text, out int value) =>
        int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);

    private static bool TryFlag(string text, out bool value)
    {
        value = text == "1";
        return value || text == "0";
    }
}

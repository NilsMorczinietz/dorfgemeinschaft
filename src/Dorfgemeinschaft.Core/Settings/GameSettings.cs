using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Dorfgemeinschaft.Net;

namespace Dorfgemeinschaft.Settings;

/// <summary>
/// How one game is played: its mode and every setting that applies to it (<see cref="SettingsCatalog"/>).
/// Always in canonical form: exactly the settings that apply to the mode, ordered by id, each within
/// its range. Two equal settings start the same game; the host sends them with the game's start and
/// a group keeps them with its open game and in its history. Immutable.
/// </summary>
public sealed class GameSettings : IEquatable<GameSettings>
{
    private readonly KeyValuePair<int, int>[] entries;

    private GameSettings(KeyValuePair<int, int>[] entries) => this.entries = entries;

    /// <summary>The game's Classic mode, as games were played before settings existed.</summary>
    public static GameSettings Classic { get; } = ForMode(SharedMode.Classic);

    public SharedMode Mode => (SharedMode)Value(SettingsCatalog.ModeId);

    /// <summary>All settings of this game, ordered by id; the mode first.</summary>
    public IReadOnlyList<KeyValuePair<int, int>> Entries => entries;

    /// <summary>A game of this mode with every other setting at its default.</summary>
    public static GameSettings ForMode(SharedMode mode)
    {
        if (!SettingsCatalog.IsMode((int)mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode));
        }

        return new GameSettings(SettingsCatalog.All
            .Where(d => d.AppliesTo(mode))
            .Select(d => new KeyValuePair<int, int>(d.Id, d.Id == SettingsCatalog.ModeId ? (int)mode : d.Default))
            .ToArray());
    }

    /// <summary>Settings from entries as read from the network or a file; null unless they are exactly canonical.</summary>
    public static GameSettings? FromEntries(IReadOnlyList<KeyValuePair<int, int>>? candidate)
    {
        if (candidate == null || candidate.Count == 0 || candidate.Count > SettingsCatalog.MaxEntries
            || candidate[0].Key != SettingsCatalog.ModeId || !SettingsCatalog.IsMode(candidate[0].Value))
        {
            return null;
        }

        var mode = (SharedMode)candidate[0].Value;
        var expected = SettingsCatalog.All.Where(d => d.AppliesTo(mode)).ToList();
        if (expected.Count != candidate.Count)
        {
            return null;
        }

        for (var i = 0; i < expected.Count; i++)
        {
            if (candidate[i].Key != expected[i].Id || !expected[i].Allows(candidate[i].Value))
            {
                return null;
            }
        }

        return new GameSettings(candidate.ToArray());
    }

    /// <summary>The value of a setting; its default when it does not apply to this game's mode.</summary>
    public int Value(int id)
    {
        foreach (var entry in entries)
        {
            if (entry.Key == id)
            {
                return entry.Value;
            }
        }

        return SettingsCatalog.Find(id)?.Default ?? throw new ArgumentOutOfRangeException(nameof(id));
    }

    /// <summary>The level of a Custom mode rule (its default in other modes, where the rule is fixed by the game).</summary>
    public int RuleLevel(CustomRule rule) => Value(SettingsCatalog.RuleId(rule));

    /// <summary>
    /// The same settings with another mode. Settings that apply to both keep their value, the
    /// others take <paramref name="remembered"/>'s value (the host's last Custom rules) or their default.
    /// </summary>
    public GameSettings WithMode(SharedMode mode, GameSettings? remembered = null)
    {
        if (!SettingsCatalog.IsMode((int)mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode));
        }

        if (mode == Mode)
        {
            return this;
        }

        var result = SettingsCatalog.All
            .Where(d => d.AppliesTo(mode))
            .Select(d => new KeyValuePair<int, int>(
                d.Id,
                d.Id == SettingsCatalog.ModeId ? (int)mode
                : d.AppliesTo(Mode) ? Value(d.Id)
                : remembered != null && d.AppliesTo(remembered.Mode) ? remembered.Value(d.Id)
                : d.Default))
            .ToArray();
        return new GameSettings(result);
    }

    /// <summary>The same settings with one value changed; refused when the setting does not apply or the value is out of range.</summary>
    public GameSettings With(int id, int value)
    {
        var definition = SettingsCatalog.Find(id);
        if (definition == null || !definition.AppliesTo(Mode) || id == SettingsCatalog.ModeId)
        {
            throw new ArgumentException("The setting does not apply to this game.", nameof(id));
        }

        if (!definition.Allows(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        return new GameSettings(entries.Select(e => e.Key == id ? new KeyValuePair<int, int>(id, value) : e).ToArray());
    }

    public GameSettings WithRule(CustomRule rule, int level) => With(SettingsCatalog.RuleId(rule), level);

    /// <summary>The players have the hearts their group has unlocked.</summary>
    public bool UsesHearts => Value(SettingsCatalog.HeartsId) != 0;

    public GameSettings WithHearts(bool used) => With(SettingsCatalog.HeartsId, used ? 1 : 0);

    /// <summary>The next tiles lie face down on the stack; else they are shown as in a game of one's own.</summary>
    public bool HidesStack => Value(SettingsCatalog.HiddenStackId) != 0;

    public GameSettings WithHiddenStack(bool hidden) => With(SettingsCatalog.HiddenStackId, hidden ? 1 : 0);

    /// <summary>
    /// The same game shown as <paramref name="other"/> says: only the settings that change nothing in the game itself
    /// are taken over (<see cref="SettingDefinition.IsDisplayOnly"/>), so an open game can be continued with them.
    /// </summary>
    public GameSettings WithDisplayOf(GameSettings other)
    {
        if (other == null)
        {
            throw new ArgumentNullException(nameof(other));
        }

        return SettingsCatalog.All
            .Where(d => d.IsDisplayOnly && d.AppliesTo(Mode) && d.AppliesTo(other.Mode))
            .Aggregate(this, (settings, d) => settings.With(d.Id, other.Value(d.Id)));
    }

    /// <summary>A Custom game with every rule at its default; everything that is no rule stays.</summary>
    public GameSettings WithDefaultRules() =>
        SettingsCatalog.Rules.Aggregate(this, (settings, rule) => settings.WithRule(rule, SettingsCatalog.DefaultLevel(rule)));

    /// <summary>True when every rule of the Custom mode is at its default (the game's own start).</summary>
    public bool HasDefaultRules => SettingsCatalog.Rules.All(r => RuleLevel(r) == SettingsCatalog.DefaultLevel(r));

    public void Write(PacketWriter writer)
    {
        if (writer == null)
        {
            throw new ArgumentNullException(nameof(writer));
        }

        writer.WriteByte((byte)entries.Length);
        foreach (var entry in entries)
        {
            writer.WriteInt32(entry.Key);
            writer.WriteInt32(entry.Value);
        }
    }

    /// <summary>Reads settings written by <see cref="Write"/>; false for anything not exactly canonical.</summary>
    /// <param name="fromOlderFile">
    /// True for a group file written before the newest settings existed: features of the mod it does not name are at
    /// their default. Everything else is checked as strictly as ever.
    /// </param>
    public static bool TryRead(PacketReader reader, out GameSettings? settings, bool fromOlderFile = false)
    {
        settings = null;
        if (reader == null || !reader.TryReadByte(out var count) || count == 0 || count > SettingsCatalog.MaxEntries)
        {
            return false;
        }

        var read = new KeyValuePair<int, int>[count];
        for (var i = 0; i < count; i++)
        {
            if (!reader.TryReadInt32(out var id) || !reader.TryReadInt32(out var value))
            {
                return false;
            }

            read[i] = new KeyValuePair<int, int>(id, value);
        }

        settings = FromEntries(fromOlderFile ? WithMissingFeatures(read) : read);
        return settings != null;
    }

    /// <summary>The entries with the default of every feature they do not name; still to be checked by <see cref="FromEntries"/>.</summary>
    private static KeyValuePair<int, int>[] WithMissingFeatures(KeyValuePair<int, int>[] read)
    {
        if (read[0].Key != SettingsCatalog.ModeId || !SettingsCatalog.IsMode(read[0].Value))
        {
            return read;
        }

        var completed = read.ToList();
        foreach (var feature in SettingsCatalog.All.Where(d => d.Id >= SettingsCatalog.FeatureIdBase && d.AppliesTo((SharedMode)read[0].Value)))
        {
            if (completed.All(e => e.Key != feature.Id))
            {
                // Entries are ordered by id; what is out of order stays so and is refused.
                var at = completed.FindIndex(e => e.Key > feature.Id);
                completed.Insert(at < 0 ? completed.Count : at, new KeyValuePair<int, int>(feature.Id, feature.Default));
            }
        }

        return completed.ToArray();
    }

    /// <summary>
    /// Short form for logs and result files: "classic", "quick", "hard", "custom 555433151544"; features of the mod
    /// that are not at their default follow as "id=value" ("classic 202=0").
    /// </summary>
    public string Describe()
    {
        var text = new StringBuilder(Mode.ToString().ToLowerInvariant());
        if (Mode == SharedMode.Custom)
        {
            text.Append(' ').Append(RuleDigits());
        }

        foreach (var entry in entries.Where(e => e.Key >= SettingsCatalog.FeatureIdBase && e.Value != SettingsCatalog.Find(e.Key)!.Default))
        {
            text.Append(' ').Append(entry.Key.ToString(CultureInfo.InvariantCulture)).Append('=').Append(entry.Value.ToString(CultureInfo.InvariantCulture));
        }

        return text.ToString();
    }

    /// <summary>The Custom mode's rule levels as twelve digits, in the game's order (<see cref="SettingsCatalog.Rules"/>).</summary>
    public string RuleDigits() =>
        string.Concat(SettingsCatalog.Rules.Select(r => RuleLevel(r).ToString(CultureInfo.InvariantCulture)));

    /// <summary>Settings from the short form of a launch option: "classic", "quick", "hard", "custom" or "custom:" and twelve digits; then ":id=value" for features of the mod.</summary>
    public static GameSettings? Parse(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var parts = text!.Split(':');
        SharedMode mode;
        switch (parts[0].ToLowerInvariant())
        {
            case "classic":
                mode = SharedMode.Classic;
                break;
            case "quick":
                mode = SharedMode.Quick;
                break;
            case "hard":
                mode = SharedMode.Hard;
                break;
            case "custom":
                mode = SharedMode.Custom;
                break;
            default:
                return null;
        }

        var settings = ForMode(mode);
        var plain = parts.Length;
        for (; plain > 1 && parts[plain - 1].Contains('='); plain--)
        {
            var feature = parts[plain - 1].Split('=');
            if (feature.Length != 2
                || !int.TryParse(feature[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                || !int.TryParse(feature[1], NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                || id < SettingsCatalog.FeatureIdBase
                || SettingsCatalog.Find(id) is not { } definition || !definition.AppliesTo(mode) || !definition.Allows(value))
            {
                return null;
            }

            settings = settings.With(id, value);
        }

        if (plain == 1)
        {
            return settings;
        }

        var digits = parts[1];
        if (mode != SharedMode.Custom || plain != 2 || digits.Length != SettingsCatalog.Rules.Count)
        {
            return null;
        }

        for (var i = 0; i < digits.Length; i++)
        {
            var level = digits[i] - '0';
            if (level < SettingsCatalog.MinRuleLevel || level > SettingsCatalog.MaxRuleLevel)
            {
                return null;
            }

            settings = settings.WithRule(SettingsCatalog.Rules[i], level);
        }

        return settings;
    }

    public bool Equals(GameSettings? other) =>
        other != null && other.entries.Length == entries.Length
        && entries.Zip(other.entries, (a, b) => a.Key == b.Key && a.Value == b.Value).All(same => same);

    public override bool Equals(object? obj) => Equals(obj as GameSettings);

    public override int GetHashCode()
    {
        var hash = 17;
        foreach (var entry in entries)
        {
            hash = unchecked((hash * 31) + entry.Key) * 31 + entry.Value;
        }

        return hash;
    }

    public override string ToString() => Describe();
}

using System;
using System.Linq;
using System.Text.RegularExpressions;
using Dorfgemeinschaft.Localization;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

public class UiStringsTests
{
    [Fact]
    public void EveryTextExistsInEveryLanguage()
    {
        Assert.Equal(Enum.GetValues<UiText>().OrderBy(t => t), UiStrings.All.OrderBy(t => t));
        foreach (var text in Enum.GetValues<UiText>())
        {
            foreach (var language in Enum.GetValues<UiLanguage>())
            {
                Assert.False(string.IsNullOrWhiteSpace(UiStrings.Get(language, text)), $"{text} in {language}");
            }
        }
    }

    [Fact]
    public void TranslationsUseTheSamePlaceholders()
    {
        foreach (var text in Enum.GetValues<UiText>())
        {
            var english = Placeholders(UiStrings.Get(UiLanguage.English, text));
            var german = Placeholders(UiStrings.Get(UiLanguage.German, text));
            Assert.True(english.SequenceEqual(german), $"{text}: {string.Join(",", english)} vs {string.Join(",", german)}");

            // Numbered from 0 without gaps, so a call with that many arguments fills them all.
            Assert.Equal(Enumerable.Range(0, english.Length), english);
            var args = english.Select(i => (object)("x" + i)).ToArray();
            foreach (var language in Enum.GetValues<UiLanguage>())
            {
                var formatted = UiStrings.Format(language, text, args);
                Assert.DoesNotContain("{", formatted, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void GermanIsReallyGerman()
    {
        Assert.Equal("Mehrspieler", UiStrings.Get(UiLanguage.German, UiText.MenuEntry));
        Assert.Equal("Der Host nutzt Version 1.2 der Mod, du hast 1.3.", UiStrings.Format(UiLanguage.German, UiText.OtherModVersion, "1.2", "1.3"));
        Assert.Equal("1234 tiles placed, 56789 points together.", UiStrings.Format(UiLanguage.English, UiText.OutcomeGameOver, 1234, 56789));

        // A German text that equals the English one is a forgotten translation, except where both languages write it alike.
        var alike = new[] { UiText.HistoryPlayer, UiText.RulesStandard, UiText.GroupCardHost, UiText.ScoringNoteQuest };
        var untranslated = Enum.GetValues<UiText>()
            .Where(t => !alike.Contains(t) && UiStrings.Get(UiLanguage.German, t) == UiStrings.Get(UiLanguage.English, t))
            .ToList();
        Assert.Empty(untranslated);
    }

    [Fact]
    public void DatesAndTimesAreWrittenTheSameOnEveryComputer()
    {
        var moment = new DateTime(2026, 12, 9, 21, 4, 0);
        Assert.Equal("09.12.2026", UiStrings.Date(UiLanguage.German, moment));
        Assert.Equal("9 Dec 2026", UiStrings.Date(UiLanguage.English, moment));
        Assert.Equal("21:04", UiStrings.Time(moment));
    }

    private static int[] Placeholders(string text) =>
        Regex.Matches(text, @"\{(\d+)\}").Select(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture))
            .Distinct().OrderBy(i => i).ToArray();
}

using Dorfgemeinschaft.Localization;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>Language setting of the mod's own texts.</summary>
public enum LanguageSetting
{
    /// <summary>Follows the game's language: German if the game is set to German, otherwise English.</summary>
    Auto,
    English,
    German,
}

/// <summary>Picks the language of the mod's texts and looks them up in <see cref="UiStrings"/>.</summary>
internal static class Localizer
{
    public static LanguageSetting Setting { get; set; } = LanguageSetting.Auto;

    /// <summary>Asked every time, so a change in the game's settings shows at once.</summary>
    public static UiLanguage Language => Setting switch
    {
        LanguageSetting.English => UiLanguage.English,
        LanguageSetting.German => UiLanguage.German,
        _ => LocalizationManager.Instance != null && LocalizationManager.Instance.Language == global::Language.German
            ? UiLanguage.German
            : UiLanguage.English,
    };

    public static string T(UiText text) => UiStrings.Get(Language, text);

    public static string F(UiText text, params object[] args) => UiStrings.Format(Language, text, args);
}

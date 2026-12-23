using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>
/// The mod's own images, embedded in the plugin assembly (made by tools/make-github-icon.py,
/// tools/make-tab-icons.py, tools/make-rules-icon.py and tools/make-heart-images.py in the style of the game's menu icons). Loaded once; null if an image cannot be read.
/// </summary>
internal static class ModSprites
{
    /// <summary>GitHub button: hexagon outline with the Octocat (like the game's icons at rest).</summary>
    public const string GitHubNormal = "github-normal";

    /// <summary>GitHub button under the pointer: filled hexagon, Octocat cut out.</summary>
    public const string GitHubHover = "github-hover";

    /// <summary>Page tab "Players" at rest: two figures in outline (tools/make-tab-icons.py, like the game's mode icons).</summary>
    public const string PlayersNormal = "tab-players-normal";

    /// <summary>Page tab "Players" under the pointer: the figures filled.</summary>
    public const string PlayersHover = "tab-players-hover";

    /// <summary>Page tab "History" at rest: a clock whose ring runs back, in outline.</summary>
    public const string HistoryNormal = "tab-history-normal";

    /// <summary>Page tab "History" under the pointer: the clock filled, its hands cut out.</summary>
    public const string HistoryHover = "tab-history-hover";

    /// <summary>Page tab "Settings" at rest: a gear in outline.</summary>
    public const string SettingsNormal = "tab-settings-normal";

    /// <summary>Page tab "Settings" under the pointer: the gear filled, its hole left open.</summary>
    public const string SettingsHover = "tab-settings-hover";

    /// <summary>Rules icon of a shared game: hexagon outline with a question mark (tools/make-rules-icon.py).</summary>
    public const string RulesNormal = "rules-normal";

    /// <summary>Rules icon under the pointer or with the rules open: filled hexagon, the mark cut out.</summary>
    public const string RulesHover = "rules-hover";

    /// <summary>Back of a face-down tile in shared games (tools/make-tile-back.py), a texture for the board.</summary>
    public const string TileBack = "tile-back";

    /// <summary>The stock's icons: the wooden blocks of the hearts as pictures (tools/make-heart-images.py).</summary>
    public const string HeartRed = "heart-red";

    /// <summary>The golden heart's icon.</summary>
    public const string HeartGold = "heart-gold";

    /// <summary>The grain of the hearts' wood, gray: a texture for their blocks on the board, tinted there.</summary>
    public const string HeartWood = "heart-wood";

    private static readonly Dictionary<string, Sprite?> Loaded = new Dictionary<string, Sprite?>(StringComparer.Ordinal);

    public static Sprite? Get(string name)
    {
        if (Loaded.TryGetValue(name, out var known))
        {
            return known;
        }

        var sprite = Load(name);
        Loaded[name] = sprite;
        return sprite;
    }

    /// <summary>An image as a texture with mipmaps, for the board (not cached: callers keep it).</summary>
    public static Texture2D? Texture(string name) => Read(name, mipmaps: true);

    private static Sprite? Load(string name)
    {
        var texture = Read(name, mipmaps: false);
        if (texture == null)
        {
            return null;
        }

        var sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
        sprite.name = texture.name;
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }

    private static Texture2D? Read(string name, bool mipmaps)
    {
        using var stream = typeof(ModSprites).Assembly.GetManifestResourceStream("Dorfgemeinschaft." + name + ".png");
        if (stream == null)
        {
            Plugin.Log.LogWarning($"Image '{name}' is missing from the plugin.");
            return null;
        }

        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, mipmaps)
        {
            name = Plugin.Name + "_" + name,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave,
        };
        if (!ImageConversion.LoadImage(texture, buffer.ToArray(), markNonReadable: true))
        {
            Plugin.Log.LogWarning($"Image '{name}' could not be read.");
            UnityEngine.Object.Destroy(texture);
            return null;
        }

        return texture;
    }
}

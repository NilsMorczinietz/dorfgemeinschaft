using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>
/// The game's own sprites and fonts, looked up by name among what it has loaded, so the mod's
/// interface parts look like the game's. Missing ones are null: callers fall back to something plain.
/// </summary>
internal static class GameAssets
{
    /// <summary>The little house of the game's quest markers and tile icons: the mod's player icon.</summary>
    public const string HouseIcon = "UI_element_house_512x512";

    /// <summary>A plain white disc.</summary>
    public const string Circle = "circle";

    /// <summary>The steep hexagon the game's buttons and badges are made of.</summary>
    public const string Hexagon = "UI_512x512_steep_hexagon_filled";

    /// <summary>A filled rectangle with cut corners, as on the game's cards.</summary>
    public const string CutCornerCard = "UI_512x512_cornered_rect_5pt_filled";

    /// <summary>A thin hexagon outline, for the rings of a ping.</summary>
    public const string HexagonOutline = "UI_128x128_hexagon_handle_rounded_45_outline_3pt";

    /// <summary>Unity's "UI" layer: the game's board input ignores pointers over anything on it.</summary>
    public const int InterfaceLayer = 5;

    public const string BoldFont = "OpenSans-Bold SDF";
    public const string ExtraBoldFont = "OpenSans-ExtraBold SDF";
    public const string SemiboldFont = "OpenSans-Semibold SDF";

    private static readonly Dictionary<string, Sprite?> Sprites = new Dictionary<string, Sprite?>(StringComparer.Ordinal);
    private static readonly Dictionary<string, TMP_FontAsset?> Fonts = new Dictionary<string, TMP_FontAsset?>(StringComparer.Ordinal);

    private static Material? silhouette;
    private static bool silhouetteLooked;

    /// <summary>
    /// A material that draws a sprite as a silhouette in the image's color alone (the game's
    /// house icon is reddish brown, so tinting it would darken every player color). Null if the
    /// built-in text shader is missing; the icon is then tinted as it is.
    /// </summary>
    public static Material? Silhouette
    {
        get
        {
            if (!silhouetteLooked)
            {
                silhouetteLooked = true;
                var shader = Shader.Find("GUI/Text Shader");
                if (shader != null)
                {
                    silhouette = new Material(shader) { name = Plugin.Name + "_Silhouette", hideFlags = HideFlags.HideAndDontSave };
                }
                else
                {
                    Plugin.Log.LogWarning("Icons: the built-in text shader is missing; icons keep their own colors.");
                }
            }

            return silhouette;
        }
    }

    public static Sprite? Sprite(string name)
    {
        if (Sprites.TryGetValue(name, out var known) && known != null)
        {
            return known;
        }

        var found = Resources.FindObjectsOfTypeAll<Sprite>().FirstOrDefault(sprite => sprite.name == name);
        Sprites[name] = found;
        return found;
    }

    public static TMP_FontAsset? Font(string name)
    {
        if (Fonts.TryGetValue(name, out var known) && known != null)
        {
            return known;
        }

        var found = Resources.FindObjectsOfTypeAll<TMP_FontAsset>().FirstOrDefault(font => font.name == name);
        Fonts[name] = found;
        return found;
    }
}

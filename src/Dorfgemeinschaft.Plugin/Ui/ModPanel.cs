using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>
/// Shared pieces of the mod's small on-screen panels (Unity's immediate-mode GUI, drawn on top of
/// the game). The game ships a stripped Unity: only some overloads of GUI and GUILayout exist
/// (mostly those taking a GUIContent). The build checks this (tools/StrippingCheck). Also remembers whether the pointer is over a panel, because the game underneath
/// receives the same click and must not place a tile there.
/// </summary>
internal static class ModPanel
{
    /// <summary>Panels are laid out for a 1080 pixel high screen and scaled to the real one.</summary>
    private const float ReferenceHeight = 1080f;

    private static int pointerFrame = -1;

    /// <summary>True if the pointer was over one of the mod's panels in this or the previous frame.</summary>
    public static bool PointerIsOverPanel => Time.frameCount - pointerFrame <= 1;

    public static float Scale => Mathf.Max(1f, Screen.height / ReferenceHeight);

    /// <summary>Call first in OnGUI: scales everything that follows.</summary>
    public static void Begin() => GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1f));

    /// <summary>
    /// Dark backing for text over the landscape. The skin's box is half transparent and too light
    /// for colored text on the game's bright scenery; drawn twice it is dark enough (the stripped
    /// Unity has no way to draw a texture of our own).
    /// </summary>
    public static void Backing(Rect area)
    {
        GUI.Box(area, GUIContent.none, GUI.skin.box);
        GUI.Box(area, GUIContent.none, GUI.skin.box);
    }

    /// <summary>Call for every panel drawn, with its rectangle in panel coordinates.</summary>
    public static void Track(Rect panel)
    {
        if (Event.current != null && panel.Contains(Event.current.mousePosition))
        {
            pointerFrame = Time.frameCount;
        }
    }
}

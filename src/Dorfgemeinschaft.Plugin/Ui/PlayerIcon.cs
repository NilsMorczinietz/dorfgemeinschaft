using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>Which icon stands in front of a name.</summary>
internal enum PlayerIconKind
{
    /// <summary>The game's little house: it is the host's village the others join.</summary>
    Host,

    /// <summary>A head-and-shoulders figure.</summary>
    Player,

    /// <summary>Two figures, one behind the other: "Multiplayer".</summary>
    Group,
}

/// <summary>
/// The icons in front of names and on the multiplayer tab. The game has no person icon, so the
/// figures are made of its round sprite. All are drawn as one-colored silhouettes; <see cref="Color"/>
/// sets that color (the rear figure of the group a little paler, so the two stay apart).
/// </summary>
internal sealed class PlayerIcon
{
    private const float RearAlpha = 0.6f;

    private readonly List<(Image Part, float Alpha)> parts = new List<(Image Part, float Alpha)>();

    /// <summary>The icon's drawing area, of a fixed size in the middle of <see cref="Root"/>.</summary>
    private readonly RectTransform box;

    private PlayerIcon(GameObject root, RectTransform box)
    {
        Root = root;
        this.box = box;
    }

    public GameObject Root { get; }

    /// <summary>Width of the icon for a given height (the group is wider).</summary>
    public static float WidthFor(PlayerIconKind kind, float size) => kind == PlayerIconKind.Group ? size * 1.45f : size;

    /// <param name="size">Height of the icon (and width, but for the group).</param>
    public static PlayerIcon Create(Transform parent, float size, PlayerIconKind kind)
    {
        var root = new GameObject(kind + "Icon", typeof(RectTransform), typeof(LayoutElement));
        root.layer = parent.gameObject.layer;
        root.transform.SetParent(parent, false);
        var layout = root.GetComponent<LayoutElement>();
        layout.minWidth = layout.preferredWidth = WidthFor(kind, size);
        layout.minHeight = layout.preferredHeight = size;
        layout.flexibleWidth = 0f;
        layout.flexibleHeight = 0f;

        // A layout may stretch the root (a menu row makes it as tall as the row); the parts are
        // placed in a box of the icon's own size, so the figure keeps its proportions.
        var boxObject = new GameObject("Box", typeof(RectTransform));
        boxObject.layer = root.layer;
        var box = (RectTransform)boxObject.transform;
        box.SetParent(root.transform, false);
        box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
        box.pivot = new Vector2(0.5f, 0.5f);
        box.sizeDelta = new Vector2(WidthFor(kind, size), size);
        box.anchoredPosition = Vector2.zero;
        var icon = new PlayerIcon(root, box);

        var round = GameAssets.Sprite(GameAssets.Circle);
        if (kind == PlayerIconKind.Host || round == null)
        {
            icon.Part(GameAssets.Sprite(GameAssets.HouseIcon) ?? round, Vector2.zero, Vector2.one, 1f, Image.Type.Simple);
            return icon;
        }

        if (kind == PlayerIconKind.Group)
        {
            // The rear figure, smaller and to the right; the front one overlaps it.
            icon.Figure(round, new Rect(0.42f, 0.08f, 0.58f, 0.8f), RearAlpha);
            icon.Figure(round, new Rect(0f, 0f, 0.69f, 1f), 1f);
            return icon;
        }

        icon.Figure(round, new Rect(0f, 0f, 1f, 1f), 1f);
        return icon;
    }

    public Color Color
    {
        set
        {
            foreach (var (part, alpha) in parts)
            {
                part.color = new Color(value.r, value.g, value.b, value.a * alpha);
            }
        }
    }

    /// <summary>A head over rounded shoulders (the upper part of a wide circle), within <paramref name="area"/> of the icon.</summary>
    private void Figure(Sprite round, Rect area, float alpha)
    {
        Vector2 At(float x, float y) => new Vector2(area.x + (x * area.width), area.y + (y * area.height));

        Part(round, At(0.29f, 0.55f), At(0.71f, 0.97f), alpha, Image.Type.Simple);
        var shoulders = Part(round, At(0.08f, -0.42f), At(0.92f, 0.47f), alpha, Image.Type.Filled);
        shoulders.fillMethod = Image.FillMethod.Vertical;
        shoulders.fillOrigin = 1; // top
        shoulders.fillAmount = 0.53f;
    }

    /// <summary>One image of the icon, placed by anchors within the icon's box (0 to 1).</summary>
    private Image Part(Sprite? sprite, Vector2 min, Vector2 max, float alpha, Image.Type type)
    {
        var part = new GameObject("Part", typeof(RectTransform), typeof(Image));
        part.layer = Root.layer;
        var rect = (RectTransform)part.transform;
        rect.SetParent(box, false);
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        var image = part.GetComponent<Image>();
        image.sprite = sprite;
        image.type = type;
        image.preserveAspect = true;
        image.raycastTarget = false;
        image.material = GameAssets.Silhouette;
        parts.Add((image, alpha));
        return image;
    }
}

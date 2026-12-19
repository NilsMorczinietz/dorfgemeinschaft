using Dorfromantik.UI;
using Dorfromantik.UI.Components;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>
/// The parts of the game's save card (<c>SaveGameUi</c>, see docs/game-internals.md) the menu's
/// group cards are made of: the picture (a save game's screenshot, here the group's board), the
/// big line at the bottom (a save game's score, here the group's name), the line that fades in over
/// the picture (a save game's date, here who plays in the group) and the delete hexagon.
/// </summary>
internal static class SaveCardParts
{
    private const string Card = "Card";
    private const string DropShadow = "Dropshadow_Container";
    private const string SelectablePath = "Card/UI_Selectable";
    private const string Picture = "Card/Image_Mask/Image_Screenshot_Raw";
    private const string DefaultPicture = "Card/Image_Mask/Image_Screenshot";
    private const string Shade = "Card/Image_Mask/Gradientshadow";
    private const string Border = "Card/Image_Mask/Image_Border_Selected";
    private const string Buttons = "Card/ButtonContainer";
    private const string Delete = "Card/ButtonContainer/Container_Delete";
    private const string Save = "Card/ButtonContainer/Container_Save";
    private const string Line = "Card/LastPlayedLabel";
    private const string Name = "Card/Score";

    /// <summary>Whether a save card of this build of the game has everything the group cards use.</summary>
    public static bool IsComplete(Transform root) =>
        root.Find(Card) != null
        && root.Find(Picture)?.GetComponent<RawImage>() != null
        && root.Find(DefaultPicture)?.GetComponent<Image>() != null
        && root.Find(Buttons)?.GetComponent<CanvasGroup>() != null
        && root.Find(Delete)?.GetComponentInChildren<UiIconButton>(true) != null
        && root.Find(Line)?.GetComponent<TextMeshProUGUI>() != null
        && root.Find(Name)?.GetComponent<TextMeshProUGUI>() != null;

    /// <summary>The save card inside <paramref name="holder"/> (or the holder itself); null without one.</summary>
    public static Transform? FindCard(Transform holder)
    {
        foreach (var part in holder.GetComponentsInChildren<Transform>(true))
        {
            if (part.Find(Name) != null && part.Find(Picture) != null)
            {
                return part;
            }
        }

        return null;
    }

    /// <summary>Once, on the template: the game's workings out, the mod's in (for a card that only shows, no button and no motion).</summary>
    public static void Prepare(GameObject root, bool interactive = true)
    {
        // It would report to the save game behind it, which there is none of.
        if (root.transform.Find(SelectablePath) is { } selectable)
        {
            foreach (var behaviour in selectable.GetComponents<UiSelectable>())
            {
                Object.DestroyImmediate(behaviour);
            }
        }

        if (root.transform.Find(Save) is { } save)
        {
            Object.DestroyImmediate(save.gameObject);
        }

        if (!interactive && root.transform.Find(Buttons) is { } buttons)
        {
            buttons.gameObject.SetActive(false);
        }

        if (interactive)
        {
            // Pointer, keyboard and gamepad reach the card as one button; the picture catches the pointer.
            var button = root.GetComponent<Button>();
            if (button == null)
            {
                button = root.AddComponent<Button>();
            }

            button.transition = Selectable.Transition.None;
        }

        var name = root.transform.Find(Name).GetComponent<TextMeshProUGUI>();
        name.richText = false;
        name.enableAutoSizing = true;
        name.fontSizeMin = 20f;
        name.fontSizeMax = 40f;
        name.enableWordWrapping = true;
        name.overflowMode = TextOverflowModes.Ellipsis;

        // Up to two lines standing on the separator, where the save game's date has one.
        var line = root.transform.Find(Line).GetComponent<TextMeshProUGUI>();
        line.richText = false;
        line.enableAutoSizing = true;
        line.fontSizeMin = 16f;
        line.fontSizeMax = 26f;
        line.enableWordWrapping = true;
        line.overflowMode = TextOverflowModes.Ellipsis;
        line.alignment = TextAlignmentOptions.Bottom;
        var area = line.rectTransform;
        var bottom = area.anchoredPosition.y - (area.rect.height * area.pivot.y);
        if (area.rect.height <= 0f)
        {
            bottom = area.anchoredPosition.y - (area.sizeDelta.y * area.pivot.y);
        }

        area.pivot = new Vector2(area.pivot.x, 0f);
        area.anchoredPosition = new Vector2(area.anchoredPosition.x, bottom + 6f);
        area.sizeDelta = new Vector2(area.sizeDelta.x, 62f);

        if (!interactive)
        {
            // As in the game's question: picture and name only, the line and its separator stay hidden.
            if (line.GetComponent<CanvasGroup>() is { } lineGroup)
            {
                lineGroup.alpha = 0f;
            }

            return;
        }

        var motion = root.AddComponent<SaveCardMotion>();
        motion.Attach(
            root.transform.Find(Card),
            root.transform.Find(DropShadow),
            line.GetComponent<CanvasGroup>(),
            root.transform.Find(Buttons).GetComponent<CanvasGroup>(),
            root.transform.Find(Border)?.GetComponent<CanvasGroup>(),
            root.transform.Find(Shade) as RectTransform);
    }

    /// <summary>A placed copy gets its card's name, line, picture and actions.</summary>
    public static void Fill(GameObject copy, MenuCard definition)
    {
        var root = copy.transform;
        var click = definition.Click;
        var button = copy.GetComponent<Button>();
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(() => click());

        Show(root, definition);
        var motion = copy.GetComponent<SaveCardMotion>();
        if (motion != null)
        {
            motion.LineAlwaysShown = definition.Announced;
        }

        var delete = definition.Delete;
        root.Find(Buttons).gameObject.SetActive(delete != null);
        if (delete != null)
        {
            var hexagon = root.Find(Delete).GetComponentInChildren<UiIconButton>(true);
            hexagon.onClick = new UnityEvent<bool>();
            hexagon.onClick.AddListener(_ => delete());
        }
    }

    /// <summary>Name, line and picture of a card; also for the card that only shows (in a question).</summary>
    public static void Show(Transform root, MenuCard definition)
    {
        root.Find(Name).GetComponent<TextMeshProUGUI>().text = definition.Title;
        root.Find(Line).GetComponent<TextMeshProUGUI>().text = definition.Details;

        var picture = root.Find(Picture).GetComponent<RawImage>();
        var texture = definition.Picture;
        picture.gameObject.SetActive(texture != null);
        root.Find(DefaultPicture).gameObject.SetActive(texture == null);
        if (texture != null)
        {
            // Covering the card's picture area whatever its shape, centred and cut where it sticks out: the square
            // cards in the menu cut it at the sides, the wide card in a question at the top and bottom. The fitter
            // follows the area when the layout sizes it later, so the picture never falls short of the frame.
            picture.texture = texture;
            var fitter = picture.GetComponent<AspectRatioFitter>();
            if (fitter == null)
            {
                fitter = picture.gameObject.AddComponent<AspectRatioFitter>();
            }

            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = (float)texture.width / Mathf.Max(texture.height, 1);
            var area = picture.rectTransform;
            area.pivot = new Vector2(0.5f, 0.5f);
            area.anchoredPosition = Vector2.zero;
        }
    }
}

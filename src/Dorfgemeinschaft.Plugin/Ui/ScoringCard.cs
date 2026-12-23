using System.Collections.Generic;
using System.Globalization;
using Dorfgemeinschaft.Hearts;
using Dorfgemeinschaft.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>
/// How a shared game scores, on demand: an icon under the game's menu icon (top left) opens a small
/// card with what gives points and tiles, and closes it again; so does a click on the card. The
/// numbers are read from the running game (those of the hearts from <see cref="HeartValue"/>), never written down here. Drawn on the turn display's
/// canvas, on the interface layer, so clicks and the held tile do not go through to the board.
/// </summary>
internal sealed class ScoringCard
{
    private const float IconSize = 80f;
    private const float CardWidth = 680f;
    private const float NumberWidth = 110f;
    private const float NoteNameWidth = 100f;

    /// <summary>The middle of the game's menu icon, from the left edge.</summary>
    private const float IconCenterX = 75f;
    private const float IconTop = 140f;

    private static readonly Color Soft = new Color(TurnDisplay.Ink.r, TurnDisplay.Ink.g, TurnDisplay.Ink.b, 0.72f);

    private static ScoringCard? current;

    private readonly TMP_FontAsset? bold;
    private readonly TMP_FontAsset? semibold;
    private readonly GameObject icon;
    private readonly Image iconImage;
    private readonly TurnDisplay.Hover iconHover;
    private readonly GameObject card;
    private readonly List<(TextMeshProUGUI Label, UiText Text)> texts = new List<(TextMeshProUGUI, UiText)>();
    private readonly TextMeshProUGUI[] points = new TextMeshProUGUI[4];
    private readonly TextMeshProUGUI[] tiles = new TextMeshProUGUI[4];

    /// <summary>What is about the hearts: only shown in a game that has some of that kind.</summary>
    private readonly List<(GameObject Row, HeartKind Kind)> heartRows = new List<(GameObject, HeartKind)>();
    private bool open;
    private bool wasOver;

    public ScoringCard(RectTransform canvas)
    {
        bold = GameAssets.Font(GameAssets.BoldFont) ?? TMP_Settings.defaultFontAsset;
        semibold = GameAssets.Font(GameAssets.SemiboldFont) ?? bold;

        icon = Box("ScoringIcon", canvas, typeof(Image));
        var iconRect = PlaceTopLeft(icon, IconCenterX - (IconSize / 2f), IconTop);
        iconRect.sizeDelta = new Vector2(IconSize, IconSize);
        iconImage = icon.GetComponent<Image>();
        MakeButton(icon, iconImage);
        iconHover = icon.AddComponent<TurnDisplay.Hover>();

        card = Box("ScoringCard", canvas, typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        PlaceTopLeft(card, IconCenterX + (IconSize / 2f) + 20f, IconTop).sizeDelta = new Vector2(CardWidth, 0f);

        // Behind the content and outside the layout: the sprite's own size would stretch a short card.
        var backdrop = Box("Background", card.transform, typeof(Image), typeof(LayoutElement));
        backdrop.GetComponent<LayoutElement>().ignoreLayout = true;
        var backdropRect = (RectTransform)backdrop.transform;
        backdropRect.anchorMin = Vector2.zero;
        backdropRect.anchorMax = Vector2.one;
        backdropRect.offsetMin = backdropRect.offsetMax = Vector2.zero;
        var background = backdrop.GetComponent<Image>();
        background.color = new Color(1f, 1f, 1f, 0.98f);
        background.sprite = GameAssets.Sprite(GameAssets.CutCornerCard);
        if (background.sprite != null)
        {
            background.type = Image.Type.Sliced;
            background.pixelsPerUnitMultiplier = 9f;
        }

        MakeButton(card, background);
        var layout = card.GetComponent<VerticalLayoutGroup>();
        Arrange(layout, 9f);
        layout.padding = new RectOffset(32, 32, 22, 26);
        card.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        FillCard();

        icon.SetActive(false);
        card.SetActive(false);
        current = this;
    }

    /// <summary>Whether the card is in view, for unattended runs.</summary>
    public static bool IsOpen => current != null && current.card != null && current.card.activeInHierarchy;

    /// <summary>For unattended runs: clicks what lies under a pointer over the icon; false if that is not the icon.</summary>
    public static bool ClickIcon()
    {
        var events = EventSystem.current;
        if (current == null || current.icon == null || !current.icon.activeInHierarchy || events == null)
        {
            return false;
        }

        // On an overlay canvas a position is the pixel on the screen.
        var rect = (RectTransform)current.icon.transform;
        var pointer = new PointerEventData(events) { position = rect.TransformPoint(rect.rect.center) };
        var hits = new List<RaycastResult>();
        events.RaycastAll(pointer, hits);
        return hits.Count > 0 && hits[0].gameObject == current.icon
            && ExecuteEvents.Execute(current.icon, pointer, ExecuteEvents.pointerClickHandler);
    }

    /// <param name="rewards">What the running game rewards; null hides icon and card (no game, or a menu is open).</param>
    public void Update(RewardSystem? rewards)
    {
        var configuration = rewards != null ? rewards.Configuration : null;
        if (configuration == null)
        {
            open = false;
            wasOver = false;
            icon.SetActive(false);
            card.SetActive(false);
            return;
        }

        icon.SetActive(true);
        var over = iconHover.IsOver;
        if (over && !wasOver)
        {
            PlaySound(hover: true);
        }

        wasOver = over;
        iconImage.sprite = ModSprites.Get(over || open ? ModSprites.RulesHover : ModSprites.RulesNormal);
        if (open && !card.activeSelf)
        {
            // Once per opening: neither the language nor the rewards change while the card is in view.
            Write(rewards!, configuration);
        }

        card.SetActive(open);
        if (open)
        {
            // Name tags on the board are made as they are needed, on the same canvas: the card stays above them.
            card.transform.SetAsLastSibling();
        }
    }

    private void Write(RewardSystem rewards, RewardSystemConfiguration configuration)
    {
        foreach (var (label, text) in texts)
        {
            label.text = text == UiText.ScoringNoteHeartText ? Localizer.F(text, Net.NetGame.HeartKey.ToString()) : Localizer.T(text);
        }

        var stock = Net.NetGame.Active?.Hearts?.Stock ?? HeartStock.None;
        foreach (var (row, kind) in heartRows)
        {
            row.SetActive(kind == HeartKind.None ? stock.Total > 0 : stock.Count(kind) > 0);
        }

        var questTiles = configuration.gainQuestRewardTiles ? Mathf.RoundToInt(configuration.questRewardByScore.Evaluate(rewards.Score)) : 0;
        SetRow(0, rewards.CalculateScore(configuration.tileFitScoreCalculationMethod, 1, configuration.tileFitScoreModifier), 0);
        SetRow(1, configuration.perfectPlacementScore, configuration.perfectPlacementTileReward);
        SetRow(2, configuration.questScoreReward, questTiles);
        SetRow(3, configuration.closingQuestScoreReward, questTiles);
    }

    private void SetRow(int row, int score, int gained)
    {
        points[row].text = "+" + score.ToString(CultureInfo.InvariantCulture);
        tiles[row].text = gained > 0 ? "+" + gained.ToString(CultureInfo.InvariantCulture) : "–";
    }

    private void FillCard()
    {
        var head = Row(card.transform);
        Words(head, UiText.ScoringTitle, bold, 28f, TurnDisplay.Ink, 0f);
        Words(head, UiText.ScoringPoints, semibold, 18f, Soft, NumberWidth);
        Words(head, UiText.ScoringTiles, semibold, 18f, Soft, NumberWidth);

        var rows = new[] { UiText.ScoringEdge, UiText.ScoringPerfect, UiText.ScoringQuest, UiText.ScoringFlag };
        for (var i = 0; i < rows.Length; i++)
        {
            var row = Row(card.transform);
            Words(row, rows[i], semibold, 22f, TurnDisplay.Ink, 0f);
            points[i] = Label(row, bold, 24f, TurnDisplay.Ink, NumberWidth, TextAlignmentOptions.BottomRight);
            tiles[i] = Label(row, bold, 24f, TurnDisplay.Ink, NumberWidth, TextAlignmentOptions.BottomRight);
        }

        HeartRow(UiText.ScoringHeart, HeartKind.Red);
        HeartRow(UiText.ScoringHeartGold, HeartKind.Gold);

        var line = Box("Line", card.transform, typeof(Image), typeof(LayoutElement));
        line.GetComponent<Image>().color = new Color(TurnDisplay.Ink.r, TurnDisplay.Ink.g, TurnDisplay.Ink.b, 0.18f);
        line.GetComponent<Image>().raycastTarget = false;
        var lineSize = line.GetComponent<LayoutElement>();
        lineSize.minHeight = lineSize.preferredHeight = 2f;

        Note(UiText.ScoringNoteEdge, UiText.ScoringNoteEdgeText);
        Note(UiText.ScoringNotePerfect, UiText.ScoringNotePerfectText);
        Note(UiText.ScoringNoteQuest, UiText.ScoringNoteQuestText);
        Note(UiText.ScoringNoteFlag, UiText.ScoringNoteFlagText);
        heartRows.Add((Note(UiText.ScoringNoteHeart, UiText.ScoringNoteHeartText), HeartKind.None));
        Note(UiText.ScoringNoteEnd, UiText.ScoringNoteEndText);
    }

    private void HeartRow(UiText text, HeartKind kind)
    {
        var row = Row(card.transform);
        Words(row, text, semibold, 22f, TurnDisplay.Ink, 0f);
        Label(row, bold, 24f, TurnDisplay.Ink, NumberWidth, TextAlignmentOptions.BottomRight).text = "+" + HeartValue.PerEdge(kind).ToString(CultureInfo.InvariantCulture);
        Label(row, bold, 24f, TurnDisplay.Ink, NumberWidth, TextAlignmentOptions.BottomRight).text = "–";
        heartRows.Add((row.gameObject, kind));
    }

    private GameObject Note(UiText name, UiText text)
    {
        var row = Row(card.transform);
        var title = Label(row, bold, 19f, TurnDisplay.Ink, NoteNameWidth, TextAlignmentOptions.TopLeft);
        texts.Add((title, name));
        var body = Label(row, semibold, 19f, Soft, 0f, TextAlignmentOptions.TopLeft);
        body.enableWordWrapping = true;
        texts.Add((body, text));
        return row.gameObject;
    }

    /// <param name="width">A fixed column on the right; 0 takes the space that is left, written from the left.</param>
    private void Words(Transform row, UiText text, TMP_FontAsset? font, float size, Color color, float width) =>
        texts.Add((Label(row, font, size, color, width, width > 0f ? TextAlignmentOptions.BottomRight : TextAlignmentOptions.BottomLeft), text));

    private static Transform Row(Transform parent)
    {
        var row = Box("Row", parent, typeof(HorizontalLayoutGroup));
        var layout = row.GetComponent<HorizontalLayoutGroup>();
        Arrange(layout, 8f);

        // Every label as tall as its row, so small and large words can share a line at the bottom.
        layout.childForceExpandHeight = true;
        return row.transform;
    }

    private static TextMeshProUGUI Label(Transform row, TMP_FontAsset? font, float size, Color color, float width, TextAlignmentOptions alignment)
    {
        var holder = Box("Label", row, typeof(TextMeshProUGUI), typeof(LayoutElement));
        var element = holder.GetComponent<LayoutElement>();
        element.minWidth = element.preferredWidth = width;
        element.flexibleWidth = width > 0f ? 0f : 1f;
        var label = holder.GetComponent<TextMeshProUGUI>();
        label.font = font;
        label.fontSize = size;
        label.color = color;
        label.alignment = alignment;
        label.enableWordWrapping = false;
        label.raycastTarget = false;
        return label;
    }

    private static void Arrange(HorizontalOrVerticalLayoutGroup layout, float spacing)
    {
        layout.spacing = spacing;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        if (layout is VerticalLayoutGroup)
        {
            layout.childForceExpandWidth = true;
        }
    }

    private void MakeButton(GameObject target, Image image)
    {
        var button = target.AddComponent<Button>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.None;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() =>
        {
            open = !open;
            PlaySound(hover: false);

            // At once, not with the next frame: the card is what the click is about.
            Update(Net.NetGame.Active?.Rewards);
        });
    }

    /// <summary>The sounds of the game's own menu icon next to it.</summary>
    public static void PlaySound(bool hover)
    {
        var game = OverwritingSingleton<IngameUi>.Instance;
        var source = game != null ? game.menuButton : null;
        var sound = source == null ? null : hover ? source.hoverSound : source.clickSound;
        if (sound != null && AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayGlobalSound(sound);
        }
    }

    private static RectTransform PlaceTopLeft(GameObject target, float x, float y)
    {
        var rect = (RectTransform)target.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        return rect;
    }

    private static GameObject Box(string name, Transform parent, params System.Type[] parts)
    {
        var box = new GameObject(name, parts) { layer = GameAssets.InterfaceLayer };
        box.transform.SetParent(parent, false);
        return box;
    }
}

using System.Collections.Generic;
using System.Globalization;
using Dorfgemeinschaft.Hearts;
using Dorfgemeinschaft.Plugin.Net;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>
/// The hearts the players of a shared game have left, at the right edge of the screen under the game's challenges:
/// for each kind the number and the wooden heart, written like the game's score with its crown, on nothing. The player on
/// turn clicks one to put it on the tile in hand (it is then drawn larger) and once more to take it back; for the others,
/// and when none is left, they are pale.
/// </summary>
internal sealed class HeartStockDisplay
{
    private const float IconSize = 58f;
    private const float NumberSize = 40f;

    /// <summary>Between the game's challenges (or its score) and the hearts, and to the right edge without either.</summary>
    private const float Gap = 22f;
    private const float RightMargin = 30f;
    private const float TopMargin = 250f;

    /// <summary>How often a part of the interface that is missing is looked for.</summary>
    private const float SearchSeconds = 1f;

    private const float InHandScale = 1.25f;
    private const float HoverScale = 1.1f;

    private static HeartStockDisplay? current;

    private readonly RectTransform root;
    private readonly RectTransform canvas;
    private readonly Entry[] entries;
    private readonly Vector3[] corners = new Vector3[4];
    private SessionQuestBar? challenges;
    private ScoreUI? score;
    private NetGame? shownGame;
    private float nextSearch;

    public HeartStockDisplay(RectTransform canvas)
    {
        this.canvas = canvas;
        var holder = new GameObject("HeartStock", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter)) { layer = GameAssets.InterfaceLayer };
        root = (RectTransform)holder.transform;
        root.SetParent(canvas, false);
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(1f, 1f);
        Arrange(holder.GetComponent<HorizontalLayoutGroup>(), 26f);
        var fitter = holder.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        entries = new[] { new Entry(root, HeartKind.Red, ModSprites.HeartRed), new Entry(root, HeartKind.Gold, ModSprites.HeartGold) };
        holder.SetActive(false);
        current = this;
    }

    /// <summary>For unattended runs: clicks what lies under a pointer over the heart of this kind; false if that is not the heart.</summary>
    public static bool Click(HeartKind kind)
    {
        var events = EventSystem.current;
        if (current == null || current.root == null || events == null)
        {
            return false;
        }

        foreach (var entry in current.entries)
        {
            if (entry.Kind != kind || !entry.Root.activeInHierarchy)
            {
                continue;
            }

            // On an overlay canvas a position is the pixel on the screen.
            var rect = (RectTransform)entry.Root.transform;
            var pointer = new PointerEventData(events) { position = rect.TransformPoint(rect.rect.center) };
            var hits = new List<RaycastResult>();
            events.RaycastAll(pointer, hits);
            return hits.Count > 0 && hits[0].gameObject == entry.Root && ExecuteEvents.Execute(entry.Root, pointer, ExecuteEvents.pointerClickHandler);
        }

        return false;
    }

    /// <param name="net">The running game while its board is in view; null hides the hearts.</param>
    public void Update(NetGame? net)
    {
        // The explanation of a challenge opens where the hearts are: they make room for it.
        var stock = net?.Hearts?.Stock ?? HeartStock.None;
        if (net == null || stock.Total == 0 || !Place(net))
        {
            root.gameObject.SetActive(false);
            return;
        }

        root.gameObject.SetActive(true);
        foreach (var entry in entries)
        {
            entry.Show(net, stock.Count(entry.Kind) > 0);
        }
    }

    /// <summary>Under the challenges, else under the score, with their right edge. False while a challenge is explained there.</summary>
    private bool Place(NetGame net)
    {
        if (net != shownGame || ((challenges == null || score == null) && Time.realtimeSinceStartup >= nextSearch))
        {
            shownGame = net;
            nextSearch = Time.realtimeSinceStartup + SearchSeconds;
            challenges = Object.FindObjectOfType<SessionQuestBar>();
            score = Object.FindObjectOfType<ScoreUI>();
        }

        if (challenges != null && challenges.tooltip != null && challenges.tooltip.gameObject.activeInHierarchy)
        {
            return false;
        }

        var found = false;
        float bottom = 0f, right = 0f;
        void Below(RectTransform part)
        {
            part.GetWorldCorners(corners);
            bottom = found ? Mathf.Min(bottom, corners[0].y) : corners[0].y;
            right = found ? Mathf.Max(right, corners[2].x) : corners[2].x;
            found = true;
        }

        if (challenges != null && challenges.sessionQuestContainer != null && challenges.sessionQuestContainer.gameObject.activeInHierarchy)
        {
            foreach (Transform bubble in challenges.sessionQuestContainer)
            {
                if (bubble.gameObject.activeSelf)
                {
                    Below((RectTransform)bubble);
                }
            }
        }

        if (!found && score != null && score.scoreLabel != null && score.scoreLabel.gameObject.activeInHierarchy)
        {
            Below(score.scoreLabel.rectTransform);
        }

        if (!found)
        {
            root.anchoredPosition = new Vector2(-RightMargin, -TopMargin);
            return true;
        }

        // Both canvases are overlays: a position is a pixel of the screen. The game slides its corner in and out.
        var scale = canvas.lossyScale.x;
        root.position = new Vector3(right, bottom - (Gap * scale), 0f);
        return true;
    }

    private static void Arrange(HorizontalLayoutGroup layout, float spacing)
    {
        layout.spacing = spacing;
        layout.childAlignment = TextAnchor.MiddleRight;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = layout.childForceExpandHeight = false;
    }

    /// <summary>One kind of heart: the number and the block.</summary>
    private sealed class Entry
    {
        private readonly TextMeshProUGUI number;
        private readonly Image heart;
        private readonly CanvasGroup group;
        private readonly TurnDisplay.Hover hover;

        public Entry(Transform parent, HeartKind kind, string picture)
        {
            Kind = kind;
            Root = new GameObject("Hearts" + kind, typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(CanvasGroup)) { layer = GameAssets.InterfaceLayer };
            Root.transform.SetParent(parent, false);
            Arrange(Root.GetComponent<HorizontalLayoutGroup>(), 8f);
            group = Root.GetComponent<CanvasGroup>();

            // Not seen, only there to be clicked: number and heart as one.
            var surface = Root.GetComponent<Image>();
            surface.color = Color.clear;
            var button = Root.AddComponent<Button>();
            button.targetGraphic = surface;
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => NetGame.Active?.ToggleHeart(kind));
            hover = Root.AddComponent<TurnDisplay.Hover>();

            var label = new GameObject("Number", typeof(RectTransform), typeof(TextMeshProUGUI)) { layer = GameAssets.InterfaceLayer };
            label.transform.SetParent(Root.transform, false);
            number = label.GetComponent<TextMeshProUGUI>();
            number.font = GameAssets.Font(GameAssets.BoldFont) ?? TMP_Settings.defaultFontAsset;
            number.fontSize = NumberSize;
            number.color = Color.white;
            number.alignment = TextAlignmentOptions.MidlineRight;
            number.enableWordWrapping = false;
            number.raycastTarget = false;

            var icon = new GameObject("Heart", typeof(RectTransform), typeof(Image), typeof(LayoutElement)) { layer = GameAssets.InterfaceLayer };
            icon.transform.SetParent(Root.transform, false);
            var size = icon.GetComponent<LayoutElement>();
            size.minWidth = size.preferredWidth = size.minHeight = size.preferredHeight = IconSize;
            heart = icon.GetComponent<Image>();
            heart.sprite = ModSprites.Get(picture);
            heart.preserveAspect = true;
            heart.raycastTarget = false;
        }

        public HeartKind Kind { get; }

        public GameObject Root { get; }

        /// <param name="had">Whether the game began with hearts of this kind.</param>
        public void Show(NetGame net, bool had)
        {
            Root.SetActive(had);
            if (!had)
            {
                return;
            }

            var inHand = net.HeartInHand == Kind;
            var left = net.Hearts!.Left.Count(Kind) - (inHand ? 1 : 0);
            var usable = net.CanTakeHeart && (inHand || left > 0);
            number.text = left.ToString(CultureInfo.InvariantCulture);
            group.alpha = inHand || usable ? 1f : left > 0 ? 0.6f : 0.35f;
            var goal = inHand ? InHandScale : usable && hover.IsOver ? HoverScale : 1f;
            var scale = Mathf.MoveTowards(heart.rectTransform.localScale.x, goal, Time.unscaledDeltaTime * 2.5f);
            heart.rectTransform.localScale = new Vector3(scale, scale, 1f);
        }
    }
}

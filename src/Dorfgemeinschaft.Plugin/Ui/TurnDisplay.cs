using System;
using System.Collections.Generic;
using Dorfgemeinschaft.Localization;
using Dorfgemeinschaft.Net;
using Dorfgemeinschaft.Plugin.Net;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>
/// Whose turn it is, as one quiet row at the top edge of the screen: a white chip per player in
/// the game's hexagon shape and font, with the house for the host and a figure for the others.
/// The player on turn is plain white, the others pale; only the names are written, so nothing
/// changes size from turn to turn. A click on a name brings that player's spot into view. After a
/// game the same place tells for a while how it ended. Before the game has begun (a lobby is open
/// but nobody started it) the same place says so, with the way to the multiplayer menu and out of
/// the lobby: the board behind the menu cannot be played meanwhile. Name tags on the board come from
/// <see cref="BoardMarks"/>.
/// Built with uGUI on an overlay canvas of its own that scales like the game's interface;
/// the game's main menu (a higher canvas) covers it.
/// </summary>
internal sealed class TurnDisplay : MonoBehaviour
{
    public const float ChipHeight = 54f;

    private const float TopMargin = 25f;
    private const float OutcomeSeconds = 20f;

    /// <summary>The widest text of a note on the board: clear of the game's tree icon (left) and score (right) at 16:10.</summary>
    private const float MaxNoticeWidth = 1150f;
    private const float RetrySeconds = 2f;
    private const int MaxNameLength = 18;

    /// <summary>The dark text color of the game's light buttons.</summary>
    public static readonly Color Ink = new Color32(0x18, 0x18, 0x18, 0xFF);

    /// <summary>The chip of the player on turn, and the board's name tags.</summary>
    public static readonly Look Active = new Look(new Color(1f, 1f, 1f, 0.95f), Ink);

    /// <summary>Name tags where players not on turn point: paler than the tile's tag, still easy to spot.</summary>
    public static readonly Look Pointing = new Look(new Color(1f, 1f, 1f, 0.62f), new Color(Ink.r, Ink.g, Ink.b, 0.8f));

    /// <summary>The brick red of the roofs on the game's tiles: a ping lights the name tag up in it.</summary>
    public static readonly Color PingRed = new Color32(0xD4, 0x55, 0x3F, 0xFF);

    /// <summary>The name tag of a player who just pinged.</summary>
    public static readonly Look Ping = new Look(PingRed, Color.white);

    private static readonly Look Waiting = new Look(new Color(1f, 1f, 1f, 0.45f), new Color(Ink.r, Ink.g, Ink.b, 0.6f));
    private static readonly Look Gone = new Look(new Color(1f, 1f, 1f, 0.2f), new Color(Ink.r, Ink.g, Ink.b, 0.35f));

    private const float LobbyButtonHeight = 46f;

    private readonly List<Chip> chips = new List<Chip>();
    private RectTransform? row;
    private Chip? notice;
    private RectTransform? lobbyCard;
    private Chip? lobbyText;
    private Chip? lobbyMenu;
    private Chip? lobbyLeave;
    private NetGame? lobbyShown;
    private BoardMarks? marks;
    private ScoringCard? scoring;
    private HeartPieces? hearts;
    private HeartStockDisplay? heartStock;
    private ChipFactory? factory;
    private float nextAttempt;

    /// <summary>Set by a menu that tells how the game ended itself; the display then stays away.</summary>
    public static bool OutcomeShownElsewhere { get; set; }

    public static void Launch()
    {
        var holder = new GameObject(Plugin.Name + ".TurnDisplay") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(holder);
        holder.AddComponent<TurnDisplay>();
    }

    /// <summary>Names stay short enough for four chips in a row.</summary>
    public static string ShortName(string name) =>
        name.Length <= MaxNameLength ? name : name.Substring(0, MaxNameLength - 1).TrimEnd() + "…";

    private void Update()
    {
        if (factory == null)
        {
            TryBuild();
            return;
        }

        var net = NetGame.Active;
        var beforeStart = net != null && !net.IsPlaying && !net.IsCatchingUp;
        if (net != null && (net.IsPlaying || net.IsCatchingUp))
        {
            ShowSeats(net);
        }
        else if (net == null && OutcomeVisible())
        {
            // Only the short sentence: the line must stay between the game's icons in the corners.
            var outcome = NetGame.LastOutcome;
            var headline = outcome.Headline(Localizer.Language);
            ShowNotice(outcome.Kind == OutcomeKind.GameOver ? Localizer.T(UiText.OutcomeTitle) + " · " + headline : headline);
        }
        else
        {
            row!.gameObject.SetActive(false);
        }

        // The multiplayer menu draws the note in the game's question panel; this is the plain stand-in.
        var drawnElsewhere = MultiplayerMenu.Instance != null && MultiplayerMenu.Instance.DrawsBoardNotice;
        ShowLobby(beforeStart && BoardInView() && !drawnElsewhere ? net : null);
        marks!.Update(net);
        hearts!.Update(net);
        heartStock!.Update(net != null && net.IsPlaying && !net.IsCatchingUp && BoardInView() ? net : null);
        scoring!.Update(net != null && (net.IsPlaying || net.IsCatchingUp) && BoardInView() ? net.Rewards : null);
    }

    private static bool OutcomeVisible() =>
        NetGame.LastOutcome.Kind != OutcomeKind.None && !OutcomeShownElsewhere
        && Time.realtimeSinceStartup - NetGame.LastOutcomeTime < OutcomeSeconds;

    private void TryBuild()
    {
        if (Time.realtimeSinceStartup < nextAttempt)
        {
            return;
        }

        nextAttempt = Time.realtimeSinceStartup + RetrySeconds;
        var created = ChipFactory.Create();
        if (created == null)
        {
            return;
        }

        factory = created;
        var rowObject = new GameObject("TurnRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
        rowObject.layer = GameAssets.InterfaceLayer;
        row = (RectTransform)rowObject.transform;
        row.SetParent(factory.Canvas, false);
        row.anchorMin = row.anchorMax = new Vector2(0.5f, 1f);
        row.pivot = new Vector2(0.5f, 1f);
        row.anchoredPosition = new Vector2(0f, -TopMargin);
        var layout = rowObject.GetComponent<HorizontalLayoutGroup>();
        layout.spacing = 12f;
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        var fitter = rowObject.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        notice = factory.Chip(row, ChipHeight, 28f, icon: null);
        notice.LimitWidth(MaxNoticeWidth);
        marks = new BoardMarks(factory);
        hearts = new HeartPieces();
        heartStock = new HeartStockDisplay(factory.Canvas);
        scoring = new ScoringCard(factory.Canvas);
        rowObject.SetActive(false);
        BuildLobbyCard();
    }

    /// <summary>The note before the start: one line, and below it the two ways on.</summary>
    private void BuildLobbyCard()
    {
        var card = new GameObject("LobbyCard", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        card.layer = GameAssets.InterfaceLayer;
        lobbyCard = (RectTransform)card.transform;
        lobbyCard.SetParent(factory!.Canvas, false);
        lobbyCard.anchorMin = lobbyCard.anchorMax = new Vector2(0.5f, 1f);
        lobbyCard.pivot = new Vector2(0.5f, 1f);
        lobbyCard.anchoredPosition = new Vector2(0f, -TopMargin);
        var layout = card.GetComponent<VerticalLayoutGroup>();
        layout.spacing = 12f;
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        var fitter = card.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        lobbyText = factory.Chip(lobbyCard, ChipHeight, 28f, icon: null);
        var buttons = new GameObject("Buttons", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        buttons.layer = GameAssets.InterfaceLayer;
        buttons.transform.SetParent(lobbyCard, false);
        var buttonLayout = buttons.GetComponent<HorizontalLayoutGroup>();
        buttonLayout.spacing = 12f;
        buttonLayout.childAlignment = TextAnchor.MiddleCenter;
        buttonLayout.childControlWidth = true;
        buttonLayout.childControlHeight = true;
        buttonLayout.childForceExpandWidth = false;
        buttonLayout.childForceExpandHeight = false;
        lobbyMenu = factory.Chip(buttons.transform, LobbyButtonHeight, 24f, icon: null);
        lobbyMenu.Clickable(() => MultiplayerMenu.Instance?.Open());
        lobbyLeave = factory.Chip(buttons.transform, LobbyButtonHeight, 24f, icon: null);
        lobbyLeave.Clickable(() => lobbyShown?.Leave());
        card.SetActive(false);
    }

    /// <summary>True while the board is in view: the game's main menu is closed.</summary>
    private static bool BoardInView()
    {
        var menu = MainMenuUi.Instance;
        return menu == null || menu.ActiveScreen == MainMenuScreenType.None;
    }

    /// <param name="table">The table that has not started yet; null hides the note.</param>
    private void ShowLobby(NetGame? table)
    {
        lobbyShown = table;
        if (table == null)
        {
            lobbyCard!.gameObject.SetActive(false);
            return;
        }

        lobbyCard!.gameObject.SetActive(true);
        var inLobby = table.InLobby || table.Seats.Count == 0;
        var text = table.Seats.Count == 0 ? UiText.Connecting
            : !table.InLobby ? UiText.SettingUpGame
            : UiText.BoardNotStarted;
        lobbyText!.Set(Localizer.T(text), Active);
        lobbyMenu!.Root.transform.parent.gameObject.SetActive(inLobby);
        lobbyMenu.Set(Localizer.T(UiText.BoardOpenMenu), Active);
        lobbyLeave!.Set(Localizer.T(UiText.BoardLeaveLobby), Active);
    }

    private void ShowNotice(string text)
    {
        row!.gameObject.SetActive(true);
        foreach (var chip in chips)
        {
            chip.Root.SetActive(false);
        }

        notice!.Root.SetActive(true);
        notice.Set(text, Active);
    }

    private void ShowSeats(NetGame net)
    {
        row!.gameObject.SetActive(true);
        notice!.Root.SetActive(false);
        var seats = net.Seats;
        while (chips.Count < seats.Count)
        {
            // A click on a name brings that player's spot into view.
            var seatIndex = chips.Count;
            var chip = factory!.Chip(row, ChipHeight, 28f, icon: seatIndex == 0);
            chip.Clickable(() => NetGame.Active?.FocusOnPlayer(seatIndex));
            chips.Add(chip);
        }

        for (var i = 0; i < chips.Count; i++)
        {
            var chip = chips[i];
            if (i >= seats.Count)
            {
                chip.Root.SetActive(false);
                continue;
            }

            var seat = seats[i];
            chip.Root.SetActive(true);
            var look = seat.Status == SeatStatus.Left ? Gone
                : seat.Index == net.CurrentPlayer && net.IsPlaying && !net.IsCatchingUp ? Active
                : Waiting;
            chip.Set(ShortName(seat.Name), look);
        }
    }

    private void OnDestroy()
    {
        // At shutdown Unity may have destroyed the canvas first.
        if (factory != null && factory.Canvas != null)
        {
            Destroy(factory.Canvas.gameObject);
        }
    }

    /// <summary>How a chip is drawn: its white and the dark of its icon and text.</summary>
    internal readonly struct Look
    {
        public Look(Color fill, Color ink)
        {
            Fill = fill;
            Ink = ink;
        }

        public Color Fill { get; }

        public Color Ink { get; }
    }

    /// <summary>One chip: a hexagon with an optional player icon and a text, updated in place.</summary>
    internal sealed class Chip
    {
        private readonly Image background;
        private readonly PlayerIcon? icon;
        private readonly TextMeshProUGUI label;
        private readonly LayoutElement labelSize;
        private Hover? hover;

        public Chip(GameObject root, Image background, PlayerIcon? icon, TextMeshProUGUI label)
        {
            Root = root;
            this.background = background;
            this.icon = icon;
            this.label = label;
            labelSize = label.gameObject.AddComponent<LayoutElement>();
        }

        public GameObject Root { get; }

        private float maxLabelWidth = float.MaxValue;

        /// <summary>A longer text ends in "…" instead of growing the chip past this width.</summary>
        public void LimitWidth(float width)
        {
            maxLabelWidth = width;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Ellipsis;
        }

        /// <summary>Makes the chip a button, darkening a little under the pointer like the game's buttons.</summary>
        public void Clickable(Action click)
        {
            background.raycastTarget = true;
            var button = Root.AddComponent<Button>();
            button.targetGraphic = background;
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() => click());
            hover = Root.AddComponent<Hover>();
        }

        public void Set(string text, Look look)
        {
            if (label.text != text)
            {
                // The chip is exactly as wide as its name needs.
                label.text = text;
                labelSize.preferredWidth = Mathf.Min(Mathf.Ceil(label.GetPreferredValues(text).x), maxLabelWidth);
            }

            // Under the pointer a clickable chip darkens a little, like the game's buttons.
            var fill = look.Fill;
            background.color = hover != null && hover.IsOver ? new Color(fill.r * 0.86f, fill.g * 0.86f, fill.b * 0.86f, Mathf.Max(fill.a, 0.8f)) : fill;
            label.color = look.Ink;
            if (icon != null)
            {
                icon.Color = look.Ink;
            }
        }
    }

    /// <summary>Whether the pointer is over a chip.</summary>
    internal sealed class Hover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public bool IsOver { get; private set; }

        public void OnPointerEnter(PointerEventData eventData) => IsOver = true;

        public void OnPointerExit(PointerEventData eventData) => IsOver = false;

        private void OnDisable() => IsOver = false;
    }

    /// <summary>Makes chips from the game's hexagon, icons and font, on the display's canvas.</summary>
    internal sealed class ChipFactory
    {
        private readonly TMP_FontAsset font;
        private readonly Sprite? hexagon;
        private readonly float referencePixelsPerUnit;
        private readonly Canvas canvasComponent;

        private ChipFactory(RectTransform canvas, TMP_FontAsset font, float referencePixelsPerUnit)
        {
            Canvas = canvas;
            canvasComponent = canvas.GetComponent<Canvas>();
            this.font = font;
            this.referencePixelsPerUnit = referencePixelsPerUnit;
            hexagon = GameAssets.Sprite(GameAssets.Hexagon);
        }

        public RectTransform Canvas { get; }

        /// <summary>Screen pixels per canvas unit.</summary>
        public float Scale => canvasComponent.scaleFactor;

        /// <summary>Null while the game's font is not loaded yet.</summary>
        public static ChipFactory? Create()
        {
            var font = GameAssets.Font(GameAssets.BoldFont) ?? TMP_Settings.defaultFontAsset;
            if (font == null)
            {
                return null;
            }

            // On the interface layer, so the game's board input ignores pointers over the mod's chips.
            var canvasObject = new GameObject(Plugin.Name + "_TurnCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.layer = GameAssets.InterfaceLayer;
            canvasObject.hideFlags = HideFlags.HideAndDontSave;
            DontDestroyOnLoad(canvasObject);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 0;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            CopyGameScaling(scaler);
            Plugin.Log.LogInfo($"Turn display: {font.name}, scaling with {scaler.referenceResolution}.");
            return new ChipFactory((RectTransform)canvasObject.transform, font, scaler.referencePixelsPerUnit);
        }

        /// <summary>Scales like the game's own interface (1920 × 1080 reference in game 1.2.3.3).</summary>
        private static void CopyGameScaling(CanvasScaler scaler)
        {
            CanvasScaler? game = null;
            foreach (var candidate in Resources.FindObjectsOfTypeAll<CanvasScaler>())
            {
                if (candidate.gameObject.scene.IsValid() && candidate.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize
                    && (game == null || candidate.name == "UI_Canvas"))
                {
                    game = candidate;
                }
            }

            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = game != null ? game.referenceResolution : new Vector2(1920f, 1080f);
            scaler.screenMatchMode = game != null ? game.screenMatchMode : CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = game != null ? game.matchWidthOrHeight : 0.5f;
            scaler.referencePixelsPerUnit = game != null ? game.referencePixelsPerUnit : 100f;
        }

        /// <param name="icon">True for the host's icon, false for another player's, null for none.</param>
        public Chip Chip(Transform parent, float height, float fontSize, bool? icon)
        {
            var root = new GameObject("Chip", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            root.layer = GameAssets.InterfaceLayer;
            root.transform.SetParent(parent, false);

            // The hexagon lies behind the content, outside the layout: an image would claim its
            // sprite's width and make every chip as wide as the widest.
            var backgroundObject = new GameObject("Background", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            backgroundObject.layer = GameAssets.InterfaceLayer;
            var backgroundRect = (RectTransform)backgroundObject.transform;
            backgroundRect.SetParent(root.transform, false);
            backgroundRect.anchorMin = Vector2.zero;
            backgroundRect.anchorMax = Vector2.one;
            backgroundRect.offsetMin = Vector2.zero;
            backgroundRect.offsetMax = Vector2.zero;
            backgroundObject.GetComponent<LayoutElement>().ignoreLayout = true;
            var background = backgroundObject.GetComponent<Image>();
            background.raycastTarget = false;
            background.sprite = hexagon;
            if (hexagon != null)
            {
                background.type = hexagon.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;

                // Corners as steep as on the game's buttons, whatever the chip's height.
                background.pixelsPerUnitMultiplier = hexagon.rect.height * referencePixelsPerUnit / (hexagon.pixelsPerUnit * height);
            }

            var size = root.GetComponent<LayoutElement>();
            size.minHeight = size.preferredHeight = height;
            var layout = root.GetComponent<HorizontalLayoutGroup>();
            var side = Mathf.RoundToInt((height / 4f) + 14f);
            layout.padding = new RectOffset(side, side, 0, 0);
            layout.spacing = 10f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            var playerIcon = icon.HasValue
                ? PlayerIcon.Create(root.transform, height * 0.5f, icon.Value ? PlayerIconKind.Host : PlayerIconKind.Player)
                : null;

            var labelObject = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelObject.layer = GameAssets.InterfaceLayer;
            labelObject.transform.SetParent(root.transform, false);
            var label = labelObject.GetComponent<TextMeshProUGUI>();
            label.font = font;
            label.fontSize = fontSize;
            label.enableWordWrapping = false;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            label.color = Ink;
            return new Chip(root, background, playerIcon, label);
        }

        /// <summary>
        /// A small triangle pointing down, cut from the pointed end of the game's hexagon sprite (so
        /// its edges are as smooth as the chips'). Returns the triangle's box, to place or turn it.
        /// </summary>
        public RectTransform Triangle(Transform parent, float baseWidth, float height, out Image image)
        {
            var box = new GameObject("Triangle", typeof(RectTransform), typeof(LayoutElement));
            box.layer = GameAssets.InterfaceLayer;
            var boxRect = (RectTransform)box.transform;
            boxRect.SetParent(parent, false);
            boxRect.sizeDelta = new Vector2(baseWidth, height);
            var size = box.GetComponent<LayoutElement>();
            size.minWidth = size.preferredWidth = baseWidth;
            size.minHeight = size.preferredHeight = height;

            var shape = new GameObject("Shape", typeof(RectTransform), typeof(Image));
            shape.layer = GameAssets.InterfaceLayer;
            var rect = (RectTransform)shape.transform;
            rect.SetParent(boxRect, false);
            image = shape.GetComponent<Image>();
            image.raycastTarget = false;
            image.sprite = hexagon;
            if (hexagon == null || hexagon.border.x <= 0f)
            {
                // No pointed end to cut: a plain small square stands in.
                rect.sizeDelta = new Vector2(height, height);
                return boxRect;
            }

            // The left end of the hexagon is a triangle pointing left, the border's width wide;
            // show only that end, as tall as the base, and turn it to point down.
            var end = hexagon.border.x / hexagon.rect.width;
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Horizontal;
            image.fillOrigin = 0; // left
            image.fillAmount = end;
            rect.sizeDelta = new Vector2(height / end, baseWidth);
            rect.pivot = new Vector2(end / 2f, 0.5f);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.localRotation = Quaternion.Euler(0f, 0f, 90f);
            return boxRect;
        }
    }
}

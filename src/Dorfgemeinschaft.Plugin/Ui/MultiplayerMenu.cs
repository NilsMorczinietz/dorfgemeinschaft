using System;
using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Localization;
using Dorfgemeinschaft.Plugin.Patches;
using Dorfgemeinschaft.Updates;
using Dorfromantik;
using Dorfromantik.UI;
using Dorfromantik.UI.Components;
using Dorfromantik.UI.MainMenu;
using Michsky.UI.ModernUIPack;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>
/// The multiplayer menu inside the game's own main menu: a tab at the right edge of the start
/// screen, made like the game's mode tab ("Classic Mode" in the top right corner), and a screen
/// that slides in like "Leaderboards" or "News". Everything is cloned from the game's interface
/// (the mode tab, the news screen, its heading strip and text, a leaderboard row, a settings
/// button), so fonts, sizes, colors, the blurred background and sounds are the game's. The screen is registered with the
/// game's <see cref="MainMenuUi"/>, which then opens, closes and animates it like its own
/// (Escape, the other entries, gamepad navigation).
/// If the game's interface does not have what is needed, <see cref="GaveUp"/> becomes true and
/// the simple panel takes over.
/// </summary>
internal sealed partial class MultiplayerMenu : MonoBehaviour
{
    /// <summary>A screen number the game does not use.</summary>
    public const MainMenuScreenType ScreenType = (MainMenuScreenType)1455;

    private const int MaxAttempts = 3;
    private const float RetrySeconds = 2f;

    /// <summary>Distance of the status lines from the bottom of the screen, clear of the bug report button.</summary>
    private const float StatusBottom = 150f;

    /// <summary>
    /// The navigation list with the multiplayer entry: at least this much room above and below it (between the logo
    /// and the icon row); where the screen is too low for that, the entries get lower, down to the smallest height.
    /// </summary>
    private const float NavigationMinGap = 40f;
    private const float NavigationMinEntryHeight = 60f;

    /// <summary>Size and corner distance of the GitHub button, like the game's icon buttons at the bottom left.</summary>
    private const float LinkButtonSize = 85f;
    private const float LinkButtonMargin = 20f;
    private static readonly Vector3[] Corners = new Vector3[4];
    private const string LinkButtonName = "Dorfgemeinschaft_GitHub";

    /// <summary>The status lines' distance from the right edge (as below the mode tab).</summary>
    private const float StatusInset = 25f;

    private Func<MenuContent> source = () => new MenuContent();
    private Func<string?> statusSource = () => null;
    private Func<PopupContent?> boardSource = () => null;

    /// <summary>On the board while the menu is closed: a game that has not begun yet.</summary>
    private GamePopup? board;

    /// <summary>A question over the screen (a group's name, deleting a group).</summary>
    private GamePopup? dialog;

    /// <summary>At the bottom right of the start screen: which table and group one is at, while there is one.</summary>
    private TextMeshProUGUI? status;
    private string shownStatus = string.Empty;
    private MainMenuUi? builtInto;
    private MainMenuScreen? screen;
    /// <summary>The entry "Multiplayer" in the start screen's navigation list, below the game's own.</summary>
    private ButtonManager? entry;

    /// <summary>The navigation list (between logo and icon row) and its column of entries, centred anew when its height changes.</summary>
    private RectTransform? navigationList;
    private RectTransform? navigationContent;
    private float navigationEntryHeight;
    private Vector2 navigationAligned;
    private GameObject? linkButton;

    /// <summary>The news button the GitHub button was copied from; it stands level with it.</summary>
    private RectTransform? linkTemplate;
    private Templates? templates;
    private string shownSignature = string.Empty;

    /// <summary>What can be selected on the screen as drawn last, in order.</summary>
    private List<Selectable> drawn = new List<Selectable>();
    private string drawnPage = string.Empty;

    /// <summary>Whether the screen was open last frame: when it opens, it takes the selection from the start screen.</summary>
    private bool wasOpen;
    private string entryLabel = string.Empty;
    private float nextAttempt;
    private int attempts;
    private bool openWhenBuilt;

    /// <summary>The game's rewards screen was opened from this screen (and leads back to it).</summary>
    private bool rewardsFromHere;

    public static MultiplayerMenu? Instance { get; private set; }

    /// <summary>True when the game's interface could not be used; the simple panel is shown instead.</summary>
    public bool GaveUp { get; private set; }

    public bool IsBuilt => screen != null && entry != null && builtInto != null;

    public bool IsOpen => IsBuilt && builtInto!.ActiveScreen == ScreenType;

    /// <summary>True when the note on the board before a game is drawn here, in the game's question panel.</summary>
    public bool DrawsBoardNotice => IsBuilt && board != null && board.Alive;

    /// <param name="content">Called every frame for what the screen shows.</param>
    /// <param name="statusLines">Called every frame for the lines above the tab; null or empty for none.</param>
    /// <param name="boardNotice">Called every frame while the board is in view, for its note; null for none.</param>
    public static MultiplayerMenu Launch(Func<MenuContent> content, Func<string?>? statusLines = null, Func<PopupContent?>? boardNotice = null)
    {
        var holder = new GameObject(Plugin.Name + ".MultiplayerMenu") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(holder);
        var menu = holder.AddComponent<MultiplayerMenu>();
        menu.source = content;
        menu.statusSource = statusLines ?? (() => null);
        menu.boardSource = boardNotice ?? (() => null);
        Instance = menu;
        return menu;
    }

    /// <summary>Shows the screen (and the main menu with it), for example after an invitation was accepted.</summary>
    public void Open()
    {
        if (!IsBuilt)
        {
            openWhenBuilt = true;
        }
        else if (!IsOpen)
        {
            // From the board the start screen comes first, so the screen slides in beside it as usual.
            if (builtInto!.ActiveScreen == MainMenuScreenType.None)
            {
                builtInto.SwitchToScreen(MainMenuScreenType.NavigationBar);
            }

            builtInto.SwitchToScreen(ScreenType);
        }
    }

    /// <summary>The game's rewards screen (challenges, their levels and what they unlock); false if it cannot be opened.</summary>
    public bool OpenRewards()
    {
        if (!IsBuilt || !builtInto!.menuScreenByType.ContainsKey(MainMenuScreenType.Rewards))
        {
            return false;
        }

        builtInto.SwitchToScreen(MainMenuScreenType.Rewards);
        rewardsFromHere = true;
        return true;
    }

    /// <summary>
    /// The game closes its rewards screen to the start screen (Escape, or its entry clicked again); opened from
    /// here, it leads back here instead. Another entry chosen meanwhile ends that.
    /// </summary>
    private void ReturnFromRewards()
    {
        var active = builtInto!.ActiveScreen;
        if (!rewardsFromHere || active == MainMenuScreenType.Rewards)
        {
            return;
        }

        rewardsFromHere = false;
        if (active == MainMenuScreenType.NavigationBar)
        {
            Open();
        }
    }

    private void Update()
    {
        MultiplayerMenuPatches.RefreshModeLabel();
        if (GaveUp)
        {
            return;
        }

        if (!IsBuilt)
        {
            TryBuild();
            return;
        }

        if (openWhenBuilt)
        {
            openWhenBuilt = false;
            Open();
        }

        ReturnFromRewards();

        var label = Localizer.T(UiText.MenuEntry);
        if (label != entryLabel)
        {
            SetButtonText(entry!, label);
            entryLabel = label;
        }

        AlignNavigation();
        var onStart = builtInto!.ActiveScreen == MainMenuScreenType.NavigationBar;
        ShowStatus(onStart);
        ShowBoardNotice();
        AlignLinkButton();
        var content = source();
        var signature = content.Signature();
        if (signature != shownSignature)
        {
            Render(content);
            shownSignature = signature;
        }

        // Opened without a change of content (nothing redrawn): the selection would stay on the start screen's
        // entry, lit beside this screen's. The game's own screens take it, so this one does too.
        var open = IsOpen;
        if (open && !wasOpen)
        {
            TakeSelection();
        }

        wasOpen = open;
        ShowDialog(open ? content.Dialog : null);
    }

    /// <summary>
    /// The first button of this screen gets the selection (gamepad), or the menu's entry on the left (mouse): no other
    /// left entry stays lit.
    /// </summary>
    private void TakeSelection()
    {
        var events = UnityEngine.EventSystems.EventSystem.current;
        if (events == null || screen == null)
        {
            return;
        }

        var current = events.currentSelectedGameObject;
        if (current != null && current.transform.IsChildOf(screen.transform))
        {
            return;
        }

        // With the mouse the menu's own entry stays lit beside the screen, as the game's entries do beside theirs.
        Selectable? target = UsesPointer
            ? entry != null ? entry.GetComponent<Button>() : null
            : drawn.FirstOrDefault(s => s != null && s.interactable && s.gameObject.activeInHierarchy && s == screen.defaultSelectable);
        if (target != null)
        {
            target.Select();
        }
        else
        {
            events.SetSelectedGameObject(null);
        }
    }

    /// <summary>The menu's question over its screen; it goes with the screen.</summary>
    private void ShowDialog(PopupContent? content)
    {
        if (dialog == null || !dialog.Alive)
        {
            return;
        }

        if (content == null)
        {
            dialog.Hide();
        }
        else
        {
            dialog.Show(content);
        }
    }

    private void TryBuild()
    {
        var menu = MainMenuUi.Instance;
        if (menu == null || !menu.IsInitialized || Time.realtimeSinceStartup < nextAttempt)
        {
            return;
        }

        // A new main menu (the game reloaded it): everything is built again.
        screen = null;
        entry = null;
        navigationList = null;
        navigationContent = null;
        navigationAligned = Vector2.zero;
        status = null;
        shownStatus = string.Empty;
        board?.Destroy();
        board = null;
        dialog?.Destroy();
        dialog = null;
        linkButton = null;
        linkTemplate = null;
        shownSignature = string.Empty;
        entryLabel = string.Empty;
        nextAttempt = Time.realtimeSinceStartup + RetrySeconds;

        var problem = Build(menu);
        if (problem == null)
        {
            builtInto = menu;
            Plugin.Log.LogInfo("Multiplayer menu added to the game's main menu.");
            return;
        }

        if (++attempts >= MaxAttempts)
        {
            GaveUp = true;
            Plugin.Log.LogWarning($"Multiplayer menu: {problem}; showing the simple panel instead.");
        }
    }

    /// <summary>Returns what is missing, or null when the entry and the screen are in place.</summary>
    private string? Build(MainMenuUi menu)
    {
        if (!menu.menuScreenByType.TryGetValue(MainMenuScreenType.NavigationBar, out var navigation)
            || !menu.menuScreenByType.TryGetValue(MainMenuScreenType.NewsSection, out var news))
        {
            return "the main menu has no navigation bar or news screen";
        }

        var navigationEntry = LastNavigationEntry(navigation);
        if (navigationEntry == null || navigationEntry.transform.parent.parent is not RectTransform list)
        {
            return "the main menu's navigation list has no entry to copy";
        }

        templates ??= Templates.Find(news, navigation.transform.parent);
        if (templates == null)
        {
            return "the game's interface lacks the parts the menu is built from";
        }

        // The screen: the news screen's frame (blurred background, margins, slide-in), emptied.
        var copy = templates.Clone(news.gameObject);
        copy.name = "Dorfgemeinschaft_Multiplayer";
        foreach (Transform child in copy.transform.Cast<Transform>().ToList())
        {
            DestroyImmediate(child.gameObject);
        }

        var newScreen = copy.GetComponent<MainMenuScreen>();
        newScreen.screenType = ScreenType;
        newScreen.defaultSelectable = null;
        newScreen.defaultSelectableParent = null;
        newScreen.SetVisibleAnchorPos(news.isVisibleAnchorPosSet ? news.visibleAnchorPos : Vector2.zero);
        var layout = copy.GetComponent<VerticalLayoutGroup>();
        if (layout != null)
        {
            layout.childForceExpandHeight = false;
        }

        copy.SetActive(false);
        var rect = (RectTransform)copy.transform;
        rect.SetParent(news.transform.parent, false);
        rect.SetSiblingIndex(news.transform.GetSiblingIndex() + 1);
        rect.anchoredPosition = new Vector2(rect.rect.width, newScreen.hiddenAnchoredPos.y);
        menu.menuScreenByType[ScreenType] = newScreen;

        // The entry: a copy of the navigation list's last entry, below it.
        var navEntry = BuildEntry(menu, navigationEntry);
        navigationList = list;
        navigationContent = (RectTransform)navigationEntry.transform.parent;
        navigationEntryHeight = navigationEntry.GetComponent<LayoutElement>() is { preferredHeight: > 0f } element ? element.preferredHeight : 80f;

        // The status lines look like the "Highscore" line below the mode tab: plain, without an outline.
        var highscoreLabel = menu.scoreScreen == null ? null
            : menu.scoreScreen.GetComponentsInChildren<TextMeshProUGUI>(true).FirstOrDefault(t => t.name == "Label_Highscore");
        status = templates.StatusLines(menu.transform, highscoreLabel);
        board = templates.Popup(menu.transform, PopupPlace.Top, 900f, withInput: false);
        dialog = templates.Popup(menu.transform, PopupPlace.Center, 820f, withInput: true);

        // A link to the project in the screen's bottom right corner; optional, the menu works without it.
        linkButton = BuildLinkButton(navigation, rect);

        screen = newScreen;
        entry = navEntry;
        return null;
    }

    /// <summary>
    /// "Multiplayer" as the navigation list's last entry: a copy of the game's last entry (look, hover, sounds,
    /// gamepad), opening this screen.
    /// </summary>
    private ButtonManager BuildEntry(MainMenuUi menu, ButtonManager template)
    {
        var copy = templates!.Clone(template.gameObject);
        copy.name = "Button_MenuNav_Dorfgemeinschaft_Multiplayer";
        copy.transform.SetParent(template.transform.parent, false);
        copy.transform.SetSiblingIndex(template.transform.GetSiblingIndex() + 1);
        copy.SetActive(true);

        var manager = copy.GetComponent<ButtonManager>();
        SetButtonText(manager, Localizer.T(UiText.MenuEntry));
        GameButtonClick.Set(manager, () => menu.SwitchToScreen(ScreenType));
        var button = copy.GetComponent<Button>();
        button.onClick = new Button.ButtonClickedEvent();

        // Keyboard and gamepad: up from here is the game's last entry, down from it this one.
        var above = template.GetComponent<Button>();
        if (above != null && above.navigation.mode == Navigation.Mode.Explicit)
        {
            var down = above.navigation;
            var own = down;
            own.selectOnUp = above;
            own.selectOnDown = down.selectOnDown;
            down.selectOnDown = button;
            above.navigation = down;
            button.navigation = own;
        }

        return manager;
    }

    /// <summary>
    /// The navigation list with one entry more: its column stands in the middle between the logo and the icon row,
    /// with equal room above and below; on a low screen all entries get a little lower instead of crowding the icons.
    /// </summary>
    private void AlignNavigation()
    {
        if (navigationList == null || navigationContent == null)
        {
            return;
        }

        var height = navigationList.rect.height;
        var entries = navigationContent.Cast<Transform>()
            .Where(t => t.gameObject.activeSelf && t.GetComponent<LayoutElement>() is not { ignoreLayout: true })
            .ToList();
        var key = new Vector2(height, entries.Count);
        if (height <= 0f || key == navigationAligned)
        {
            return;
        }

        navigationAligned = key;
        var buttons = entries.Where(t => t.GetComponent<ButtonManager>() != null).Select(t => t.GetComponent<LayoutElement>()).Where(e => e != null).ToList();
        var others = entries.Where(t => t.GetComponent<ButtonManager>() == null).Sum(t => LayoutUtility.GetPreferredHeight((RectTransform)t));
        var spacing = navigationContent.GetComponent<VerticalLayoutGroup>()?.spacing ?? 0f;
        var room = height - 2f * NavigationMinGap - others - spacing * Math.Max(0, entries.Count - 1);
        var entryHeight = buttons.Count == 0 ? navigationEntryHeight
            : Mathf.Clamp(Mathf.Floor(room / buttons.Count), NavigationMinEntryHeight, navigationEntryHeight);
        foreach (var element in buttons)
        {
            element.preferredHeight = entryHeight;
        }

        // Centred in the whole list area (the game keeps a gap above and lets the column hang down from it).
        navigationContent.anchorMin = new Vector2(navigationContent.anchorMin.x, 0f);
        navigationContent.anchorMax = new Vector2(navigationContent.anchorMax.x, 1f);
        navigationContent.pivot = new Vector2(navigationContent.pivot.x, 0.5f);
        navigationContent.anchoredPosition = new Vector2(navigationContent.anchoredPosition.x, 0f);
        LayoutRebuilder.MarkLayoutForRebuild(navigationContent);
    }

    /// <summary>
    /// A copy of the game's "News" icon button (size, hover fade, press punch, sounds), showing the
    /// GitHub icon and opening the repository. Null if the button or the images are missing.
    /// </summary>
    private GameObject? BuildLinkButton(MainMenuScreen navigation, RectTransform parent)
    {
        var source = navigation.GetComponentsInChildren<UiIconButton>(true).FirstOrDefault(b => b.name == "UI_Icon_Button_News");
        var normal = ModSprites.Get(ModSprites.GitHubNormal);
        var hover = ModSprites.Get(ModSprites.GitHubHover);
        if (source == null || normal == null || hover == null)
        {
            Plugin.Log.LogWarning($"Multiplayer menu: no GitHub button (template {source != null}, images {normal != null && hover != null}).");
            return null;
        }

        var copy = templates!.Clone(source.gameObject);
        copy.name = LinkButtonName;
        foreach (var component in copy.GetComponents<MonoBehaviour>())
        {
            // These follow the news screen (underline while it is open, gamepad routes into it).
            if (component is IconButtonMenuScreenListener || component is DynamicUiNavigationSwitcher)
            {
                DestroyImmediate(component);
            }
        }

        foreach (var image in copy.GetComponentsInChildren<Image>(true))
        {
            if (image.name == "Enabled_Image")
            {
                image.sprite = normal;
            }
            else if (image.name == "Hover_Image")
            {
                image.sprite = hover;
            }
        }

        var button = copy.GetComponent<UiIconButton>();
        button.onClick = new UnityEvent<bool>();
        button.onClick.AddListener(_ => ExternalLink.Open(ProjectLinks.Repository));

        var layout = copy.GetComponent<LayoutElement>() ?? copy.AddComponent<LayoutElement>();
        layout.ignoreLayout = true;
        var rect = (RectTransform)copy.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(1f, 0f);
        rect.pivot = new Vector2(1f, 0f);
        rect.sizeDelta = new Vector2(LinkButtonSize, LinkButtonSize);
        rect.anchoredPosition = new Vector2(-LinkButtonMargin, LinkButtonMargin);
        rect.localScale = Vector3.one;
        copy.SetActive(true);
        linkTemplate = (RectTransform)source.transform;
        return copy;
    }

    /// <summary>
    /// Level with the start screen's icon row and as far from the right edge as that row is from the
    /// bottom, so the corner looks like the game's own. The row is laid out by the game, so this follows it.
    /// </summary>
    private void AlignLinkButton()
    {
        if (linkButton == null || linkTemplate == null || !linkButton.activeInHierarchy)
        {
            return;
        }

        var rect = (RectTransform)linkButton.transform;
        var parent = (RectTransform)rect.parent;
        linkTemplate.GetWorldCorners(Corners);
        var bottom = parent.InverseTransformPoint(Corners[0]).y - parent.rect.yMin;
        var height = parent.InverseTransformPoint(Corners[1]).y - parent.InverseTransformPoint(Corners[0]).y;
        if (bottom <= 0f || bottom > parent.rect.height / 3f || height <= 0f)
        {
            return;
        }

        var position = new Vector2(-bottom, bottom);
        if ((rect.anchoredPosition - position).sqrMagnitude > 0.25f || Mathf.Abs(rect.sizeDelta.y - height) > 0.5f)
        {
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(height, height);
        }
    }

    /// <summary>The status lines stand at the bottom right above the bug report button, on the start screen only.</summary>
    private void ShowStatus(bool onStart)
    {
        if (status == null)
        {
            return;
        }

        var lines = onStart ? statusSource() ?? string.Empty : string.Empty;
        if (lines != shownStatus)
        {
            status.text = lines;
            shownStatus = lines;
            status.gameObject.SetActive(lines.Length > 0);
        }

        if (lines.Length == 0)
        {
            return;
        }

        var rect = (RectTransform)status.transform;
        rect.sizeDelta = new Vector2(rect.sizeDelta.x, Mathf.Ceil(status.preferredHeight));
        rect.anchoredPosition = new Vector2(-StatusInset, StatusBottom);
    }

    /// <summary>The note stands on the board only: once any menu screen opens, it gives way.</summary>
    private void ShowBoardNotice()
    {
        if (board == null || !board.Alive)
        {
            return;
        }

        var content = builtInto!.ActiveScreen == MainMenuScreenType.None ? boardSource() : null;
        if (content == null)
        {
            board.Hide();
        }
        else
        {
            board.Show(content);
        }
    }

    private static void Play(AudioClipOptions? sound)
    {
        if (sound != null && AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayGlobalSound(sound);
        }
    }

    /// <summary>The last visible entry of the navigation list ("Leaderboards" in game 1.2.3.3).</summary>
    private static ButtonManager? LastNavigationEntry(MainMenuScreen navigation) =>
        navigation.GetComponentsInChildren<ButtonManager>(true)
            .Where(button => button.gameObject.activeSelf && button.transform.parent.GetComponent<VerticalLayoutGroup>() != null)
            .OrderBy(button => button.transform.GetSiblingIndex())
            .LastOrDefault();

    private void Render(MenuContent content)
    {
        var parent = screen!.transform;

        // Keyboard and gamepad keep their place when the screen is redrawn (a rule slider moved, a tab chosen).
        // Only on the same page: another one starts on its first button.
        var page = content.Items.OfType<MenuHeading>().FirstOrDefault(h => h.IsTitle).Text ?? string.Empty;
        var selectedBefore = page == drawnPage ? SelectedIndex(parent) : -1;
        drawnPage = page;
        var selectables = new List<Selectable>();
        foreach (Transform child in parent.Cast<Transform>().ToList())
        {
            if (child.gameObject != linkButton)
            {
                DestroyImmediate(child.gameObject);
            }
        }

        Selectable? first = null;
        foreach (var item in content.Items)
        {
            switch (item)
            {
                case MenuHeading heading when heading.IsTitle:
                    templates!.PageTitle(parent, heading.Text);
                    break;
                case MenuHeading heading:
                    templates!.Heading(parent, heading.Text);
                    break;
                case MenuText text when text.Kind == MenuTextKind.Description:
                    templates!.Description(parent, text.Text);
                    break;
                case MenuText text:
                    if (templates!.Text(parent, text.Text, text.Kind, text.Click) is { } textButton)
                    {
                        selectables.Add(textButton);
                    }

                    break;
                case MenuSeat seat when templates!.Seat(parent, seat) is { } clickable:
                    selectables.Add(clickable);
                    break;
                case MenuCard[] cards:
                    templates!.Cards(parent, cards);
                    break;
                case MenuTabs tabs:
                    selectables.AddRange(templates!.Tabs(parent, tabs));
                    break;
                case MenuRuleColumn[] columns:
                    selectables.AddRange(templates!.Rules(parent, columns));
                    break;
                case MenuRow row when templates!.Row(parent, row) is { } clickable:
                    selectables.Add(clickable);
                    break;
                case MenuToggle toggle when templates!.Toggle(parent, toggle) is { } switchable:
                    selectables.Add(switchable);
                    first ??= switchable;
                    break;
                case MenuHeartPath path:
                    Templates.HeartTrack(parent, path);
                    break;
                case PanelButton[] buttons:
                    var buttonRow = templates!.ButtonRow(parent, buttons);
                    selectables.AddRange(buttonRow);
                    first ??= buttonRow.FirstOrDefault(button => button.interactable);
                    break;
            }
        }

        // The link stays in the corner, drawn over the rows.
        if (linkButton != null)
        {
            linkButton.transform.SetAsLastSibling();
        }

        // Gamepad and keyboard start on the first button, as on the game's own screens.
        screen.defaultSelectable = first;
        // Only for keyboard and gamepad: with the mouse a part selected again would stay lit as if pointed at.
        var again = !UsesPointer && selectedBefore >= 0 && selectedBefore < selectables.Count && selectables[selectedBefore].interactable
            ? selectables[selectedBefore]
            : null;
        drawn = selectables;
        if (IsOpen && (again ?? (UsesPointer ? null : first)) is { } target)
        {
            target.Select();
        }
    }

    /// <summary>For the self-test: clicks the first switch on the screen; false if there is none to click.</summary>
    public bool PressFirstSwitch()
    {
        var button = drawn.OfType<Button>().FirstOrDefault(b => b != null && b.interactable && b.transform.Find("Toggle") != null);
        button?.onClick.Invoke();
        return button != null;
    }

    /// <summary>
    /// The player uses mouse and keyboard: no button is picked for them, a selected button would look pointed at
    /// (lit) and stay so when the pointer leaves. Gamepad players start on the first button.
    /// </summary>
    private static bool UsesPointer =>
        InputManager.Instance != null && InputManager.Instance.CurrentInputDevice == Dorfromantik.InputDevice.MouseKeyboard;

    /// <summary>Which of the parts drawn last has the keyboard's or gamepad's selection; -1 for none.</summary>
    private int SelectedIndex(Transform parent)
    {
        var current = UnityEngine.EventSystems.EventSystem.current != null ? UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject : null;
        return current == null || !current.transform.IsChildOf(parent) ? -1 : drawn.FindIndex(s => s != null && s.gameObject == current);
    }

    private static void SetButtonText(ButtonManager button, string text)
    {
        button.buttonText = text;
        if (button.normalText != null)
        {
            button.normalText.text = text;
        }

        if (button.highlightedText != null)
        {
            button.highlightedText.text = text;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    /// <summary>
    /// Clean copies of the game's interface parts, kept inactive in a holder object: they are
    /// copied again for every redraw, independent of what the game later does with its own.
    /// </summary>
    private sealed partial class Templates
    {
        private readonly Transform holder;
        private readonly GameObject heading;
        private readonly GameObject text;
        private readonly GameObject seat;
        private readonly GameObject button;

        /// <summary>The panel of the game's questions ("Do you want to quit?"); optional.</summary>
        private readonly GameObject? popup;

        /// <summary>The game's text field (the seed of the custom mode); optional.</summary>
        private readonly GameObject? field;

        /// <summary>The game's "+" card for a new game, and a save game's card (picture, score, delete button); optional.</summary>
        private readonly GameObject? card;
        private readonly GameObject? saveCard;

        /// <summary>
        /// The parts of a game mode's page ("Classic Mode"): its big title, its description with the
        /// mode's icon, its section strip ("Save games") and its text; optional, the news screen's stand in.
        /// </summary>
        private GameObject? pageTitle;

        private const float TitleShadowHeight = 34f;

        /// <summary>From the title's band to the first line of the page, as in the game's scrolling list (30).</summary>
        private const float TitleShadowGap = 30f;

        private const float TitleShadowAlpha = 0.28f;
        private GameObject? description;
        private GameObject? sectionHeading;
        private GameObject? pageText;

        /// <summary>The save card in the game's "delete this save game?" question; optional.</summary>
        private GameObject? cardDisplay;

        private Templates(Transform holder, GameObject heading, GameObject text, GameObject seat, GameObject button, GameObject? popup,
            GameObject? field, GameObject? card, GameObject? saveCard)
        {
            this.popup = popup;
            this.field = field;
            this.card = card;
            this.saveCard = saveCard;
            this.holder = holder;
            this.heading = heading;
            this.text = text;
            this.seat = seat;
            this.button = button;
        }

        /// <summary>Collects the parts; null if any is missing.</summary>
        public static Templates? Find(MainMenuScreen news, Transform canvas)
        {
            var headingSource = news.GetComponentsInChildren<Transform>(true)
                .FirstOrDefault(t => t.name.StartsWith("UI_Row_Title_H2", StringComparison.Ordinal) && t.GetComponentInChildren<TextMeshProUGUI>(true) != null);
            var textSource = news.GetComponentsInChildren<TextMeshProUGUI>(true).FirstOrDefault(t => t.name == "Description");
            var seatSource = Resources.FindObjectsOfTypeAll<UiLeaderboardScreen>()
                .FirstOrDefault(s => s.gameObject.scene.IsValid() && s.leaderboardEntryPrefab != null)?.leaderboardEntryPrefab;
            var buttonSource = Resources.FindObjectsOfTypeAll<ButtonManager>()
                .Where(b => b.gameObject.scene.IsValid() && b.GetComponent<CanvasGroup>() != null && b.normalText != null)
                .OrderBy(b => b.name == "UI_Button_ClearProgress" ? 0 : b.name == "UI_Button_Connect" ? 1 : 2)
                .FirstOrDefault(b => b.name == "UI_Button_ClearProgress" || b.name == "UI_Button_Connect");
            var popupSource = Resources.FindObjectsOfTypeAll<ConfirmationScreen>()
                .Where(s => s.gameObject.scene.IsValid())
                .OrderBy(s => s.type == ConfirmationScreenType.QuitGame ? 0 : 1)
                .Select(s => s.transform.Find("Popup"))
                .FirstOrDefault(p => p != null);
            var fieldSource = Resources.FindObjectsOfTypeAll<TMP_InputField>()
                .Where(f => f.gameObject.scene.IsValid() && f.name.StartsWith("UI_InputBar_ConfigurationSeed", StringComparison.Ordinal))
                .OrderBy(f => f.name == "UI_InputBar_ConfigurationSeed" ? 0 : 1)
                .FirstOrDefault();
            var cardSource = Resources.FindObjectsOfTypeAll<RectTransform>()
                .FirstOrDefault(t => t.gameObject.scene.IsValid() && t.name == "SaveGameContainer_NewGame" && t.GetComponentInChildren<ButtonManager>(true) != null);
            var saveCardSource = Resources.FindObjectsOfTypeAll<SaveGameUi>()
                .Where(s => s.gameObject.scene.IsValid() && SaveCardParts.IsComplete(s.transform))
                .OrderBy(s => s.name == "AutoSaveGameContainer" ? 0 : 1)
                .FirstOrDefault();
            if (headingSource == null || textSource == null || seatSource == null || buttonSource == null)
            {
                Plugin.Log.LogWarning(
                    $"Multiplayer menu parts: heading {headingSource != null}, text {textSource != null}, row {seatSource != null}, button {buttonSource != null}.");
                return null;
            }

            // Inactive, so nothing copied into it runs until it is placed somewhere visible.
            var holderObject = new GameObject(Plugin.Name + "_Templates", typeof(RectTransform));
            holderObject.SetActive(false);
            holderObject.transform.SetParent(canvas, false);
            var holder = holderObject.transform;

            var templates = new Templates(
                holder,
                CleanCopy(headingSource.gameObject, holder),
                CleanCopy(textSource.gameObject, holder),
                CleanCopy(seatSource.gameObject, holder),
                CleanCopy(buttonSource.gameObject, holder),
                popupSource != null ? CleanCopy(popupSource.gameObject, holder) : null,
                fieldSource != null ? CleanCopy(fieldSource.gameObject, holder) : null,
                cardSource != null ? CleanCopy(cardSource.gameObject, holder) : null,
                saveCardSource != null ? CleanCopy(saveCardSource.gameObject, holder) : null);
            if (popupSource == null || fieldSource == null || cardSource == null || saveCardSource == null)
            {
                Plugin.Log.LogWarning(
                    $"Multiplayer menu parts: question panel {popupSource != null}, text field {fieldSource != null}, card {cardSource != null}, save card {saveCardSource != null}; plainer stand-ins are used.");
            }

            templates.PrepareSeat();
            templates.PrepareSaveCard();
            templates.FindModePage(holder);
            templates.FindCardDisplay(holder);
            templates.FindSettingsParts(holder);
            return templates;
        }

        /// <summary>A copy that is not yet awake, for changes before it runs.</summary>
        public GameObject Clone(GameObject original)
        {
            var copy = UnityEngine.Object.Instantiate(original, holder, false);
            RemoveGameBehaviour(copy);
            return copy;
        }

        /// <summary>A popup made from the question panel (with the text field and the save card if wanted and there); null without one.</summary>
        public GamePopup? Popup(Transform parent, PopupPlace place, float width, bool withInput) =>
            popup == null ? null : GamePopup.Create(popup, parent, place, width, withInput ? field : null, withInput ? cardDisplay : null);

        /// <summary>The page's title in big capitals, like "CLASSIC MODE"; the strip where the game mode's page is missing.</summary>
        public void PageTitle(Transform parent, string title)
        {
            if (pageTitle == null)
            {
                Heading(parent, title);
                return;
            }

            var copy = Place(pageTitle, parent);
            var label = copy.GetComponent<TextMeshProUGUI>();
            var height = Mathf.Max(label.rectTransform.sizeDelta.y, label.fontSize * 1.36f);
            label.text = title;
            if (titleShadow == null)
            {
                FixHeight(copy, height);
                return;
            }

            // As on the game's save game pages: the title stands on a band that casts a soft shadow across the
            // whole screen, and the page begins a little below it.
            FixHeight(copy, height + TitleShadowGap);
            var padding = parent.GetComponent<VerticalLayoutGroup>()?.padding;
            var shadow = new GameObject("Title_Shadow", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            shadow.transform.SetParent(copy.transform, false);
            shadow.GetComponent<LayoutElement>().ignoreLayout = true;
            var rect = (RectTransform)shadow.transform;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(-(padding?.left ?? 0), -height - TitleShadowHeight);
            rect.offsetMax = new Vector2(padding?.right ?? 0, -height);

            // The gradient is dark at its bottom edge; turned over, it is dark right under the title.
            rect.localScale = new Vector3(1f, -1f, 1f);
            var image = shadow.GetComponent<Image>();
            image.sprite = titleShadow;
            image.type = Image.Type.Simple;
            image.color = new Color(0f, 0f, 0f, TitleShadowAlpha);
            image.raycastTarget = false;
        }

        /// <summary>
        /// A line of text as a button: the pointer counts over its words only (not the empty width beside them), and
        /// they turn pale under it.
        /// </summary>
        private Button TextButton(TextMeshProUGUI label, Action click)
        {
            var size = label.GetPreferredValues(label.text);
            var hit = new GameObject("Text_Hit", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            hit.transform.SetParent(label.transform, false);
            hit.GetComponent<LayoutElement>().ignoreLayout = true;
            var rect = (RectTransform)hit.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(size.x, size.y);
            hit.GetComponent<Image>().color = Color.clear;

            var button = hit.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() =>
            {
                PlayClick();
                click();
            });
            hit.AddComponent<TextButtonLook>().Initialize(label, PlayHover);
            return button;
        }

        /// <summary>What the page is for, with the two figures where a game mode shows its icon.</summary>
        public void Description(Transform parent, string content)
        {
            if (description == null)
            {
                Text(parent, content, MenuTextKind.Body);
                return;
            }

            var copy = Place(description, parent);
            FixHeight(copy, -1f);
            copy.transform.Find("Container_Text/Text_Description").GetComponent<TextMeshProUGUI>().text = content;
        }

        /// <summary>
        /// The parts of the classic mode's page (<c>SaveGameScreen</c>), so the menu's title, texts and
        /// strips have exactly its fonts, sizes and materials.
        /// </summary>
        private void FindModePage(Transform holder)
        {
            var page = Resources.FindObjectsOfTypeAll<SaveGameScreen>()
                .Where(s => s.gameObject.scene.IsValid())
                .OrderBy(s => s.name == "UI_TabContent_Gamemode_Classic" ? 0 : 1)
                .FirstOrDefault(s => s.transform.Find("UI_SaveGamesSection") != null);
            var parts = page != null ? page.GetComponentsInChildren<Transform>(true) : Array.Empty<Transform>();
            var title = parts.FirstOrDefault(t => t.name == "Title_Text" && t.GetComponent<TextMeshProUGUI>() != null);
            var about = parts.FirstOrDefault(t => t.name == "Gamemode_Description" && t.Find("Container_Text/Text_Description") != null && t.Find("Container_Image/Image_Gamemode") != null);
            var strip = parts.FirstOrDefault(t => t.name == "UI_Row_Title_H2" && t.GetComponentInChildren<TextMeshProUGUI>(true) != null);
            if (title == null || about == null || strip == null)
            {
                Plugin.Log.LogWarning($"Multiplayer menu: no game mode page to copy (title {title != null}, description {about != null}, strip {strip != null}); the news screen's parts stand in.");
                return;
            }

            pageTitle = CleanCopy(title.gameObject, holder);
            sectionHeading = CleanCopy(strip.gameObject, holder);
            description = CleanCopy(about.gameObject, holder);
            pageText = CleanCopy(about.Find("Container_Text/Text_Description").gameObject, holder);

            // Written once, at the size the game shows them at; the mod's texts never shrink to fit.
            foreach (var label in new[] { pageTitle.GetComponent<TextMeshProUGUI>(), pageText.GetComponent<TextMeshProUGUI>(), description.GetComponentInChildren<TextMeshProUGUI>(true) })
            {
                FixFontSize(label);
            }

            var textElement = pageText.GetComponent<LayoutElement>() ?? pageText.AddComponent<LayoutElement>();
            textElement.flexibleHeight = 0f;

            // Two figures instead of the mode's crown, as large as the crown.
            var image = description.transform.Find("Container_Image/Image_Gamemode");
            var crown = image.GetComponent<Image>();
            crown.enabled = false;
            var size = Mathf.Max(((RectTransform)image).rect.width, 150f) * 0.62f;
            var icon = PlayerIcon.Create(image, size, PlayerIconKind.Group);
            var iconElement = icon.Root.GetComponent<LayoutElement>();
            if (iconElement != null)
            {
                iconElement.ignoreLayout = true;
            }

            var iconRect = (RectTransform)icon.Root.transform;
            iconRect.anchorMin = iconRect.anchorMax = iconRect.pivot = new Vector2(0.5f, 0.5f);
            iconRect.anchoredPosition = Vector2.zero;
            iconRect.sizeDelta = new Vector2(PlayerIcon.WidthFor(PlayerIconKind.Group, size), size);
            icon.Color = crown.color;
            Plugin.Log.LogInfo($"Multiplayer menu: game mode page copied (title {pageTitle.GetComponent<TextMeshProUGUI>().fontSize:0}, text {pageText.GetComponent<TextMeshProUGUI>().fontSize:0}).");
        }

        /// <summary>The save card in the game's "delete this save game?" question, without the save game behind it.</summary>
        private void FindCardDisplay(Transform holder)
        {
            var display = Resources.FindObjectsOfTypeAll<ConfirmationScreen>()
                .Where(s => s.gameObject.scene.IsValid() && s.type == ConfirmationScreenType.DeleteSaveGame)
                .SelectMany(s => s.GetComponentsInChildren<Transform>(true))
                .FirstOrDefault(t => t.name == "SaveGameDisplay" && t.GetComponentInChildren<SaveGameUi>(true) is { } ui && SaveCardParts.IsComplete(ui.transform));
            if (display == null)
            {
                return;
            }

            var copy = CleanCopy(display.gameObject, holder);
            foreach (var behaviour in copy.GetComponents<MonoBehaviour>())
            {
                if (behaviour is ConfirmationScreenSaveGameDisplay)
                {
                    DestroyImmediate(behaviour);
                }
            }

            var shown = copy.GetComponentInChildren<SaveGameUi>(true);
            var cardRoot = shown.gameObject;
            DestroyImmediate(shown);
            SaveCardParts.Prepare(cardRoot, interactive: false);
            cardDisplay = copy;
        }

        /// <summary>A text at the size the game draws it, without shrinking to fit.</summary>
        private static void FixFontSize(TextMeshProUGUI? label)
        {
            if (label != null && label.enableAutoSizing)
            {
                label.fontSize = label.fontSizeMax > 0f ? Mathf.Min(label.fontSizeMax, Mathf.Max(label.fontSize, label.fontSizeMin)) : label.fontSize;
                label.enableAutoSizing = false;
            }
        }

        /// <summary>Cards in rows of four, like the game's save games; plain buttons if the game's cards are missing.</summary>
        public void Cards(Transform parent, MenuCard[] cards)
        {
            if (card == null || saveCard == null)
            {
                ButtonRow(parent, cards.Select(c => new PanelButton(c.Title, c.Click)).ToArray());
                return;
            }

            const int PerRow = 4;
            var cardSize = saveCard.GetComponent<LayoutElement>() is { } size && size.preferredWidth > 0f
                ? new Vector2(size.preferredWidth, size.preferredHeight)
                : new Vector2(210f, 260f);
            var grid = new GameObject("Cards", typeof(RectTransform), typeof(GridLayoutGroup), typeof(LayoutElement));
            grid.transform.SetParent(parent, false);
            var layout = grid.GetComponent<GridLayoutGroup>();
            layout.cellSize = cardSize;
            layout.spacing = new Vector2(40f, 10f);
            layout.padding = new RectOffset(15, 0, 15, 0);
            layout.startCorner = GridLayoutGroup.Corner.UpperLeft;
            layout.startAxis = GridLayoutGroup.Axis.Horizontal;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            layout.constraintCount = PerRow;
            var rows = (cards.Length + PerRow - 1) / PerRow;
            var element = grid.GetComponent<LayoutElement>();
            element.minHeight = element.preferredHeight = layout.padding.top + (rows * cardSize.y) + (Math.Max(0, rows - 1) * layout.spacing.y);
            element.flexibleHeight = 0f;

            foreach (var definition in cards)
            {
                if (definition.IsNew)
                {
                    var copy = Place(card, grid.transform);
                    var manager = copy.GetComponentInChildren<ButtonManager>(true);
                    var click = definition.Click;
                    GameButtonClick.Set(manager, () => click());
                }
                else
                {
                    SaveCardParts.Fill(Place(saveCard, grid.transform), definition);
                }
            }
        }

        public void Heading(Transform parent, string title)
        {
            var row = Place(sectionHeading ?? heading, parent);
            FixHeight(row, 70f);
            row.GetComponentInChildren<TextMeshProUGUI>(true).text = title;
        }

        /// <summary>A line of the page's text; with a click its words are a button (returned).</summary>
        public Button? Text(Transform parent, string content, MenuTextKind kind, Action? click = null)
        {
            var copy = Place(pageText ?? text, parent);
            FixHeight(copy, -1f);
            var label = copy.GetComponent<TextMeshProUGUI>();
            label.text = content;
            label.enableWordWrapping = true;
            if (pageText == null)
            {
                // The news screen's outlined text, at a size close to a game mode's description.
                label.enableAutoSizing = false;
                label.fontSize = 32f;
            }

            label.color = Color.white;
            return click != null ? TextButton(label, click) : null;
        }

        /// <summary>
        /// Right-aligned lines anchored at the bottom right of <paramref name="parent"/>, in the font, material and size of
        /// <paramref name="look"/> (the game's "Highscore" line below the mode tab); the screen's text style without it.
        /// </summary>
        public TextMeshProUGUI StatusLines(Transform parent, TextMeshProUGUI? look)
        {
            var copy = UnityEngine.Object.Instantiate(text, parent, false);
            copy.name = "Dorfgemeinschaft_MultiplayerStatus";
            var element = copy.GetComponent<LayoutElement>();
            if (element != null)
            {
                element.ignoreLayout = true;
            }

            var rect = (RectTransform)copy.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(1f, 0f);
            rect.sizeDelta = new Vector2(900f, 80f);
            rect.localScale = Vector3.one;
            var label = copy.GetComponent<TextMeshProUGUI>();
            label.text = string.Empty;
            label.enableAutoSizing = false;
            label.enableWordWrapping = false;
            label.fontSize = 30f;
            if (look != null)
            {
                label.font = look.font;
                label.fontSharedMaterial = look.fontSharedMaterial;
                label.fontSize = look.fontSize;
                label.fontStyle = FontStyles.Normal;
                label.characterSpacing = look.characterSpacing;
                label.lineSpacing = look.lineSpacing;
            }
            else
            {
                Plugin.Log.LogWarning("Multiplayer menu parts: no highscore line below the mode tab; the status lines keep the news screen's text style.");
            }

            label.alignment = TextAlignmentOptions.BottomRight;
            label.color = Color.white;
            label.raycastTarget = false;
            copy.SetActive(false);
            return label;
        }

        /// <summary>A player's row like a leaderboard row; a button (returned) when the seat has a click.</summary>
        public Button? Seat(Transform parent, MenuSeat seat)
        {
            var row = Place(this.seat, parent);
            FixHeight(row, 70f);
            var entry = row.GetComponent<UiLeaderboardEntry>();
            entry.nameLabel.text = seat.Name;
            entry.scoreLabel.text = seat.Status;

            // One line, growing to the left into the free space after the name ("40 tiles · 870 points").
            entry.scoreLabel.enableWordWrapping = false;
            entry.scoreLabel.overflowMode = TextOverflowModes.Overflow;
            var alpha = seat.Present ? 1f : 0.55f;
            entry.nameLabel.color = new Color(1f, 1f, 1f, alpha);
            entry.scoreLabel.color = new Color(1f, 1f, 1f, alpha);

            // White like the texts: the house for the host, the figure for everyone else.
            var icon = PlayerIcon.Create(row.transform, 40f, seat.Index == 0 ? PlayerIconKind.Host : PlayerIconKind.Player);
            icon.Root.transform.SetSiblingIndex(entry.rankLabel.transform.GetSiblingIndex());
            icon.Color = new Color(1f, 1f, 1f, alpha);

            // The row of the local player stands out the way the player's own leaderboard row does.
            var resting = seat.IsLocal ? entry.currentUserColorModifier : entry.defaultColorModifier;
            if (entry.biomeAffectedUi != null)
            {
                entry.biomeAffectedUi.ApplyNewColorModifier(resting);
            }

            if (seat.Click == null)
            {
                return null;
            }

            var button = row.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            var click = seat.Click;
            button.onClick.AddListener(() =>
            {
                PlayClick();
                click();
            });
            row.AddComponent<RowLook>().Initialize(entry.biomeAffectedUi, resting, entry.currentUserColorModifier, PlayHover);
            return button;
        }

        public List<Button> ButtonRow(Transform parent, PanelButton[] buttons)
        {
            var row = new GameObject("Buttons", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(parent, false);
            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 25f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
            var element = row.GetComponent<LayoutElement>();
            element.minHeight = 80f;
            element.preferredHeight = 80f;
            element.flexibleHeight = 0f;

            var placed = new List<Button>();
            foreach (var definition in buttons)
            {
                var copy = Place(button, row.transform);
                var manager = copy.GetComponent<ButtonManager>();
                SetButtonText(manager, definition.Label);
                var click = definition.Click;
                GameButtonClick.Set(manager, () => click());

                var unityButton = copy.GetComponent<Button>();
                unityButton.interactable = definition.Enabled;
                var group = copy.GetComponent<CanvasGroup>();
                if (group != null)
                {
                    group.alpha = definition.Enabled ? 1f : 0.45f;
                }

                placed.Add(unityButton);
            }

            return placed;
        }

        private static GameObject CleanCopy(GameObject original, Transform holder)
        {
            var copy = UnityEngine.Object.Instantiate(original, holder, false);
            copy.SetActive(true);
            RemoveGameBehaviour(copy);
            return copy;
        }

        /// <summary>
        /// Removes what would overwrite the mod's texts or act on its own: localized texts (they
        /// look up the game's own keys), tooltips, menu shortcuts.
        /// </summary>
        private static void RemoveGameBehaviour(GameObject copy)
        {
            foreach (var component in copy.GetComponentsInChildren<MonoBehaviour>(true))
            {
                // Also the keyboard and gamepad shortcuts of the save cards' buttons: they would fire here too.
                if (component is LocalizedText || component is TooltipTarget || component is MainMenuReference || component is NewsItem
                    || component is ActionInput || component is UiGamepadVisibility)
                {
                    DestroyImmediate(component);
                }
            }
        }

        /// <summary>
        /// The game's screens share out spare height among their rows; here every row keeps its
        /// own height and the space stays at the bottom. A negative height keeps the preferred one.
        /// </summary>
        private static void FixHeight(GameObject row, float height)
        {
            var element = row.GetComponent<LayoutElement>();
            if (element == null)
            {
                element = row.AddComponent<LayoutElement>();
            }

            element.flexibleHeight = 0f;
            if (height > 0f)
            {
                element.minHeight = height;
                element.preferredHeight = height;
            }
        }

        private static GameObject Place(GameObject template, Transform parent)
        {
            var copy = UnityEngine.Object.Instantiate(template, parent, false);
            copy.SetActive(true);
            return copy;
        }

        /// <summary>
        /// The save card without the game's own workings: no save game behind it, no save button;
        /// clicks, the delete button and the motion when pointed at are the mod's.
        /// </summary>
        private void PrepareSaveCard()
        {
            if (saveCard == null)
            {
                return;
            }

            foreach (var behaviour in saveCard.GetComponents<SaveGameUi>())
            {
                DestroyImmediate(behaviour);
            }

            SaveCardParts.Prepare(saveCard);
        }

        /// <summary>The rank column gives way to the player's icon, placed per row.</summary>
        private void PrepareSeat()
        {
            var entry = seat.GetComponent<UiLeaderboardEntry>();
            var label = entry.rankLabel;
            label.gameObject.SetActive(false);

            // The name takes the free width; the icon keeps its own.
            var layout = seat.GetComponent<HorizontalLayoutGroup>();
            if (layout != null)
            {
                layout.childForceExpandWidth = false;
            }

            var nameLayout = entry.nameLabel.GetComponent<LayoutElement>();
            if (nameLayout != null)
            {
                nameLayout.flexibleWidth = 1f;
            }
        }
    }
}

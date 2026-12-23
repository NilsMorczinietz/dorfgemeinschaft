using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Dorfgemeinschaft.Hearts;
using Dorfgemeinschaft.Localization;
using Dorfgemeinschaft.Plugin.Patches;
using Dorfgemeinschaft.Settings;
using Dorfromantik;
using Dorfromantik.UI;
using Dorfromantik.UI.Components;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>
/// The parts of the lobby that set up a game and show the group's history, copied from the game's
/// own: the mode tabs over its game selection (<c>UiTabIcon</c>), the rule rows of its custom mode
/// (<c>CustomRuleSlider</c> with its hexagon slider) and, for a game of the history, the
/// leaderboard row with the mode's icon.
/// </summary>
internal sealed partial class MultiplayerMenu
{
    private sealed partial class Templates
    {
        /// <summary>A rule row: the label (<see cref="RuleLabelSize"/>) over the slider.</summary>
        private const float RuleRowHeight = 98f;

        /// <summary>One size for every rule's label: the game's own differ (18 to 42) and only fit by shrinking.</summary>
        private const float RuleLabelSize = 32f;

        private const float RuleLabelHeight = 46f;

        private const float RuleSliderHeight = 36f;

        private const float RuleStripHeight = 64f;

        private const float RuleStripGap = 6f;

        /// <summary>A page tab is this much narrower than a mode tab, so the two groups stand visibly apart.</summary>
        private const float PageTabNarrowing = 20f;

        /// <summary>Between the mode tabs and the page tabs at least.</summary>
        private const float TabGroupGap = 24f;

        private const float PageIconSize = 46f;

        /// <summary>As in the game's settings.</summary>
        private const float ToggleRowHeight = 70f;

        private const float ToggleTextSize = 36f;

        /// <summary>The path to the hearts: icons on a line, their steps below.</summary>
        private const float HeartTrackHeight = 100f;
        private const float HeartTrackInset = 44f;
        private const float HeartIconSize = 64f;
        private const float HeartLineHeight = 8f;

        /// <summary>The statistics icon is drawn in a hexagon: a little larger than the figures to look as big.</summary>
        private const float PageStatsSize = 60f;

        private readonly Dictionary<SharedMode, TabTemplate> modeTabs = new Dictionary<SharedMode, TabTemplate>();
        private readonly Dictionary<CustomRule, GameObject> ruleRows = new Dictionary<CustomRule, GameObject>();
        private AudioClipOptions? tabClick;

        /// <summary>A check box row of the game's own settings ("Fullscreen"); null if the game has none as expected.</summary>
        private GameObject? toggleRow;

        /// <summary>The game's statistics icon (the start screen's leaderboard button), for the history tab.</summary>
        private Sprite? statsIcon;
        private Sprite? statsIconActive;

        /// <summary>The game's soft gradient (under the names on its save cards), as the shadow under a page title.</summary>
        private Sprite? titleShadow;
        private AudioClipOptions? tabHover;

        /// <summary>The game's tabs' sound for a click that does nothing (a tab that cannot be chosen).</summary>
        private AudioClipOptions? tabInvalid;

        /// <summary>The mode tabs and rule rows; what is missing falls back to plain buttons and rows.</summary>
        private void FindSettingsParts(Transform holder)
        {
            var tabSources = Resources.FindObjectsOfTypeAll<UiTabIcon>()
                .Where(t => t != null && t.gameObject.scene.IsValid() && t.assignedGameMode != null)
                .ToList();
            foreach (var mode in new[] { SharedMode.Classic, SharedMode.Quick, SharedMode.Hard, SharedMode.Custom })
            {
                var id = GameModeSetup.GameModeOf(mode);
                var source = tabSources.FirstOrDefault(t => t.assignedGameMode.id == id);
                if (source != null && TabTemplate.From(source, holder) is { } template)
                {
                    modeTabs[mode] = template;
                    tabClick ??= source.clickSound;
                    tabHover ??= source.hoverSound;
                    tabInvalid ??= source.clickInvalidSound;
                }
            }

            foreach (var slider in Resources.FindObjectsOfTypeAll<CustomRuleSlider>().Where(s => s != null && s.gameObject.scene.IsValid()))
            {
                var rule = (CustomRule)(int)slider.customRuleType;
                if (!SettingsCatalog.Rules.Contains(rule) || ruleRows.ContainsKey(rule) || slider.probabilitySlider == null || slider.typeLabel == null)
                {
                    continue;
                }

                ruleRows[rule] = PrepareRuleRow(CleanCopy(slider.gameObject, holder));
            }

            toggleRow = Resources.FindObjectsOfTypeAll<UiToggle>()
                .Where(t => t != null && t.gameObject.scene.IsValid() && t.name.StartsWith("UI_ButtonToggle_", StringComparison.Ordinal))
                .Select(t => PrepareToggleRow(CleanCopy(t.gameObject, holder)))
                .FirstOrDefault(t => t != null);

            var sprites = Resources.FindObjectsOfTypeAll<Sprite>();
            statsIcon = sprites.FirstOrDefault(s => s != null && s.name == "UI_ingame_stats_default_512x512");
            statsIconActive = sprites.FirstOrDefault(s => s != null && s.name == "UI_ingame_stats_active_512x512");
            titleShadow = sprites.FirstOrDefault(s => s != null && s.name == "Horizontal Shadow");
            Plugin.Log.LogInfo($"Multiplayer menu: {modeTabs.Count} of 4 mode tabs, {ruleRows.Count} of {SettingsCatalog.Rules.Count} rule rows copied, statistics icon {(statsIcon != null ? "found" : "missing")}, check box {(toggleRow != null ? "copied" : "missing")}.");
            GameModeInfo.LogFacts();
        }

        /// <summary>The game's tab sounds, for every clickable row of the screen.</summary>
        private void PlayClick() => Play(tabClick);

        private void PlayHover() => Play(tabHover);

        /// <summary>A click on a tab without an action, as the game's tabs answer it: the chosen one clicks, another sounds invalid.</summary>
        private Action IdleClick(bool selected) => () => Play(selected ? tabClick : tabInvalid);

        /// <summary>
        /// The tab row over a table: the mode tabs on the left, the table's pages on the right (an icon and a count,
        /// made from the game's tab); plain buttons if the game's tabs are missing.
        /// </summary>
        public List<Selectable> Tabs(Transform parent, MenuTabs tabs)
        {
            var placed = new List<Selectable>();
            if (!modeTabs.TryGetValue(SharedMode.Classic, out var pageLook) || tabs.Modes.Any(t => !modeTabs.ContainsKey(t.Mode)))
            {
                var buttons = tabs.Modes.Select(t => new PanelButton((t.Selected ? "• " : string.Empty) + t.Name, t.Click ?? (() => { }), t.Click != null))
                    .Concat(tabs.Pages.Select(p => new PanelButton((p.Selected ? "• " : string.Empty) + p.Name, p.Click ?? (() => { }), p.Click != null)))
                    .ToArray();
                placed.AddRange(ButtonRow(parent, buttons));
                return placed;
            }

            var row = new GameObject("Tabs", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(parent, false);
            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 0f;
            layout.childAlignment = TextAnchor.LowerLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            var height = modeTabs.Values.Max(t => t.Size.y);
            var element = row.GetComponent<LayoutElement>();
            element.minHeight = element.preferredHeight = height;
            element.flexibleHeight = 0f;

            // The game's tabs are too wide for all of them in one row: each gives up the same, so that the row fits the page.
            var padding = parent.GetComponent<LayoutGroup>()?.padding.horizontal ?? 0;
            var available = ((RectTransform)parent).rect.width - padding;
            var wanted = tabs.Modes.Sum(t => modeTabs[t.Mode].Size.x) + (tabs.Pages.Length * (pageLook.Size.x - PageTabNarrowing)) + TabGroupGap;
            var count = tabs.Modes.Length + tabs.Pages.Length;
            var narrowing = available > 0f && count > 0 ? Mathf.Max(0f, (wanted - available) / count) : 0f;
            void Narrow(GameObject tab)
            {
                var width = tab.GetComponent<LayoutElement>();
                width.minWidth = width.preferredWidth = width.preferredWidth - narrowing;
            }

            void Wire(Button? selectable, Action? click)
            {
                if (selectable == null || click == null)
                {
                    return;
                }

                selectable.onClick.AddListener(() =>
                {
                    Play(tabClick);
                    click();
                });
                placed.Add(selectable);
            }

            for (var i = 0; i < tabs.Modes.Length; i++)
            {
                var tab = tabs.Modes[i];
                var copy = Place(modeTabs[tab.Mode].Root, row.transform);
                Wire(modeTabs[tab.Mode].Dress(copy, tab.Selected, tab.Click != null, alternate: i % 2 == 1, () => Play(tabHover), IdleClick(tab.Selected)), tab.Click);
                Narrow(copy);
            }

            // The pages stand apart at the right edge.
            var gap = new GameObject("Gap", typeof(RectTransform), typeof(LayoutElement));
            gap.transform.SetParent(row.transform, false);
            gap.GetComponent<LayoutElement>().flexibleWidth = 1f;

            for (var i = 0; i < tabs.Pages.Length; i++)
            {
                var page = tabs.Pages[i];
                var copy = Place(pageLook.Root, row.transform);
                var button = pageLook.Dress(copy, page.Selected, page.Click != null, alternate: i % 2 == 1, () => Play(tabHover), IdleClick(page.Selected));
                DressPage(copy, page, pageLook.Size);
                Narrow(copy);
                Wire(button, page.Click);
            }

            return placed;
        }

        /// <summary>A page tab: the page's icon instead of the mode's, a little narrower than a mode tab.</summary>
        private void DressPage(GameObject copy, MenuPageTab page, Vector2 size)
        {
            var element = copy.GetComponent<LayoutElement>();
            element.minWidth = element.preferredWidth = size.x - PageTabNarrowing;
            var images = copy.GetComponentsInChildren<Image>(true);
            var enabled = images.FirstOrDefault(i => i.name == "Enabled_Image");
            var hover = images.FirstOrDefault(i => i.name == "Hover_Image");
            if (copy.transform.Find("Background/Container_Icon") is not RectTransform box)
            {
                return;
            }

            // The mod's own icons in the game's style: outline at rest, filled under the pointer; the icon box stays
            // as on the mode tabs, so the chosen tab's underline sits where theirs does.
            var (atRest, underPointer) = page.Page switch
            {
                MenuPage.History => (ModSprites.HistoryNormal, ModSprites.HistoryHover),
                MenuPage.Settings => (ModSprites.SettingsNormal, ModSprites.SettingsHover),
                _ => (ModSprites.PlayersNormal, ModSprites.PlayersHover),
            };
            var normal = ModSprites.Get(atRest);
            var pointed = ModSprites.Get(underPointer);
            if (normal != null && pointed != null)
            {
                SetSprite(enabled, normal);
                SetSprite(hover, pointed);
                return;
            }

            Vector2 iconSize;
            if (page.Page == MenuPage.History && statsIcon != null)
            {
                SetSprite(enabled, statsIcon);
                SetSprite(hover, statsIconActive ?? statsIcon);
                iconSize = new Vector2(PageStatsSize, PageStatsSize);
            }
            else
            {
                // Two figures, as on the multiplayer tab of the start screen.
                foreach (var image in new[] { enabled, hover })
                {
                    if (image != null)
                    {
                        image.enabled = false;
                    }
                }

                iconSize = new Vector2(PlayerIcon.WidthFor(PlayerIconKind.Group, PageIconSize), PageIconSize);
                if (enabled != null)
                {
                    // Beside the resting and hover states (which crossfade), so the figures stay under the pointer.
                    var holder = enabled.transform.parent.parent ?? enabled.transform.parent;
                    var icon = PlayerIcon.Create(holder, PageIconSize, PlayerIconKind.Group);
                    icon.Root.GetComponent<LayoutElement>().ignoreLayout = true;
                    var rect = (RectTransform)icon.Root.transform;
                    rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
                    rect.anchoredPosition = Vector2.zero;
                    rect.sizeDelta = iconSize;
                }
            }

            // Centred, about as large as the mode icons beside it.
            box.anchorMin = box.anchorMax = box.pivot = new Vector2(0.5f, 0.5f);
            box.anchoredPosition = Vector2.zero;
            box.sizeDelta = iconSize;
        }

        private static void SetSprite(Image? image, Sprite sprite)
        {
            if (image != null)
            {
                image.sprite = sprite;
                image.preserveAspect = true;
            }
        }

        /// <summary>
        /// The rules in columns side by side, each under the game's strip ("Probabilities", "Other") with the game's
        /// rule rows (the label over the slider); plain lines without them.
        /// </summary>
        public List<Selectable> Rules(Transform parent, MenuRuleColumn[] columns)
        {
            var placed = new List<Selectable>();
            if (columns.Any(c => c.Rules.Any(r => !ruleRows.ContainsKey(r.Rule))))
            {
                foreach (var column in columns)
                {
                    Heading(parent, column.Title);
                    foreach (var rule in column.Rules)
                    {
                        Text(parent, rule.Name + ": " + rule.Value, MenuTextKind.Body);
                    }
                }

                return placed;
            }

            var grid = new GameObject("Rules", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            grid.transform.SetParent(parent, false);
            var layout = grid.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 40f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var element = grid.GetComponent<LayoutElement>();
            element.minHeight = element.preferredHeight = RuleStripHeight + RuleStripGap + (columns.Length > 0 ? columns.Max(c => c.Rules.Length) : 0) * RuleRowHeight;
            element.flexibleHeight = 0f;

            foreach (var column in columns)
            {
                var stack = new GameObject("Column", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
                stack.transform.SetParent(grid.transform, false);
                var vertical = stack.GetComponent<VerticalLayoutGroup>();
                vertical.spacing = 0f;
                vertical.childControlWidth = true;
                vertical.childControlHeight = true;
                vertical.childForceExpandWidth = true;
                vertical.childForceExpandHeight = false;
                vertical.childAlignment = TextAnchor.UpperLeft;
                stack.GetComponent<LayoutElement>().flexibleWidth = 1f;

                var strip = Place(sectionHeading ?? heading, stack.transform);
                FixHeight(strip, RuleStripHeight);
                strip.GetComponentInChildren<TextMeshProUGUI>(true).text = column.Title;
                var gap = new GameObject("Gap", typeof(RectTransform), typeof(LayoutElement));
                gap.transform.SetParent(stack.transform, false);
                gap.GetComponent<LayoutElement>().minHeight = gap.GetComponent<LayoutElement>().preferredHeight = RuleStripGap;

                foreach (var rule in column.Rules)
                {
                    if (RuleRow(stack.transform, rule) is { } slider)
                    {
                        placed.Add(slider);
                    }
                }
            }

            return placed;
        }

        /// <summary>A game of the history, as a leaderboard row with the mode's icon; clickable for its details.</summary>
        public Button? Row(Transform parent, MenuRow definition)
        {
            var row = Place(seat, parent);
            FixHeight(row, 70f);
            var entry = row.GetComponent<UiLeaderboardEntry>();
            entry.nameLabel.text = definition.Text;
            entry.scoreLabel.text = definition.Details;
            entry.scoreLabel.enableWordWrapping = false;
            entry.scoreLabel.overflowMode = TextOverflowModes.Overflow;
            var alpha = definition.Faded ? 0.55f : 1f;
            entry.nameLabel.color = new Color(1f, 1f, 1f, alpha);
            entry.scoreLabel.color = new Color(1f, 1f, 1f, alpha);

            // The mode's icon where a seat shows the player's.
            if (modeTabs.TryGetValue(definition.Mode, out var tab) && tab.Icon != null)
            {
                var icon = new GameObject("ModeIcon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                icon.transform.SetParent(row.transform, false);
                icon.transform.SetSiblingIndex(entry.rankLabel.transform.GetSiblingIndex());
                var image = icon.GetComponent<Image>();
                image.sprite = tab.Icon;
                image.preserveAspect = true;
                image.raycastTarget = false;
                image.color = new Color(1f, 1f, 1f, alpha);
                var size = icon.GetComponent<LayoutElement>();
                size.minWidth = size.preferredWidth = 44f;
                size.minHeight = size.preferredHeight = 44f;
                size.flexibleWidth = 0f;
            }

            if (entry.biomeAffectedUi != null)
            {
                entry.biomeAffectedUi.ApplyNewColorModifier(entry.defaultColorModifier);
            }

            if (definition.Click == null)
            {
                return null;
            }

            var button = row.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            var click = definition.Click;
            button.onClick.AddListener(() =>
            {
                Play(tabClick);
                click();
            });
            row.AddComponent<RowLook>().Initialize(entry.biomeAffectedUi, entry.defaultColorModifier, entry.currentUserColorModifier, () => Play(tabHover));
            return button;
        }

        /// <summary>
        /// A setting to switch on or off, as the game's own settings show theirs: a hexagon that is filled when on, the
        /// text beside it. A plain button (or line) where the game's row is missing.
        /// </summary>
        public Button? Toggle(Transform parent, MenuToggle definition)
        {
            var change = definition.Change;
            var next = !definition.On;
            if (toggleRow == null)
            {
                var text = (definition.On ? "[x] " : "[  ] ") + definition.Text;
                if (change == null)
                {
                    Text(parent, text, MenuTextKind.Body);
                    return null;
                }

                return ButtonRow(parent, new[] { new PanelButton(text, () => change(next)) }).FirstOrDefault();
            }

            var row = Place(toggleRow, parent);
            FixHeight(row, ToggleRowHeight);
            foreach (var label in row.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                label.text = definition.Text;
            }

            row.transform.Find("Toggle/Background/Checkmark").GetComponent<Image>().enabled = definition.On;
            (row.GetComponent<CanvasGroup>() ?? row.AddComponent<CanvasGroup>()).alpha = change != null ? 1f : 0.7f;
            row.AddComponent<ModeTabLook>().Initialize(
                null,
                row.transform.Find("Normal").GetComponent<CanvasGroup>(),
                row.transform.Find("Highlighted").GetComponent<CanvasGroup>(),
                isSelected: false,
                canChoose: change != null,
                () => Play(tabHover),
                IdleClick(selected: false));
            if (change == null)
            {
                return null;
            }

            var button = row.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() =>
            {
                Play(tabClick);
                change(next);
            });
            return button;
        }

        /// <summary>
        /// The path to the hearts: a line, filled as far as the save game has come, with each heart at its step, pale
        /// until it is reached, and the step's number below.
        /// </summary>
        public static void HeartTrack(Transform parent, MenuHeartPath path)
        {
            var row = new GameObject("HeartPath", typeof(RectTransform), typeof(LayoutElement));
            row.transform.SetParent(parent, false);
            var element = row.GetComponent<LayoutElement>();
            element.minHeight = element.preferredHeight = HeartTrackHeight;
            element.flexibleHeight = 0f;

            // Room at both ends for half a heart.
            var track = Part("Track", row.transform);
            track.anchorMin = new Vector2(0f, 1f);
            track.anchorMax = new Vector2(1f, 1f);
            track.offsetMin = new Vector2(HeartTrackInset, -(HeartIconSize / 2f) - (HeartLineHeight / 2f));
            track.offsetMax = new Vector2(-HeartTrackInset, -(HeartIconSize / 2f) + (HeartLineHeight / 2f));

            var stages = HeartPath.Stages;
            var last = stages[stages.Count - 1].Steps;
            var before = 0;
            foreach (var stage in stages)
            {
                var reached = path.Steps >= stage.Steps;
                var at = (float)stage.Steps / last;

                // The line goes from heart to heart, so it does not shine through the pale ones.
                var stretch = Part("Stretch", track);
                stretch.anchorMin = new Vector2((float)before / last, 0f);
                stretch.anchorMax = new Vector2(at, 1f);
                stretch.offsetMin = new Vector2(before == 0 ? 0f : HeartIconSize * 0.42f, 0f);
                stretch.offsetMax = new Vector2(-HeartIconSize * 0.42f, 0f);
                Line(stretch, 1f, 0.3f);
                Line(stretch, Mathf.Clamp01((float)(path.Steps - before) / (stage.Steps - before)), 1f);
                before = stage.Steps;

                var icon = Part("Heart", track, typeof(Image));
                icon.anchorMin = icon.anchorMax = new Vector2(at, 0.5f);
                icon.sizeDelta = new Vector2(HeartIconSize, HeartIconSize);
                var image = icon.GetComponent<Image>();
                image.sprite = ModSprites.Get(stage.Kind == HeartKind.Gold ? ModSprites.HeartGold : ModSprites.HeartRed);
                image.preserveAspect = true;
                image.raycastTarget = false;
                image.color = reached ? Color.white : new Color(1f, 1f, 1f, 0.45f);

                var number = Part("Step", track, typeof(TextMeshProUGUI));
                number.anchorMin = number.anchorMax = new Vector2(at, 0.5f);
                number.anchoredPosition = new Vector2(0f, -(HeartIconSize / 2f) - 12f);
                number.sizeDelta = new Vector2(80f, 30f);
                var label = number.GetComponent<TextMeshProUGUI>();
                label.font = GameAssets.Font(GameAssets.BoldFont) ?? TMP_Settings.defaultFontAsset;
                label.fontSize = 24f;
                label.alignment = TextAlignmentOptions.Center;
                label.enableWordWrapping = false;
                label.raycastTarget = false;
                label.color = new Color(1f, 1f, 1f, reached ? 1f : 0.7f);
                label.text = stage.Steps.ToString(CultureInfo.InvariantCulture);
            }

            void Line(RectTransform along, float part, float alpha)
            {
                if (part <= 0f)
                {
                    return;
                }

                var line = Part("Line", along, typeof(Image));
                line.anchorMin = Vector2.zero;
                line.anchorMax = new Vector2(part, 1f);
                line.offsetMin = line.offsetMax = Vector2.zero;
                var image = line.GetComponent<Image>();
                image.color = new Color(1f, 1f, 1f, alpha);
                image.raycastTarget = false;
            }

            static RectTransform Part(string name, Transform holder, params Type[] parts)
            {
                var part = new GameObject(name, parts) { layer = GameAssets.InterfaceLayer };
                var rect = part.GetComponent<RectTransform>() ?? part.AddComponent<RectTransform>();
                rect.SetParent(holder, false);
                return rect;
            }
        }

        /// <summary>The game's check box row without its own workings; null if its parts are not as expected.</summary>
        private static GameObject? PrepareToggleRow(GameObject row)
        {
            var root = row.transform;
            if (root.Find("Toggle/Background/Checkmark")?.GetComponent<Image>() == null
                || root.Find("Normal")?.GetComponent<CanvasGroup>() == null || root.Find("Highlighted")?.GetComponent<CanvasGroup>() == null)
            {
                DestroyImmediate(row);
                return null;
            }

            // The switch would set the game's own setting, its animation follows that switch; both are the mod's here.
            foreach (var behaviour in row.GetComponents<UiToggle>().Cast<Component>()
                .Concat(row.GetComponents<UiRippleCreator>())
                .Concat(row.GetComponents<UiAudioPlayer>())
                .Concat(row.GetComponents<UiTweenAnimator>())
                .Concat(row.GetComponents<Animator>())
                .ToList())
            {
                DestroyImmediate(behaviour);
            }

            foreach (var label in row.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                label.enableAutoSizing = false;
                label.fontSize = ToggleTextSize;
                label.enableWordWrapping = false;
                label.overflowMode = TextOverflowModes.Ellipsis;
            }

            // Set by hand per row: the switch no longer fades it.
            root.Find("Toggle/Background/Checkmark").GetComponent<CanvasRenderer>().SetAlpha(1f);
            return row;
        }

        private static GameObject PrepareRuleRow(GameObject row)
        {
            foreach (var behaviour in row.GetComponents<CustomRuleSlider>())
            {
                DestroyImmediate(behaviour);
            }

            // Label over slider, so that two columns fit the screen.
            var horizontal = row.GetComponent<HorizontalLayoutGroup>();
            if (horizontal != null)
            {
                DestroyImmediate(horizontal);
            }

            var vertical = row.GetComponent<VerticalLayoutGroup>() ?? row.AddComponent<VerticalLayoutGroup>();
            vertical.padding = new RectOffset(10, 10, 4, 10);
            vertical.spacing = 2f;
            vertical.childAlignment = TextAnchor.UpperLeft;
            vertical.childControlWidth = true;
            vertical.childControlHeight = true;
            vertical.childForceExpandWidth = true;
            vertical.childForceExpandHeight = false;
            FixHeight(row, RuleRowHeight);
            foreach (var element in row.GetComponents<LayoutElement>())
            {
                element.preferredWidth = -1f;
                element.flexibleWidth = 1f;
            }

            foreach (Transform child in row.transform)
            {
                foreach (var element in child.GetComponents<LayoutElement>())
                {
                    element.preferredWidth = -1f;
                    element.minWidth = -1f;
                    element.flexibleWidth = 1f;
                    element.flexibleHeight = 0f;
                    element.minHeight = element.preferredHeight = child.GetComponent<Slider>() != null ? RuleSliderHeight : RuleLabelHeight;
                }
            }

            var label = row.GetComponentsInChildren<TextMeshProUGUI>(true).FirstOrDefault(t => t.name == "UI_Row_Label");
            if (label != null)
            {
                // Too big a label for its line would vanish entirely (TextMeshPro hides lines that do not fit).
                label.enableAutoSizing = false;
                label.fontSize = RuleLabelSize;
                label.enableWordWrapping = false;
                label.overflowMode = TextOverflowModes.Ellipsis;
                label.alignment = TextAlignmentOptions.Left;
                label.richText = true;
                var labelElement = label.GetComponent<LayoutElement>() ?? label.gameObject.AddComponent<LayoutElement>();
                labelElement.minHeight = labelElement.preferredHeight = RuleLabelHeight;
                labelElement.flexibleWidth = 1f;
            }

            return row;
        }

        private Slider? RuleRow(Transform parent, MenuRule rule)
        {
            var row = Place(ruleRows[rule.Rule], parent);
            var label = row.GetComponentsInChildren<TextMeshProUGUI>(true).FirstOrDefault(t => t.name == "UI_Row_Label");
            var slider = row.GetComponentInChildren<Slider>(true);
            void Show(int level)
            {
                var value = GameModeInfo.RuleValue(rule.Rule, level);
                if (label != null)
                {
                    // As the game writes it: the name, then the value a little smaller; a rule that is off is paler.
                    label.text = rule.Name + " <size=70%>" + value;
                    label.color = value == Localizer.T(UiText.RuleOff) ? new Color(1f, 1f, 1f, 0.6f) : Color.white;
                }
            }

            Show(rule.Level);
            if (slider == null)
            {
                return null;
            }

            slider.minValue = SettingsCatalog.MinRuleLevel;
            slider.maxValue = SettingsCatalog.MaxRuleLevel;
            slider.wholeNumbers = true;
            slider.SetValueWithoutNotify(rule.Level);
            slider.interactable = rule.Change != null;
            if (rule.Change != null)
            {
                slider.gameObject.AddComponent<RuleSliderInput>().Initialize(slider, rule.Level, Show, rule.Change);
                return slider;
            }

            // Only shown: the game's animation would leave its "can be moved" arrows on a locked slider.
            slider.onValueChanged = new Slider.SliderEvent();
            slider.transition = Selectable.Transition.None;
            if (slider.GetComponent<Animator>() is { } animator)
            {
                animator.enabled = false;
            }

            foreach (var group in slider.GetComponentsInChildren<CanvasGroup>(true))
            {
                group.alpha = group.name == "Highlighted" ? 0f : group.alpha;
            }

            return null;
        }

        /// <summary>A copied mode tab and what the game's tab sets on it.</summary>
        private sealed class TabTemplate
        {
            private Sprite? background;
            private Sprite? alternateBackground;
            private Sprite? border;
            private Sprite? alternateBorder;

            private TabTemplate(GameObject root) => Root = root;

            public GameObject Root { get; }

            /// <summary>The mode's white icon, also for the rows of the history.</summary>
            public Sprite? Icon { get; private set; }

            public Vector2 Size { get; private set; }

            public static TabTemplate? From(UiTabIcon source, Transform holder)
            {
                var copy = CleanCopy(source.gameObject, holder);
                var template = new TabTemplate(copy)
                {
                    background = source.defaultBackgroundSprite,
                    alternateBackground = source.alternateBackgroundSprite,
                    border = source.defaultBorderSprite,
                    alternateBorder = source.alternateBorderSprite,
                };

                // The game's tab logic would switch the game's own pages; the copy gets the mod's.
                foreach (var behaviour in copy.GetComponentsInChildren<UiSelectable>(true).Cast<MonoBehaviour>()
                    .Concat(copy.GetComponentsInChildren<UiIconButton>(true))
                    .Concat(copy.GetComponentsInChildren<UiTabIcon>(true))
                    .ToList())
                {
                    DestroyImmediate(behaviour);
                }

                var icon = copy.transform.GetComponentsInChildren<Image>(true).FirstOrDefault(i => i.name == "Enabled_Image");
                template.Icon = icon != null ? icon.sprite : null;
                var element = copy.GetComponent<LayoutElement>();
                template.Size = element != null && element.preferredWidth > 0f
                    ? new Vector2(element.preferredWidth, element.preferredHeight)
                    : new Vector2(160f, 105f);
                if (copy.transform.Find("Background") == null || template.Icon == null)
                {
                    Plugin.Log.LogWarning($"Multiplayer menu: the mode tab {source.name} is not as expected; plain buttons stand in.");
                    DestroyImmediate(copy);
                    return null;
                }

                return template;
            }

            /// <summary>Sets a placed copy up for one tab; returns its button, null when it is not to be chosen.</summary>
            public Button? Dress(GameObject copy, bool selected, bool clickable, bool alternate, Action hoverSound, Action idleClickSound)
            {
                var root = copy.transform;
                var element = copy.GetComponent<LayoutElement>() ?? copy.AddComponent<LayoutElement>();
                element.minWidth = element.preferredWidth = Size.x;
                element.minHeight = element.preferredHeight = Size.y;

                // Alternating shapes, as along the game's own tab bar.
                if (root.Find("Background")?.GetComponent<Image>() is { } backgroundImage && (alternate ? alternateBackground : background) is { } shape)
                {
                    backgroundImage.sprite = shape;
                }

                var borderImage = root.Find("Container_Border/Image_Border")?.GetComponent<Image>();
                if (borderImage != null && (alternate ? alternateBorder : border) is { } outline)
                {
                    borderImage.sprite = outline;
                }

                if (root.Find("Container_Border")?.GetComponent<CanvasGroup>() is { } borderGroup)
                {
                    borderGroup.alpha = selected ? 1f : 0f;
                }

                CanvasGroup? hover = null;
                CanvasGroup? resting = null;
                foreach (var group in copy.GetComponentsInChildren<CanvasGroup>(true))
                {
                    switch (group.name)
                    {
                        case "Enabled":
                            group.alpha = 1f;
                            resting = group;
                            break;
                        case "Hover":
                            group.alpha = 0f;
                            hover = group;
                            break;
                        case "Activated":
                            group.alpha = selected ? 1f : 0f;
                            break;
                    }
                }

                // A tab that is not to be chosen stays readable, but quieter.
                var whole = copy.GetComponent<CanvasGroup>() ?? copy.AddComponent<CanvasGroup>();
                whole.alpha = !clickable && !selected ? 0.55f : 1f;

                var biome = root.Find("Background")?.GetComponent<Ui_BiomeAffected>();
                copy.AddComponent<ModeTabLook>().Initialize(biome, resting, hover, selected, clickable, hoverSound, idleClickSound);
                if (!clickable)
                {
                    return null;
                }

                var button = copy.AddComponent<Button>();
                button.transition = Selectable.Transition.None;
                return button;
            }
        }
    }
}

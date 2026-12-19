using System;
using System.Collections.Generic;
using System.Linq;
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

        private readonly Dictionary<SharedMode, TabTemplate> modeTabs = new Dictionary<SharedMode, TabTemplate>();
        private readonly Dictionary<CustomRule, GameObject> ruleRows = new Dictionary<CustomRule, GameObject>();
        private AudioClipOptions? tabClick;
        private AudioClipOptions? tabHover;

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

            Plugin.Log.LogInfo($"Multiplayer menu: {modeTabs.Count} of 4 mode tabs, {ruleRows.Count} of {SettingsCatalog.Rules.Count} rule rows copied.");
            GameModeInfo.LogFacts();
        }

        /// <summary>The mode tabs in a row; plain buttons if the game's tabs are missing.</summary>
        public List<Selectable> ModeTabs(Transform parent, MenuModeTab[] tabs)
        {
            var placed = new List<Selectable>();
            if (tabs.Any(t => !modeTabs.ContainsKey(t.Mode)))
            {
                foreach (var button in ButtonRow(parent, tabs.Select(t => new PanelButton((t.Selected ? "• " : string.Empty) + t.Name, t.Click ?? (() => { }), t.Click != null)).ToArray()))
                {
                    placed.Add(button);
                }

                return placed;
            }

            var row = new GameObject("ModeTabs", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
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

            for (var i = 0; i < tabs.Length; i++)
            {
                var tab = tabs[i];
                var copy = Place(modeTabs[tab.Mode].Root, row.transform);
                var selectable = modeTabs[tab.Mode].Dress(copy, tab, alternate: i % 2 == 1, () => Play(tabHover));
                if (selectable != null)
                {
                    var click = tab.Click!;
                    selectable.onClick.AddListener(() =>
                    {
                        Play(tabClick);
                        click();
                    });
                    placed.Add(selectable);
                }
            }

            return placed;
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
            public Button? Dress(GameObject copy, MenuModeTab tab, bool alternate, Action hoverSound)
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
                    borderGroup.alpha = tab.Selected ? 1f : 0f;
                }

                CanvasGroup? hover = null;
                foreach (var group in copy.GetComponentsInChildren<CanvasGroup>(true))
                {
                    switch (group.name)
                    {
                        case "Enabled":
                            group.alpha = 1f;
                            break;
                        case "Hover":
                            group.alpha = 0f;
                            hover = group;
                            break;
                        case "Activated":
                            group.alpha = tab.Selected ? 1f : 0f;
                            break;
                    }
                }

                // A tab that is not to be chosen stays readable, but quieter.
                var whole = copy.GetComponent<CanvasGroup>() ?? copy.AddComponent<CanvasGroup>();
                whole.alpha = tab.Click == null && !tab.Selected ? 0.55f : 1f;

                var biome = root.Find("Background")?.GetComponent<Ui_BiomeAffected>();
                copy.AddComponent<ModeTabLook>().Initialize(biome, hover, tab.Selected, tab.Click != null, hoverSound);
                if (tab.Click == null)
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

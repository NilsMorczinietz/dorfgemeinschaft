using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Michsky.UI.ModernUIPack;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>A text field in a popup: what it holds, what it shows while empty, and who hears of changes.</summary>
internal sealed class PopupInput
{
    public PopupInput(string text, string placeholder, int maxCharacters, Action<string> changed)
    {
        Text = text;
        Placeholder = placeholder;
        MaxCharacters = maxCharacters;
        Changed = changed;
    }

    public string Text { get; }

    public string Placeholder { get; }

    public int MaxCharacters { get; }

    public Action<string> Changed { get; }
}

/// <summary>What a popup in the game's question style says and offers (the note on the board, the menu's questions).</summary>
internal sealed class PopupContent
{
    public PopupContent(string title, string text, params PanelButton[] buttons)
    {
        Title = title;
        Text = text;
        Buttons = buttons;
    }

    public string Title { get; }

    /// <summary>The line below the title; may be empty.</summary>
    public string Text { get; }

    /// <summary>Players at the table, drawn above the title: the host's house and a figure for each further one.</summary>
    public int Seated { get; set; }

    /// <summary>Places at the table; the free ones are drawn pale. Zero draws no figures.</summary>
    public int Places { get; set; }

    /// <summary>A text field between the text and the buttons; Enter in it presses the first button.</summary>
    public PopupInput? Input { get; set; }

    /// <summary>A click beside the popup; null when it stays until a button is pressed.</summary>
    public Action? Cancel { get; set; }

    /// <summary>A card shown below the question, as the game shows the save game it asks about; null for none.</summary>
    public MenuCard? Card { get; set; }

    /// <summary>At most two, side by side like the game's "Yes" and "No".</summary>
    public PanelButton[] Buttons { get; }

    /// <summary>Everything that needs a redraw; not what is typed into the field (that stays as typed).</summary>
    public string Signature()
    {
        var text = new StringBuilder().Append(Title).Append('|').Append(Text).Append('|')
            .Append(Seated.ToString(CultureInfo.InvariantCulture)).Append('/').Append(Places.ToString(CultureInfo.InvariantCulture))
            .Append('|').Append(Input != null ? "input:" + Input.Placeholder : "-")
            .Append('|').Append(Card != null ? Card.Title + "/" + (Card.Picture != null ? Card.Picture.GetInstanceID().ToString(CultureInfo.InvariantCulture) : "0") : "-");
        foreach (var button in Buttons)
        {
            text.Append('|').Append(button.Label).Append(button.Enabled ? "+" : "-");
        }

        return text.ToString();
    }
}

/// <summary>Where a popup stands.</summary>
internal enum PopupPlace
{
    /// <summary>At the top edge, for the note on the board: the board stays usable around it.</summary>
    Top,

    /// <summary>In the middle of the screen, like the game's questions; a click beside it cancels.</summary>
    Center,
}

/// <summary>
/// A popup made from the game's question panel ("Do you want to quit?"): its blurred, beveled panel
/// in the biome's color, its text and its two buttons, optionally with a copy of the game's text
/// field (the seed field of the custom mode) and a row of player figures. Lives on the main menu's
/// canvas, so it looks exactly like the game's panels.
/// </summary>
internal sealed class GamePopup
{
    private const float TopMargin = 20f;
    private const float IconSize = 38f;
    private const float ButtonHeight = 60f;
    private const float InputHeight = 80f;
    private const int MaxButtons = 2;

    private readonly GameObject root;
    private readonly GameObject? blocker;
    private readonly TextMeshProUGUI title;
    private readonly TextMeshProUGUI text;
    private readonly Transform figures;
    private readonly TMP_InputField? input;
    private readonly GameObject? card;
    private readonly GameObject buttonRow;
    private readonly ButtonManager[] buttons;
    private readonly Action?[] clicks = new Action?[MaxButtons];
    private readonly List<PlayerIcon> icons = new List<PlayerIcon>();
    private Action<string>? inputChanged;
    private Action? cancel;
    private string shown = string.Empty;

    private GamePopup(GameObject root, GameObject? blocker, TextMeshProUGUI title, TextMeshProUGUI text, Transform figures, TMP_InputField? input, GameObject? card, GameObject buttonRow, ButtonManager[] buttons)
    {
        this.card = card;
        this.root = root;
        this.blocker = blocker;
        this.title = title;
        this.text = text;
        this.figures = figures;
        this.input = input;
        this.buttonRow = buttonRow;
        this.buttons = buttons;
        for (var i = 0; i < buttons.Length; i++)
        {
            var index = i;

            // The button calls its click event from Start on; what it does is looked up at the click.
            buttons[i].clickEvent = new UnityEvent();
            buttons[i].clickEvent.AddListener(() => clicks[index]?.Invoke());
        }

        if (input != null)
        {
            input.onValueChanged.AddListener(value => inputChanged?.Invoke(value));
            input.onSubmit.AddListener(_ => clicks[0]?.Invoke());
        }
    }

    public bool Alive => root != null;

    public bool Visible => root != null && root.activeSelf;

    /// <summary>
    /// A copy of the question panel <paramref name="popup"/> (its "Popup" child: panel, text,
    /// "Yes" and "No"), placed in <paramref name="parent"/>; with a copy of <paramref name="field"/>
    /// when given, and with a copy of the save card of the game's delete question (<paramref name="cardDisplay"/>)
    /// when given. Null if its parts are not where they were in game 1.2.3.3.
    /// </summary>
    public static GamePopup? Create(GameObject popup, Transform parent, PopupPlace place, float width, GameObject? field = null, GameObject? cardDisplay = null)
    {
        GameObject? blocker = null;
        if (place == PopupPlace.Center)
        {
            // Beside the popup nothing else can be clicked; a click there cancels, like the game's questions.
            blocker = new GameObject(Plugin.Name + "_PopupBlocker", typeof(RectTransform), typeof(Image), typeof(Button));
            blocker.layer = GameAssets.InterfaceLayer;
            var area = (RectTransform)blocker.transform;
            area.SetParent(parent, false);
            area.anchorMin = Vector2.zero;
            area.anchorMax = Vector2.one;
            area.offsetMin = area.offsetMax = Vector2.zero;
            var shade = blocker.GetComponent<Image>();
            shade.color = new Color(0f, 0f, 0f, 0.001f);
            var press = blocker.GetComponent<Button>();
            press.transition = Selectable.Transition.None;
            press.navigation = new Navigation { mode = Navigation.Mode.None };
        }

        var copy = UnityEngine.Object.Instantiate(popup, parent, false);
        copy.name = Plugin.Name + "_Popup";
        var content = copy.transform.Find("Content");
        var label = content != null ? content.Find("Text")?.GetComponent<TextMeshProUGUI>() : null;
        var row = content != null ? content.Find("Buttons") : null;
        var yes = row != null ? row.Find("UI_Button_Yes")?.GetComponent<ButtonManager>() : null;
        var no = row != null ? row.Find("UI_Button_No")?.GetComponent<ButtonManager>() : null;
        var layout = content != null ? content.GetComponent<VerticalLayoutGroup>() : null;
        if (content == null || label == null || row == null || yes == null || no == null || layout == null)
        {
            UnityEngine.Object.Destroy(copy);
            if (blocker != null)
            {
                UnityEngine.Object.Destroy(blocker);
            }

            Plugin.Log.LogWarning("Popup: the game's question panel is not built as expected.");
            return null;
        }

        var rect = (RectTransform)copy.transform;
        var anchor = place == PopupPlace.Top ? new Vector2(0.5f, 1f) : new Vector2(0.5f, 0.5f);
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        rect.sizeDelta = new Vector2(width, 0f);
        rect.anchoredPosition = place == PopupPlace.Top ? new Vector2(0f, -TopMargin) : Vector2.zero;
        rect.localScale = Vector3.one;
        var fitter = copy.GetComponent<ContentSizeFitter>();
        if (fitter != null)
        {
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        // In the middle exactly the game's question (75 all round, 30 between); at the edge less air.
        if (place == PopupPlace.Top)
        {
            layout.padding = new RectOffset(50, 50, 30, 34);
            layout.spacing = 10f;
        }

        label.enableAutoSizing = false;
        label.fontSize = place == PopupPlace.Top ? 34f : 36f;
        label.enableWordWrapping = true;
        label.text = string.Empty;
        var body = UnityEngine.Object.Instantiate(label.gameObject, content, false).GetComponent<TextMeshProUGUI>();
        body.name = "Body";
        body.transform.SetSiblingIndex(label.transform.GetSiblingIndex() + 1);
        body.fontSize = place == PopupPlace.Top ? 26f : 28f;
        body.color = new Color(1f, 1f, 1f, 0.85f);

        var figureRow = new GameObject("Table", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        figureRow.layer = GameAssets.InterfaceLayer;
        figureRow.transform.SetParent(content, false);
        figureRow.transform.SetSiblingIndex(label.transform.GetSiblingIndex());
        var figureLayout = figureRow.GetComponent<HorizontalLayoutGroup>();
        figureLayout.spacing = 16f;
        figureLayout.childAlignment = TextAnchor.MiddleLeft;
        figureLayout.childControlWidth = true;
        figureLayout.childControlHeight = true;
        figureLayout.childForceExpandWidth = false;
        figureLayout.childForceExpandHeight = false;
        var figureSize = figureRow.GetComponent<LayoutElement>();
        figureSize.minHeight = figureSize.preferredHeight = IconSize;

        TMP_InputField? textField = null;
        if (field != null)
        {
            var fieldCopy = UnityEngine.Object.Instantiate(field, content, false);
            fieldCopy.name = "Input";
            fieldCopy.transform.SetSiblingIndex(body.transform.GetSiblingIndex() + 1);
            fieldCopy.SetActive(true);
            textField = PrepareField(fieldCopy);
        }

        GameObject? cardCopy = null;
        if (cardDisplay != null)
        {
            cardCopy = UnityEngine.Object.Instantiate(cardDisplay, content, false);
            cardCopy.name = "Card";
            cardCopy.transform.SetSiblingIndex(body.transform.GetSiblingIndex() + 1);
            cardCopy.SetActive(false);
        }

        var rowSize = row.GetComponent<LayoutElement>();
        if (rowSize != null && place == PopupPlace.Top)
        {
            rowSize.minHeight = rowSize.preferredHeight = ButtonHeight;
        }

        var air = content.Find("GameObject");
        if (air != null)
        {
            var airSize = air.GetComponent<LayoutElement>() ?? air.gameObject.AddComponent<LayoutElement>();
            airSize.minHeight = airSize.preferredHeight = 4f;
            air.gameObject.SetActive(true);
        }

        copy.SetActive(false);
        blocker?.SetActive(false);
        var made = new GamePopup(copy, blocker, label, body, figureRow.transform, textField, cardCopy, row.gameObject, new[] { yes, no });
        if (blocker != null)
        {
            blocker.GetComponent<Button>().onClick.AddListener(() => made.cancel?.Invoke());
        }

        return made;
    }

    public void Hide()
    {
        if (root != null && root.activeSelf)
        {
            root.SetActive(false);
            shown = string.Empty;
        }

        if (blocker != null && blocker.activeSelf)
        {
            blocker.SetActive(false);
        }
    }

    public void Show(PopupContent content)
    {
        var opened = !root.activeSelf;
        if (opened)
        {
            if (blocker != null)
            {
                blocker.SetActive(true);
                blocker.transform.SetAsLastSibling();
            }

            root.SetActive(true);
            root.transform.SetAsLastSibling();
        }

        for (var i = 0; i < MaxButtons; i++)
        {
            clicks[i] = i < content.Buttons.Length && content.Buttons[i].Enabled ? content.Buttons[i].Click : null;
        }

        cancel = content.Cancel;
        inputChanged = content.Input?.Changed;
        var signature = content.Signature();
        if (signature == shown)
        {
            return;
        }

        shown = signature;
        title.text = content.Title;
        text.text = content.Text;
        text.gameObject.SetActive(content.Text.Length > 0);
        ShowTable(content.Seated, content.Places);
        ShowInput(content.Input);
        if (card != null)
        {
            card.SetActive(content.Card != null);
            var shown = content.Card != null ? SaveCardParts.FindCard(card.transform) : null;
            if (shown != null)
            {
                SaveCardParts.Show(shown, content.Card!);
            }
        }

        buttonRow.SetActive(content.Buttons.Length > 0);
        for (var i = 0; i < MaxButtons; i++)
        {
            var visible = i < content.Buttons.Length;
            buttons[i].gameObject.SetActive(visible);
            if (!visible)
            {
                continue;
            }

            var definition = content.Buttons[i];
            SetText(buttons[i], definition.Label);
            buttons[i].GetComponent<Button>().interactable = definition.Enabled;
        }
    }

    public void Destroy()
    {
        if (root != null)
        {
            UnityEngine.Object.Destroy(root);
        }

        if (blocker != null)
        {
            UnityEngine.Object.Destroy(blocker);
        }
    }

    /// <summary>The seed field of the custom mode becomes a plain text field: no seed check, no tooltip, room for the text.</summary>
    private static TMP_InputField? PrepareField(GameObject copy)
    {
        foreach (var component in copy.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (component is Dorfromantik.ConfigurationStringValidator || component is TooltipTarget || component is LocalizedText)
            {
                UnityEngine.Object.DestroyImmediate(component);
            }
        }

        var field = copy.GetComponent<TMP_InputField>();
        if (field == null)
        {
            return null;
        }

        field.onValueChanged = new TMP_InputField.OnChangeEvent();
        field.onSubmit = new TMP_InputField.SubmitEvent();
        field.onEndEdit = new TMP_InputField.SubmitEvent();
        field.onValidateInput = null;
        field.contentType = TMP_InputField.ContentType.Standard;
        field.lineType = TMP_InputField.LineType.SingleLine;
        field.characterValidation = TMP_InputField.CharacterValidation.None;
        var size = copy.GetComponent<LayoutElement>() ?? copy.AddComponent<LayoutElement>();
        size.minHeight = size.preferredHeight = InputHeight;
        var area = copy.transform.Find("Text Area") as RectTransform;
        if (area != null)
        {
            area.sizeDelta = new Vector2(-120f, area.sizeDelta.y);
            area.anchoredPosition = Vector2.zero;
        }

        if (field.textComponent != null)
        {
            field.textComponent.enableAutoSizing = false;
            field.textComponent.fontSize = 36f;
            field.textComponent.characterSpacing = 0f;
        }

        if (field.placeholder is TextMeshProUGUI placeholder)
        {
            placeholder.enableAutoSizing = false;
            placeholder.fontSize = 32f;
            placeholder.characterSpacing = 0f;
        }

        return field;
    }

    private void ShowInput(PopupInput? wanted)
    {
        if (input == null)
        {
            return;
        }

        input.gameObject.SetActive(wanted != null);
        if (wanted == null)
        {
            return;
        }

        input.characterLimit = wanted.MaxCharacters;
        if (input.placeholder is TextMeshProUGUI placeholder)
        {
            placeholder.text = wanted.Placeholder;
        }

        input.SetTextWithoutNotify(wanted.Text);
        input.ActivateInputField();
        input.Select();
    }

    private void ShowTable(int seated, int places)
    {
        foreach (var icon in icons)
        {
            UnityEngine.Object.Destroy(icon.Root);
        }

        icons.Clear();
        figures.gameObject.SetActive(places > 0);
        for (var i = 0; i < places; i++)
        {
            var icon = PlayerIcon.Create(figures, IconSize, i == 0 ? PlayerIconKind.Host : PlayerIconKind.Player);
            icon.Color = new Color(1f, 1f, 1f, i < seated ? 1f : 0.3f);
            icons.Add(icon);
        }
    }

    private static void SetText(ButtonManager button, string label)
    {
        button.buttonText = label;
        if (button.normalText != null)
        {
            button.normalText.text = label;
        }

        if (button.highlightedText != null)
        {
            button.highlightedText.text = label;
        }
    }
}

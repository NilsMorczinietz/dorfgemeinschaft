using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>
/// What the game's save card does when pointed at or selected (<c>SaveGameUi.SetVisualState</c>),
/// for the mod's copies of it: the card rises, its border and buttons appear, the line over the
/// picture fades in and the shadow at the bottom grows. Eased by hand every frame instead of with
/// tweens, so a card the menu redraws away mid-motion leaves nothing running behind.
/// </summary>
internal sealed class SaveCardMotion : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
{
    /// <summary>The game's timings lie between 0.2 and 0.75 seconds; this lands in the middle.</summary>
    private const float Seconds = 0.3f;

    // Serialized, so a copy of a prepared card points at its own parts (Instantiate remaps them).
    [SerializeField]
    private Transform? card;
    [SerializeField]
    private Transform? dropShadow;
    [SerializeField]
    private CanvasGroup? line;
    [SerializeField]
    private CanvasGroup? buttons;
    [SerializeField]
    private CanvasGroup? border;
    [SerializeField]
    private RectTransform? shade;
    [SerializeField]
    private Graphic? shadeImage;

    private bool pointed;
    private bool selected;
    private float shown;
    private bool lineAlwaysShown;

    /// <summary>The line stays readable without pointing at the card (a friend's open table).</summary>
    public bool LineAlwaysShown
    {
        get => lineAlwaysShown;
        set
        {
            lineAlwaysShown = value;
            Apply();
        }
    }

    public void Attach(Transform? card, Transform? dropShadow, CanvasGroup? line, CanvasGroup? buttons, CanvasGroup? border, RectTransform? shade)
    {
        this.card = card;
        this.dropShadow = dropShadow;
        this.line = line;
        this.buttons = buttons;
        this.border = border;
        this.shade = shade;
        shadeImage = shade != null ? shade.GetComponent<Graphic>() : null;
        Apply();
    }

    public void OnPointerEnter(PointerEventData eventData) => pointed = true;

    public void OnPointerExit(PointerEventData eventData) => pointed = false;

    public void OnSelect(BaseEventData eventData) => selected = true;

    public void OnDeselect(BaseEventData eventData) => selected = false;

    private void OnDisable()
    {
        pointed = selected = false;
        shown = 0f;
        Apply();
    }

    private void Update()
    {
        var target = pointed || selected ? 1f : 0f;
        if (Mathf.Approximately(shown, target))
        {
            return;
        }

        shown = Mathf.MoveTowards(shown, target, Time.unscaledDeltaTime / Seconds);
        Apply();
    }

    private void Apply()
    {
        // Smooth at both ends, like the game's eased tweens.
        var t = shown * shown * (3f - (2f * shown));
        if (card != null)
        {
            var position = card.localPosition;
            card.localPosition = new Vector3(position.x, Mathf.Lerp(0f, 15f, t), position.z);
        }

        if (dropShadow != null)
        {
            dropShadow.localScale = Vector3.one * Mathf.Lerp(1f, 0.8f, t);
        }

        SetAlpha(line, lineAlwaysShown ? 1f : t);
        SetAlpha(buttons, t);
        SetAlpha(border, t);
        if (shade != null)
        {
            // A line shown all the time needs the darker ground under it from the start.
            shade.sizeDelta = new Vector2(shade.sizeDelta.x, Mathf.Lerp(lineAlwaysShown ? 170f : 75f, 250f, t));
        }

        if (shadeImage != null)
        {
            var color = shadeImage.color;
            shadeImage.color = new Color(color.r, color.g, color.b, Mathf.Lerp(0.6f, 0.7f, t));
        }
    }

    private static void SetAlpha(CanvasGroup? group, float alpha)
    {
        if (group != null)
        {
            group.alpha = alpha;
        }
    }
}

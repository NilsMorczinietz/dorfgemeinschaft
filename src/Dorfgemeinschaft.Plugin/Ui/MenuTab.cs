using System;
using Dorfromantik.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>
/// The behaviour of the multiplayer tab at the right edge of the main menu, a copy of the game's
/// mode tab ("Classic Mode") made clickable: under the pointer or the gamepad's selection it
/// slides a little further out of the edge and darkens, the way the game marks what is selected;
/// a click (or Submit) opens the multiplayer screen. Shown only while the menu is on its start
/// screen, fading in like the game's own corner panels.
/// </summary>
internal sealed class MenuTab : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
{
    private const float SlideOut = 14f;
    private const float AnimationSeconds = 0.15f;
    private const float FadeSeconds = 0.3f;

    private VerticalLayoutGroup? layout;
    private Ui_BiomeAffected? background;
    private CanvasGroup? group;
    private Action? hoverSound;
    private int basePadding;
    private float extended;
    private bool highlighted;

    public void Initialize(VerticalLayoutGroup? padding, Ui_BiomeAffected? biome, Action? onHover)
    {
        layout = padding;
        background = biome;
        hoverSound = onHover;
        basePadding = padding != null ? padding.padding.right : 0;
        group = GetComponent<CanvasGroup>();
        if (group == null)
        {
            group = gameObject.AddComponent<CanvasGroup>();
        }

        group.alpha = 0f;
    }

    public void OnPointerEnter(PointerEventData eventData) => Highlight(true);

    public void OnPointerExit(PointerEventData eventData) => Highlight(false);

    public void OnSelect(BaseEventData eventData) => Highlight(true);

    public void OnDeselect(BaseEventData eventData) => Highlight(false);

    private void OnEnable()
    {
        if (group != null)
        {
            group.alpha = 0f;
        }

        highlighted = false;
        extended = 0f;
        Apply();
    }

    private void Update()
    {
        if (group != null && group.alpha < 1f)
        {
            group.alpha = Mathf.Min(1f, group.alpha + (Time.unscaledDeltaTime / FadeSeconds));
        }

        var target = highlighted ? SlideOut : 0f;
        if (!Mathf.Approximately(extended, target))
        {
            extended = Mathf.MoveTowards(extended, target, SlideOut * Time.unscaledDeltaTime / AnimationSeconds);
            Apply();
        }
    }

    private void Highlight(bool on)
    {
        if (on == highlighted)
        {
            return;
        }

        highlighted = on;
        if (on)
        {
            hoverSound?.Invoke();
        }

        if (background != null)
        {
            background.ApplyNewColorModifier(on ? UiColorModifier.Darker : UiColorModifier.Lighter);
        }
    }

    private void Apply()
    {
        if (layout == null)
        {
            return;
        }

        layout.padding.right = basePadding + Mathf.RoundToInt(extended);
        LayoutRebuilder.MarkLayoutForRebuild((RectTransform)transform);
    }
}

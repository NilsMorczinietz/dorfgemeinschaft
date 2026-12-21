using System;
using Dorfromantik.UI;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>
/// What the game's mode tab (<c>UiTabIcon</c> with its <c>UiIconButton</c>) does, for the mod's
/// copies of it over the lobby: the chosen tab is lighter, outlined and underlined; a tab under
/// the pointer or the gamepad's selection lightens and shows the icon's highlight in place of the
/// icon at rest (crossfaded, as the game's <c>UiIconButton</c> does). Eased by hand
/// every frame, so a tab the menu redraws away leaves nothing running behind.
/// </summary>
internal sealed class ModeTabLook : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler, ISelectHandler, IDeselectHandler
{
    /// <summary>As the game's icon buttons (<c>transitionDuration</c>).</summary>
    private const float Seconds = 0.25f;

    private Ui_BiomeAffected? background;
    private CanvasGroup? hoverIcon;
    private CanvasGroup? restingIcon;
    private Action? hoverSound;
    private Action? idleClickSound;
    private bool selected;
    private bool interactive;
    private bool pointed;
    private bool focused;
    private float shown;
    private UiColorModifier applied = UiColorModifier.None;

    /// <param name="onIdleClick">
    /// The sound of a click on a tab without an action, as the game's tabs answer it: the chosen tab clicks,
    /// one that cannot be chosen sounds invalid.
    /// </param>
    public void Initialize(
        Ui_BiomeAffected? biome, CanvasGroup? resting, CanvasGroup? hover, bool isSelected, bool canChoose, Action? onHover, Action? onIdleClick = null)
    {
        background = biome;
        restingIcon = resting;
        hoverIcon = hover;
        selected = isSelected;
        interactive = canChoose;
        hoverSound = onHover;
        idleClickSound = onIdleClick;
        Apply();
    }

    public void OnPointerEnter(PointerEventData eventData) => Highlight(ref pointed, true);

    public void OnPointerExit(PointerEventData eventData) => Highlight(ref pointed, false);

    /// <summary>A tab with an action has its button, which plays the click; this answers the others.</summary>
    public void OnPointerClick(PointerEventData eventData)
    {
        if (!interactive)
        {
            idleClickSound?.Invoke();
        }
    }

    public void OnSelect(BaseEventData eventData) => Highlight(ref focused, true);

    public void OnDeselect(BaseEventData eventData) => Highlight(ref focused, false);

    private void OnDisable()
    {
        pointed = focused = false;
        shown = 0f;
        applied = UiColorModifier.None;
        Apply();
    }

    private void Update()
    {
        var target = Highlighted ? 1f : 0f;
        if (!Mathf.Approximately(shown, target) || applied == UiColorModifier.None)
        {
            shown = Mathf.MoveTowards(shown, target, Time.unscaledDeltaTime / Seconds);
            Apply();
        }
    }

    private bool Highlighted => interactive && (pointed || focused);

    private void Highlight(ref bool flag, bool on)
    {
        // Like the game's tabs, every tab sounds when the pointer comes onto it: chosen, choosable or not.
        var before = pointed || focused;
        flag = on;
        if (!before && (pointed || focused))
        {
            hoverSound?.Invoke();
        }

        Apply();
    }

    private void Apply()
    {
        if (hoverIcon != null)
        {
            hoverIcon.alpha = shown;
        }

        // The highlight has cut-outs (a filled shape with its details left open): the icon at rest must not show through.
        if (restingIcon != null)
        {
            restingIcon.alpha = 1f - shown;
        }

        // The game darkens its tabs and lightens the chosen one and the one pointed at.
        var modifier = selected || Highlighted ? UiColorModifier.Lighter : UiColorModifier.Darker;
        if (background != null && modifier != applied && background.isActiveAndEnabled)
        {
            background.ApplyNewColorModifier(modifier);
            applied = modifier;
        }
    }
}

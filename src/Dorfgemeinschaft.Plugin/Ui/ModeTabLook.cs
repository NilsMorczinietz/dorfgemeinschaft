using System;
using Dorfromantik.UI;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>
/// What the game's mode tab (<c>UiTabIcon</c> with its <c>UiIconButton</c>) does, for the mod's
/// copies of it over the lobby: the chosen tab is lighter, outlined and underlined; a tab under
/// the pointer or the gamepad's selection lightens and shows the icon's highlight. Eased by hand
/// every frame, so a tab the menu redraws away leaves nothing running behind.
/// </summary>
internal sealed class ModeTabLook : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
{
    /// <summary>As the game's icon buttons (<c>transitionDuration</c>).</summary>
    private const float Seconds = 0.25f;

    private Ui_BiomeAffected? background;
    private CanvasGroup? hoverIcon;
    private Action? hoverSound;
    private bool selected;
    private bool interactive;
    private bool pointed;
    private bool focused;
    private float shown;
    private UiColorModifier applied = UiColorModifier.None;

    public void Initialize(Ui_BiomeAffected? biome, CanvasGroup? hover, bool isSelected, bool canChoose, Action? onHover)
    {
        background = biome;
        hoverIcon = hover;
        selected = isSelected;
        interactive = canChoose;
        hoverSound = onHover;
        Apply();
    }

    public void OnPointerEnter(PointerEventData eventData) => Highlight(ref pointed, true);

    public void OnPointerExit(PointerEventData eventData) => Highlight(ref pointed, false);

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
        var before = Highlighted;
        flag = on;
        if (!before && Highlighted && !selected)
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

        // The game darkens its tabs and lightens the chosen one and the one pointed at.
        var modifier = selected || Highlighted ? UiColorModifier.Lighter : UiColorModifier.Darker;
        if (background != null && modifier != applied && background.isActiveAndEnabled)
        {
            background.ApplyNewColorModifier(modifier);
            applied = modifier;
        }
    }
}

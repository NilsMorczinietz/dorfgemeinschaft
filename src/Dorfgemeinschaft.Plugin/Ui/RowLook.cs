using System;
using Dorfromantik.UI;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>
/// A clickable row made from the game's leaderboard row: under the pointer or the gamepad's
/// selection it takes the color the game gives the player's own row.
/// </summary>
internal sealed class RowLook : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
{
    private Ui_BiomeAffected? background;
    private UiColorModifier normal;
    private UiColorModifier highlighted;
    private Action? hoverSound;
    private bool pointed;
    private bool focused;

    public void Initialize(Ui_BiomeAffected? biome, UiColorModifier normalModifier, UiColorModifier highlightModifier, Action? onHover)
    {
        background = biome;
        normal = normalModifier;
        highlighted = highlightModifier;
        hoverSound = onHover;
    }

    public void OnPointerEnter(PointerEventData eventData) => Set(ref pointed, true);

    public void OnPointerExit(PointerEventData eventData) => Set(ref pointed, false);

    public void OnSelect(BaseEventData eventData) => Set(ref focused, true);

    public void OnDeselect(BaseEventData eventData) => Set(ref focused, false);

    private void OnDisable()
    {
        pointed = focused = false;
    }

    private void Set(ref bool flag, bool on)
    {
        var before = pointed || focused;
        flag = on;
        var now = pointed || focused;
        if (now && !before)
        {
            hoverSound?.Invoke();
        }

        if (now != before && background != null && background.isActiveAndEnabled)
        {
            background.ApplyNewColorModifier(now ? highlighted : normal);
        }
    }
}

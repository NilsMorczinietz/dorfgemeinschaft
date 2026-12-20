using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>
/// A line of text that can be clicked (the save game's name, to rename it): under the pointer or the gamepad's
/// selection its letters turn pale.
/// </summary>
internal sealed class TextButtonLook : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
{
    private const float LitAlpha = 0.7f;

    private TextMeshProUGUI? label;
    private Action? hoverSound;
    private bool pointed;
    private bool focused;

    public void Initialize(TextMeshProUGUI text, Action? onHover)
    {
        label = text;
        hoverSound = onHover;
    }

    public void OnPointerEnter(PointerEventData eventData) => Set(ref pointed, true);

    public void OnPointerExit(PointerEventData eventData) => Set(ref pointed, false);

    public void OnSelect(BaseEventData eventData) => Set(ref focused, true);

    public void OnDeselect(BaseEventData eventData) => Set(ref focused, false);

    private void OnDisable()
    {
        pointed = focused = false;
        Show(false);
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

        if (now != before)
        {
            Show(now);
        }
    }

    private void Show(bool lit)
    {
        if (label != null)
        {
            var color = label.color;
            label.color = new Color(color.r, color.g, color.b, lit ? LitAlpha : 1f);
        }
    }
}

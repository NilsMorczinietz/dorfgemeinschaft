using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>
/// The input of a copied rule slider: while it is dragged only its own label follows (the menu is
/// redrawn when the rules change, which would take the slider from under the pointer); the new
/// level counts when it is let go. Keyboard and gamepad steps count at once.
/// </summary>
internal sealed class RuleSliderInput : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    private Action<int>? change;
    private Action<int>? show;
    private bool dragging;
    private int level;
    private int committed;

    public void Initialize(Slider slider, int current, Action<int> showLevel, Action<int> changeLevel)
    {
        level = committed = current;
        show = showLevel;
        change = changeLevel;
        slider.onValueChanged = new Slider.SliderEvent();
        slider.onValueChanged.AddListener(value =>
        {
            level = Mathf.RoundToInt(value);
            show?.Invoke(level);
            if (!dragging)
            {
                Commit();
            }
        });
    }

    public void OnPointerDown(PointerEventData eventData) => dragging = true;

    public void OnPointerUp(PointerEventData eventData)
    {
        dragging = false;
        Commit();
    }

    private void OnDisable()
    {
        if (dragging)
        {
            dragging = false;
            Commit();
        }
    }

    private void Commit()
    {
        if (level != committed)
        {
            committed = level;
            change?.Invoke(level);
        }
    }
}

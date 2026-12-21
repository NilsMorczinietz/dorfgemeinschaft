using System;
using Michsky.UI.ModernUIPack;
using UnityEngine;
using UnityEngine.Events;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>
/// What a copied game button does when clicked, with the game's click sound kept. The game's
/// <c>ButtonSound</c> subscribes to the button's click event when it wakes; replacing that event
/// (to drop the game's own actions) would drop the sound with it. So the event stays, the game's
/// stored actions on it are switched off, and the mod's action is looked up at the click.
/// </summary>
internal sealed class GameButtonClick : MonoBehaviour
{
    private Action? click;

    /// <summary>Points the button at <paramref name="action"/>; may be called again to change it.</summary>
    public static void Set(ButtonManager manager, Action action)
    {
        var target = manager.GetComponent<GameButtonClick>();
        if (target == null)
        {
            var clicked = manager.clickEvent ?? new UnityEvent();
            for (var i = 0; i < clicked.GetPersistentEventCount(); i++)
            {
                clicked.SetPersistentListenerState(i, UnityEventCallState.Off);
            }

            manager.clickEvent = clicked;
            target = manager.gameObject.AddComponent<GameButtonClick>();
            clicked.AddListener(target.Invoke);
        }

        target.click = action;
    }

    private void Invoke() => click?.Invoke();
}

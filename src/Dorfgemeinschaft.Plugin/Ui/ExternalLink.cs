using System;
using Dorfgemeinschaft.Plugin.Steam;
using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>Opens a web page: in the Steam overlay, so the player stays in the game, else in the browser.</summary>
internal static class ExternalLink
{
    public static void Open(string url)
    {
        if (!url.StartsWith("https://", StringComparison.Ordinal))
        {
            Plugin.Log.LogWarning($"Link not opened (not https): {url}");
            return;
        }

        try
        {
            var friends = SteamNative.Friends();
            if (friends != IntPtr.Zero && SteamNative.IsOverlayEnabled(SteamNative.Utils()))
            {
                SteamNative.ActivateGameOverlayToWebPage(friends, url);
                return;
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
        {
            Plugin.Log.LogWarning($"Steam overlay not available ({ex.GetType().Name}); opening the browser.");
        }

        Application.OpenURL(url);
    }
}

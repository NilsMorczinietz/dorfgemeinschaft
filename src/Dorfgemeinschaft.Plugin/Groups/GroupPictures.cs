using System;
using System.Collections.Generic;
using System.Globalization;
using Dorfgemeinschaft.Groups;
using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Groups;

/// <summary>
/// The pictures on the group cards: when a group's game ends here, the game's own screen recorder
/// (the one that takes the save games' pictures, without the interface) photographs the board, and
/// the picture is kept beside the group's file. The menu loads each picture once and keeps it
/// until the file changes. Without a recorder or a picture the card shows the game's default one.
/// </summary>
internal static class GroupPictures
{
    /// <summary>Loaded pictures by file and the time it was written; few groups, so kept for the session.</summary>
    private static readonly Dictionary<string, (DateTime Taken, Texture2D Texture)> Loaded = new Dictionary<string, (DateTime, Texture2D)>();

    /// <summary>Photographs the board for the group's card; quietly nothing outside a game.</summary>
    public static void Capture(GroupStore store, Guid group)
    {
        try
        {
            var recorder = UnityEngine.Object.FindObjectOfType<ScreenRecorder>();
            if (recorder == null)
            {
                return;
            }

            // The recorder renders the board camera alone and encodes the picture the way save games keep it.
            recorder.CaptureScreenshotInstantly();
            var picture = recorder.screenshotData;
            if (!GroupPicture.IsPicture(picture))
            {
                Plugin.Log.LogInfo("Groups: the game's recorder gave no usable picture; the card keeps its old one.");
                return;
            }

            if (store.SavePicture(group, picture))
            {
                Plugin.Log.LogInfo($"Groups: picture of {Short(group)} taken ({picture.Length / 1024} KB).");
            }
        }
        catch (Exception ex)
        {
            // A picture is never worth a failed game end.
            Plugin.Log.LogWarning($"Groups: no picture of {Short(group)}: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>The group's picture as a texture, or null to keep the game's default picture.</summary>
    public static Texture2D? Texture(GroupStore store, Guid group)
    {
        var key = store.Directory + "|" + group.ToString("N", CultureInfo.InvariantCulture);
        var taken = store.PictureTaken(group);
        if (taken == null)
        {
            Forget(key);
            return null;
        }

        if (Loaded.TryGetValue(key, out var known) && known.Taken == taken.Value && known.Texture != null)
        {
            return known.Texture;
        }

        Forget(key);
        if (store.LoadPicture(group) is not { } picture)
        {
            return null;
        }

        var texture = new Texture2D(2, 2, TextureFormat.RGB24, false) { name = "Dorfgemeinschaft_GroupPicture", hideFlags = HideFlags.HideAndDontSave };
        if (!texture.LoadImage(picture.Data, markNonReadable: true))
        {
            UnityEngine.Object.Destroy(texture);
            return null;
        }

        Loaded[key] = (picture.Taken, texture);
        return texture;
    }

    private static void Forget(string key)
    {
        if (Loaded.TryGetValue(key, out var known))
        {
            if (known.Texture != null)
            {
                UnityEngine.Object.Destroy(known.Texture);
            }

            Loaded.Remove(key);
        }
    }

    private static string Short(Guid group) => group.ToString("N", CultureInfo.InvariantCulture).Substring(0, 8);
}

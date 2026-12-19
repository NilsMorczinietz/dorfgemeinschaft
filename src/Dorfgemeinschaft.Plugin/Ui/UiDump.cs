using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Dorfgemeinschaft.Plugin.Ui;

/// <summary>
/// Development tool: waits for the main menu, writes the game's whole interface (every canvas,
/// with layout, texts, fonts, colors, images and the serialized fields of the game's own
/// components) to a text file, takes a picture of the screen and closes the game. The mod's own
/// menu entries are built from what this shows. Reads only.
/// </summary>
internal sealed class UiDump : MonoBehaviour
{
    public const string ResultFileName = "ui-dump-result.txt";
    public const string DumpFileName = "ui-dump.txt";

    private const float SettleSeconds = 6f;
    private const float TimeoutSeconds = 180f;

    private string resultPath = string.Empty;
    private string dumpPath = string.Empty;
    private float menuSince = -1f;
    private bool done;

    public static void Launch(string directory)
    {
        var holder = new GameObject(Plugin.Name + ".UiDump") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(holder);
        var dump = holder.AddComponent<UiDump>();
        dump.resultPath = Path.Combine(directory, ResultFileName);
        dump.dumpPath = Path.Combine(directory, DumpFileName);
        if (File.Exists(dump.resultPath))
        {
            File.Delete(dump.resultPath);
        }
    }

    private void Update()
    {
        if (done)
        {
            return;
        }

        if (Time.realtimeSinceStartup > TimeoutSeconds)
        {
            Finish("FAILED", "the main menu never showed up");
            return;
        }

        if (!MenuIsShown())
        {
            menuSince = -1f;
            return;
        }

        if (menuSince < 0f)
        {
            menuSince = Time.realtimeSinceStartup;
        }
        else if (Time.realtimeSinceStartup - menuSince >= SettleSeconds)
        {
            done = true;
            StartCoroutine(DumpAndQuit());
        }
    }

    /// <summary>The menu is set up; which of its screens are shown is part of the dump.</summary>
    private static bool MenuIsShown()
    {
        var menu = MainMenuUi.Instance;
        return menu != null && menu.IsInitialized;
    }

    private IEnumerator DumpAndQuit()
    {
        var text = new StringBuilder();
        foreach (var screen in Resources.FindObjectsOfTypeAll<MainMenuScreen>())
        {
            if (screen.gameObject.scene.IsValid())
            {
                text.Append("screen ").Append(screen.screenType).Append(" object=").Append(screen.name).Append(" visible=").Append(screen.Visible)
                    .Append(" active=").Append(screen.gameObject.activeInHierarchy).AppendLine();
            }
        }

        var canvases = 0;
        foreach (var canvas in Resources.FindObjectsOfTypeAll<Canvas>())
        {
            if (canvas.gameObject.scene.IsValid() && canvas.isRootCanvas)
            {
                canvases++;
                text.Append("=== canvas ").Append(canvas.name).Append(" scene=").Append(canvas.gameObject.scene.name)
                    .Append(" renderMode=").Append(canvas.renderMode).Append(" sortingOrder=").Append(canvas.sortingOrder).AppendLine();
                Dump(canvas.transform, 0, text);
            }
        }

        // Every loaded image, also those not on screen now, and the icon sets of the text system.
        text.AppendLine("=== sprites");
        foreach (var sprite in Resources.FindObjectsOfTypeAll<Sprite>().OrderBy(s => s.name, StringComparer.Ordinal))
        {
            text.Append("sprite ").Append(sprite.name).Append(' ').Append(V(sprite.rect.size)).Append(" border=").Append(sprite.border).AppendLine();
        }

        foreach (var asset in Resources.FindObjectsOfTypeAll<TMP_SpriteAsset>())
        {
            text.Append("=== sprite asset ").Append(asset.name).Append(" (").Append(asset.spriteCharacterTable.Count).Append(" icons)").AppendLine();
        }

        File.WriteAllText(dumpPath, text.ToString());
        ScreenCapture.CaptureScreenshot(Path.ChangeExtension(dumpPath, ".png"), 1);
        yield return new WaitForSecondsRealtime(1f);

        // Pictures of a few of the game's screens, as a reference for the mod's own.
        foreach (var screen in new[] { MainMenuScreenType.Settings_Other, MainMenuScreenType.NewsSection, MainMenuScreenType.LeaderboardScreen })
        {
            MainMenuUi.Instance.SwitchToScreen(screen);
            yield return new WaitForSecondsRealtime(1.5f);
            ScreenCapture.CaptureScreenshot(Path.Combine(Path.GetDirectoryName(dumpPath), "ui-dump-" + screen + ".png"), 1);
            yield return new WaitForSecondsRealtime(0.5f);
        }

        Finish("OK", $"{canvases} canvases written to {DumpFileName}; {Sandbox.SandboxState.DirectPreferenceWrites} direct preference writes kept in the sandbox");
    }

    private void Finish(string status, string message)
    {
        done = true;
        File.WriteAllLines(resultPath, new[] { status, "message: " + message });
        Plugin.Log.LogInfo($"UI dump {status}: {message}");
        Application.Quit();
    }

    private static void Dump(Transform node, int depth, StringBuilder text)
    {
        var indent = new string(' ', depth * 2);
        text.Append(indent).Append(node.name).Append(node.gameObject.activeSelf ? string.Empty : " [inactive]").AppendLine();
        foreach (var component in node.GetComponents<Component>())
        {
            if (component == null)
            {
                text.Append(indent).AppendLine("  - (missing script)");
                continue;
            }

            text.Append(indent).Append("  - ").Append(component.GetType().FullName);
            Describe(component, text);
            text.AppendLine();
        }

        for (var i = 0; i < node.childCount; i++)
        {
            Dump(node.GetChild(i), depth + 1, text);
        }
    }

    private static void Describe(Component component, StringBuilder text)
    {
        switch (component)
        {
            case RectTransform rect:
                text.Append(" anchors=").Append(V(rect.anchorMin)).Append('-').Append(V(rect.anchorMax))
                    .Append(" pivot=").Append(V(rect.pivot)).Append(" pos=").Append(V(rect.anchoredPosition))
                    .Append(" size=").Append(V(rect.sizeDelta)).Append(" scale=").Append(rect.localScale.x.ToString("0.##", CultureInfo.InvariantCulture));
                return;
            case TMP_Text label:
                text.Append(" text=\"").Append(Short(label.text)).Append("\" font=").Append(label.font != null ? label.font.name : "null")
                    .Append(" material=").Append(label.fontSharedMaterial != null ? label.fontSharedMaterial.name : "null")
                    .Append(" size=").Append(label.fontSize).Append(" auto=").Append(label.enableAutoSizing)
                    .Append(" style=").Append(label.fontStyle).Append(" color=").Append(C(label.color))
                    .Append(" align=").Append(label.alignment).Append(" spacing=").Append(label.characterSpacing);
                return;
            case Selectable selectable:
                text.Append(" interactable=").Append(selectable.interactable).Append(" transition=").Append(selectable.transition)
                    .Append(" target=").Append(selectable.targetGraphic != null ? selectable.targetGraphic.name : "null");
                if (selectable is Button button)
                {
                    // Targets and method names of the listeners are stripped from this Unity; the count is not.
                    text.Append(" onClickListeners=").Append(button.onClick.GetPersistentEventCount());
                }

                break;
            case Graphic graphic:
                text.Append(" color=").Append(C(graphic.color)).Append(" raycast=").Append(graphic.raycastTarget);
                if (graphic is Image image)
                {
                    text.Append(" sprite=").Append(image.sprite != null ? image.sprite.name : "null").Append(" type=").Append(image.type)
                        .Append(" material=").Append(image.material != null ? image.material.name : "null");
                }

                break;
            case HorizontalOrVerticalLayoutGroup layout:
                text.Append(" spacing=").Append(layout.spacing).Append(" padding=").Append(layout.padding)
                    .Append(" align=").Append(layout.childAlignment).Append(" controlSize=").Append(layout.childControlWidth).Append('/').Append(layout.childControlHeight)
                    .Append(" expand=").Append(layout.childForceExpandWidth).Append('/').Append(layout.childForceExpandHeight);
                return;
            case LayoutElement element:
                text.Append(" min=").Append(element.minWidth).Append('x').Append(element.minHeight)
                    .Append(" preferred=").Append(element.preferredWidth).Append('x').Append(element.preferredHeight)
                    .Append(" ignore=").Append(element.ignoreLayout);
                return;
            case CanvasGroup group:
                text.Append(" alpha=").Append(group.alpha).Append(" interactable=").Append(group.interactable);
                return;
        }

        // The game's own components and those of its UI packages: their serialized fields.
        var type = component.GetType();
        var assembly = type.Assembly.GetName().Name;
        if (assembly.StartsWith("UnityEngine", StringComparison.Ordinal) || assembly.StartsWith("Unity.", StringComparison.Ordinal))
        {
            return;
        }

        for (var current = type; current != null && current != typeof(MonoBehaviour); current = current.BaseType)
        {
            foreach (var field in current.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (field.IsPublic || field.IsDefined(typeof(SerializeField), false))
                {
                    var value = Value(field.GetValue(component));
                    if (value != null)
                    {
                        text.Append(' ').Append(field.Name).Append('=').Append(value);
                    }
                }
            }
        }
    }

    private static string? Value(object? value) => value switch
    {
        null => "null",
        UnityEngine.Object unityObject => unityObject != null ? unityObject.name + ":" + unityObject.GetType().Name : "null",
        string s => "\"" + Short(s) + "\"",
        Color color => C(color),
        Vector2 vector => V(vector),
        bool or int or float or Enum or Vector3 or Vector4 or Rect => Convert.ToString(value, CultureInfo.InvariantCulture),
        _ => null,
    };

    private static string Short(string s)
    {
        var line = s.Replace("\n", "\\n");
        return line.Length > 60 ? line.Substring(0, 60) + "…" : line;
    }

    private static string V(Vector2 v) => string.Format(CultureInfo.InvariantCulture, "({0:0.##},{1:0.##})", v.x, v.y);

    private static string C(Color c) => "#" + ColorUtility.ToHtmlStringRGBA(c);
}

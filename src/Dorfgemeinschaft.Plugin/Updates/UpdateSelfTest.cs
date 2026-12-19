using System;
using System.IO;
using Dorfgemeinschaft.Plugin.Ui;
using Dorfgemeinschaft.Updates;
using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Updates;

/// <summary>
/// Development check for tools/update-test.sh: waits for the update check, opens the multiplayer
/// screen and photographs it. A newer release is installed with the screen's own button (the game
/// closes, the installer updates it and starts it again); up to date, the result is written and the
/// game closes. Result file: <see cref="ResultFileName"/>, first line OK, UPDATING or FAILED; pictures
/// next to it.
/// </summary>
internal sealed class UpdateSelfTest : MonoBehaviour
{
    public const string ResultFileName = "update-selftest-result.txt";
    private const float TimeoutSeconds = 90f;

    private MultiplayerMenu menu = null!;
    private string resultPath = string.Empty;
    private int step;
    private float stepSince;
    private bool done;

    public static void Launch(MultiplayerMenu menu, string resultPath)
    {
        if (File.Exists(resultPath))
        {
            File.Delete(resultPath);
        }

        var holder = new GameObject(Plugin.Name + ".UpdateSelfTest") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(holder);
        var test = holder.AddComponent<UpdateSelfTest>();
        test.menu = menu;
        test.resultPath = resultPath;
    }

    private void Update()
    {
        if (done)
        {
            return;
        }

        var updates = UpdateService.Current;
        var waited = Time.realtimeSinceStartup - stepSince;
        var picture = Path.ChangeExtension(resultPath, null);
        switch (step)
        {
            case 0 when menu.GaveUp:
                Finish("FAILED", "the multiplayer menu could not be built from the game's interface");
                return;
            case 0 when updates != null && !UpdateService.IsChecking && menu.IsBuilt && waited > 3f:
                menu.Open();
                Next();
                break;
            case 1 when menu.IsOpen && waited > 1.5f:
                // -update.png before the update (with the notice), -current.png after it.
                ScreenCapture.CaptureScreenshot(picture + (updates!.Result.BlocksPlay ? "-update.png" : "-current.png"), 1);
                Next();
                break;
            case 2 when waited > 1f:
                switch (updates!.Result.State)
                {
                    case UpdateState.UpToDate:
                        Finish("OK", $"up to date, newest release {updates.Result.Latest!.Version}");
                        Application.Quit();
                        return;
                    case UpdateState.UpdateAvailable:
                        Write("UPDATING", $"to {updates.Result.Latest!.Version}");
                        updates.BeginUpdate();
                        Next();
                        break;
                    default:
                        Finish("FAILED", $"no answer: {updates.Result.Problem}");
                        Application.Quit();
                        return;
                }

                break;
            case 3 when updates!.Failed:
                Finish("FAILED", "the installer could not be started");
                Application.Quit();
                return;
            case 3 when waited > 0.5f:
                // The game closes by itself in a moment.
                ScreenCapture.CaptureScreenshot(picture + "-starting.png", 1);
                Next();
                break;
        }

        if (step < 3 && Time.realtimeSinceStartup > TimeoutSeconds)
        {
            Finish("FAILED", $"stuck in step {step}");
            Application.Quit();
        }
    }

    private void Next()
    {
        step++;
        stepSince = Time.realtimeSinceStartup;
    }

    private void Finish(string state, string text)
    {
        done = true;
        Write(state, text);
    }

    private void Write(string state, string text)
    {
        try
        {
            File.WriteAllLines(resultPath, new[] { state, "version: " + Plugin.ModVersion, "message: " + text });
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            Plugin.Log.LogError($"Updates: could not write the self-test result: {ex.Message}");
        }

        Plugin.Log.LogInfo($"Update self-test {state}: {text}");
    }
}

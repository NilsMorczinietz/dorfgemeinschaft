using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using Dorfgemeinschaft.Plugin.Ui;
using Dorfgemeinschaft.Updates;
using UnityEngine;
using UnityEngine.Networking;

namespace Dorfgemeinschaft.Plugin.Updates;

/// <summary>
/// Everyone at a table must run the same version, so multiplayer mode looks for a newer release
/// when it starts: it fetches the newest release's manifest and its signature, checks the signature
/// against the key built into the mod (<see cref="ReleaseKey.Official"/>) and compares the version.
/// A newer release blocks hosting and joining until the player updates. Updating hands over to the
/// installed copy of the installer, which downloads the package, checks its SHA-256 from the signed
/// manifest, waits for the game to close, installs and starts the game again in multiplayer mode.
/// Offline, before the first release or with a damaged answer nothing is blocked: the version check
/// in the lobby handshake still keeps different versions apart.
/// </summary>
internal sealed class UpdateService : MonoBehaviour
{
    public const string InstallerFolder = "installer";
    public const string InstallerFile = "Dorfgemeinschaft.Installer.ps1";

    private const int TimeoutSeconds = 15;
    private const float QuitDelaySeconds = 2f;

    private string source = UpdateSource.Official;
    private float quitAt = -1f;

    /// <summary>The running check, or null when multiplayer mode is off or the check is switched off.</summary>
    public static UpdateService? Current { get; private set; }

    /// <summary>True while the answer is outstanding: hosting and joining wait for it.</summary>
    public static bool IsChecking => Current != null && Current.Result.State == UpdateState.Checking;

    /// <summary>A newer release is out: hosting and joining stay closed until the player has updated.</summary>
    public static bool BlocksPlay => Current != null && Current.Result.BlocksPlay;

    public ReleaseCheckResult Result { get; private set; } = new ReleaseCheckResult(UpdateState.Checking, null, string.Empty);

    /// <summary>The installer has been started; the game closes in a moment.</summary>
    public bool Starting => quitAt >= 0f;

    /// <summary>The last attempt to start the update failed; the player may retry or update by hand.</summary>
    public bool Failed { get; private set; }

    public static string InstallerPath =>
        Path.Combine(Path.Combine(Path.GetDirectoryName(typeof(UpdateService).Assembly.Location) ?? string.Empty, InstallerFolder), InstallerFile);

    /// <param name="sourceSetting">Development only: another base URL for the release files (see <see cref="UpdateSource.TryParse"/>).</param>
    public static void Launch(string sourceSetting)
    {
        var holder = new GameObject(Plugin.Name + ".Updates") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(holder);
        var service = holder.AddComponent<UpdateService>();
        if (sourceSetting.Length > 0)
        {
            if (UpdateSource.TryParse(sourceSetting, out var custom))
            {
                service.source = custom;
                Plugin.Log.LogWarning($"Updates: using the test source {custom} instead of GitHub.");
            }
            else
            {
                Plugin.Log.LogError($"Updates: [Debug] UpdateSource '{sourceSetting}' ignored (only https, or http on 127.0.0.1).");
            }
        }

        Current = service;
        service.StartCoroutine(service.Check());
    }

    /// <summary>Starts the installer for <see cref="ReleaseCheckResult.Latest"/> and closes the game.</summary>
    public void BeginUpdate()
    {
        var latest = Result.Latest;
        if (latest == null || !Result.BlocksPlay || Starting)
        {
            return;
        }

        Failed = false;
        var script = InstallerPath;
        try
        {
            if (!File.Exists(script))
            {
                throw new FileNotFoundException("the installer copy is missing (installed by hand?)", script);
            }

            var start = new ProcessStartInfo(PowerShellPath(), UpdateLaunch.Arguments(script, UpdateSource.PackageUrl(source, latest), latest, Process.GetCurrentProcess().Id))
            {
                // Its own window: the player sees the download and the installation.
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(script),
            };
            using (Process.Start(start))
            {
            }
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException
            || ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception)
        {
            Plugin.Log.LogError($"Updates: could not start the installer: {ex.Message}");
            Failed = true;
            return;
        }

        Plugin.Log.LogInfo($"Updates: installer started for version {latest.Version}; closing the game.");
        quitAt = Time.realtimeSinceStartup + QuitDelaySeconds;
    }

    /// <summary>Looks once more, e.g. when a host turns out to have a newer version than this game found when it started.</summary>
    public void CheckAgain()
    {
        if (Result.State == UpdateState.Checking || Starting)
        {
            return;
        }

        Result = new ReleaseCheckResult(UpdateState.Checking, null, string.Empty);
        StartCoroutine(Check());
    }

    /// <summary>What is new, and where to download by hand.</summary>
    public void OpenReleasePage() => ExternalLink.Open(Result.Latest?.Page ?? ProjectLinks.Releases);

    private void Update()
    {
        // A moment to read that the update starts; the installer waits for the game to close.
        if (Starting && Time.realtimeSinceStartup >= quitAt)
        {
            quitAt = float.MaxValue;
            Application.Quit();
        }
    }

    private IEnumerator Check()
    {
        // Both files at once, so a slow network costs one timeout, not two.
        using var manifest = Request(source + ReleaseManifest.FileName);
        using var signature = Request(source + ReleaseManifest.SignatureFileName);
        var manifestDone = manifest.SendWebRequest();
        var signatureDone = signature.SendWebRequest();
        while (!manifestDone.isDone || !signatureDone.isDone)
        {
            // Release files are tiny; something large is not one of them.
            if (manifest.downloadedBytes > ReleaseManifest.MaxBytes)
            {
                manifest.Abort();
            }

            if (signature.downloadedBytes > (ulong)ReleaseSignature.MaxTextLength)
            {
                signature.Abort();
            }

            yield return null;
        }

        var problem = Problem(manifest) ?? Problem(signature);
        Result = problem != null
            ? ReleaseCheck.Unknown(problem)
            : ReleaseCheck.Evaluate(Plugin.ModVersion, manifest.downloadHandler.text, signature.downloadHandler.text, ReleaseKey.Official);

        switch (Result.State)
        {
            case UpdateState.UpdateAvailable:
                Plugin.Log.LogWarning($"Updates: version {Result.Latest!.Version} is out (this is {Plugin.ModVersion}); hosting and joining wait for the update.");
                break;
            case UpdateState.UpToDate:
                Plugin.Log.LogInfo($"Updates: up to date ({Plugin.ModVersion}; newest release {Result.Latest!.Version}).");
                break;
            default:
                Plugin.Log.LogInfo($"Updates: no answer ({Result.Problem}); multiplayer stays open.");
                break;
        }
    }

    private static UnityWebRequest Request(string url)
    {
        var request = UnityWebRequest.Get(url);
        request.timeout = TimeoutSeconds;
        request.redirectLimit = 5;
        return request;
    }

    private static string? Problem(UnityWebRequest request)
    {
        if (request.result != UnityWebRequest.Result.Success)
        {
            var status = request.responseCode > 0 ? $"HTTP {request.responseCode}" : request.error;
            return $"{Path.GetFileName(new Uri(request.url).AbsolutePath)}: {status}";
        }

        return null;
    }

    /// <summary>Windows PowerShell from the system folder, not whatever "powershell" the search path finds first.</summary>
    private static string PowerShellPath()
    {
        var path = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        return File.Exists(path) ? path : "powershell.exe";
    }

    private void OnDestroy()
    {
        if (Current == this)
        {
            Current = null;
        }
    }
}

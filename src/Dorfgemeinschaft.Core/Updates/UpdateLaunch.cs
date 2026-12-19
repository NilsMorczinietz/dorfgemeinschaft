using System;
using System.Globalization;
using System.Text;

namespace Dorfgemeinschaft.Updates;

/// <summary>The command line that hands an update over to the installed copy of the installer.</summary>
public static class UpdateLaunch
{
    /// <summary>
    /// Arguments for <c>powershell.exe</c>: run <paramref name="installerScript"/>, which downloads
    /// the package from <paramref name="packageUrl"/>, checks it against the signed manifest's
    /// SHA-256, waits for the game (<paramref name="gameProcessId"/>) to close, installs it and
    /// starts the game again in multiplayer mode.
    /// </summary>
    public static string Arguments(string installerScript, string packageUrl, ReleaseManifest release, int gameProcessId)
    {
        if (release == null)
        {
            throw new ArgumentNullException(nameof(release));
        }

        if (string.IsNullOrEmpty(installerScript) || !IsQuotable(installerScript) || installerScript[installerScript.Length - 1] == '\\')
        {
            throw new ArgumentException("not a usable script path", nameof(installerScript));
        }

        if (!UpdateSource.TryParse(packageUrl, out _) || packageUrl[packageUrl.Length - 1] == '/')
        {
            throw new ArgumentException("not a usable package URL", nameof(packageUrl));
        }

        if (gameProcessId <= 0)
        {
            throw new ArgumentException("not a process id", nameof(gameProcessId));
        }

        // The version and the hash were read strictly from the signed manifest: digits, letters, dots and hyphens.
        return new StringBuilder()
            .Append("-NoProfile -ExecutionPolicy Bypass -File \"").Append(installerScript).Append('"')
            .Append(" -UpdateUrl \"").Append(packageUrl).Append('"')
            .Append(" -UpdateVersion ").Append(release.Version)
            .Append(" -UpdateSha256 ").Append(release.Sha256)
            .Append(" -WaitForProcessId ").Append(gameProcessId.ToString(CultureInfo.InvariantCulture))
            .ToString();
    }

    /// <summary>Windows paths cannot hold a quote; one that does is not a path of ours.</summary>
    private static bool IsQuotable(string value)
    {
        foreach (var c in value)
        {
            if (c == '"' || c < ' ')
            {
                return false;
            }
        }

        return true;
    }
}

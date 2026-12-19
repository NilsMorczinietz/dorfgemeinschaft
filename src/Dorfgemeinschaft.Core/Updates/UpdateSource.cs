using System;

namespace Dorfgemeinschaft.Updates;

/// <summary>
/// Where the release files come from. Players always use GitHub; a development test may point the
/// mod at a local server (<c>[Debug] UpdateSource</c>), but only over https or on the loopback address.
/// </summary>
public static class UpdateSource
{
    /// <summary>The newest release's manifest and signature.</summary>
    public const string Official = ProjectLinks.LatestDownload;

    /// <summary>
    /// A base URL for the manifest, signature and package: https anywhere, plain http only on
    /// 127.0.0.1. Ends with a slash. Anything else (other schemes, user info, query, fragment,
    /// quotes or spaces) is refused, because the URL also ends up on the installer's command line.
    /// </summary>
    public static bool TryParse(string? text, out string baseUrl)
    {
        baseUrl = string.Empty;
        if (string.IsNullOrEmpty(text) || text!.Length > 512 || !Uri.TryCreate(text, UriKind.Absolute, out var uri))
        {
            return false;
        }

        foreach (var c in text)
        {
            if (c <= ' ' || c > '~' || c == '"' || c == '\'' || c == '`' || c == '\\')
            {
                return false;
            }
        }

        var secure = uri.Scheme == Uri.UriSchemeHttps;
        var loopback = uri.Scheme == Uri.UriSchemeHttp && uri.Host == "127.0.0.1";
        if ((!secure && !loopback) || uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0)
        {
            return false;
        }

        baseUrl = text[text.Length - 1] == '/' ? text : text + "/";
        return true;
    }

    /// <summary>
    /// The package of <paramref name="release"/>. From GitHub it is taken from the release's own tag,
    /// not from "latest", so a release published in between cannot swap it.
    /// </summary>
    public static string PackageUrl(string baseUrl, ReleaseManifest release)
    {
        if (release == null)
        {
            throw new ArgumentNullException(nameof(release));
        }

        return baseUrl == Official
            ? ProjectLinks.Releases + "/download/v" + release.Version + "/" + release.Package
            : baseUrl + release.Package;
    }
}

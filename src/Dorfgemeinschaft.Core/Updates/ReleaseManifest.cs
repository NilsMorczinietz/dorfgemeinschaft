using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Dorfgemeinschaft.Updates;

/// <summary>
/// The small, signed description of a release (asset <see cref="FileName"/>, signature
/// <see cref="SignatureFileName"/>): which version it is and which package belongs to it, with
/// size and SHA-256. Written by tools/package-release.sh. Read strictly: it comes from the network.
/// <code>
/// dorfgemeinschaft-release 1
/// version 0.2.0
/// package Dorfgemeinschaft-0.2.0.zip
/// size 451234
/// sha256 3f…(64 hex digits)
/// page https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/tag/v0.2.0
/// </code>
/// </summary>
public sealed class ReleaseManifest
{
    public const string FileName = "dorfgemeinschaft-release.txt";
    public const string SignatureFileName = FileName + ".sig";
    public const string Header = "dorfgemeinschaft-release 1";
    public const int MaxBytes = 2048;
    public const long MaxPackageBytes = 64L * 1024 * 1024;

    private static readonly string[] Keys = { "version", "package", "size", "sha256", "page" };
    private static readonly Regex Sha256Pattern = new Regex(@"\A[0-9a-f]{64}\z", RegexOptions.CultureInvariant);

    private ReleaseManifest(SemanticVersion version, string package, long size, string sha256, string page)
    {
        Version = version;
        Package = package;
        Size = size;
        Sha256 = sha256;
        Page = page;
    }

    public SemanticVersion Version { get; }

    /// <summary>File name of the package among the release's assets.</summary>
    public string Package { get; }

    public long Size { get; }

    /// <summary>SHA-256 of the package, 64 lower-case hex digits.</summary>
    public string Sha256 { get; }

    /// <summary>The release's page on GitHub (what is new).</summary>
    public string Page { get; }

    public static string ExpectedPackage(SemanticVersion version) => "Dorfgemeinschaft-" + version + ".zip";

    /// <summary>The manifest's text, as tools/package-release.sh writes it.</summary>
    public static string Format(SemanticVersion version, long size, string sha256) =>
        Header + "\n"
        + "version " + version + "\n"
        + "package " + ExpectedPackage(version) + "\n"
        + "size " + size.ToString(CultureInfo.InvariantCulture) + "\n"
        + "sha256 " + sha256 + "\n"
        + "page " + ProjectLinks.Releases + "/tag/v" + version + "\n";

    public static bool TryParse(byte[]? bytes, out ReleaseManifest? manifest, out string error)
    {
        manifest = null;
        if (bytes == null || bytes.Length == 0 || bytes.Length > MaxBytes)
        {
            error = "size";
            return false;
        }

        foreach (var b in bytes)
        {
            if ((b < 0x20 || b > 0x7E) && b != (byte)'\n')
            {
                error = "characters";
                return false;
            }
        }

        var lines = Encoding.ASCII.GetString(bytes).Split('\n');
        if (lines[0] != Header)
        {
            error = "header";
            return false;
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 1; i < lines.Length; i++)
        {
            if (lines[i].Length == 0 && i == lines.Length - 1)
            {
                break;
            }

            var space = lines[i].IndexOf(' ');
            var key = space > 0 ? lines[i].Substring(0, space) : string.Empty;
            if (Array.IndexOf(Keys, key) < 0 || values.ContainsKey(key))
            {
                error = "line " + i.ToString(CultureInfo.InvariantCulture);
                return false;
            }

            values[key] = lines[i].Substring(space + 1);
        }

        if (values.Count != Keys.Length)
        {
            error = "missing entries";
            return false;
        }

        if (!SemanticVersion.TryParse(values["version"], out var version) || version.ToString() != values["version"])
        {
            error = "version";
            return false;
        }

        if (values["package"] != ExpectedPackage(version))
        {
            error = "package";
            return false;
        }

        if (!long.TryParse(values["size"], NumberStyles.None, CultureInfo.InvariantCulture, out var size) || size <= 0 || size > MaxPackageBytes)
        {
            error = "package size";
            return false;
        }

        if (!Sha256Pattern.IsMatch(values["sha256"]))
        {
            error = "sha256";
            return false;
        }

        // Only a page of this project's releases is ever shown as a link.
        if (values["page"] != ProjectLinks.Releases + "/tag/v" + version)
        {
            error = "page";
            return false;
        }

        manifest = new ReleaseManifest(version, values["package"], size, values["sha256"], values["page"]);
        error = string.Empty;
        return true;
    }
}

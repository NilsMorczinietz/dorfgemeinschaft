namespace Dorfgemeinschaft.Updates;

/// <summary>Where the mod lives: the repository, its releases and the files of the latest release.</summary>
public static class ProjectLinks
{
    public const string Repository = "https://github.com/NilsMorczinietz/dorfgemeinschaft";

    public const string Releases = Repository + "/releases";

    /// <summary>GitHub redirects this to the assets of the newest (non-pre-)release.</summary>
    public const string LatestDownload = Releases + "/latest/download/";
}

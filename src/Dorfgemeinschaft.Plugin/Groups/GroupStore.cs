using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Dorfgemeinschaft.Groups;

namespace Dorfgemeinschaft.Plugin.Groups;

/// <summary>
/// The group files of this computer, one per group (<c>&lt;id&gt;.dgroup</c>, see <see cref="GroupCodec"/>).
/// Written to a temporary file first; the previous version stays as <c>.bak</c> and is read when
/// the file itself is missing or damaged. Files that cannot be read are left alone and skipped.
/// </summary>
internal sealed class GroupStore
{
    private const string Extension = ".dgroup";
    private const string BackupExtension = ".bak";
    private const string TemporaryExtension = ".tmp";

    /// <summary>The card's picture beside the group's file (<see cref="GroupPicture"/>).</summary>
    private const string PictureExtension = ".picture";

    /// <summary>Where deleted groups go; the folder is not read.</summary>
    private const string DeletedFolder = "deleted";

    /// <summary>More group files than this are not read (each holds one group of friends).</summary>
    private const int MaxFiles = 256;

    public GroupStore(string directory) => Directory = directory;

    public string Directory { get; }

    public List<Group> LoadAll()
    {
        var groups = new List<Group>();
        if (!System.IO.Directory.Exists(Directory))
        {
            return groups;
        }

        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in System.IO.Directory.GetFiles(Directory))
        {
            var name = Path.GetFileName(path);
            var stem = name.EndsWith(Extension + BackupExtension, StringComparison.OrdinalIgnoreCase)
                ? name.Substring(0, name.Length - BackupExtension.Length - Extension.Length)
                : name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - Extension.Length) : null;
            if (stem != null && Guid.TryParseExact(stem, "N", out _))
            {
                names.Add(stem.ToLowerInvariant());
            }
        }

        foreach (var stem in names)
        {
            if (groups.Count >= MaxFiles)
            {
                Plugin.Log.LogWarning($"Groups: more than {MaxFiles} group files in {Directory}; the rest is not read.");
                break;
            }

            var path = Path.Combine(Directory, stem + Extension);
            if (TryRead(path, stem, out var group) || TryRead(path + BackupExtension, stem, out group))
            {
                groups.Add(group!);
            }
            else
            {
                Plugin.Log.LogWarning($"Groups: {stem}{Extension} cannot be read and is skipped (the file stays as it is).");
            }
        }

        Plugin.Log.LogInfo($"Groups: {groups.Count} group(s) in {Directory}.");
        return groups;
    }

    public bool Save(Group group)
    {
        var stem = group.Id.ToString("N", CultureInfo.InvariantCulture);
        var path = Path.Combine(Directory, stem + Extension);
        var temporary = path + TemporaryExtension;
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            var data = GroupCodec.EncodeFile(group);
            using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(data, 0, data.Length);
                file.Flush(flushToDisk: true);
            }

            if (File.Exists(path))
            {
                // The last good version stays next to the new one.
                File.Copy(path, path + BackupExtension, overwrite: true);
                File.Delete(path);
            }

            File.Move(temporary, path);
            return true;
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is InvalidOperationException)
        {
            Plugin.Log.LogError($"Groups: could not save {stem}{Extension}: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Deletes a group here: its file and backup move to <c>deleted/</c> beside them (never read
    /// again, but not lost should the player change their mind). False if that failed.
    /// </summary>
    public bool Remove(Guid id)
    {
        var stem = id.ToString("N", CultureInfo.InvariantCulture);
        var path = Path.Combine(Directory, stem + Extension);
        var bin = Path.Combine(Directory, DeletedFolder);
        try
        {
            System.IO.Directory.CreateDirectory(bin);
            foreach (var file in new[] { path, path + BackupExtension, Path.Combine(Directory, stem + PictureExtension) })
            {
                if (File.Exists(file))
                {
                    var target = Path.Combine(bin, Path.GetFileName(file));
                    if (File.Exists(target))
                    {
                        File.Delete(target);
                    }

                    File.Move(file, target);
                }
            }

            Plugin.Log.LogInfo($"Groups: {stem.Substring(0, 8)} deleted here (moved to {DeletedFolder}/).");
            return true;
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
        {
            Plugin.Log.LogError($"Groups: could not delete {stem}{Extension}: {ex.Message}");
            return false;
        }
    }

    private static bool TryRead(string path, string stem, out Group? group)
    {
        group = null;
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length > GroupCodec.MaxDocumentBytes + 64)
            {
                return false;
            }

            return GroupCodec.TryDecodeFile(File.ReadAllBytes(path), out group)
                && string.Equals(group!.Id.ToString("N", CultureInfo.InvariantCulture), stem, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            Plugin.Log.LogWarning($"Groups: could not read {Path.GetFileName(path)}: {ex.Message}");
            return false;
        }
    }

    /// <summary>The picture for the group's card, as taken at the end of its last game here; false if that failed.</summary>
    public bool SavePicture(Guid id, byte[] picture)
    {
        if (!GroupPicture.IsPicture(picture))
        {
            return false;
        }

        var path = PicturePath(id);
        var temporary = path + TemporaryExtension;
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            File.WriteAllBytes(temporary, picture);
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            File.Move(temporary, path);
            return true;
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
        {
            Plugin.Log.LogWarning($"Groups: could not keep the picture of {Path.GetFileName(path)}: {ex.Message}");
            return false;
        }
    }

    /// <summary>The group's picture and when it was taken; null without one (or with a damaged one).</summary>
    public (byte[] Data, DateTime Taken)? LoadPicture(Guid id)
    {
        var path = PicturePath(id);
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.Length > GroupPicture.MaxBytes)
            {
                return null;
            }

            var data = File.ReadAllBytes(path);
            return GroupPicture.IsPicture(data) ? (data, file.LastWriteTimeUtc) : null;
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
        {
            return null;
        }
    }

    /// <summary>When the group's picture was taken; null without one. Cheap: only looks at the file.</summary>
    public DateTime? PictureTaken(Guid id)
    {
        try
        {
            var file = new FileInfo(PicturePath(id));
            return file.Exists ? file.LastWriteTimeUtc : null;
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
        {
            return null;
        }
    }

    private string PicturePath(Guid id) => Path.Combine(Directory, id.ToString("N", CultureInfo.InvariantCulture) + PictureExtension);
}

namespace Dorfgemeinschaft.Groups;

/// <summary>
/// The picture on a group's card: the board of the group's last game, as the game's own screen
/// recorder takes it for save games (PNG or JPEG). Kept beside the group's file on this computer
/// only; never sent. Anything else in the file is not shown.
/// </summary>
public static class GroupPicture
{
    /// <summary>A full-HD JPEG or PNG of the board is well below this.</summary>
    public const int MaxBytes = 8 * 1024 * 1024;

    private static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
    private static readonly byte[] Jpeg = { 0xFF, 0xD8, 0xFF };

    /// <summary>Whether <paramref name="data"/> is a picture worth handing to the image decoder: a PNG or JPEG of sane size.</summary>
    public static bool IsPicture(byte[]? data) =>
        data != null && data.Length >= 32 && data.Length <= MaxBytes && (StartsWith(data, Png) || StartsWith(data, Jpeg));

    private static bool StartsWith(byte[] data, byte[] signature)
    {
        for (var i = 0; i < signature.Length; i++)
        {
            if (data[i] != signature[i])
            {
                return false;
            }
        }

        return true;
    }
}

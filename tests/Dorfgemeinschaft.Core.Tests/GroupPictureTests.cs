using System.Linq;
using Dorfgemeinschaft.Groups;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

/// <summary>Only real pictures of sane size reach the image decoder.</summary>
public class GroupPictureTests
{
    [Fact]
    public void PngAndJpegAreTaken()
    {
        Assert.True(GroupPicture.IsPicture(WithHeader(0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A)));
        Assert.True(GroupPicture.IsPicture(WithHeader(0xFF, 0xD8, 0xFF, 0xE0)));
    }

    [Fact]
    public void AnythingElseIsRefused()
    {
        Assert.False(GroupPicture.IsPicture(null));
        Assert.False(GroupPicture.IsPicture(System.Array.Empty<byte>()));
        Assert.False(GroupPicture.IsPicture(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }));
        Assert.False(GroupPicture.IsPicture(WithHeader(0x50, 0x36, 0x0A)));
        Assert.False(GroupPicture.IsPicture(WithHeader(0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x00)));

        var huge = new byte[GroupPicture.MaxBytes + 1];
        huge[0] = 0xFF;
        huge[1] = 0xD8;
        huge[2] = 0xFF;
        Assert.False(GroupPicture.IsPicture(huge));
    }

    private static byte[] WithHeader(params byte[] header) => header.Concat(new byte[64]).ToArray();
}

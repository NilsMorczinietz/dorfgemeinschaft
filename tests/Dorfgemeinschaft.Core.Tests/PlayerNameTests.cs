using System.Text;
using Dorfgemeinschaft.Net;
using Dorfgemeinschaft.Session;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

public class PlayerNameTests
{
    [Theory]
    [InlineData("Nils", "Nils")]
    [InlineData("  Jörg Müller ", "Jörg Müller")]
    [InlineData("a\nb\tc\u0000d", "abcd")]
    [InlineData("x\u202Ey\u200Bz", "xyz")]
    [InlineData("", "Player")]
    [InlineData(null, "Player")]
    [InlineData("\u0001\u0002", "Player")]
    [InlineData("   ", "Player")]
    [InlineData("🌲Dorf🌲", "🌲Dorf🌲")]
    [InlineData("<size=300>Nils</size>", "\u2039size=300>Nils\u2039/size>")]
    public void NamesAreCleaned(string? input, string expected) => Assert.Equal(expected, PlayerName.Sanitize(input));

    [Fact]
    public void HalfSurrogatePairsAreDropped()
    {
        // Built at run time: attribute arguments cannot carry unpaired surrogates.
        var high = ((char)0xD83D).ToString();
        var low = ((char)0xDE00).ToString();

        Assert.Equal("ab", PlayerName.Sanitize("ab" + high));
        Assert.Equal("ab", PlayerName.Sanitize(low + "ab"));
        Assert.Equal("ab", PlayerName.Sanitize("a" + low + high + "b"));
    }

    [Fact]
    public void LongNamesAreCutWithoutBreakingCharacters()
    {
        var name = PlayerName.Sanitize(new string('x', 100));
        Assert.Equal(PlayerName.MaxCharacters, name.Length);

        var emoji = PlayerName.Sanitize(string.Concat(System.Linq.Enumerable.Repeat("🌲", 40)));
        Assert.True(emoji.Length <= PlayerName.MaxCharacters);
        Assert.True(Encoding.UTF8.GetByteCount(emoji) <= MessageCodec.MaxStringBytes);
        Assert.Equal(0, emoji.Length % 2);
        Assert.DoesNotContain('\uFFFD', emoji);
    }

    [Fact]
    public void ACleanedNameAlwaysFitsIntoAHello()
    {
        var random = new System.Random(7);
        for (var i = 0; i < 2000; i++)
        {
            var chars = new char[random.Next(0, 60)];
            for (var c = 0; c < chars.Length; c++)
            {
                chars[c] = (char)random.Next(0, 0x10000);
            }

            var name = PlayerName.Sanitize(new string(chars));
            var packet = MessageCodec.Encode(new HelloMessage(1, "0.1.0", "1.2.3.3", name));
            Assert.True(MessageCodec.TryDecode(packet, out var decoded));
            Assert.Equal(name, ((HelloMessage)decoded!).PlayerName);
        }
    }
}

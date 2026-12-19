using System;
using System.Security.Cryptography;
using System.Text;
using Dorfgemeinschaft.Updates;
using Xunit;

namespace Dorfgemeinschaft.Core.Tests;

public class SemanticVersionTests
{
    [Theory]
    [InlineData("0.1.0")]
    [InlineData("1.20.3")]
    [InlineData("1.0.0-beta.2")]
    [InlineData("1.0.0-x-y.7.z")]
    public void ValidVersionsRoundTrip(string text)
    {
        Assert.True(SemanticVersion.TryParse(text, out var version));
        Assert.Equal(text, version.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1.0")]
    [InlineData("v1.0.0")]
    [InlineData("01.0.0")]
    [InlineData("1.0.0-01")]
    [InlineData("1.0.0-")]
    [InlineData("1.0.0-a..b")]
    [InlineData("1.0.0 ")]
    [InlineData("1.0.0\n")]
    [InlineData("123456.0.0")]
    public void InvalidVersionsAreRejected(string? text) => Assert.False(SemanticVersion.TryParse(text, out _));

    [Fact]
    public void BuildMetadataIsIgnored()
    {
        Assert.True(SemanticVersion.TryParse("0.1.0+4865251c", out var version));
        Assert.Equal("0.1.0", version.ToString());
    }

    [Fact]
    public void PrecedenceFollowsSemVer()
    {
        // The example chain of SemVer 2.0, section 11, plus numeric parts beyond one digit.
        var ordered = new[]
        {
            "0.9.9", "1.0.0-alpha", "1.0.0-alpha.1", "1.0.0-alpha.beta", "1.0.0-beta", "1.0.0-beta.2", "1.0.0-beta.11",
            "1.0.0-rc.1", "1.0.0", "1.0.1", "1.2.0", "1.10.0", "2.0.0",
        };
        for (var i = 0; i < ordered.Length; i++)
        {
            for (var j = 0; j < ordered.Length; j++)
            {
                Assert.True(SemanticVersion.TryParse(ordered[i], out var a));
                Assert.True(SemanticVersion.TryParse(ordered[j], out var b));
                Assert.Equal(Math.Sign(i.CompareTo(j)), Math.Sign(a.CompareTo(b)));
            }
        }
    }
}

public class ReleaseManifestTests
{
    private static readonly string Hash = new string('a', 64);

    private static byte[] Text(string text) => Encoding.ASCII.GetBytes(text);

    private static string Valid(string version = "0.2.0") => ReleaseManifest.Format(Parse(version), 451234, Hash);

    private static SemanticVersion Parse(string text)
    {
        Assert.True(SemanticVersion.TryParse(text, out var version));
        return version;
    }

    [Fact]
    public void TheWrittenFormatIsRead()
    {
        Assert.True(ReleaseManifest.TryParse(Text(Valid()), out var manifest, out var error), error);
        Assert.Equal("0.2.0", manifest!.Version.ToString());
        Assert.Equal("Dorfgemeinschaft-0.2.0.zip", manifest.Package);
        Assert.Equal(451234, manifest.Size);
        Assert.Equal(Hash, manifest.Sha256);
        Assert.Equal("https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/tag/v0.2.0", manifest.Page);
    }

    [Theory]
    [InlineData("version 0.2.0", "version 0.2")]
    [InlineData("version 0.2.0", "version 0.2.0+abc")]
    [InlineData("package Dorfgemeinschaft-0.2.0.zip", "package ../../evil.zip")]
    [InlineData("package Dorfgemeinschaft-0.2.0.zip", "package Dorfgemeinschaft-0.3.0.zip")]
    [InlineData("size 451234", "size 0")]
    [InlineData("size 451234", "size -5")]
    [InlineData("size 451234", "size 999999999999")]
    [InlineData("size 451234", "size 1e5")]
    [InlineData("dorfgemeinschaft-release 1", "dorfgemeinschaft-release 2")]
    [InlineData("page https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/tag/v0.2.0", "page https://evil.example/")]
    [InlineData("page https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/tag/v0.2.0", "page https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/tag/v0.2.0/../x")]
    [InlineData("\nsize 451234", "\nsize 451234\nsize 451234")]
    [InlineData("\nsize 451234", "\nsizes 451234")]
    [InlineData("\nsize 451234", "")]
    [InlineData("\n", "\r\n")]
    public void DamagedManifestsAreRejected(string original, string replacement)
    {
        var text = Valid();
        Assert.Contains(original, text, StringComparison.Ordinal);
        Assert.False(ReleaseManifest.TryParse(Text(text.Replace(original, replacement, StringComparison.Ordinal)), out _, out _));
    }

    [Fact]
    public void UppercaseOrShortHashesAreRejected()
    {
        Assert.False(ReleaseManifest.TryParse(Text(Valid().Replace(Hash, Hash.ToUpperInvariant(), StringComparison.Ordinal)), out _, out _));
        Assert.False(ReleaseManifest.TryParse(Text(Valid().Replace(Hash, Hash.Substring(1), StringComparison.Ordinal)), out _, out _));
    }

    [Fact]
    public void SizeAndCharactersAreLimited()
    {
        Assert.False(ReleaseManifest.TryParse(null, out _, out _));
        Assert.False(ReleaseManifest.TryParse(Array.Empty<byte>(), out _, out _));
        Assert.False(ReleaseManifest.TryParse(Text(Valid() + new string('x', ReleaseManifest.MaxBytes)), out _, out _));
        Assert.False(ReleaseManifest.TryParse(Encoding.UTF8.GetBytes(Valid().Replace("0.2.0\n", "0.2.0ä\n", StringComparison.Ordinal)), out _, out _));
        Assert.False(ReleaseManifest.TryParse(Text(Valid().Replace("version", "version\t", StringComparison.Ordinal)), out _, out _));
    }

    [Fact]
    public void EveryTruncationIsRejected()
    {
        var bytes = Text(Valid());
        for (var length = 0; length < bytes.Length - 1; length++)
        {
            Assert.False(ReleaseManifest.TryParse(bytes.AsSpan(0, length).ToArray(), out _, out _));
        }

        // Without the final line break it is still complete.
        Assert.True(ReleaseManifest.TryParse(bytes.AsSpan(0, bytes.Length - 1).ToArray(), out _, out _));
    }
}

public class ReleaseSignatureTests
{
    // Made with OpenSSL, exactly as tools/package-release.sh signs (a throw-away test key, not the release key):
    //   openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:3072 -out test.pem
    //   openssl dgst -sha256 -sign test.pem -out manifest.sig manifest.txt
    private const string OpenSslModulus = "ALLLq1agMv/8Vv8os+amUg/24kXiWydYegtYWV77b4vT71+/ZvqGNy/qhEMke7Catg6WZ4au94M3dZ4T+IONkW3MNHwwrkr0n1oZEM0fHsH2aIo4wrsuFJHCwuI62gfzfgD/NQlIvUxJqsuCQ7bpCYwHjT3Pe0sa1BKKf5cjieMnJt2Y+XGe4GmoRYUvDHzpJdYJ1N8KpDaZxaRRkvc6bf8OfSIZzITeaHH1dyjwF6tn3Q8NceHIT1Z/qqffc5AQiiR4nQGcKjwOH3AKcYo3rcvvvyzw6YNfakc21AEKh2E12KSzudRLIMCYb2csV2mGOEscMxxI04MeuWbpBWRSKvkjA5vBwbOG27FkwP+bsg8vYBOkiO5E2gBMsEQ1X06If5Z/0RV6yEqpPWbhfo7WsMMeuZLd7leCV+XUss0M/TGIqtCNmx81oi1DczFzbH1YNL4z7JMirCfo1wnBN59i/qWohsvEl0dZ4DMQJTqck8+nxq7DxMH9rNOC5+GyvMk+Uw==";
    private const string OpenSslSignature = "QNeywAoptRNdMs80xCRwIC+y4jCnZYT3C2dBVdf2MO8vh+Ee2mNDWVnjR5L53bnBK9nXFOeeKGLZ8iTnba90T2hTRx3O0+K6ylccfop9YhS17hkP+UpWIe/dYNX263ThreDoMBE/mF6GzHXLq3FfahP7Bh1x9yXG8lHnu5mSwpolKo3mHlO+woRE0iPIRDzCZ2P5kd1p5peNSkI8YtPCQR9UMLE1AuNRopu9YNu2wDPQi2rn0HO/jMR/um52o5/H4QSCA3uFPNOHZ7rrK9UEmJXUoErokQgdrJtKegK/4HG3qgunJee+2qQI41hD1iSZkhhOczz+z69t4znibjOfp7YlqIAH1heXoY0l1mXOzg6/mCttc2xOaLt+1eX+h6h7ZOIaWncNtvHKYZbOOH/o1nNNDIwordlwByCv+PDOZaWiI4aJ/P3B+l1+wRPMsdP6jA8meDvzbdMpnt3yPiW88W1cOeCLegErvkviRT1wG6uhE2pHmbTwmXNmArGiqDHW";
    private const string OpenSslManifest = "ZG9yZmdlbWVpbnNjaGFmdC1yZWxlYXNlIDEKdmVyc2lvbiAwLjIuMApwYWNrYWdlIERvcmZnZW1laW5zY2hhZnQtMC4yLjAuemlwCnNpemUgNDUxMjM0CnNoYTI1NiAyZDcxMTY0MmI3MjZiMDQ0MDE2MjdjYTlmYmFjMzJmNWM4NTMwZmIxOTAzY2M0ZGIwMjI1ODcxNzkyMWE0ODgxCnBhZ2UgaHR0cHM6Ly9naXRodWIuY29tL05pbHNNb3JjemluaWV0ei9kb3JmZ2VtZWluc2NoYWZ0L3JlbGVhc2VzL3RhZy92MC4yLjAK";

    private static readonly ReleaseKey OpenSslKey = ReleaseKey.FromBase64(OpenSslModulus, "AQAB");

    [Fact]
    public void AnOpenSslSignatureIsAccepted()
    {
        Assert.True(ReleaseSignature.Verify(Convert.FromBase64String(OpenSslManifest), Convert.FromBase64String(OpenSslSignature), OpenSslKey));
    }

    [Fact]
    public void EveryChangedBitIsNoticed()
    {
        var data = Convert.FromBase64String(OpenSslManifest);
        var signature = Convert.FromBase64String(OpenSslSignature);
        for (var bit = 0; bit < data.Length * 8; bit += 7)
        {
            var changed = (byte[])data.Clone();
            changed[bit / 8] ^= (byte)(1 << (bit % 8));
            Assert.False(ReleaseSignature.Verify(changed, signature, OpenSslKey));
        }

        for (var bit = 0; bit < signature.Length * 8; bit += 5)
        {
            var changed = (byte[])signature.Clone();
            changed[bit / 8] ^= (byte)(1 << (bit % 8));
            Assert.False(ReleaseSignature.Verify(data, changed, OpenSslKey));
        }
    }

    [Fact]
    public void WrongLengthsAndOtherKeysAreRejected()
    {
        var data = Convert.FromBase64String(OpenSslManifest);
        var signature = Convert.FromBase64String(OpenSslSignature);
        Assert.False(ReleaseSignature.Verify(data, signature.AsSpan(1).ToArray(), OpenSslKey));
        Assert.False(ReleaseSignature.Verify(data, new byte[signature.Length], OpenSslKey));
        Assert.False(ReleaseSignature.Verify(data, null, OpenSslKey));
        Assert.False(ReleaseSignature.Verify(null, signature, OpenSslKey));
        Assert.False(ReleaseSignature.Verify(data, signature, ReleaseKey.Official));
    }

    [Fact]
    public void MatchesTheStandardImplementationForFreshKeys()
    {
        for (var round = 0; round < 3; round++)
        {
            using var rsa = RSA.Create(3072);
            var parameters = rsa.ExportParameters(false);
            var key = new ReleaseKey(parameters.Modulus!, parameters.Exponent!);
            var data = Encoding.ASCII.GetBytes("release " + round);
            var pkcs1 = rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var pss = rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
            var sha1 = rsa.SignData(data, HashAlgorithmName.SHA1, RSASignaturePadding.Pkcs1);
            Assert.True(ReleaseSignature.Verify(data, pkcs1, key));
            Assert.False(ReleaseSignature.Verify(data, pss, key));
            Assert.False(ReleaseSignature.Verify(data, sha1, key));
        }
    }

    [Fact]
    public void SmallKeysAreRefused()
    {
        using var rsa = RSA.Create(2048);
        var parameters = rsa.ExportParameters(false);
        Assert.Throws<ArgumentException>(() => new ReleaseKey(parameters.Modulus!, parameters.Exponent!));
    }

    [Fact]
    public void TheOfficialKeyIsLoaded() => Assert.True(ReleaseKey.Official.Length * 8 >= ReleaseKey.MinimumBits);

    [Fact]
    public void TheOfficialKeyIsTheOneInTheRepository()
    {
        // tools/package-release.sh signs with the private half of tools/release-signing-key.pub.pem.
        var folder = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null && !System.IO.File.Exists(System.IO.Path.Combine(folder.FullName, "tools", "release-signing-key.pub.pem")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        using var rsa = RSA.Create();
        rsa.ImportFromPem(System.IO.File.ReadAllText(System.IO.Path.Combine(folder!.FullName, "tools", "release-signing-key.pub.pem")));
        var parameters = rsa.ExportParameters(false);
        var key = new ReleaseKey(parameters.Modulus!, parameters.Exponent!);
        Assert.Equal(key.Fingerprint, ReleaseKey.Official.Fingerprint);
        Assert.NotEqual(key.Fingerprint, OpenSslKey.Fingerprint);
    }

    [Fact]
    public void PackageHashesAreLowerCaseHex() =>
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", ReleaseSignature.Sha256Hex(Encoding.ASCII.GetBytes("abc")));
}

public class ReleaseCheckTests
{
    private static readonly RSA Signer = RSA.Create(3072);
    private static readonly ReleaseKey Key = MakeKey();

    private static ReleaseKey MakeKey()
    {
        var parameters = Signer.ExportParameters(false);
        return new ReleaseKey(parameters.Modulus!, parameters.Exponent!);
    }

    private static (byte[] Manifest, byte[] Signature) Release(string version, byte[] package)
    {
        Assert.True(SemanticVersion.TryParse(version, out var parsed));
        var manifest = Encoding.ASCII.GetBytes(ReleaseManifest.Format(parsed, package.Length, ReleaseSignature.Sha256Hex(package)));
        return (manifest, Signer.SignData(manifest, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    [Theory]
    [InlineData("0.1.0", "0.2.0", UpdateState.UpdateAvailable)]
    [InlineData("0.1.0", "0.1.1", UpdateState.UpdateAvailable)]
    [InlineData("0.2.0-rc.1", "0.2.0", UpdateState.UpdateAvailable)]
    [InlineData("0.2.0", "0.2.0", UpdateState.UpToDate)]
    [InlineData("0.3.0", "0.2.0", UpdateState.UpToDate)]
    [InlineData("0.2.0", "0.2.0-rc.1", UpdateState.UpToDate)]
    public void NewerReleasesBlockPlayUntilUpdated(string installed, string latest, UpdateState expected)
    {
        var (manifest, signature) = Release(latest, new byte[] { 1, 2, 3 });
        var result = ReleaseCheck.Evaluate(installed, manifest, signature, Key);
        Assert.Equal(expected, result.State);
        Assert.Equal(expected == UpdateState.UpdateAvailable, result.BlocksPlay);
        Assert.Equal(latest, result.Latest!.Version.ToString());
    }

    [Fact]
    public void UnsignedOrForeignManifestsChangeNothing()
    {
        var (manifest, signature) = Release("9.0.0", new byte[] { 1 });
        using var other = RSA.Create(3072);
        var foreign = other.SignData(manifest, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

        foreach (var result in new[]
        {
            ReleaseCheck.Evaluate("0.1.0", manifest, foreign, Key),
            ReleaseCheck.Evaluate("0.1.0", manifest, null, Key),
            ReleaseCheck.Evaluate("0.1.0", (byte[]?)null, null, Key),
            ReleaseCheck.Evaluate("not a version", manifest, signature, Key),
        })
        {
            Assert.Equal(UpdateState.Unknown, result.State);
            Assert.False(result.BlocksPlay);
            Assert.Null(result.Latest);
            Assert.NotEmpty(result.Problem);
        }
    }

    [Fact]
    public void ASignedButMalformedManifestIsUnknown()
    {
        var manifest = Encoding.ASCII.GetBytes("dorfgemeinschaft-release 1\nversion 9.0.0\n");
        var signature = Signer.SignData(manifest, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        Assert.Equal(UpdateState.Unknown, ReleaseCheck.Evaluate("0.1.0", manifest, signature, Key).State);
    }

    [Fact]
    public void TheTextFilesAreJudgedLikeTheBytes()
    {
        var (manifest, signature) = Release("0.2.0", new byte[] { 7 });
        var text = Encoding.ASCII.GetString(manifest);
        var base64 = Convert.ToBase64String(signature);

        Assert.Equal(UpdateState.UpdateAvailable, ReleaseCheck.Evaluate("0.1.0", text, base64, Key).State);
        Assert.Equal(UpdateState.UpdateAvailable, ReleaseCheck.Evaluate("0.1.0", text, base64 + "\n", Key).State);
        Assert.Equal(UpdateState.UpdateAvailable, ReleaseCheck.Evaluate("0.1.0", text, base64 + "\r\n", Key).State);
        Assert.Equal(UpdateState.Unknown, ReleaseCheck.Evaluate("0.1.0", text, base64 + "\n\n", Key).State);
        Assert.Equal(UpdateState.Unknown, ReleaseCheck.Evaluate("0.1.0", text, null, Key).State);
        Assert.Equal(UpdateState.Unknown, ReleaseCheck.Evaluate("0.1.0", (string?)null, base64, Key).State);
        Assert.Equal(UpdateState.Unknown, ReleaseCheck.Evaluate("0.1.0", text + "x", base64, Key).State);
        Assert.Equal(UpdateState.Unknown, ReleaseCheck.Evaluate("0.1.0", text.Replace("0.2.0", "0.2.\u00b9", StringComparison.Ordinal), base64, Key).State);
        Assert.Equal(UpdateState.Unknown, ReleaseCheck.Evaluate("0.1.0", new string('a', ReleaseManifest.MaxBytes + 1), base64, Key).State);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n")]
    [InlineData("QUJD")]
    [InlineData("QUJ")]
    [InlineData("QU JD")]
    [InlineData("QUJD\n\n")]
    [InlineData(" QUJD")]
    [InlineData("QUJD-_==")]
    [InlineData("Q===")]
    public void SignatureTextOtherThanOneLineOfBase64IsRefusedOrDecoded(string text)
    {
        var ok = ReleaseSignature.TryParseText(text, out var signature);
        Assert.Equal(text == "QUJD", ok);
        Assert.Equal(ok ? "ABC" : null, signature == null ? null : Encoding.ASCII.GetString(signature));
        Assert.False(ReleaseSignature.TryParseText(new string('A', ReleaseSignature.MaxTextLength + 4), out _));
    }
}

public class UpdateSourceTests
{
    private static ReleaseManifest Manifest(string version)
    {
        Assert.True(SemanticVersion.TryParse(version, out var parsed));
        var text = ReleaseManifest.Format(parsed, 1234, new string('a', 64));
        Assert.True(ReleaseManifest.TryParse(Encoding.ASCII.GetBytes(text), out var manifest, out _));
        return manifest!;
    }

    [Theory]
    [InlineData("https://example.org/releases/", "https://example.org/releases/")]
    [InlineData("https://example.org/releases", "https://example.org/releases/")]
    [InlineData("http://127.0.0.1:8123/", "http://127.0.0.1:8123/")]
    [InlineData("http://127.0.0.1:8123", "http://127.0.0.1:8123/")]
    public void HttpsAndLoopbackSourcesAreAccepted(string text, string expected)
    {
        Assert.True(UpdateSource.TryParse(text, out var baseUrl));
        Assert.Equal(expected, baseUrl);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://example.org/")]
    [InlineData("http://localhost:8123/")]
    [InlineData("http://127.0.0.2/")]
    [InlineData("ftp://127.0.0.1/")]
    [InlineData("file:///C:/updates/")]
    [InlineData("https://user:pw@example.org/")]
    [InlineData("https://example.org/?a=1")]
    [InlineData("https://example.org/#x")]
    [InlineData("https://example.org/a b/")]
    [InlineData("https://example.org/\"-Uninstall")]
    [InlineData("https://example.org/\u00e4/")]
    [InlineData("releases/")]
    public void OtherSourcesAreRefused(string? text)
    {
        Assert.False(UpdateSource.TryParse(text, out var baseUrl));
        Assert.Empty(baseUrl);
    }

    [Fact]
    public void TheOfficialPackageComesFromTheReleaseTag()
    {
        Assert.True(UpdateSource.TryParse(UpdateSource.Official, out var official));
        Assert.Equal(
            "https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/download/v0.2.0/Dorfgemeinschaft-0.2.0.zip",
            UpdateSource.PackageUrl(official, Manifest("0.2.0")));
        Assert.Equal("http://127.0.0.1:8123/Dorfgemeinschaft-0.2.0-test.zip", UpdateSource.PackageUrl("http://127.0.0.1:8123/", Manifest("0.2.0-test")));
    }

    [Fact]
    public void TheInstallerGetsAQuotedCommandLine()
    {
        var manifest = Manifest("0.2.0-test.1");
        var arguments = UpdateLaunch.Arguments(
            @"C:\Program Files (x86)\Steam\steamapps\common\Dorfromantik\BepInEx\plugins\Dorfgemeinschaft\installer\Dorfgemeinschaft.Installer.ps1",
            "http://127.0.0.1:8123/Dorfgemeinschaft-0.2.0-test.1.zip",
            manifest,
            4242);
        Assert.Equal(
            "-NoProfile -ExecutionPolicy Bypass -File \"C:\\Program Files (x86)\\Steam\\steamapps\\common\\Dorfromantik\\BepInEx\\plugins\\Dorfgemeinschaft\\installer\\Dorfgemeinschaft.Installer.ps1\""
            + " -UpdateUrl \"http://127.0.0.1:8123/Dorfgemeinschaft-0.2.0-test.1.zip\" -UpdateVersion 0.2.0-test.1 -UpdateSha256 " + new string('a', 64)
            + " -WaitForProcessId 4242",
            arguments);
    }

    [Theory]
    [InlineData("C:\\x\"y.ps1", "https://example.org/p.zip", 1)]
    [InlineData("C:\\x\\", "https://example.org/p.zip", 1)]
    [InlineData("", "https://example.org/p.zip", 1)]
    [InlineData("C:\\x.ps1", "http://example.org/p.zip", 1)]
    [InlineData("C:\\x.ps1", "https://example.org/", 1)]
    [InlineData("C:\\x.ps1", "https://example.org/p.zip", 0)]
    public void UnusableLaunchValuesAreRefused(string script, string url, int processId)
    {
        Assert.ThrowsAny<ArgumentException>(() => UpdateLaunch.Arguments(script, url, Manifest("0.2.0"), processId));
    }
}

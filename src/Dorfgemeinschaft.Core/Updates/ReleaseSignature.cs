using System;
using System.Numerics;
using System.Security.Cryptography;

namespace Dorfgemeinschaft.Updates;

/// <summary>An RSA public key that release manifests are signed with.</summary>
public sealed class ReleaseKey
{
    public const int MinimumBits = 3072;

    private readonly byte[] modulus;
    private readonly byte[] exponent;

    /// <param name="modulus">Big-endian, as OpenSSL prints it (a leading zero byte is dropped).</param>
    /// <param name="exponent">Big-endian public exponent.</param>
    public ReleaseKey(byte[] modulus, byte[] exponent)
    {
        if (modulus == null || exponent == null)
        {
            throw new ArgumentNullException(modulus == null ? nameof(modulus) : nameof(exponent));
        }

        var start = 0;
        while (start < modulus.Length && modulus[start] == 0)
        {
            start++;
        }

        this.modulus = new byte[modulus.Length - start];
        Array.Copy(modulus, start, this.modulus, 0, this.modulus.Length);
        this.exponent = (byte[])exponent.Clone();
        if (this.modulus.Length * 8 < MinimumBits || (this.modulus[this.modulus.Length - 1] & 1) == 0 || this.exponent.Length == 0)
        {
            throw new ArgumentException("not a usable RSA public key", nameof(modulus));
        }
    }

    /// <summary>The key of this project's releases (<see cref="ReleaseKeys"/>).</summary>
    public static ReleaseKey Official { get; } = FromBase64(ReleaseKeys.OfficialModulus, ReleaseKeys.OfficialExponent);

    public int Length => modulus.Length;

    /// <summary>SHA-256 over exponent and modulus (both big-endian, exponent length first): tells keys apart.</summary>
    public string Fingerprint
    {
        get
        {
            var both = new byte[1 + exponent.Length + modulus.Length];
            both[0] = (byte)exponent.Length;
            Array.Copy(exponent, 0, both, 1, exponent.Length);
            Array.Copy(modulus, 0, both, 1 + exponent.Length, modulus.Length);
            return ReleaseSignature.Sha256Hex(both);
        }
    }

    public static ReleaseKey FromBase64(string modulus, string exponent) =>
        new ReleaseKey(Convert.FromBase64String(modulus), Convert.FromBase64String(exponent));

    internal BigInteger Modulus => ToInteger(modulus);

    internal BigInteger Exponent => ToInteger(exponent);

    internal static BigInteger ToInteger(byte[] bigEndian)
    {
        var little = new byte[bigEndian.Length + 1];
        for (var i = 0; i < bigEndian.Length; i++)
        {
            little[i] = bigEndian[bigEndian.Length - 1 - i];
        }

        return new BigInteger(little);
    }
}

/// <summary>
/// Checks RSA signatures in the form <c>openssl dgst -sha256 -sign</c> writes them
/// (RSASSA-PKCS1-v1_5 with SHA-256, RFC 8017 section 8.2). Done here with plain integer
/// arithmetic, so the game's Mono runtime and the tests run exactly the same code.
/// </summary>
public static class ReleaseSignature
{
    /// <summary>DER prefix of a SHA-256 DigestInfo (RFC 8017, section 9.2, note 1).</summary>
    private static readonly byte[] Sha256DigestInfo =
    {
        0x30, 0x31, 0x30, 0x0d, 0x06, 0x09, 0x60, 0x86, 0x48, 0x01, 0x65, 0x03, 0x04, 0x02, 0x01, 0x05, 0x00, 0x04, 0x20,
    };

    public static bool Verify(byte[]? data, byte[]? signature, ReleaseKey key)
    {
        if (data == null || signature == null || key == null || signature.Length != key.Length)
        {
            return false;
        }

        var n = key.Modulus;
        var s = ReleaseKey.ToInteger(signature);
        if (s >= n)
        {
            return false;
        }

        var m = BigInteger.ModPow(s, key.Exponent, n);
        var encoded = ToBigEndian(m, key.Length);
        if (encoded == null)
        {
            return false;
        }

        var hash = Sha256(data);

        // 00 01 FF … FF 00 DigestInfo hash
        var expected = new byte[key.Length];
        expected[1] = 0x01;
        var tail = Sha256DigestInfo.Length + hash.Length;
        for (var i = 2; i < key.Length - tail - 1; i++)
        {
            expected[i] = 0xFF;
        }

        Array.Copy(Sha256DigestInfo, 0, expected, key.Length - tail, Sha256DigestInfo.Length);
        Array.Copy(hash, 0, expected, key.Length - hash.Length, hash.Length);

        var difference = 0;
        for (var i = 0; i < expected.Length; i++)
        {
            difference |= expected[i] ^ encoded[i];
        }

        return difference == 0;
    }

    /// <summary>Longest signature asset accepted: Base64 of a 4096-bit signature is 684 characters.</summary>
    public const int MaxTextLength = 1024;

    /// <summary>
    /// Reads the signature asset (<see cref="ReleaseManifest.SignatureFileName"/>): the signature in
    /// Base64 on one line, as <c>openssl base64 -A</c> writes it, optionally followed by one line
    /// break. Text, because the game's networking can only hand over text.
    /// </summary>
    public static bool TryParseText(string? text, out byte[]? signature)
    {
        signature = null;
        if (text == null || text.Length > MaxTextLength)
        {
            return false;
        }

        if (text.EndsWith("\r\n", StringComparison.Ordinal))
        {
            text = text.Substring(0, text.Length - 2);
        }
        else if (text.Length > 0 && text[text.Length - 1] == '\n')
        {
            text = text.Substring(0, text.Length - 1);
        }

        if (text.Length == 0 || text.Length % 4 != 0)
        {
            return false;
        }

        foreach (var c in text)
        {
            var valid = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '+' || c == '/' || c == '=';
            if (!valid)
            {
                return false;
            }
        }

        try
        {
            signature = Convert.FromBase64String(text);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>SHA-256 of a downloaded package, as lower-case hex.</summary>
    public static string Sha256Hex(byte[] data)
    {
        if (data == null)
        {
            throw new ArgumentNullException(nameof(data));
        }

        var hash = Sha256(data);
        var text = new char[hash.Length * 2];
        const string Digits = "0123456789abcdef";
        for (var i = 0; i < hash.Length; i++)
        {
            text[2 * i] = Digits[hash[i] >> 4];
            text[(2 * i) + 1] = Digits[hash[i] & 0xF];
        }

        return new string(text);
    }

    private static byte[] Sha256(byte[] data)
    {
#if NETFRAMEWORK
        // The game's runtime (net472 API) has no one-shot SHA256.HashData.
        using var sha = SHA256.Create();
        return sha.ComputeHash(data);
#else
        return SHA256.HashData(data);
#endif
    }

    private static byte[]? ToBigEndian(BigInteger value, int length)
    {
        var little = value.ToByteArray();
        var size = little.Length;
        while (size > 0 && little[size - 1] == 0)
        {
            size--;
        }

        if (size > length)
        {
            return null;
        }

        var result = new byte[length];
        for (var i = 0; i < size; i++)
        {
            result[length - 1 - i] = little[i];
        }

        return result;
    }
}

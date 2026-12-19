using System.Text;

namespace Dorfgemeinschaft.Net;

/// <summary>
/// Reads one packet received from another machine. Every read is bounds-checked and reports failure
/// instead of throwing: the content is untrusted.
/// </summary>
public sealed class PacketReader
{
    private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly byte[] data;
    private int position;

    public PacketReader(byte[] data) => this.data = data ?? System.Array.Empty<byte>();

    public bool AtEnd => position == data.Length;

    public bool TryReadByte(out byte value)
    {
        if (position + 1 > data.Length)
        {
            value = 0;
            return false;
        }

        value = data[position++];
        return true;
    }

    /// <summary>Only 0 and 1 are valid.</summary>
    public bool TryReadBool(out bool value)
    {
        value = false;
        if (!TryReadByte(out var raw) || raw > 1)
        {
            return false;
        }

        value = raw == 1;
        return true;
    }

    public bool TryReadInt32(out int value)
    {
        if (position + 4 > data.Length)
        {
            value = 0;
            return false;
        }

        value = data[position] | (data[position + 1] << 8) | (data[position + 2] << 16) | (data[position + 3] << 24);
        position += 4;
        return true;
    }

    public bool TryReadInt64(out long value)
    {
        value = 0;
        if (!TryReadInt32(out var low) || !TryReadInt32(out var high))
        {
            return false;
        }

        value = ((long)high << 32) | (uint)low;
        return true;
    }

    /// <summary>A block of bytes written by <see cref="PacketWriter.WriteBytes"/>, at most <paramref name="maxLength"/> long.</summary>
    public bool TryReadBytes(int maxLength, out byte[] value)
    {
        value = System.Array.Empty<byte>();
        if (!TryReadInt32(out var count) || count < 0 || count > maxLength || position + count > data.Length)
        {
            return false;
        }

        value = new byte[count];
        System.Buffer.BlockCopy(data, position, value, 0, count);
        position += count;
        return true;
    }

    public bool TryReadString(out string value)
    {
        value = string.Empty;
        if (!TryReadByte(out var byteCount) || byteCount > MessageCodec.MaxStringBytes || position + byteCount > data.Length)
        {
            return false;
        }

        try
        {
            value = StrictUtf8.GetString(data, position, byteCount);
        }
        catch (System.ArgumentException)
        {
            return false;
        }

        position += byteCount;
        foreach (var c in value)
        {
            if (char.IsControl(c))
            {
                return false;
            }
        }

        return true;
    }
}

using System;
using System.Text;

namespace Dorfgemeinschaft.Net;

/// <summary>
/// Builds one packet (or a larger document such as a group file). Integers are little-endian;
/// strings are UTF-8 with a one-byte length; byte blocks have a four-byte length.
/// </summary>
public sealed class PacketWriter
{
    private readonly byte[] buffer;
    private int length;

    /// <summary>A writer for one network packet.</summary>
    public PacketWriter()
        : this(MessageCodec.MaxPacketSize)
    {
    }

    /// <summary>A writer that holds at most <paramref name="capacity"/> bytes; more throws.</summary>
    public PacketWriter(int capacity) => buffer = new byte[capacity];

    /// <summary>Bytes written so far.</summary>
    public int Length => length;

    public void WriteByte(byte value)
    {
        Reserve(1);
        buffer[length++] = value;
    }

    public void WriteBool(bool value) => WriteByte(value ? (byte)1 : (byte)0);

    public void WriteInt32(int value)
    {
        Reserve(4);
        unchecked
        {
            buffer[length++] = (byte)value;
            buffer[length++] = (byte)(value >> 8);
            buffer[length++] = (byte)(value >> 16);
            buffer[length++] = (byte)(value >> 24);
        }
    }

    public void WriteInt64(long value)
    {
        WriteInt32(unchecked((int)value));
        WriteInt32(unchecked((int)(value >> 32)));
    }

    /// <summary>A block of bytes with its length in front.</summary>
    public void WriteBytes(byte[] value)
    {
        var bytes = value ?? Array.Empty<byte>();
        WriteInt32(bytes.Length);
        Reserve(bytes.Length);
        Buffer.BlockCopy(bytes, 0, buffer, length, bytes.Length);
        length += bytes.Length;
    }

    /// <summary>Writes a string, cut to <see cref="MessageCodec.MaxStringBytes"/> bytes without splitting a character.</summary>
    public void WriteString(string? value)
    {
        var text = value ?? string.Empty;
        while (Encoding.UTF8.GetByteCount(text) > MessageCodec.MaxStringBytes)
        {
            var cut = char.IsLowSurrogate(text[text.Length - 1]) && text.Length > 1 ? 2 : 1;
            text = text.Substring(0, text.Length - cut);
        }

        var bytes = Encoding.UTF8.GetBytes(text);
        WriteByte((byte)bytes.Length);
        Reserve(bytes.Length);
        Buffer.BlockCopy(bytes, 0, buffer, length, bytes.Length);
        length += bytes.Length;
    }

    public byte[] ToArray()
    {
        var result = new byte[length];
        Buffer.BlockCopy(buffer, 0, result, 0, length);
        return result;
    }

    private void Reserve(int count)
    {
        if (length + count > buffer.Length)
        {
            throw new InvalidOperationException("Packet exceeds the maximum size.");
        }
    }
}

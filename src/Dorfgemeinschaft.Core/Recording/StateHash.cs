using System;
using System.Collections.Generic;
using System.Text;

namespace Dorfgemeinschaft.Recording;

/// <summary>
/// A small, stable checksum (32-bit FNV-1a) for comparing game state between computers. Not a
/// security measure: it detects differences, it does not prove anything. The value depends only
/// on what is added and in which order, never on the platform or the run.
/// </summary>
public sealed class StateHash
{
    private const uint OffsetBasis = 2166136261;
    private const uint Prime = 16777619;

    private uint value = OffsetBasis;

    public int Value => unchecked((int)value);

    /// <summary>Checksum of a set of entries, independent of the order they come in.</summary>
    public static int OfSet(IEnumerable<string> entries)
    {
        if (entries == null)
        {
            throw new ArgumentNullException(nameof(entries));
        }

        var sorted = new List<string>(entries);
        sorted.Sort(StringComparer.Ordinal);
        var hash = new StateHash();
        hash.Add(sorted.Count);
        foreach (var entry in sorted)
        {
            hash.Add(entry);
        }

        return hash.Value;
    }

    public StateHash Add(int number)
    {
        unchecked
        {
            AddByte((byte)number);
            AddByte((byte)(number >> 8));
            AddByte((byte)(number >> 16));
            AddByte((byte)(number >> 24));
        }

        return this;
    }

    public StateHash Add(bool flag) => Add(flag ? 1 : 0);

    /// <summary>Adds the length and the UTF-8 bytes, so "ab"+"c" and "a"+"bc" differ.</summary>
    public StateHash Add(string? text)
    {
        var bytes = Encoding.UTF8.GetBytes(text ?? string.Empty);
        Add(bytes.Length);
        foreach (var b in bytes)
        {
            AddByte(b);
        }

        return this;
    }

    private void AddByte(byte b)
    {
        unchecked
        {
            value = (value ^ b) * Prime;
        }
    }
}

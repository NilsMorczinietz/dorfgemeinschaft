using System;
using System.Collections.Generic;

namespace Dorfgemeinschaft.Net;

/// <summary>
/// Puts documents sent in parts back together, one per kind at a time. Parts must come in order
/// (the transports keep order); part 0 starts a document anew. Anything else (a gap, a changed
/// part count, more than the largest document) means the sender does not follow the protocol.
/// </summary>
public sealed class DocumentAssembler
{
    private readonly Dictionary<DocumentKind, Pending> pending = new Dictionary<DocumentKind, Pending>();

    /// <summary>Splits a document into the parts to send, in order.</summary>
    public static IReadOnlyList<DocumentPartMessage> Split(DocumentKind kind, byte[] document)
    {
        if (document == null || document.Length == 0 || document.Length > Groups.GroupCodec.MaxDocumentBytes)
        {
            throw new ArgumentException("A document must have between 1 byte and the maximum size.", nameof(document));
        }

        var count = (document.Length + MessageCodec.MaxPartBytes - 1) / MessageCodec.MaxPartBytes;
        var parts = new List<DocumentPartMessage>(count);
        for (var i = 0; i < count; i++)
        {
            var offset = i * MessageCodec.MaxPartBytes;
            var data = new byte[Math.Min(MessageCodec.MaxPartBytes, document.Length - offset)];
            Buffer.BlockCopy(document, offset, data, 0, data.Length);
            parts.Add(new DocumentPartMessage(kind, i, count, data));
        }

        return parts;
    }

    /// <summary>
    /// Takes one part. Returns false if the part breaks the order; otherwise true, with the whole
    /// document in <paramref name="document"/> once its last part has arrived.
    /// </summary>
    public bool TryAdd(DocumentPartMessage part, out byte[]? document)
    {
        document = null;
        if (part == null)
        {
            return false;
        }

        if (part.Part == 0)
        {
            pending[part.Kind] = new Pending(part.Parts);
        }
        else if (!pending.TryGetValue(part.Kind, out var open) || open.Parts != part.Parts || open.Next != part.Part)
        {
            pending.Remove(part.Kind);
            return false;
        }

        var current = pending[part.Kind];
        if (current.Data.Count + part.Data.Length > Groups.GroupCodec.MaxDocumentBytes)
        {
            pending.Remove(part.Kind);
            return false;
        }

        current.Data.AddRange(part.Data);
        current.Next++;
        if (current.Next == current.Parts)
        {
            pending.Remove(part.Kind);
            document = current.Data.ToArray();
        }

        return true;
    }

    /// <summary>Forgets every unfinished document.</summary>
    public void Clear() => pending.Clear();

    private sealed class Pending
    {
        public Pending(int parts) => Parts = parts;

        public int Parts { get; }

        public int Next { get; set; }

        public List<byte> Data { get; } = new List<byte>();
    }
}

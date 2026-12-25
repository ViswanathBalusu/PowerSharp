// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.FileStructure;

/// <summary>One object that the header of an object stream lists.</summary>
/// <param name="Number">The object number.</param>
/// <param name="Offset">The offset of the value in the decoded data.</param>
internal readonly record struct ObjectStreamMember(int Number, int Offset);

/// <summary>Reads the objects stored in object streams (ISO 32000-2 section 7.5.7, spec 31 FR-IMP-045) for the <see cref="PdfObjectStore"/>.</summary>
/// <remarks>
/// <para>
/// The header holds <c>/N</c> pairs of an object number and an offset from <c>/First</c>; at most <see cref="PdfImportLimits.MaxObjectStreamObjects"/> are
/// read (PS3119). The object at the index of the cross-reference entry is used when its number is the one looked for; otherwise it is searched by its number
/// in the stream and then in the streams that <c>/Extends</c> leads to, with PS3104. A chain of <c>/Extends</c> ends when it comes back to a stream or after
/// <see cref="MaxExtends"/> streams (FR-IMP-503).
/// </para>
/// <para>
/// Decoded object streams are kept, least recently used first out, while their data is at most <see cref="CacheBytes"/>; the one in use always is.
/// </para>
/// </remarks>
internal sealed class ObjectStreamReader : IPdfObjectStreamSource
{
    /// <summary>The most streams of an <c>/Extends</c> chain that are searched for one object.</summary>
    public const int MaxExtends = 64;

    /// <summary>The default of <see cref="CacheBytes"/>.</summary>
    public const long DefaultCacheBytes = 64L * 1024 * 1024;

    // What one member costs in the cache beside the decoded data.
    private const int MemberBytes = 8;

    private readonly Dictionary<int, LinkedListNode<Decoded>> _cache = [];
    private readonly LinkedList<Decoded> _recency = new();
    private long _cachedBytes;

    /// <summary>Initializes a reader.</summary>
    /// <param name="cacheBytes">The most bytes of decoded object streams that are kept.</param>
    public ObjectStreamReader(long cacheBytes = DefaultCacheBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cacheBytes);
        CacheBytes = cacheBytes;
    }

    /// <summary>Gets the most bytes of decoded object streams that are kept.</summary>
    public long CacheBytes { get; }

    /// <summary>Gets the number of object streams in the cache.</summary>
    public int CachedCount => _cache.Count;

    /// <summary>Gets the number of object streams decoded so far.</summary>
    public int DecodeCount { get; private set; }

    /// <inheritdoc />
    public void Clear()
    {
        _cache.Clear();
        _recency.Clear();
        _cachedBytes = 0;
    }

    /// <summary>Reads the header of an object stream: the objects it holds, without those of the stream it extends.</summary>
    /// <param name="store">The store of the document.</param>
    /// <param name="container">The object stream.</param>
    /// <param name="containerNumber">Its object number.</param>
    /// <returns>The objects, in the order of their indexes; empty when the stream is not an object stream that can be read.</returns>
    public ReadOnlySpan<ObjectStreamMember> ReadMembers(PdfObjectStore store, PdfStream container, int containerNumber)
    {
        return Open(store, container, containerNumber).Members;
    }

    /// <inheritdoc />
    public PdfObject? ReadObject(PdfObjectStore store, PdfStream container, int containerNumber, int index, int objectNumber)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(container);
        Decoded decoded = Open(store, container, containerNumber);
        if ((uint)index < (uint)decoded.Members.Length && decoded.Members[index].Number == objectNumber)
        {
            return Parse(store, decoded, index);
        }

        HashSet<int> visited = [containerNumber];
        while (true)
        {
            store.Guard.Tick();
            int found = Array.FindLastIndex(decoded.Members, member => member.Number == objectNumber);
            if (found >= 0)
            {
                store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
                return Parse(store, decoded, found);
            }

            if (container.Dictionary.Get("Extends"u8)?.AsReference() is not { } next || visited.Count >= MaxExtends || !visited.Add(next.ObjectNumber)
                || store.Resolve(next).AsStream() is not { } extended)
            {
                return null;
            }

            container = extended;
            decoded = Open(store, container, next.ObjectNumber);
        }
    }

    private static PdfObject? Parse(PdfObjectStore store, Decoded decoded, int index)
    {
        ReadOnlySpan<byte> data = decoded.Data.Span;
        int offset = decoded.Members[index].Offset;
        if (offset >= data.Length)
        {
            return null;
        }

        var parser = new PdfObjectParser(data, store.Names, store.Guard, store.Limits);
        parser.Seek(offset);
        PdfObject value = parser.ReadObject();
        if (value is PdfDictionary)
        {
            // Section 7.5.7: a stream cannot be in an object stream.
            var lexer = new PdfLexer(data);
            lexer.Seek(parser.Position);
            PdfToken next = lexer.Peek();
            if (next.Kind == PdfTokenKind.Keyword && lexer.GetContent(next).SequenceEqual("stream"u8))
            {
                return null;
            }
        }

        return value;
    }

    private static ObjectStreamMember[] ReadHeader(PdfObjectStore store, PdfStream container, ReadOnlySpan<byte> data)
    {
        PdfDictionary dictionary = container.Dictionary;
        if (store.Resolve(dictionary.Get("Type"u8)).AsName() is { } type && !type.Equals("ObjStm"u8))
        {
            return [];
        }

        long count = store.Resolve(dictionary.Get("N"u8)).AsInteger() ?? 0;
        long first = store.Resolve(dictionary.Get("First"u8)).AsInteger() ?? -1;
        if (count <= 0 || first < 0 || first > data.Length)
        {
            return [];
        }

        ImportLimit limit = store.Limits[PdfLimitKind.MaxObjectStreamObjects];
        if (store.Guard.Check(limit, count) != Primitives.Limits.LimitDecision.WithinLimit)
        {
            count = limit.Value;
        }

        // The pairs come before /First; the shortest is two digits and two separators.
        var members = new List<ObjectStreamMember>((int)Math.Min(count, (first / 4) + 1));
        var lexer = new PdfLexer(data[..(int)first], store.Guard.Aggregator);
        for (long i = 0; i < count; i++)
        {
            store.Guard.Tick();
            PdfToken number = lexer.Next();
            PdfToken offset = lexer.Next();
            if (number.Kind != PdfTokenKind.Integer || offset.Kind != PdfTokenKind.Integer)
            {
                store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
                break;
            }

            // A pair that cannot be right keeps its index, and no object has the number 0.
            bool valid = number.IntegerValue is > 0 and < int.MaxValue && offset.IntegerValue >= 0 && offset.IntegerValue <= data.Length - first;
            members.Add(valid ? new ObjectStreamMember((int)number.IntegerValue, (int)(first + offset.IntegerValue)) : default);
        }

        return [.. members];
    }

    private Decoded Open(PdfObjectStore store, PdfStream container, int number)
    {
        if (_cache.TryGetValue(number, out LinkedListNode<Decoded>? node) && node.Value.DataOffset == container.DataOffset)
        {
            _recency.Remove(node);
            _recency.AddFirst(node);
            return node.Value;
        }

        ReadOnlyMemory<byte> data = new FilterPipeline(store.Guard, store.Limits, store.Resolve).Decode(container.Dictionary, store.GetEncodedData(container)).Data;
        DecodeCount++;
        var decoded = new Decoded(number, container.DataOffset, data, ReadHeader(store, container, data.Span));
        if (_cache.TryGetValue(number, out node))
        {
            Remove(node);
        }

        _cache[number] = _recency.AddFirst(decoded);
        _cachedBytes += decoded.Size;
        while (_cachedBytes > CacheBytes && _recency.Count > 1)
        {
            Remove(_recency.Last!);
        }

        return decoded;
    }

    private void Remove(LinkedListNode<Decoded> node)
    {
        _recency.Remove(node);
        _ = _cache.Remove(node.Value.Number);
        _cachedBytes -= node.Value.Size;
    }

    private sealed record Decoded(int Number, long DataOffset, ReadOnlyMemory<byte> Data, ObjectStreamMember[] Members)
    {
        public long Size => Data.Length + ((long)Members.Length * MemberBytes);
    }
}

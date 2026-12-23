// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Pdf.Document;

/// <summary>One page, with the attributes that it inherits from the page tree (ISO 32000-2 section 7.7.3.4, spec 31 FR-IMP-100, FR-IMP-104).</summary>
internal sealed class PdfPage
{
    private readonly PdfObjectStore _store;

    internal PdfPage(PdfObjectStore store, int index, PdfReference? reference, PdfDictionary dictionary, in InheritedAttributes inherited)
    {
        _store = store;
        Index = index;
        Reference = reference;
        Dictionary = dictionary;
        Resources = store.Resolve(inherited.Resources).AsDictionary() ?? PdfDictionary.Empty;
        MediaBox = inherited.MediaBox;
        CropBox = inherited.CropBox;
        Rotate = inherited.Rotate;
    }

    /// <summary>Gets the zero-based index of the page.</summary>
    public int Index { get; }

    /// <summary>Gets the reference to the page object, or <see langword="null"/> when the page tree holds it directly.</summary>
    public PdfReference? Reference { get; }

    /// <summary>Gets the page dictionary.</summary>
    public PdfDictionary Dictionary { get; }

    /// <summary>Gets the resources, inherited when the page has none; empty when there are none at all.</summary>
    public PdfDictionary Resources { get; }

    /// <summary>Gets the <c>/MediaBox</c>, inherited or own.</summary>
    public PdfObject? MediaBox { get; }

    /// <summary>Gets the <c>/CropBox</c>, inherited or own.</summary>
    public PdfObject? CropBox { get; }

    /// <summary>Gets the <c>/Rotate</c>, inherited or own.</summary>
    public PdfObject? Rotate { get; }

    /// <summary>Decodes the content of the page: its streams in order, with a space between two, because a token never spans them (FR-IMP-104).</summary>
    /// <param name="streams">The decoder of the document.</param>
    /// <returns>The content; empty for a page without one. It is cut at <see cref="PdfImportLimits.MaxStreamDecodedBytes"/> (PS3119).</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The import decodes more than <see cref="PdfImportLimits.MaxTotalDecodedBytes"/>.</exception>
    public ReadOnlyMemory<byte> ReadContent(PdfStreamDecoder streams)
    {
        ArgumentNullException.ThrowIfNull(streams);
        PdfObject contents = _store.Resolve(Dictionary.Get("Contents"u8));
        if (contents is PdfStream single)
        {
            return streams.Decode(single).Data;
        }

        if (contents is not PdfArray { Count: > 0 } array)
        {
            if (!contents.IsNull && contents is not PdfArray)
            {
                _store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
            }

            return default;
        }

        // The same stream can be listed any number of times, so the sum is limited like one stream.
        ImportLimit limit = _store.Limits[PdfLimitKind.MaxStreamDecodedBytes];
        long most = Math.Min(limit.Value, Array.MaxLength);
        var buffer = new ArrayBufferWriter<byte>();
        for (int i = 0; i < array.Count; i++)
        {
            _store.Guard.Tick();
            if (_store.Resolve(array[i]) is not PdfStream part)
            {
                // A missing stream was reported when it was looked for; what follows can still be read.
                continue;
            }

            ReadOnlySpan<byte> data = streams.Decode(part).Data.Span;
            long total = (long)buffer.WrittenCount + data.Length + 1;
            if (_store.Guard.Check(limit, total) == LimitDecision.Clamp || total > most)
            {
                buffer.Write(data[..(int)Math.Clamp(most - buffer.WrittenCount, 0, data.Length)]);
                break;
            }

            buffer.Write(data);
            buffer.Write(" "u8);
        }

        return buffer.WrittenMemory;
    }
}

/// <summary>The attributes of a page tree node that its descendants inherit, as the tree has them.</summary>
/// <param name="Resources">The <c>/Resources</c>.</param>
/// <param name="MediaBox">The <c>/MediaBox</c>.</param>
/// <param name="CropBox">The <c>/CropBox</c>.</param>
/// <param name="Rotate">The <c>/Rotate</c>.</param>
internal readonly record struct InheritedAttributes(PdfObject? Resources, PdfObject? MediaBox, PdfObject? CropBox, PdfObject? Rotate)
{
    /// <summary>Gets the attributes below a node: its own where it has them.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The attributes.</returns>
    public InheritedAttributes With(PdfDictionary node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return new InheritedAttributes(
            Own(node, "Resources"u8) ?? Resources, Own(node, "MediaBox"u8) ?? MediaBox, Own(node, "CropBox"u8) ?? CropBox, Own(node, "Rotate"u8) ?? Rotate);
    }

    private static PdfObject? Own(PdfDictionary node, ReadOnlySpan<byte> key)
    {
        return node.Get(key) is { IsNull: false } value ? value : null;
    }
}

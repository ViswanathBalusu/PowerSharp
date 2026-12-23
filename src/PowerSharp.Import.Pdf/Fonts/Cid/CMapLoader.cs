// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Fonts.Cid;

/// <summary>
/// Finds the CMap that a font dictionary names or holds (T31.12.01, T31.12.03): a predefined one by name, or a stream, whose <c>/UseCMap</c> may be either
/// again. A chain that comes back to one of its streams, or that is longer than <see cref="CMap.MaxUseDepth"/>, ends there with PS3104 (FR-IMP-503).
/// </summary>
/// <param name="store">The objects of the file.</param>
/// <param name="decoder">Decodes the streams.</param>
internal sealed class CMapLoader(PdfObjectStore store, PdfStreamDecoder decoder)
{
    private readonly Dictionary<PdfStream, CMap> _loaded = new(ReferenceEqualityComparer.Instance);

    /// <summary>Loads a CMap.</summary>
    /// <param name="value">The value of <c>/Encoding</c>, <c>/ToUnicode</c> or <c>/UseCMap</c>.</param>
    /// <returns>The CMap, or <see langword="null"/> when the value is neither a stream nor the name of a predefined CMap.</returns>
    public CMap? Load(PdfObject? value)
    {
        return Load(value, []);
    }

    private CMap? Load(PdfObject? value, HashSet<PdfStream> open)
    {
        PdfObject resolved = store.Resolve(value);
        if (resolved is PdfName name)
        {
            return PredefinedCMaps.Find(name.Text);
        }

        if (resolved is not PdfStream stream)
        {
            return null;
        }

        if (_loaded.TryGetValue(stream, out CMap? known))
        {
            return known;
        }

        if (open.Count >= CMap.MaxUseDepth || !open.Add(stream))
        {
            store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
            return null;
        }

        CMap? parent = stream.Dictionary.Get("UseCMap"u8) is { } used ? Load(used, open) : null;
        bool? isVertical = store.Resolve(stream.Dictionary.Get("WMode"u8)).AsInteger() is { } mode ? mode == 1 : null;
        ReadOnlyMemory<byte> data = decoder.Decode(stream).Data;
        CMap map = CMapParser.Parse(data.Span, store.Guard, store.Limits, PredefinedCMaps.Find, parent, isVertical);
        _loaded[stream] = map;
        return map;
    }
}

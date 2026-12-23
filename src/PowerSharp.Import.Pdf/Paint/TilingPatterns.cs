// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Pdf.Paint;

/// <summary>A tiling pattern (ISO 32000-2 section 8.7.3): a cell that is repeated.</summary>
/// <param name="Cell">What one cell paints, in the space of the pattern and clipped to the box. The cell of an uncolored pattern has the color of the paint.</param>
/// <param name="Box">The box of the cell.</param>
/// <param name="XStep">The horizontal distance of the cells, above 0.</param>
/// <param name="YStep">The vertical distance of the cells, above 0.</param>
/// <param name="IsColored">Whether the cell has its own colors (<c>/PaintType 1</c>).</param>
/// <param name="TilingType">1 for constant spacing, 2 for undistorted cells, 3 for fast tiling.</param>
internal sealed record TilingPattern(PageContent Cell, PdfRectangle Box, double XStep, double YStep, bool IsColored, int TilingType);

/// <summary>
/// Reads the patterns that paints use (spec 31 FR-IMP-241, FR-IMP-242): the shading of a shading pattern, or the cell of a tiling pattern, which is interpreted as
/// content once for each page and color. A pattern that uses itself, or that is nested deeper than <see cref="PdfImportLimits.MaxPatternDepth"/>, paints nothing.
/// </summary>
/// <param name="document">The document.</param>
/// <param name="interpreter">The interpreter.</param>
/// <param name="shadings">The reader of the shadings.</param>
internal sealed class TilingPatterns(PdfDocument document, ContentInterpreter interpreter, ShadingReader shadings)
{
    private const int UncoloredPaintType = 2;
    private const int ShadingPatternType = 2;

    private readonly Dictionary<(PdfObject, PdfRgb), TilingPattern?> _cells = [];
    private readonly HashSet<PdfReference> _open = [];

    /// <summary>Forgets the cells of a page.</summary>
    public void Clear()
    {
        _cells.Clear();
        _open.Clear();
    }

    /// <summary>Reads the pattern of a paint.</summary>
    /// <param name="paint">The paint.</param>
    /// <param name="resources">The resources of the content that uses it, for a cell or a shading that has none.</param>
    /// <returns>The paint with its pattern, or one that paints nothing when the pattern cannot be used (PS3104). A paint without a pattern stays as it is.</returns>
    public PdfPaint Resolve(PdfPaint paint, PdfDictionary resources)
    {
        ArgumentNullException.ThrowIfNull(paint);
        ArgumentNullException.ThrowIfNull(resources);
        if (paint.IsNone || paint.Pattern is not { IsRead: false } pattern)
        {
            return paint;
        }

        PdfObjectStore store = document.Store;
        PdfDictionary dictionary = pattern.Definition.AsStream()?.Dictionary ?? pattern.Definition.AsDictionary() ?? PdfDictionary.Empty;
        PdfMatrix matrix = (PdfMatrix.Read(dictionary.Get("Matrix"u8), store.Resolve) ?? PdfMatrix.Identity) * pattern.BaseMatrix;
        PdfPattern read = pattern with { Matrix = matrix };
        if (matrix.IsInvertible)
        {
            read = store.Resolve(dictionary.Get("PatternType"u8)).AsInteger() == ShadingPatternType
                ? read with { Shading = shadings.Read(dictionary.Get("Shading"u8), resources) }
                : read with { Tiling = ReadCell(pattern, resources) };
        }

        if (read.IsRead)
        {
            return paint with { Pattern = read };
        }

        store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
        return paint with { Pattern = null, IsNone = true };
    }

    private TilingPattern? ReadCell(PdfPattern pattern, PdfDictionary resources)
    {
        PdfObject key = (PdfObject?)pattern.Reference ?? pattern.Definition;
        if (pattern.Definition is not PdfStream stream || stream.Reference is not { } reference)
        {
            return null;
        }

        if (_cells.TryGetValue((key, pattern.Color), out TilingPattern? known))
        {
            return known;
        }

        LimitGuard guard = document.Store.Guard;
        if (_open.Contains(reference) || guard.Check(document.Store.Limits[PdfLimitKind.MaxPatternDepth], _open.Count + 1L) == LimitDecision.Clamp)
        {
            return null;
        }

        _ = _open.Add(reference);
        try
        {
            TilingPattern? cell = Interpret(stream, pattern.Color, resources);
            _cells.Add((key, pattern.Color), cell);
            return cell;
        }
        finally
        {
            _ = _open.Remove(reference);
        }
    }

    private TilingPattern? Interpret(PdfStream stream, PdfRgb color, PdfDictionary resources)
    {
        PdfObjectStore store = document.Store;
        PdfDictionary dictionary = stream.Dictionary;
        if (PdfRectangle.Read(dictionary.Get("BBox"u8), store.Resolve) is not { IsEmpty: false } box)
        {
            return null;
        }

        bool colored = store.Resolve(dictionary.Get("PaintType"u8)).AsInteger() != UncoloredPaintType;
        PdfPaint paint = colored ? PdfPaint.Black : new PdfPaint(color);
        var start = new GraphicsState
        {
            Clip = ClipChain.Intersect(null, PdfPath.FromRectangle(box, PdfMatrix.Identity), PdfFillRule.NonZero),
            Fill = paint,
            Stroke = paint,
        };
        PageContent content = interpreter.InterpretNested(stream, store.Resolve(dictionary.Get("Resources"u8)).AsDictionary() ?? resources, start, !colored);
        long? type = store.Resolve(dictionary.Get("TilingType"u8)).AsInteger();
        return new TilingPattern(content, box, Step("XStep"u8, box.Width), Step("YStep"u8, box.Height), colored, type is 2 or 3 ? (int)type : 1);

        // The sign only says in which order the cells are painted.
        double Step(ReadOnlySpan<byte> key, double fallback)
        {
            double step = Math.Abs(store.Resolve(dictionary.Get(key)).AsNumber() ?? 0);
            if (step > 0 && double.IsFinite(step))
            {
                return step;
            }

            store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
            return fallback;
        }
    }
}

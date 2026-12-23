// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Pdf.Content;

/// <summary>What a scan of content finds.</summary>
/// <param name="Operators">The number of operators.</param>
/// <param name="HasText">Whether text is shown.</param>
/// <param name="Images">The number of images that are painted.</param>
/// <param name="ImageArea">The area of the images in the space of the content, overlaps counted twice.</param>
internal readonly record struct ContentSummary(int Operators, bool HasText, int Images, double ImageArea);

/// <summary>
/// Counts the operators, the text and the images of pages without interpreting them (spec 31 FR-IMP-111). Images are not decoded, not even looked at beyond their
/// subtype; of the transforms only the change of area is followed.
/// </summary>
internal sealed class ContentScanner
{
    private readonly PdfDocument _document;
    private readonly PdfObjectStore _store;

    // The summaries of forms, so that a form painted many times is scanned once: those with resources of their own, and those that use the ones of the page.
    private readonly Dictionary<PdfReference, ContentSummary> _forms = [];
    private readonly Dictionary<PdfReference, ContentSummary> _pageForms = [];
    private readonly HashSet<PdfReference> _open = [];

    /// <summary>Initializes a scanner.</summary>
    /// <param name="document">The document.</param>
    public ContentScanner(PdfDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        _document = document;
        _store = document.Store;
    }

    /// <summary>Scans a page with the forms that it paints.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The summary. It stops at <see cref="PdfImportLimits.MaxOperatorsPerPage"/> operators for each stream (PS3119).</returns>
    public ContentSummary Scan(PdfPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        _pageForms.Clear();
        return Scan(page.ReadContent(_document.Streams).Span, page.Resources, 0);
    }

    private static int Sum(int first, int second)
    {
        return (int)Math.Min((long)first + second, int.MaxValue);
    }

    private static bool ShowsText(PdfObject? operand)
    {
        if (operand is PdfString text)
        {
            return text.Length > 0;
        }

        if (operand is PdfArray array)
        {
            foreach (PdfObject item in array.Items)
            {
                if (item is PdfString { Length: > 0 })
                {
                    return true;
                }
            }
        }

        return false;
    }

    private ContentSummary Scan(ReadOnlySpan<byte> content, PdfDictionary resources, int depth)
    {
        ImportLimit limit = _store.Limits[PdfLimitKind.MaxOperatorsPerPage];
        var parser = new ContentParser(content, _store.Names, _store.Guard, _store.Limits);
        PdfDictionary? objects = _store.Resolve(resources.Get("XObject"u8)).AsDictionary();
        var saved = new Stack<double>();
        double scale = 1;
        int operators = 0;
        int images = 0;
        bool text = false;
        double area = 0;
        while (parser.TryRead(out PdfOperatorInfo info))
        {
            if (operators >= limit.Value)
            {
                _ = _store.Guard.Check(limit, (long)operators + 1);
                break;
            }

            operators = Sum(operators, 1);
            ReadOnlySpan<ContentOperand> operands = parser.Operands;
            switch (info.Operator)
            {
                case PdfOperator.Save when saved.Count < _store.Limits.MaxGraphicsStateDepth:
                    saved.Push(scale);
                    break;

                case PdfOperator.Restore:
                    scale = saved.TryPop(out double before) ? before : scale;
                    break;

                case PdfOperator.ConcatMatrix:
                    scale *= Math.Abs((operands[0].Number * operands[3].Number) - (operands[1].Number * operands[2].Number));
                    break;

                case PdfOperator.ShowText or PdfOperator.ShowTextAdjusted or PdfOperator.NextLineShowText or PdfOperator.NextLineShowTextSpaced:
                    text |= ShowsText(operands[^1].Value);
                    break;

                case PdfOperator.InlineImage when parser.Image is not null:
                    images = Sum(images, 1);
                    area += scale;
                    break;

                case PdfOperator.PaintXObject:
                    PdfObject? value = objects?.Get((PdfName)operands[0].Value!);
                    if (_store.Resolve(value) is not PdfStream stream)
                    {
                        break;
                    }

                    if (_store.Resolve(stream.Dictionary.Get("Subtype"u8)).AsName() is { } subtype && subtype.Equals("Image"u8))
                    {
                        images = Sum(images, 1);
                        area += scale;
                    }
                    else
                    {
                        ContentSummary form = ScanForm(value as PdfReference, stream, resources, depth + 1);
                        operators = Sum(operators, form.Operators);
                        images = Sum(images, form.Images);
                        text |= form.HasText;
                        area += scale * form.ImageArea;
                    }

                    break;

                default:
                    break;
            }
        }

        return new ContentSummary(operators, text, images, double.IsFinite(area) ? area : 0);
    }

    private ContentSummary ScanForm(PdfReference? reference, PdfStream stream, PdfDictionary resources, int depth)
    {
        if (reference is null || _store.Guard.Check(_store.Limits[PdfLimitKind.MaxFormDepth], depth) == LimitDecision.Clamp || !_open.Add(reference))
        {
            return default;
        }

        try
        {
            PdfDictionary? own = _store.Resolve(stream.Dictionary.Get("Resources"u8)).AsDictionary();
            Dictionary<PdfReference, ContentSummary> known = own is null ? _pageForms : _forms;
            if (known.TryGetValue(reference, out ContentSummary summary))
            {
                return summary;
            }

            summary = Scan(_document.Streams.Decode(stream).Data.Span, own ?? resources, depth);
            double scale = Math.Abs((PdfMatrix.Read(stream.Dictionary.Get("Matrix"u8), _store.Resolve) ?? PdfMatrix.Identity).Determinant);
            summary = summary with { ImageArea = summary.ImageArea * scale };
            known[reference] = summary;
            return summary;
        }
        finally
        {
            _ = _open.Remove(reference);
        }
    }
}

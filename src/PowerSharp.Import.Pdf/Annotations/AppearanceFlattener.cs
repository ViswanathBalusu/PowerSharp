// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Paint;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Annotations;

/// <summary>An appearance that is painted over the content of its page.</summary>
/// <param name="Form">The form.</param>
/// <param name="Matrix">The matrix that places it, which follows the matrix of the form.</param>
internal readonly record struct PlacedAppearance(PdfFormXObject Form, PdfMatrix Matrix);

/// <summary>Finds the appearances that are painted with a page, those of form fields included, and places them (ISO 32000-2 section 12.5.5).</summary>
internal static class AppearanceFlattener
{
    private const int HiddenFlag = 1 << 1;
    private const int PrintFlag = 1 << 2;
    private const int NoViewFlag = 1 << 5;

    /// <summary>Gets the appearances of a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="document">The document.</param>
    /// <param name="policy">What is imported.</param>
    /// <param name="skipsNotes">Whether the icons of notes are left out, because the notes become comments.</param>
    /// <returns>The appearances in painting order.</returns>
    public static IEnumerable<PlacedAppearance> Read(PdfPage page, PdfDocument document, PdfAnnotationPolicy policy, bool skipsNotes = false)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(document);
        PdfObjectStore store = document.Store;
        if (policy < PdfAnnotationPolicy.LinksAndPrintableAppearances || store.Resolve(page.Dictionary.Get("Annots"u8)) is not PdfArray list)
        {
            yield break;
        }

        for (int i = 0; i < list.Count; i++)
        {
            store.Guard.Tick();
            if (store.Resolve(list[i]) is not PdfDictionary annotation || !IsPainted(annotation, store, policy, skipsNotes) || FindAppearance(annotation, store) is not { } stream)
            {
                continue;
            }

            if (!document.OptionalContent.IsVisible(annotation.Get("OC"u8)) || !document.OptionalContent.IsVisible(stream.Dictionary.Get("OC"u8)))
            {
                document.OptionalContent.ReportHidden();
                continue;
            }

            var form = PdfFormXObject.Read(stream, page.Resources, store);
            if (PdfRectangle.Read(annotation.Get("Rect"u8), store.Resolve) is { } rectangle && form.Box is { } box && Place(form.Matrix.TransformBounds(box), rectangle) is { } matrix)
            {
                yield return new PlacedAppearance(form, matrix);
            }
        }
    }

    private static bool IsPainted(PdfDictionary annotation, PdfObjectStore store, PdfAnnotationPolicy policy, bool skipsNotes)
    {
        string? subtype = store.Resolve(annotation.Get("Subtype"u8)).AsName()?.Text;
        if (subtype is null or "Link" or "Popup" || (skipsNotes && subtype == "Text"))
        {
            return false;
        }

        long flags = store.Resolve(annotation.Get("F"u8)).AsInteger() ?? 0;
        return (flags & (HiddenFlag | NoViewFlag)) == 0 && ((flags & PrintFlag) != 0 || policy == PdfAnnotationPolicy.AllAppearances);
    }

    // The normal appearance, or the one for the state /AS when there are several.
    private static PdfStream? FindAppearance(PdfDictionary annotation, PdfObjectStore store)
    {
        PdfObject normal = store.Resolve(store.Resolve(annotation.Get("AP"u8)).AsDictionary()?.Get("N"u8));
        return normal is PdfDictionary states && store.Resolve(annotation.Get("AS"u8)).AsName() is { } state ? store.Resolve(states.Get(state)).AsStream() : normal.AsStream();
    }

    // Maps the box around the transformed appearance to the rectangle of the annotation.
    private static PdfMatrix? Place(PdfRectangle box, PdfRectangle rectangle)
    {
        if (box.IsEmpty || rectangle.IsEmpty)
        {
            return null;
        }

        double x = rectangle.Width / box.Width;
        double y = rectangle.Height / box.Height;
        var matrix = new PdfMatrix(x, 0, 0, y, rectangle.X0 - (box.X0 * x), rectangle.Y0 - (box.Y0 * y));
        return matrix.IsInvertible ? matrix : null;
    }
}

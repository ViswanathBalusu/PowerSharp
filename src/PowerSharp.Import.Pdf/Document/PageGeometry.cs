// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Document;

/// <summary>The boxes of a page (ISO 32000-2 section 14.11.2). It becomes public with <c>PdfImportOptions</c>.</summary>
internal enum PdfPageBox
{
    /// <summary>The sheet that the page is printed on.</summary>
    MediaBox = 0,

    /// <summary>The part that viewers show.</summary>
    CropBox,

    /// <summary>The part to print including the bleed.</summary>
    BleedBox,

    /// <summary>The finished page after trimming.</summary>
    TrimBox,

    /// <summary>The meaningful content.</summary>
    ArtBox,
}

/// <summary>The geometry of a page: its box in default user space, its user unit and its rotation (spec 31 FR-IMP-101 to FR-IMP-103).</summary>
/// <param name="Box">The selected box, normalized and inside the media box.</param>
/// <param name="UserUnit">The size of a unit in points.</param>
/// <param name="Rotation">The clockwise rotation for display: 0, 90, 180 or 270.</param>
internal readonly record struct PageGeometry(PdfRectangle Box, double UserUnit, int Rotation)
{
    // No reader has to support more than 14,400 units of a page (annex C); a factor beyond this is an error of the file.
    private const double MaxUserUnit = 1e5;

    private static readonly PdfRectangle s_letter = new(0, 0, 612, 792);

    /// <summary>Gets the width of the page as it is displayed, in points.</summary>
    public double Width => (Rotation is 90 or 270 ? Box.Height : Box.Width) * UserUnit;

    /// <summary>Gets the height of the page as it is displayed, in points.</summary>
    public double Height => (Rotation is 90 or 270 ? Box.Width : Box.Height) * UserUnit;

    /// <summary>Reads the geometry of a page. What is not usable falls back: the box to the crop box and the media box, the media box to US Letter (PS3104).</summary>
    /// <param name="page">The page.</param>
    /// <param name="store">The store of the document.</param>
    /// <param name="box">The box to use.</param>
    /// <returns>The geometry.</returns>
    public static PageGeometry Read(PdfPage page, PdfObjectStore store, PdfPageBox box = PdfPageBox.CropBox)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(store);
        int recovered = 0;
        PdfRectangle media = ReadBox(page.MediaBox, store, ref recovered) ?? Missing(ref recovered);
        PdfRectangle result = media;
        if (box != PdfPageBox.MediaBox)
        {
            PdfObject? own = box switch
            {
                PdfPageBox.BleedBox => page.Dictionary.Get("BleedBox"u8),
                PdfPageBox.TrimBox => page.Dictionary.Get("TrimBox"u8),
                PdfPageBox.ArtBox => page.Dictionary.Get("ArtBox"u8),
                _ => null,
            };
            result = Within(ReadBox(own, store, ref recovered), media) ?? Within(ReadBox(page.CropBox, store, ref recovered), media) ?? media;
        }

        int rotation = ReadRotation(store.Resolve(page.Rotate), ref recovered);
        double unit = ReadUserUnit(store.Resolve(page.Dictionary.Get("UserUnit"u8)), ref recovered);
        if (recovered > 0)
        {
            store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered, count: recovered);
        }

        return new PageGeometry(result, unit, rotation);
    }

    private static PdfRectangle Missing(ref int recovered)
    {
        recovered++;
        return s_letter;
    }

    private static PdfRectangle? ReadBox(PdfObject? value, PdfObjectStore store, ref int recovered)
    {
        if (value is null)
        {
            return null;
        }

        if (PdfRectangle.Read(value, store.Resolve) is { IsEmpty: false } box)
        {
            return box;
        }

        recovered++;
        return null;
    }

    private static PdfRectangle? Within(PdfRectangle? box, in PdfRectangle media)
    {
        return box?.Intersect(media) is { IsEmpty: false } result ? result : null;
    }

    private static int ReadRotation(PdfObject value, ref int recovered)
    {
        if (value.IsNull)
        {
            return 0;
        }

        if (value.AsNumber() is not { } angle || !double.IsFinite(angle))
        {
            recovered++;
            return 0;
        }

        double turned = Math.IEEERemainder(angle, 360);
        double nearest = Math.Round(turned / 90, MidpointRounding.AwayFromZero) * 90;
        if (nearest != turned)
        {
            recovered++;
        }

        return ((int)nearest + 360) % 360;
    }

    private static double ReadUserUnit(PdfObject value, ref int recovered)
    {
        if (value.IsNull)
        {
            return 1;
        }

        if (value.AsNumber() is { } unit and > 0 and <= MaxUserUnit)
        {
            return unit;
        }

        recovered++;
        return 1;
    }
}

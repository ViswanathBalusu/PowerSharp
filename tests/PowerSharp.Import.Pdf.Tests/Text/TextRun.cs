// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Linq;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Import.Pdf.Text;

namespace PowerSharp.Import.Pdf.Tests.Text;

/// <summary>Content with the font F, in which the space, A, B and C are 0.25, 0.5, 0.6 and 0.7 em wide, from 0.2 em below the baseline to 0.8 em above it.</summary>
internal static class TextRun
{
    public static readonly string Font =
        "<< /Type /Font /Subtype /TrueType /BaseFont /Unknown /Encoding /WinAnsiEncoding /FirstChar 32 /LastChar 67 /Widths [250 "
        + string.Concat(Enumerable.Repeat("0 ", 32))
        + "500 600 700] /FontDescriptor << /Type /FontDescriptor /FontName /Unknown /Flags 32 /Ascent 800 /Descent -200 >> >>";

    public static PdfContentRun Open(string content, string resources = "", PdfImportLimits? limits = null, params (string, byte[]?)[] objects)
    {
        return new PdfContentRun(content, $"/Font << /F {Font} /V 9 0 R /T 8 0 R >> {resources}", limits, objects);
    }

    public static TextMark Mark(this PdfContentRun run, int index = 0)
    {
        return run.Page.Marks.OfType<TextMark>().ElementAt(index);
    }

    /// <summary>The origins of all glyphs, the marks separated by a bar.</summary>
    public static string Origins(this PdfContentRun run)
    {
        return string.Join(
            " | ", run.Page.Marks.OfType<TextMark>().Select(static mark => string.Join(' ', mark.Glyphs.Select(static g => string.Create(CultureInfo.InvariantCulture, $"{g.Origin.X:0.###},{g.Origin.Y:0.###}")))));
    }

    /// <summary>The text of all glyphs separated by commas, the marks separated by a bar.</summary>
    public static string Texts(this PdfContentRun run)
    {
        return string.Join('|', run.Page.Marks.OfType<TextMark>().Select(static mark => string.Join(',', mark.Glyphs.Select(static g => g.Text))));
    }
}

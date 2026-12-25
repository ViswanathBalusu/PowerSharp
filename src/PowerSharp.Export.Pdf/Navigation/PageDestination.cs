// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf.Navigation;

/// <summary>
/// A page shown whole (spec 27 FR-PDF-232, FR-PDF-239, FR-PDF-250). In tagged PDF 2.0 it also names the structure element of the slide, so that assistive technology goes to the
/// content and not only to the page (ISO 32000-2 section 12.3.2.3; ISO 14289-2 section 8.8). Only a go-to action can say both, so such a destination is an action.
/// </summary>
/// <param name="Page">The object number of the page, or 0 for no destination.</param>
/// <param name="Section">The object number of the structure element, or 0.</param>
internal readonly record struct PageDestination(int Page, int Section = 0)
{
    /// <summary>Writes the destination of an annotation or an outline item: <c>/Dest</c>, or <c>/A</c> with a structure destination.</summary>
    /// <param name="values">The open dictionary.</param>
    public void WriteEntry(PdfValueWriter values)
    {
        values.WriteName(Section == 0 ? "Dest"u8 : "A"u8);
        WriteTarget(values);
    }

    /// <summary>Writes the value of <c>/OpenAction</c>: the destination or the go-to action.</summary>
    /// <param name="values">The place of the value.</param>
    public void WriteTarget(PdfValueWriter values)
    {
        if (Section == 0)
        {
            WriteFit(values, Page);
            return;
        }

        values.BeginDictionary();
        values.WriteName("S"u8);
        values.WriteName("GoTo"u8);
        WriteBoth(values);
        values.EndDictionary();
    }

    /// <summary>Writes the value of a named destination: the array, or a dictionary with both destinations.</summary>
    /// <param name="values">The place of the value.</param>
    public void WriteNamed(PdfValueWriter values)
    {
        if (Section == 0)
        {
            WriteFit(values, Page);
            return;
        }

        values.BeginDictionary();
        WriteBoth(values);
        values.EndDictionary();
    }

    private void WriteBoth(PdfValueWriter values)
    {
        values.WriteName("D"u8);
        WriteFit(values, Page);
        values.WriteName("SD"u8);
        WriteFit(values, Section);
    }

    private static void WriteFit(PdfValueWriter values, int target)
    {
        values.BeginArray();
        values.WriteReference(target);
        values.WriteName("Fit"u8);
        values.EndArray();
    }
}

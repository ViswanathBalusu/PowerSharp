// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text;
using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf.Navigation;

/// <summary>What a link does: one of the three.</summary>
/// <param name="Uri">The URI of a URI action.</param>
/// <param name="Named">The name of a named action.</param>
/// <param name="PageObject">The object number of the page of an explicit destination.</param>
internal readonly record struct PdfLinkAction(string? Uri = null, string? Named = null, int PageObject = 0);

/// <summary>The dictionaries of link annotations (spec 27 FR-PDF-064, FR-PDF-230, SR-PDF-031): no border, printed, no appearance.</summary>
internal static class LinkAnnotationWriter
{
    /// <summary>Writes the dictionary of one annotation.</summary>
    /// <param name="values">The writer of the object.</param>
    /// <param name="quad">The region in default user space.</param>
    /// <param name="action">What the link does.</param>
    /// <param name="quadPoints">Whether a region that is not an axis-aligned rectangle also gets <c>/QuadPoints</c> (PDF 1.6, not PDF/A-1).</param>
    /// <param name="contents">The description for assistive technology (FR-PDF-237), or <see langword="null"/> without tags.</param>
    /// <param name="structParent">The key in the parent tree, which a description comes with.</param>
    public static void Write(PdfValueWriter values, in PdfQuad quad, in PdfLinkAction action, bool quadPoints, string? contents = null, int structParent = 0)
    {
        (Vector2 minimum, Vector2 maximum) = QuadPointsBuilder.Bounds(quad);
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("Annot"u8);
        values.WriteName("Subtype"u8);
        values.WriteName("Link"u8);
        values.WriteName("Rect"u8);
        values.BeginArray();
        values.WriteReal(minimum.X);
        values.WriteReal(minimum.Y);
        values.WriteReal(maximum.X);
        values.WriteReal(maximum.Y);
        values.EndArray();
        values.WriteName("Border"u8);
        values.BeginArray();
        values.WriteInteger(0);
        values.WriteInteger(0);
        values.WriteInteger(0);
        values.EndArray();
        values.WriteName("F"u8);
        values.WriteInteger(4);
        if (quadPoints && !QuadPointsBuilder.IsAxisAligned(quad))
        {
            values.WriteName("QuadPoints"u8);
            values.BeginArray();
            foreach (float number in QuadPointsBuilder.Build(quad))
            {
                values.WriteReal(number);
            }

            values.EndArray();
        }

        if (action.PageObject != 0)
        {
            values.WriteName("Dest"u8);
            DestinationResolver.WriteFit(values, action.PageObject);
        }
        else
        {
            values.WriteName("A"u8);
            values.BeginDictionary();
            values.WriteName("S"u8);
            if (action.Named is { } named)
            {
                values.WriteName("Named"u8);
                values.WriteName("N"u8);
                values.WriteName(named);
            }
            else
            {
                values.WriteName("URI"u8);
                values.WriteName("URI"u8);
                values.WriteLiteralString(Encoding.ASCII.GetBytes(action.Uri!));
            }

            values.EndDictionary();
        }

        if (contents is not null)
        {
            values.WriteName("Contents"u8);
            values.WriteTextString(contents);
            values.WriteName("StructParent"u8);
            values.WriteInteger(structParent);
        }

        values.EndDictionary();
    }
}

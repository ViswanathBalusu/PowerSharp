// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Xml;

namespace PowerSharp.Export.Xps.Writer;

/// <summary>
/// One page of the FixedDocument (spec 28 FR-XPS-015): its size on the page and the names of the link targets that its markup carries.
/// </summary>
/// <param name="WidthPoints">The width of the page in points (1/72 inch), finite and above zero; the writer converts it to XPS units.</param>
/// <param name="HeightPoints">The height of the page in points, finite and above zero.</param>
/// <param name="LinkTargets">The <c>Name</c> values of the link targets on the page in document order, or <see langword="null"/> for none.</param>
internal sealed record XpsPageInfo(double WidthPoints, double HeightPoints, IReadOnlyList<string>? LinkTargets = null);

/// <summary>
/// Writes the two small markup parts that tie the pages of an XPS package together (spec 28 FR-XPS-014, FR-XPS-015, FR-XPS-030, FR-XPS-095):
/// the FixedDocumentSequence, which points at the one FixedDocument, and the FixedDocument, which lists the pages.
/// </summary>
/// <remarks>
/// <para>
/// <b>Sequence.</b> <see cref="WriteSequence"/> writes one <c>DocumentReference</c> whose <c>Source</c> is the absolute name of the FixedDocument
/// part (<see cref="XpsPartNames.FixedDocument"/>, <c>/Documents/1/FixedDocument.fdoc</c>). The root is in the namespace of the variant
/// (<see cref="XpsRelationships.TypeBase"/>).
/// </para>
/// <para>
/// <b>Document.</b> <see cref="WriteDocument"/> writes one <c>PageContent</c> per page, in page order. <c>Source</c> is relative to the
/// FixedDocument part (<c>Pages/1.fpage</c>, <c>Pages/2.fpage</c>, …), the name <see cref="XpsPartNames.Page"/> gives less the folder of the
/// document. <c>Width</c> and <c>Height</c> are the page size in XPS units, 1/96 inch, that is points × 4/3 (spec 28 section 3.2, rule 3),
/// written with at most four fractional digits, no exponent and no trailing zeros, so a 960 × 540 point slide is <c>1280</c> by <c>720</c>.
/// A page with link targets has a <c>PageContent.LinkTargets</c> child with one <c>LinkTarget</c> per name in the order given; a page without
/// has an empty <c>PageContent</c>.
/// </para>
/// <para>
/// <b>Names.</b> Every link-target name must be a valid XML name without a colon and must occur exactly once in the whole document, on one page
/// (FR-XPS-030, FR-XPS-095). The writer checks all of that before it writes a byte, so a failure leaves the stream as it was.
/// </para>
/// </remarks>
internal static class FixedDocumentWriter
{
    /// <summary>The most fractional digits that a page size carries, one ten-thousandth of an XPS unit.</summary>
    public const int SizeDecimals = 4;

    // A page larger than this is not a page; the bound also keeps the decimal arithmetic far from its range.
    private const double MaxPageSizePoints = 1e9;

    /// <summary>Writes the FixedDocumentSequence part, <c>/FixedDocumentSequence.fdseq</c> (FR-XPS-014).</summary>
    /// <param name="variant">The variant, which decides the namespace of the markup.</param>
    /// <param name="output">The stream that receives the part, for example from <c>XpsPackageWriter.BeginFixedDocumentSequence</c>; the method does not close it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="variant"/> is not a defined variant.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> cannot be written.</exception>
    public static void WriteSequence(XpsVariant variant, Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        string ns = XpsRelationships.TypeBase(variant);
        using XmlWriter writer = SafeXml.CreateWriter(output, SafeXmlWriterOptions.Default);
        writer.WriteStartElement("FixedDocumentSequence", ns);
        writer.WriteStartElement("DocumentReference", ns);
        writer.WriteAttributeString("Source", XpsPartNames.FixedDocument);
        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.Flush();
    }

    /// <summary>Writes the FixedDocument part, <c>/Documents/1/FixedDocument.fdoc</c> (FR-XPS-015).</summary>
    /// <param name="variant">The variant, which decides the namespace of the markup.</param>
    /// <param name="pages">The pages in page order: the first is page 1, whose part is <c>Pages/1.fpage</c>.</param>
    /// <param name="output">The stream that receives the part, for example from <c>XpsPackageWriter.BeginFixedDocument</c>; the method does not close it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="pages"/> or <paramref name="output"/> is <see langword="null"/>, or a page or a link-target name is.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="variant"/> is not a defined variant.</exception>
    /// <exception cref="ArgumentException">
    /// There is no page; a size is not finite, not above zero or above 1e9 points; a link-target name is not an XML name without a colon or occurs
    /// twice; or <paramref name="output"/> cannot be written.
    /// </exception>
    public static void WriteDocument(XpsVariant variant, IReadOnlyList<XpsPageInfo> pages, Stream output)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(output);
        string ns = XpsRelationships.TypeBase(variant);
        if (pages.Count == 0)
        {
            throw new ArgumentException("A FixedDocument has at least one page.", nameof(pages));
        }

        // Everything is checked and converted before the first byte goes out.
        string[] sources = new string[pages.Count];
        string[] widths = new string[pages.Count];
        string[] heights = new string[pages.Count];
        var names = new HashSet<string>(StringComparer.Ordinal);
        string folder = FolderOf(XpsPartNames.FixedDocument);
        for (int index = 0; index < pages.Count; index++)
        {
            XpsPageInfo page = pages[index] ?? throw new ArgumentNullException(nameof(pages), "A page is null.");
            sources[index] = XpsPartNames.Page(index + 1)[folder.Length..];
            widths[index] = FormatXpsUnits(page.WidthPoints);
            heights[index] = FormatXpsUnits(page.HeightPoints);
            if (page.LinkTargets is { } targets)
            {
                foreach (string name in targets)
                {
                    ArgumentNullException.ThrowIfNull(name, nameof(pages));
                    if (!IsName(name))
                    {
                        throw new ArgumentException("The link target name '" + name + "' is not an XML name without a colon.", nameof(pages));
                    }

                    if (!names.Add(name))
                    {
                        throw new ArgumentException("The link target name '" + name + "' occurs more than once in the document.", nameof(pages));
                    }
                }
            }
        }

        using XmlWriter writer = SafeXml.CreateWriter(output, SafeXmlWriterOptions.Default);
        writer.WriteStartElement("FixedDocument", ns);
        for (int index = 0; index < pages.Count; index++)
        {
            writer.WriteStartElement("PageContent", ns);
            writer.WriteAttributeString("Source", sources[index]);
            writer.WriteAttributeString("Width", widths[index]);
            writer.WriteAttributeString("Height", heights[index]);
            IReadOnlyList<string>? targets = pages[index].LinkTargets;
            if (targets is { Count: > 0 })
            {
                writer.WriteStartElement("PageContent.LinkTargets", ns);
                foreach (string name in targets)
                {
                    writer.WriteStartElement("LinkTarget", ns);
                    writer.WriteAttributeString("Name", name);
                    writer.WriteEndElement();
                }

                writer.WriteEndElement();
            }

            writer.WriteEndElement();
        }

        writer.WriteEndElement();
        writer.Flush();
    }

    /// <summary>
    /// Converts a length in points to XPS units (1/96 inch, points × 4/3) and formats it as a markup number: culture-invariant, rounded to
    /// <see cref="SizeDecimals"/> fractional digits with a tie away from zero, no exponent and no trailing zeros.
    /// </summary>
    /// <param name="points">The length in points, finite and above zero; 540 gives <c>720</c>, 595.28 gives <c>793.7067</c>.</param>
    /// <returns>The text of the length in XPS units.</returns>
    /// <exception cref="ArgumentException"><paramref name="points"/> is not finite, not above zero or above 1e9.</exception>
    public static string FormatXpsUnits(double points)
    {
        if (!double.IsFinite(points) || points <= 0 || points > MaxPageSizePoints)
        {
            throw new ArgumentException("A page size is above zero and at most 1e9 points; the value was " + points.ToString("R", CultureInfo.InvariantCulture) + ".", nameof(points));
        }

        // decimal keeps the 15 significant digits of the double; multiplying before dividing keeps 540 × 4 / 3 exactly 720.
        decimal units = Math.Round((decimal)points * 4m / 3m, SizeDecimals, MidpointRounding.AwayFromZero);
        return units.ToString("0.####", CultureInfo.InvariantCulture);
    }

    // "/Documents/1/FixedDocument.fdoc" -> "/Documents/1/": the folder, with its closing slash, that relative sources are resolved against.
    private static string FolderOf(string partName)
    {
        return partName[..(partName.LastIndexOf('/') + 1)];
    }

    // An XML NCName: the names of the markup have no namespace prefix. Characters outside the BMP are not accepted; the derived names are ASCII.
    private static bool IsName(string name)
    {
        if (name.Length == 0 || !XmlConvert.IsStartNCNameChar(name[0]))
        {
            return false;
        }

        for (int index = 1; index < name.Length; index++)
        {
            if (!XmlConvert.IsNCNameChar(name[index]))
            {
                return false;
            }
        }

        return true;
    }
}

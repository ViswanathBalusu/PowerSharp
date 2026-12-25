// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Objects;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Formats.Pptx.Objects;

/// <summary>
/// Writes objects that were not read, and new sources of objects that were (T15.07.04): the part of the data and the Office 2010 form of <c>p:oleObj</c> with <c>p:embed</c> or <c>p:link</c> and <c>p:pic</c>
/// (spec 15 section 5.2, SR-MED-024, SR-MED-026, FR-MED-091). A new object gets no VML form (D-036).
/// </summary>
internal static class OleObjectWriter
{
    /// <summary>The content type of a compound file.</summary>
    internal const string CompoundFileContentType = "application/vnd.openxmlformats-officedocument.oleObject";

    /// <summary>The relationship type of a compound file and of a link.</summary>
    internal const string OleObjectRelationshipType = OoxmlNamespaces.TransitionalRelationshipTypePrefix + "oleObject";

    /// <summary>The relationship type of an embedded package.</summary>
    internal const string PackageRelationshipType = OoxmlNamespaces.TransitionalRelationshipTypePrefix + "package";

    private const string Embeddings = "/ppt/embeddings/";

    // ECMA-376 Part 1 section 15.2.11: a package whose own type is not known.
    private const string PackageContentType = "application/vnd.openxmlformats-officedocument.package";

    /// <summary>Gives the relationship that an object needs, and adds the part of its data to the save.</summary>
    /// <param name="frame">The object.</param>
    /// <param name="parts">The parts of the save.</param>
    /// <returns>The relationship, without an identifier.</returns>
    public static Relationship AddPart(OleObjectFrame frame, ClonedParts parts)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(parts);
        if (frame.Source is not EmbeddedOle { Data: { } data })
        {
            return LinkTo((LinkedOle)frame.Source);
        }

        IBlobSource content = frame.Presentation!.Blobs.Get(data.Data);
        bool isPackage = data.SignatureKind == OleDataKind.OoxmlPackage;
        (string stem, string extension, string contentType) = isPackage ? DescribePackage(data, frame.ProgId) : ("oleObject", "bin", CompoundFileContentType);
        PartName name = parts.Add(isPackage ? PartKind.EmbeddedPackage : PartKind.OleObject, contentType, extension, content, Embeddings + stem);
        return new Relationship(string.Empty, isPackage ? PackageRelationshipType : OleObjectRelationshipType, name.Value, TargetMode.Internal) { ResolvedTarget = name };
    }

    /// <summary>Gives the external relationship of a linked object.</summary>
    /// <param name="link">The link.</param>
    /// <returns>The relationship, without an identifier, whose target is the one of the model as written.</returns>
    public static Relationship LinkTo(LinkedOle link)
    {
        ArgumentNullException.ThrowIfNull(link);
        return new Relationship(string.Empty, OleObjectRelationshipType, link.Target.OriginalString, TargetMode.External);
    }

    /// <summary>Creates the graphic data of an object that was not read. Its values are patched into it like changes into one that was.</summary>
    /// <returns>The <c>a:graphicData</c> with an empty <c>p:oleObj</c>.</returns>
    public static XElement Create()
    {
        XNamespace a = PptxNames.DrawingMl;
        XNamespace p = PptxNames.PresentationMl;
        return new XElement(
            a + "graphicData",
            new XAttribute(XNamespace.Xmlns + "a", a.NamespaceName),
            new XAttribute("uri", GraphicDataUriTable.OleUri),
            new XElement(p + "oleObj", new XAttribute(XNamespace.Xmlns + "p", p.NamespaceName), new XAttribute(XNamespace.Xmlns + "r", PptxNames.Relationships)));
    }

    /// <summary>Makes a <c>p:oleObj</c> show another source.</summary>
    /// <param name="element">The element.</param>
    /// <param name="source">The source.</param>
    /// <param name="relationshipId">The relationship to its data or target.</param>
    public static void SetSource(XElement element, OleObjectSource source, string relationshipId)
    {
        ArgumentNullException.ThrowIfNull(element);
        XNamespace p = PptxNames.PresentationMl;
        element.Element(p + "embed")?.Remove();
        element.Element(p + "link")?.Remove();
        element.AddFirst(source is LinkedOle link ? new XElement(p + "link", link.UpdateAutomatically ? new XAttribute("updateAutomatic", "1") : null) : new XElement(p + "embed"));
        element.SetAttributeValue(XName.Get("id", PptxNames.Relationships), relationshipId);
    }

    // The document names that PowerPoint gives to the parts, with the type of the content or, for data that came without one, of the ProgID (SR-MED-028).
    private static (string Stem, string Extension, string ContentType) DescribePackage(OleEmbeddedData data, string? progId)
    {
        const string Word = "Microsoft_Word_Document";
        const string Excel = "Microsoft_Excel_Worksheet";
        const string PowerPoint = "Microsoft_PowerPoint_Presentation";
        const string OpenXml = "application/vnd.openxmlformats-officedocument.";
        (string Stem, string Extension, string ContentType)? known = progId switch
        {
            "Excel.Sheet.12" => (Excel, "xlsx", OpenXml + "spreadsheetml.sheet"),
            "Excel.SheetMacroEnabled.12" => (Excel, "xlsm", "application/vnd.ms-excel.sheet.macroEnabled.12"),
            "Word.Document.12" => (Word, "docx", OpenXml + "wordprocessingml.document"),
            "Word.DocumentMacroEnabled.12" => (Word, "docm", "application/vnd.ms-word.document.macroEnabled.12"),
            "PowerPoint.Show.12" => (PowerPoint, "pptx", OpenXml + "presentationml.presentation"),
            "PowerPoint.ShowMacroEnabled.12" => (PowerPoint, "pptm", "application/vnd.ms-powerpoint.presentation.macroEnabled.12"),
            _ => null,
        };
        return (known?.Stem ?? "package", data.Extension ?? known?.Extension ?? "bin", data.ContentType ?? known?.ContentType ?? PackageContentType);
    }
}

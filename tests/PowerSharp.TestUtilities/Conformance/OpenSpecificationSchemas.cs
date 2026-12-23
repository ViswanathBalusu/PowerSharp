// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace PowerSharp.Testing.Conformance;

/// <summary>
/// Reads the extension schemas out of a Microsoft Open Specification document (FR-TST-193). Microsoft publishes the schemas of [MS-PPTX] and [MS-ODRAWXML] only as the
/// code paragraphs of the appendix "Full XML Schemas", not as files, so the main part of the published <c>.docx</c> is the source. It stays in the standards cache.
/// </summary>
public static class OpenSpecificationSchemas
{
    private const string CodeStyle = "Code";
    private const string SchemaStart = "<xsd:schema";
    private const string SchemaEnd = "</xsd:schema>";

    private const string SharedPrefix = "sharedTypes";
    private const string SharedTypesNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/sharedTypes";
    private const string XmlSchemaNamespace = "http://www.w3.org/2001/XMLSchema";

    private static readonly XNamespace s_xsd = XmlSchemaNamespace;
    private static readonly XNamespace s_w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    // Schemas whose references cannot be resolved: the ink actions need the InkML schema, which is no part of the document, and the shapes of word processing (with the canvas and
    // the group that hold them) an element of an unpublished draft. No presentation holds the word processing kinds.
    private static readonly string[] s_leftOut =
    [
        "http://schemas.microsoft.com/office/powerpoint/2014/inkAction",
        "http://schemas.microsoft.com/office/word/2010/wordprocessingShape",
        "http://schemas.microsoft.com/office/word/2010/wordprocessingCanvas",
        "http://schemas.microsoft.com/office/word/2010/wordprocessingGroup",
    ];

    /// <summary>Extracts the schemas.</summary>
    /// <param name="name">The name of the document, which starts the name of each schema.</param>
    /// <param name="mainPart">The part <c>word/document.xml</c>.</param>
    /// <returns>One document per schema, in the order of the appendix, named by its target namespace. Four schemas are left out, because what they refer to is not published with them.</returns>
    /// <exception cref="InvalidDataException">The part is not XML, a schema has no end, or there is none.</exception>
    public static IReadOnlyList<SchemaDocument> Extract(string name, byte[] mainPart)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(mainPart);
        List<SchemaDocument> schemas = [];
        StringBuilder? current = null;
        foreach (XElement paragraph in Load(name, mainPart).Descendants(s_w + "p"))
        {
            bool isCode = (string?)paragraph.Element(s_w + "pPr")?.Element(s_w + "pStyle")?.Attribute(s_w + "val") == CodeStyle;
            string text = isCode ? Text(paragraph) : string.Empty;
            if (current is null)
            {
                if (!text.Contains(SchemaStart, StringComparison.Ordinal))
                {
                    continue;
                }

                current = new StringBuilder();
            }
            else if (!isCode)
            {
                throw new InvalidDataException($"{name}: a schema is interrupted after {current.Length} characters.");
            }

            _ = current.Append(text).Append('\n');
            if (text.Contains(SchemaEnd, StringComparison.Ordinal))
            {
                schemas.Add(Complete(name, XElement.Parse(current.ToString())));
                current = null;
            }
        }

        return current is null && schemas.Count > 0 ? [.. schemas.Where(schema => !s_leftOut.Any(left => schema.Name.EndsWith(left, StringComparison.Ordinal)))] : throw new InvalidDataException(name + " has no complete schema.");
    }

    /// <summary>Makes the schemas refer to the Strict vocabularies: they are published for the Transitional ones only, and Strict files hold the same extensions.</summary>
    /// <param name="document">A schema document.</param>
    /// <returns>The document with the Strict namespace names and without defaults: those of percentages are numbers, which the Strict types refuse, and no validity depends on one.</returns>
    public static SchemaDocument ToStrict(SchemaDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        StringBuilder text = new(Encoding.UTF8.GetString(document.Content));
        foreach ((string transitional, string strict) in s_strictNames)
        {
            _ = text.Replace('"' + transitional + '"', '"' + strict + '"');
        }

        var schema = XElement.Parse(text.ToString());
        schema.Descendants(s_xsd + "attribute").Attributes("default").Remove();
        return document with { Content = Encoding.UTF8.GetBytes(schema.ToString(System.Xml.Linq.SaveOptions.DisableFormatting)) };
    }

    // The namespaces that the published schemas import (ISO/IEC 29500-1 annex A names the Strict ones).
    private static readonly (string Transitional, string Strict)[] s_strictNames =
    [
        ("http://schemas.openxmlformats.org/drawingml/2006/chart", "http://purl.oclc.org/ooxml/drawingml/chart"),
        ("http://schemas.openxmlformats.org/drawingml/2006/chartDrawing", "http://purl.oclc.org/ooxml/drawingml/chartDrawing"),
        ("http://schemas.openxmlformats.org/drawingml/2006/diagram", "http://purl.oclc.org/ooxml/drawingml/diagram"),
        ("http://schemas.openxmlformats.org/drawingml/2006/main", "http://purl.oclc.org/ooxml/drawingml/main"),
        ("http://schemas.openxmlformats.org/drawingml/2006/picture", "http://purl.oclc.org/ooxml/drawingml/picture"),
        ("http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing", "http://purl.oclc.org/ooxml/drawingml/spreadsheetDrawing"),
        ("http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing", "http://purl.oclc.org/ooxml/drawingml/wordprocessingDrawing"),
        ("http://schemas.openxmlformats.org/officeDocument/2006/math", "http://purl.oclc.org/ooxml/officeDocument/math"),
        ("http://schemas.openxmlformats.org/officeDocument/2006/relationships", "http://purl.oclc.org/ooxml/officeDocument/relationships"),
        ("http://schemas.openxmlformats.org/officeDocument/2006/sharedTypes", "http://purl.oclc.org/ooxml/officeDocument/sharedTypes"),
        ("http://schemas.openxmlformats.org/presentationml/2006/main", "http://purl.oclc.org/ooxml/presentationml/main"),
        ("http://schemas.openxmlformats.org/spreadsheetml/2006/main", "http://purl.oclc.org/ooxml/spreadsheetml/main"),
        ("http://schemas.openxmlformats.org/wordprocessingml/2006/main", "http://purl.oclc.org/ooxml/wordprocessingml/main"),
    ];

    // The published schemas do not compile with those of ECMA-376. What is corrected here, in memory:
    // 1. Types of namespaces that a schema declares and does not import: the import is added.
    // 2. a:ST_Guid, a:ST_TextLanguageID and c:ST_Xstring, which the 1st edition of ECMA-376 had and later editions moved to the shared simple types.
    // 3. a14:ST_SaturationAmount sets a range on a:ST_Percentage, a union, which has no such facets: the range is dropped, the type stays.
    // Where a schema contradicts what the same document says or what PowerPoint writes in every file:
    // 4. a14:m holds m:oMath only; the text of [MS-ODRAWXML] allows m:oMathPara in a paragraph and m:mathPr in the presentation properties.
    // 5. c16:uniqueId, which every chart of PowerPoint holds in an extension list, is declared inside a type only.
    private static SchemaDocument Complete(string name, XElement schema)
    {
        foreach (XElement math in schema.Descendants(s_xsd + "element").Where(static element => (string?)element.Attribute("ref") == "m:oMath").ToArray())
        {
            math.ReplaceWith(new XElement(s_xsd + "choice", math, Reference("m:oMathPara"), Reference("m:mathPr")));
        }

        if ((string?)schema.Attribute("targetNamespace") == "http://schemas.microsoft.com/office/drawing/2014/chart")
        {
            schema.Add(new XElement(s_xsd + "element", new XAttribute("name", "uniqueId"), new XAttribute("type", "CT_ChartUniqueID")));
        }

        bool usesShared = false;
        foreach (XAttribute attribute in schema.Descendants().Attributes().Where(static attribute => attribute.Name.LocalName is "type" or "base"))
        {
            string shared = attribute.Value switch
            {
                "a:ST_Guid" => "ST_Guid",
                "a:ST_TextLanguageID" => "ST_Lang",
                "c:ST_Xstring" => "ST_Xstring",
                _ => string.Empty,
            };
            if (shared.Length > 0)
            {
                attribute.Value = SharedPrefix + ':' + shared;
                usesShared = true;
            }
        }

        if (usesShared)
        {
            schema.Add(new XAttribute(XNamespace.Xmlns + SharedPrefix, SharedTypesNamespace));
        }

        schema.Descendants(s_xsd + "restriction").Where(static restriction => (string?)restriction.Attribute("base") == "a:ST_Percentage").Elements().Remove();
        string? target = (string?)schema.Attribute("targetNamespace");
        HashSet<string?> known = [target, XmlSchemaNamespace, .. schema.Elements(s_xsd + "import").Select(static import => (string?)import.Attribute("namespace"))];
        XElement[] imports =
        [
            .. schema.DescendantsAndSelf().Attributes().Where(attribute => attribute.IsNamespaceDeclaration && known.Add(attribute.Value))
                .Select(static attribute => new XElement(s_xsd + "import", new XAttribute("namespace", attribute.Value))),
        ];
        schema.AddFirst(imports);
        return new SchemaDocument(name + ": " + target, Encoding.UTF8.GetBytes(schema.ToString(System.Xml.Linq.SaveOptions.DisableFormatting)));
    }

    /// <summary>
    /// Makes a schema of ECMA-376 allow what the extensions put into it: in the mathematical text of a presentation the run properties are those of DrawingML ([MS-ODRAWXML]
    /// section 2.3, <c>a14:m</c>), for which the published schema of Office Math names those of WordprocessingML only.
    /// </summary>
    /// <param name="document">A schema document of ECMA-376.</param>
    /// <returns>The document for the pass over the extensions.</returns>
    public static SchemaDocument ForExtensions(SchemaDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.Name is not ("shared-math.xsd" or "dml-main.xsd"))
        {
            return document;
        }

        var schema = XElement.Parse(Encoding.UTF8.GetString(document.Content));
        if (document.Name == "dml-main.xsd")
        {
            schema.Add(new XElement(s_xsd + "element", new XAttribute("name", "rPr"), new XAttribute("type", "CT_TextCharacterProperties")));
        }
        else
        {
            bool isStrict = ((string?)schema.Attribute("targetNamespace"))!.StartsWith("http://purl.oclc.org/", StringComparison.Ordinal);
            string drawing = isStrict ? "http://purl.oclc.org/ooxml/drawingml/main" : "http://schemas.openxmlformats.org/drawingml/2006/main";
            schema.Add(new XAttribute(XNamespace.Xmlns + "drawing", drawing));
            schema.AddFirst(new XElement(s_xsd + "import", new XAttribute("namespace", drawing)));
            foreach (XElement group in schema.Descendants(s_xsd + "group").Where(static group => (string?)group.Attribute("ref") is "w:EG_RPr" or "w:EG_RPrMath").ToArray())
            {
                group.ReplaceWith(new XElement(s_xsd + "choice", group.Attribute("minOccurs"), group, Reference("drawing:rPr")));
            }
        }

        return document with { Content = Encoding.UTF8.GetBytes(schema.ToString(System.Xml.Linq.SaveOptions.DisableFormatting)) };
    }

    private static XElement Reference(string name)
    {
        return new XElement(s_xsd + "element", new XAttribute("ref", name));
    }

    private static XDocument Load(string name, byte[] content)
    {
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(content, writable: false), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            return XDocument.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        }
        catch (XmlException exception)
        {
            throw new InvalidDataException(name + " is not XML: " + exception.Message, exception);
        }
    }

    private static string Text(XElement paragraph)
    {
        StringBuilder text = new();
        foreach (XElement element in paragraph.Descendants())
        {
            _ = element.Name == s_w + "t" ? text.Append(element.Value)
                : element.Name == s_w + "tab" ? text.Append('\t')
                : element.Name == s_w + "br" ? text.Append('\n')
                : element.Name == s_w + "noBreakHyphen" ? text.Append('-')
                : text;
        }

        return text.ToString();
    }
}

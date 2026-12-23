// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Testing.Conformance;

/// <summary>
/// The schema root element of each content type (FR-TST-192; the part tables of ECMA-376 Part 1 clauses 11 to 15 and Part 2). The names are Transitional;
/// <see cref="Find"/> gives the Strict name for a Strict package. A chapter that adds a part extends the table with <see cref="With"/>.
/// </summary>
public sealed class ContentTypeRoots
{
    private const string Pml = OoxmlNamespaces.PresentationMlTransitional;
    private const string Dml = OoxmlNamespaces.DrawingMlTransitional;
    private const string Chart = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private const string Diagram = "http://schemas.openxmlformats.org/drawingml/2006/diagram";
    private const string Sml = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Office = "application/vnd.openxmlformats-officedocument.";
    private const string Presentation = Office + "presentationml.";
    private const string Spreadsheet = Office + "spreadsheetml.";
    private const string Drawing = Office + "drawingml.";
    private const string PowerPoint = "application/vnd.ms-powerpoint.";

    private readonly Dictionary<string, XmlQualifiedName> _roots;

    private ContentTypeRoots(Dictionary<string, XmlQualifiedName> roots)
    {
        _roots = roots;
    }

    /// <summary>Gets the table of the parts that PowerSharp writes or keeps.</summary>
    public static ContentTypeRoots Default { get; } = new(new Dictionary<string, XmlQualifiedName>(StringComparer.OrdinalIgnoreCase)
    {
        [Presentation + "presentation.main+xml"] = new("presentation", Pml),
        [Presentation + "slideshow.main+xml"] = new("presentation", Pml),
        [Presentation + "template.main+xml"] = new("presentation", Pml),
        [PowerPoint + "presentation.macroEnabled.main+xml"] = new("presentation", Pml),
        [PowerPoint + "slideshow.macroEnabled.main+xml"] = new("presentation", Pml),
        [PowerPoint + "template.macroEnabled.main+xml"] = new("presentation", Pml),
        [PowerPoint + "addin.macroEnabled.main+xml"] = new("presentation", Pml),
        [Presentation + "slide+xml"] = new("sld", Pml),
        [Presentation + "slideLayout+xml"] = new("sldLayout", Pml),
        [Presentation + "slideMaster+xml"] = new("sldMaster", Pml),
        [Presentation + "handoutMaster+xml"] = new("handoutMaster", Pml),
        [Presentation + "notesMaster+xml"] = new("notesMaster", Pml),
        [Presentation + "notesSlide+xml"] = new("notes", Pml),
        [Presentation + "presProps+xml"] = new("presentationPr", Pml),
        [Presentation + "viewProps+xml"] = new("viewPr", Pml),
        [Presentation + "tableStyles+xml"] = new("tblStyleLst", Dml),
        [Presentation + "commentAuthors+xml"] = new("cmAuthorLst", Pml),
        [Presentation + "comments+xml"] = new("cmLst", Pml),
        [Presentation + "tags+xml"] = new("tagLst", Pml),
        [Presentation + "slideUpdateInfo+xml"] = new("sldSyncPr", Pml),
        [Office + "theme+xml"] = new("theme", Dml),
        [Office + "themeOverride+xml"] = new("themeOverride", Dml),
        [Office + "themeManager+xml"] = new("themeManager", Dml),
        [Drawing + "chart+xml"] = new("chartSpace", Chart),
        [Drawing + "chartshapes+xml"] = new("userShapes", Chart),
        [Drawing + "diagramData+xml"] = new("dataModel", Diagram),
        [Drawing + "diagramLayout+xml"] = new("layoutDef", Diagram),
        [Drawing + "diagramStyle+xml"] = new("styleDef", Diagram),
        [Drawing + "diagramColors+xml"] = new("colorsDef", Diagram),
        [Office + "drawing+xml"] = new("wsDr", "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing"),
        [Spreadsheet + "sheet.main+xml"] = new("workbook", Sml),
        [Spreadsheet + "template.main+xml"] = new("workbook", Sml),
        [Spreadsheet + "worksheet+xml"] = new("worksheet", Sml),
        [Spreadsheet + "chartsheet+xml"] = new("chartsheet", Sml),
        [Spreadsheet + "sharedStrings+xml"] = new("sst", Sml),
        [Spreadsheet + "styles+xml"] = new("styleSheet", Sml),
        [Spreadsheet + "table+xml"] = new("table", Sml),
        [Spreadsheet + "sheetMetadata+xml"] = new("metadata", Sml),
        [Spreadsheet + "calcChain+xml"] = new("calcChain", Sml),
        [Spreadsheet + "comments+xml"] = new("comments", Sml),
        [Office + "extended-properties+xml"] = new("Properties", "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties"),
        [Office + "custom-properties+xml"] = new("Properties", "http://schemas.openxmlformats.org/officeDocument/2006/custom-properties"),
        [Office + "customXmlProperties+xml"] = new("datastoreItem", "http://schemas.openxmlformats.org/officeDocument/2006/customXml"),
        ["application/vnd.openxmlformats-package.core-properties+xml"] = new("coreProperties", "http://schemas.openxmlformats.org/package/2006/metadata/core-properties"),
        ["application/vnd.openxmlformats-package.relationships+xml"] = new("Relationships", "http://schemas.openxmlformats.org/package/2006/relationships"),
    });

    /// <summary>Gets the content types of the table in ordinal order.</summary>
    public IReadOnlyList<string> ContentTypes => [.. _roots.Keys.Order(StringComparer.Ordinal)];

    /// <summary>Adds a content type or replaces its root.</summary>
    /// <param name="contentType">The content type, without parameters.</param>
    /// <param name="transitionalRoot">The root element with its Transitional namespace.</param>
    /// <returns>The extended table; this one does not change.</returns>
    public ContentTypeRoots With(string contentType, XmlQualifiedName transitionalRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentNullException.ThrowIfNull(transitionalRoot);
        return new ContentTypeRoots(new Dictionary<string, XmlQualifiedName>(_roots, StringComparer.OrdinalIgnoreCase) { [contentType] = transitionalRoot });
    }

    /// <summary>Finds the root element of a content type.</summary>
    /// <param name="contentType">The content type; parameters are ignored.</param>
    /// <param name="conformance">The conformance class of the package.</param>
    /// <returns>The root element, or <see langword="null"/> when the table does not have the content type.</returns>
    public XmlQualifiedName? Find(string contentType, ConformanceClass conformance)
    {
        ArgumentNullException.ThrowIfNull(contentType);
        int parameters = contentType.IndexOf(';', StringComparison.Ordinal);
        if (!_roots.TryGetValue((parameters < 0 ? contentType : contentType[..parameters]).Trim(), out XmlQualifiedName? root))
        {
            return null;
        }

        if (conformance != ConformanceClass.Strict)
        {
            return root;
        }

        // The table of spec 06 has the vocabularies of a presentation; the drawings of a workbook are not in it.
        string strict = root.Namespace == "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing" ? "http://purl.oclc.org/ooxml/drawingml/spreadsheetDrawing" : OoxmlNamespaces.ToStrict(root.Namespace);
        return new XmlQualifiedName(root.Name, strict);
    }
}

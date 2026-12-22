// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;

namespace PowerSharp.Testing.Builders;

/// <summary>The edition of the Office Open XML markup a <see cref="MinimalPptx"/> deck is written in (ECMA-376 Part 1, 2.1 and Annex A).</summary>
public enum MinimalPptxVariant
{
    /// <summary>The Transitional conformance class: the <c>http://schemas.openxmlformats.org/...</c> namespaces and relationship types.</summary>
    Transitional,

    /// <summary>The Strict conformance class: the <c>http://purl.oclc.org/ooxml/...</c> namespaces and relationship types.</summary>
    Strict,
}

/// <summary>
/// A minimal valid presentation for fixtures (FR-TST-323): a presentation part with a slide master, a slide layout, one slide
/// with a title and a body placeholder, a theme, the presentation, view and table style parts, and the core and extended
/// document properties. The XML of every part is literal text written from ECMA-376 (the PresentationML and DrawingML schemas
/// of Part 1, the Open Packaging Conventions of Part 2) and embedded from <c>Builders/Templates/Transitional</c> and
/// <c>Builders/Templates/Strict</c>; the packages are written with <see cref="OpcBuilder"/>, so nothing here uses a PowerSharp
/// writer or <c>System.IO.Packaging</c> (FR-TST-320, FR-TST-324).
/// </summary>
/// <remarks>
/// <para>
/// A fixture that needs a defect or an addition calls <see cref="CreateBuilder"/>, edits the returned builder (replace a part,
/// add a relationship, set an <see cref="OpcPart"/> switch) and builds it. Every call returns a new builder, so edits never leak
/// between tests. The bytes are deterministic: the XML is a fixed text, the document dates are fixed, ZIP items are Stored with
/// 1980-01-01 timestamps.
/// </para>
/// <para>
/// The Strict variant differs from the Transitional one in the namespaces of PresentationML, DrawingML, the relationships
/// markup (<c>r:id</c>) and the extended properties, and in the relationship types that start with
/// <c>http://purl.oclc.org/ooxml/officeDocument/relationships/</c>. The package-level markup (content types, relationships
/// part, core properties and their relationship type) belongs to the Open Packaging Conventions and is the same in both. The
/// templates use no percentage values and no line join limits, because Transitional writes them as integers and Strict as
/// strings with a percent sign; this keeps the two variants identical in structure. Schema validation of the parts is left to
/// the schema harness of S36.05 (the schemas are not available offline); <c>MinimalPptxTests</c> checks the structure
/// directly.
/// </para>
/// </remarks>
public static class MinimalPptx
{
    /// <summary>The part name of the presentation part.</summary>
    public const string PresentationPartName = "/ppt/presentation.xml";

    /// <summary>The part name of the presentation properties part.</summary>
    public const string PresentationPropertiesPartName = "/ppt/presProps.xml";

    /// <summary>The part name of the view properties part.</summary>
    public const string ViewPropertiesPartName = "/ppt/viewProps.xml";

    /// <summary>The part name of the table styles part.</summary>
    public const string TableStylesPartName = "/ppt/tableStyles.xml";

    /// <summary>The part name of the slide master.</summary>
    public const string SlideMasterPartName = "/ppt/slideMasters/slideMaster1.xml";

    /// <summary>The part name of the slide layout.</summary>
    public const string SlideLayoutPartName = "/ppt/slideLayouts/slideLayout1.xml";

    /// <summary>The part name of the slide.</summary>
    public const string SlidePartName = "/ppt/slides/slide1.xml";

    /// <summary>The part name of the theme.</summary>
    public const string ThemePartName = "/ppt/theme/theme1.xml";

    /// <summary>The part name of the core properties.</summary>
    public const string CorePropertiesPartName = "/docProps/core.xml";

    /// <summary>The part name of the extended (application) properties.</summary>
    public const string ExtendedPropertiesPartName = "/docProps/app.xml";

    /// <summary>The relationship type of the core properties; it belongs to the Open Packaging Conventions and is the same in both variants.</summary>
    public const string CorePropertiesRelationshipType = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties";

    private const string TransitionalRelationshipBase = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string StrictRelationshipBase = "http://purl.oclc.org/ooxml/officeDocument/relationships";
    private const string PresentationMlTypePrefix = "application/vnd.openxmlformats-officedocument.presentationml.";

    private static readonly ConcurrentDictionary<string, string> s_xmlCache = new(StringComparer.Ordinal);

    private static readonly PartTemplate[] s_templates =
    [
        new(PresentationPartName, "presentation.xml", PresentationMlTypePrefix + "presentation.main+xml"),
        new(PresentationPropertiesPartName, "presProps.xml", PresentationMlTypePrefix + "presProps+xml"),
        new(ViewPropertiesPartName, "viewProps.xml", PresentationMlTypePrefix + "viewProps+xml"),
        new(TableStylesPartName, "tableStyles.xml", PresentationMlTypePrefix + "tableStyles+xml"),
        new(SlideMasterPartName, "slideMaster1.xml", PresentationMlTypePrefix + "slideMaster+xml"),
        new(SlideLayoutPartName, "slideLayout1.xml", PresentationMlTypePrefix + "slideLayout+xml"),
        new(SlidePartName, "slide1.xml", PresentationMlTypePrefix + "slide+xml"),
        new(ThemePartName, "theme1.xml", "application/vnd.openxmlformats-officedocument.theme+xml"),
        new(CorePropertiesPartName, "core.xml", "application/vnd.openxmlformats-package.core-properties+xml"),
        new(ExtendedPropertiesPartName, "app.xml", "application/vnd.openxmlformats-officedocument.extended-properties+xml"),
    ];

    /// <summary>Gets the part names of a minimal deck, in the order the builder writes them.</summary>
    public static IReadOnlyList<string> PartNames { get; } = [.. s_templates.Select(static t => t.PartName)];

    /// <summary>Builds the Transitional deck.</summary>
    /// <returns>The bytes of the PPTX package.</returns>
    public static byte[] Transitional()
    {
        return Build(MinimalPptxVariant.Transitional);
    }

    /// <summary>Builds the Strict deck.</summary>
    /// <returns>The bytes of the PPTX package.</returns>
    public static byte[] Strict()
    {
        return Build(MinimalPptxVariant.Strict);
    }

    /// <summary>Builds a deck.</summary>
    /// <param name="variant">The markup edition.</param>
    /// <returns>The bytes of the PPTX package.</returns>
    public static byte[] Build(MinimalPptxVariant variant)
    {
        return CreateBuilder(variant).Build();
    }

    /// <summary>
    /// Creates a builder that holds the whole deck, so a fixture can modify its parts, relationships and switches before building.
    /// The parts are in <see cref="PartNames"/> order. The package relationships are <c>rId1</c> (the presentation), <c>rId2</c> (core
    /// properties) and <c>rId3</c> (extended properties); the presentation part has <c>rId1</c> (master), <c>rId2</c> (slide),
    /// <c>rId3</c> (presentation properties), <c>rId4</c> (view properties), <c>rId5</c> (theme) and <c>rId6</c> (table styles); the
    /// master has <c>rId1</c> (layout) and <c>rId2</c> (theme); the layout and the slide have <c>rId1</c> (master, layout).
    /// </summary>
    /// <param name="variant">The markup edition.</param>
    /// <returns>A new builder; every call returns an independent one.</returns>
    public static OpcBuilder CreateBuilder(MinimalPptxVariant variant = MinimalPptxVariant.Transitional)
    {
        string relationships = GetRelationshipBase(variant);
        OpcBuilder builder = new();
        builder.AddPackageRelationship(relationships + "/officeDocument", "ppt/presentation.xml", id: "rId1");
        builder.AddPackageRelationship(CorePropertiesRelationshipType, "docProps/core.xml", id: "rId2");
        string extended = variant == MinimalPptxVariant.Strict ? "/extendedProperties" : "/extended-properties";
        builder.AddPackageRelationship(relationships + extended, "docProps/app.xml", id: "rId3");

        foreach (PartTemplate template in s_templates)
        {
            OpcPart part = new(template.PartName, template.ContentType, GetPartXml(variant, template.PartName));
            switch (template.PartName)
            {
                case PresentationPartName:
                    part.AddRelationship(relationships + "/slideMaster", "slideMasters/slideMaster1.xml", id: "rId1");
                    part.AddRelationship(relationships + "/slide", "slides/slide1.xml", id: "rId2");
                    part.AddRelationship(relationships + "/presProps", "presProps.xml", id: "rId3");
                    part.AddRelationship(relationships + "/viewProps", "viewProps.xml", id: "rId4");
                    part.AddRelationship(relationships + "/theme", "theme/theme1.xml", id: "rId5");
                    part.AddRelationship(relationships + "/tableStyles", "tableStyles.xml", id: "rId6");
                    break;
                case SlideMasterPartName:
                    part.AddRelationship(relationships + "/slideLayout", "../slideLayouts/slideLayout1.xml", id: "rId1");
                    part.AddRelationship(relationships + "/theme", "../theme/theme1.xml", id: "rId2");
                    break;
                case SlideLayoutPartName:
                    part.AddRelationship(relationships + "/slideMaster", "../slideMasters/slideMaster1.xml", id: "rId1");
                    break;
                case SlidePartName:
                    part.AddRelationship(relationships + "/slideLayout", "../slideLayouts/slideLayout1.xml", id: "rId1");
                    break;
                default:
                    break;
            }

            builder.AddPart(part);
        }

        return builder;
    }

    /// <summary>Returns the literal XML text of a part of the deck, exactly as embedded (line ends are LF, there is no byte order mark).</summary>
    /// <param name="variant">The markup edition.</param>
    /// <param name="partName">The part name, one of <see cref="PartNames"/>.</param>
    /// <returns>The XML text, starting with the XML declaration.</returns>
    public static string GetPartXml(MinimalPptxVariant variant, string partName)
    {
        ArgumentNullException.ThrowIfNull(partName);
        PartTemplate template = Array.Find(s_templates, t => string.Equals(t.PartName, partName, StringComparison.Ordinal))
            ?? throw new ArgumentException($"'{partName}' is not a part of the minimal deck.", nameof(partName));
        string resource = string.Create(CultureInfo.InvariantCulture, $"PowerSharp.Testing.Builders.Templates.{variant}.{template.FileName}");
        return s_xmlCache.GetOrAdd(resource, static name =>
        {
            using Stream stream = typeof(MinimalPptx).Assembly.GetManifestResourceStream(name)
                ?? throw new InvalidOperationException($"The embedded template '{name}' is missing.");
            using StreamReader reader = new(stream, PackageXml.Utf8, detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal);
        });
    }

    /// <summary>Returns the PresentationML namespace of a variant.</summary>
    /// <param name="variant">The markup edition.</param>
    /// <returns>The namespace name.</returns>
    public static string GetPresentationMlNamespace(MinimalPptxVariant variant)
    {
        return variant == MinimalPptxVariant.Strict
            ? "http://purl.oclc.org/ooxml/presentationml/main"
            : "http://schemas.openxmlformats.org/presentationml/2006/main";
    }

    /// <summary>Returns the DrawingML main namespace of a variant.</summary>
    /// <param name="variant">The markup edition.</param>
    /// <returns>The namespace name.</returns>
    public static string GetDrawingMlNamespace(MinimalPptxVariant variant)
    {
        return variant == MinimalPptxVariant.Strict
            ? "http://purl.oclc.org/ooxml/drawingml/main"
            : "http://schemas.openxmlformats.org/drawingml/2006/main";
    }

    /// <summary>Returns the namespace of the relationships markup (<c>r:id</c>), which is also the base of the relationship types, of a variant.</summary>
    /// <param name="variant">The markup edition.</param>
    /// <returns>The namespace name, without a trailing slash.</returns>
    public static string GetRelationshipBase(MinimalPptxVariant variant)
    {
        return variant == MinimalPptxVariant.Strict ? StrictRelationshipBase : TransitionalRelationshipBase;
    }

    private sealed record PartTemplate(string PartName, string FileName, string ContentType);
}

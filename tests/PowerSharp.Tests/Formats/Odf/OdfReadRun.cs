// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Masters;
using PowerSharp.Formats.Odf.Meta;
using PowerSharp.Formats.Odf.Settings;
using PowerSharp.Formats.Odf.Shapes;
using PowerSharp.Formats.Odf.Slides;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf;

/// <summary>
/// Reads the masters and pages of a document written by hand, for the tests of the readers of spec 23 sections 4.4 to 4.6. The styles and the master pages are
/// read from one part and the pages from another, as in a package.
/// </summary>
internal sealed class OdfReadRun : IDisposable
{
    public const string Namespaces =
        StyleNamespaces
        + " xmlns:dr3d=\"urn:oasis:names:tc:opendocument:xmlns:dr3d:1.0\" "
        + "xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\" "
        + "xmlns:script=\"urn:oasis:names:tc:opendocument:xmlns:script:1.0\" "
        + "xmlns:dom=\"http://www.w3.org/2001/xml-events\" "
        + "xmlns:form=\"urn:oasis:names:tc:opendocument:xmlns:form:1.0\" "
        + "xmlns:xlink=\"http://www.w3.org/1999/xlink\" "
        + "xmlns:dc=\"http://purl.org/dc/elements/1.1/\" "
        + "xmlns:meta=\"urn:oasis:names:tc:opendocument:xmlns:meta:1.0\" "
        + "xmlns:config=\"urn:oasis:names:tc:opendocument:xmlns:config:1.0\" "
        + "xmlns:officeooo=\"http://openoffice.org/2009/office\" "
        + "xmlns:anim=\"urn:oasis:names:tc:opendocument:xmlns:animation:1.0\" "
        + "xmlns:smil=\"urn:oasis:names:tc:opendocument:xmlns:smil-compatible:1.0\" "
        + "xmlns:ps=\"" + OdfNamespaces.PowerSharpUri + "\"";

    /// <summary>A page of 28 cm by 15.75 cm, the size of a new document of LibreOffice.</summary>
    public const string PageLayout =
        "<style:page-layout style:name=\"PM1\"><style:page-layout-properties fo:page-width=\"28cm\" fo:page-height=\"15.75cm\"/></style:page-layout>";

    /// <summary>A master page with a title and an outline where a new document of LibreOffice has them.</summary>
    public const string Master =
        "<style:master-page style:name=\"Default\" style:page-layout-name=\"PM1\">"
        + "<draw:frame svg:x=\"1.4cm\" svg:y=\"0.628cm\" svg:width=\"25.199cm\" svg:height=\"2.629cm\" presentation:class=\"title\" presentation:placeholder=\"true\"><draw:text-box/></draw:frame>"
        + "<draw:frame svg:x=\"1.4cm\" svg:y=\"3.685cm\" svg:width=\"25.199cm\" svg:height=\"9.134cm\" presentation:class=\"outline\" presentation:placeholder=\"true\"><draw:text-box/></draw:frame>"
        + "</style:master-page>";

    private const string StyleNamespaces = Styles.StyleEmissionRun.Namespaces;

    public OdfReadRun(OdpLoadOptions? options = null, ResourceLimits? limits = null, OdfGenerator? generator = null)
    {
        Sink = new CollectingDiagnosticsSink();
        Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink));
        Presentation = new Presentation();
        Index = new OdfStyleIndex(Scope);
        Document = new OdfReadContext(Presentation, Scope, Index, options, generator);
        Drawing = new OdfDrawingReader(Document);
        Layers = new LayerMapper(Scope);
        Masters = new MasterPageReader(Drawing, Layers);
        Layouts = new OdfLayoutSynthesis(Document);
        Pages = new PageReader(Drawing, Masters, Layouts);
    }

    public CollectingDiagnosticsSink Sink { get; }

    public OperationScope Scope { get; }

    public Presentation Presentation { get; }

    public OdfStyleIndex Index { get; }

    public OdfReadContext Document { get; }

    public OdfDrawingReader Drawing { get; }

    public LayerMapper Layers { get; }

    public MasterPageReader Masters { get; }

    public OdfLayoutSynthesis Layouts { get; }

    public PageReader Pages { get; }

    public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

    /// <summary>
    /// Gets the codes that a test of a shape has to explain: all but PS2310, which <see cref="ReadShapes"/> always gives because its page names no page layout.
    /// </summary>
    public string[] ShapeCodes => [.. Codes.Where(static code => code != "PS2310")];

    /// <summary>A length written in centimeters with up to three decimals, in EMU (360,000 to the centimeter).</summary>
    public static long Cm(double value)
    {
        return (long)Math.Round((decimal)value * 360_000m, MidpointRounding.AwayFromZero);
    }

    public int Count(string code)
    {
        return Sink.Diagnostics.Count(d => d.Code.Value == code);
    }

    /// <summary>Reads the styles and the master pages.</summary>
    public OdfReadRun ReadStyles(string styles, string masterStyles, string automatic = PageLayout)
    {
        string xml = "<office:automatic-styles>" + automatic + "</office:automatic-styles><office:styles>" + styles + "</office:styles><office:master-styles>" + masterStyles + "</office:master-styles>";
        ReadStylesPart(Encoding.UTF8.GetBytes("<office:document-styles " + Namespaces + ">" + xml + "</office:document-styles>"));
        return this;
    }

    public void ReadStylesPart(byte[] part)
    {
        using (XmlReader reader = Open(part, "styles.xml"))
        {
            Index.ReadPart(reader, OdfStyleSource.Styles);
        }

        using XmlReader masters = Open(part, "styles.xml");
        Assert.IsTrue(Seek(masters, OdfNamespace.Office, "master-styles"), "the part has master styles");
        Masters.ReadMasterStyles(masters);
        new MasterRegrouper(Document).Build(Masters.Pages);
    }

    /// <summary>Reads the pages.</summary>
    public OdfReadRun ReadContent(string pages, string automatic = "")
    {
        byte[] part = Encoding.UTF8.GetBytes(
            "<office:document-content " + Namespaces + "><office:automatic-styles>" + automatic + "</office:automatic-styles><office:body><office:presentation>" + pages
            + "</office:presentation></office:body></office:document-content>");
        ReadContentPart(part);
        return this;
    }

    /// <summary>Reads a whole <c>content.xml</c>.</summary>
    public void ReadContentPart(byte[] part)
    {
        using (XmlReader reader = Open(part, "content.xml"))
        {
            Index.ReadPart(reader, OdfStyleSource.Content);
        }

        using XmlReader content = Open(part, "content.xml");
        Assert.IsTrue(Seek(content, OdfNamespace.Office, "presentation"), "the part has a presentation");
        Pages.ReadPresentation(content);
    }

    /// <summary>Reads the children of <c>office:meta</c>.</summary>
    public OdfMetaReader ReadMeta(string children)
    {
        var meta = new OdfMetaReader(Document);
        using XmlReader reader = Open(Encoding.UTF8.GetBytes("<office:document-meta " + Namespaces + "><office:meta>" + children + "</office:meta></office:document-meta>"), "meta.xml");
        Assert.IsTrue(Seek(reader, OdfNamespace.Office, "meta"), "the part has metadata");
        meta.Read(reader);
        return meta;
    }

    /// <summary>Reads the children of <c>office:settings</c>.</summary>
    public OdfReadRun ReadSettings(string children, int slidesPerHandout = 0)
    {
        using XmlReader reader = Open(
            Encoding.UTF8.GetBytes("<office:document-settings " + Namespaces + "><office:settings>" + children + "</office:settings></office:document-settings>"), "settings.xml");
        Assert.IsTrue(Seek(reader, OdfNamespace.Office, "settings"), "the part has settings");
        new OdfSettingsReader(Document).Read(reader, slidesPerHandout);
        return this;
    }

    /// <summary>Reads one page with the given children on the default master, and returns its slide.</summary>
    public Slide ReadShapes(string shapes, string automatic = "", string styles = "")
    {
        _ = ReadStyles(styles, Master);
        _ = ReadContent("<draw:page draw:name=\"page1\" draw:master-page-name=\"Default\">" + shapes + "</draw:page>", automatic);
        return Presentation.Slides[0];
    }

    public XmlReader Open(byte[] part, string name)
    {
        return OdfXmlReaderFactory.Create(new MemoryStream(part), Scope, name);
    }

    public void Dispose()
    {
        Scope.Dispose();
        Presentation.Dispose();
    }

    public static bool Seek(XmlReader reader, OdfNamespace ns, string localName)
    {
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && OdfNamespaces.IsElement(reader, ns, localName))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The placeholders of a page as text: type, index, direction.</summary>
    public static string[] Placeholders(SlideBase page)
    {
        return
        [
            .. page.Shapes.Shapes.Where(static s => s.Placeholder is not null).Select(static s =>
                s.Placeholder!.Value.Type + (s.Placeholder.Value.Index is { } index ? " " + index.ToString(CultureInfo.InvariantCulture) : string.Empty)
                + (s.Placeholder.Value.Orientation == PlaceholderOrientation.Vertical ? " vertical" : string.Empty)),
        ];
    }

    /// <summary>The text of the first paragraph of a shape, without fields.</summary>
    public static string Text(Shape shape)
    {
        return shape is AutoShape { TextBody: { } body } ? string.Concat(body.Paragraphs[0].Runs.Select(static r => r.Text)) : string.Empty;
    }

    /// <summary>The declared box of a shape in EMU, or <see langword="null"/>.</summary>
    public static (long X, long Y, long Width, long Height)? Box(Shape shape)
    {
        return shape.DeclaredTransform is { Offset: { } offset, Extent: { } extent } ? (offset.X.Emu, offset.Y.Emu, extent.Width.Emu, extent.Height.Emu) : null;
    }
}

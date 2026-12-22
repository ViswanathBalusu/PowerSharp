// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Themes;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Tests.Formats.Pptx.Preservation;

/// <summary>
/// Tests of <c>mc:AlternateContent</c> blocks around the elements of pages and shapes that the model reads (T21.23.04; spec 21 section 6.3): the background, the header and footer flags, the customer data, the
/// fill of a picture, the shape properties, the style, the text, and the children of <c>p:spPr</c> and <c>p:grpSpPr</c>. An unedited part is compared with its own source; the markup that an edited one must have is
/// written out here. ECMA-376 Part 1 gives the order of the children: section 19.3.1.16 (<c>p:cSld</c>), 19.3.1.43 (<c>p:sp</c>), 19.3.1.37 (<c>p:pic</c>), 20.1.2.2.35 (<c>p:spPr</c>) and 19.3.1.23
/// (<c>p:grpSpPr</c>).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-106")]
[Requirement("SR-PPTX-041")]
[Requirement("SR-FMT-040")]
[Requirement("SR-IMG-001")]
[Requirement("SR-SHP-003")]
public sealed partial class PropertyAlternateContentTests
{
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string A16 = "http://schemas.microsoft.com/office/drawing/2014/main";
    private const string MacDrawing = "http://schemas.microsoft.com/office/mac/drawingml/2008/main";
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string PagePart = "/ppt/slides/slide1.xml";
    private const string PngPart = "/ppt/media/image1.png";
    private const string PdfPart = "/ppt/media/image2.pdf";

    private const string Prefixes = " xmlns:a=\"" + A + "\" xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:a16=\"" + A16 + "\" xmlns:ma=\"" + MacDrawing + "\" xmlns:x=\"urn:test:x\"";
    private const string TreeHeader = "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>";
    internal const string EmptyTree = "<p:spTree>" + TreeHeader + "</p:spTree>";
    private const string ShapeNames = "<p:nvSpPr><p:cNvPr id=\"2\" name=\"S\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>";
    private const string PictureNames = "<p:nvPicPr><p:cNvPr id=\"2\" name=\"P\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>";
    private const string GroupNames = "<p:nvGrpSpPr><p:cNvPr id=\"2\" name=\"G\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>";

    internal const string Xfrm = "<a:xfrm><a:off x=\"100\" y=\"200\"/><a:ext cx=\"3000\" cy=\"4000\"/></a:xfrm>";
    internal const string GroupXfrm = "<a:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/><a:chOff x=\"5\" y=\"6\"/><a:chExt cx=\"7\" cy=\"8\"/></a:xfrm>";
    internal const string Rect = "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>";
    private const string Red = "<a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill>";
    private const string Green = "<a:solidFill><a:srgbClr val=\"008000\"/></a:solidFill>";
    private const string ThinLine = "<a:ln w=\"12700\"><a:noFill/></a:ln>";
    private const string WideLine = "<a:ln w=\"25400\"><a:noFill/></a:ln>";
    private const string Effects = "<a:effectLst/>";
    private const string Scene = "<a:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d>";
    private const string Bevel = "<a:sp3d extrusionH=\"76200\"><a:bevelT w=\"63500\" h=\"25400\"/></a:sp3d>";
    private const string Extensions = "<a:extLst><a:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000001}\"><a16:thing v=\"1\"/></a:ext></a:extLst>";

    internal const string Png = "<p:blipFill><a:blip r:embed=\"rId1\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>";
    private const string RotatedPng = "<p:blipFill rotWithShape=\"1\"><a:blip r:embed=\"rId1\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>";
    private const string Pdf = "<p:blipFill><a:blip r:embed=\"rId2\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>";

    private const string ShapeProperties = "<p:spPr>" + Xfrm + Rect + Red + "</p:spPr>";
    private const string GreenProperties = "<p:spPr>" + Xfrm + Rect + Green + "</p:spPr>";

    private static readonly string[] s_kinds = ["choice", "fallback"];

    // ---- markup ----

    // A block that the reader takes the content from: from the choice (a16 is understood) or from the fallback (x is not).
    internal static string Block(string kind, string content)
    {
        return kind == "choice"
            ? "<mc:AlternateContent><mc:Choice Requires=\"a16\">" + content + "</mc:Choice><mc:Fallback><x:other/></mc:Fallback></mc:AlternateContent>"
            : "<mc:AlternateContent><mc:Choice Requires=\"x\"><x:other/></mc:Choice><mc:Fallback>" + content + "</mc:Fallback></mc:AlternateContent>";
    }

    // What an edited block is written as: a choice is kept with the new content, the content of a fallback goes without a block (spec 21 section 6.3 step 6).
    internal static string Edited(string kind, string content)
    {
        return kind == "choice" ? "<mc:AlternateContent><mc:Choice Requires=\"a16\">" + content + "</mc:Choice></mc:AlternateContent>" : content;
    }

    internal static string Page(string common, string after = "", string root = "sld", string attributes = "")
    {
        return "<p:" + root + Prefixes + attributes + "><p:cSld>" + common + "</p:cSld>" + after + "</p:" + root + ">";
    }

    private static string Shapes(string shapes, string attributes = "")
    {
        return Page("<p:spTree>" + TreeHeader + shapes + "</p:spTree>", attributes: attributes);
    }

    private static string Sp(string content)
    {
        return Shapes("<p:sp>" + ShapeNames + content + "</p:sp>");
    }

    internal static string SpPr(string properties)
    {
        return Sp("<p:spPr>" + properties + "</p:spPr>");
    }

    internal static string Pic(string content)
    {
        return Shapes("<p:pic>" + PictureNames + content + "</p:pic>");
    }

    internal static string GrpSpPr(string properties)
    {
        return Shapes("<p:grpSp>" + GroupNames + "<p:grpSpPr>" + properties + "</p:grpSpPr></p:grpSp>");
    }

    private static string Body(string text)
    {
        return "<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>" + text + "</a:t></a:r></a:p></p:txBody>";
    }

    private static string Style(string index)
    {
        return "<p:style><a:lnRef idx=\"" + index + "\"/></p:style>";
    }

    // ---- reading and writing ----

    // A page part with the relationships of its package: rId1 a PNG image, rId2 a PDF image, rId3 a custom XML item.
    internal sealed class Deck : IDisposable
    {
        private readonly MemoryStream _source;
        private readonly OpcPackage _package;
        private readonly CustomXmlSources _items;
        private readonly RelationshipCollection _relationships;
        private readonly PageSchema _schema;
        private readonly NonVisualPropertiesReader _nonVisual = new(null);
        private readonly ShapeTransformTable _transforms = new();
        private readonly ShapeGeometryTable _geometries = new();
        private readonly PicReader _pictures;
        private readonly PagePartLayout _layout;
        private readonly PartGraphNode _node;
        private readonly Dictionary<Shape, TextBodyReadResult> _textDetails = [];

        public Deck(string part, PageSchema schema, Func<Presentation, SlideBase> create, bool mapStyles)
        {
            _schema = schema;
            _source = new MemoryStream(Package());
            var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
            _package = OpcPackage.Open(_source, PackageReadOptions.Default, scope);
            var graph = PartGraph.Build(_package, scope);
            _node = graph.GetNode(PartName.Parse(PagePart))!;
            _relationships = new RelationshipCollection(PartName.Parse(PagePart));
            _ = _relationships.Add(Odr + "image", "../media/image1.png", TargetMode.Internal, "rId1");
            _ = _relationships.Add(Odr + "image", "../media/image2.pdf", TargetMode.Internal, "rId2");
            Presentation = Presentation.Create(new CreateOptions { IdSeed = new Guid("8f0a3c52-7b1d-4e96-a5c4-0d2e6f8b1a37") });
            var png = new ImageReference(Presentation.Blobs.Add([1]), "image/png", PngPart);
            var pdf = new ImageReference(Presentation.Blobs.Add([2]), "application/pdf", PdfPart);
            var context = new PptxReadContext(scope);
            _items = CustomXmlMapper.Read(context, PartDispatcher.DispatchAll(graph, scope), Presentation);
            Content = create(Presentation);

            var host = new RelationshipBlipHost(_relationships, name => name.Value == PngPart ? png : name.Value == PdfPart ? pdf : null);
            var seams = new ShapeTreeSeams();
            _nonVisual.Register(seams);
            _pictures = new PicReader(_nonVisual, host);
            _pictures.Register(seams);
            new ShapeFormatReader(host).Register(seams, _transforms, _geometries, reportMissingTransform: false);

            // The mappers of p:style and p:txBody are not registered by the library yet (chapters 08 and 11): these stand for them.
            _ = seams.RegisterChild(ShapeElementKind.Sp, "txBody", ReadBody);
            if (mapStyles)
            {
                _ = seams.RegisterChild(ShapeElementKind.Sp, "style", ReadStyle);
                _ = seams.RegisterChild(ShapeElementKind.Pic, "style", ReadStyle);
            }

            using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(part)), PagePart, ownsStream: true);
            _layout = CommonSlideDataMapper.Read(
                context,
                reader,
                Content,
                schema,
                static _ => { },
                new PageReadOptions { BlipHost = host, ShapeSeams = seams, CustomerData = new CustomerDataReadScope(_node, _items, new TagsSources()) });
        }

        public Presentation Presentation { get; }

        public SlideBase Content { get; }

        public Shape Shape => Content.Shapes.Shapes[0];

        public PictureFrame Picture => (PictureFrame)Shape;

        public ShapeFormat Format => Shape is PictureFrame picture ? picture.Format : ((AutoShape)Shape).Format;

        public GroupFormat GroupFormat => ((GroupShape)Shape).Format;

        public Dictionary<Shape, string> Styles { get; } = [];

        public Dictionary<Shape, TextBody> Bodies { get; } = [];

        public string Write(out string[] codes)
        {
            var sink = new RecordingDiagnosticsSink();
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
            var host = new RelationshipBlipWriteHost(_relationships, static image => PartName.Parse(image.PartName!));
            var seams = new ShapeTreeWriteSeams();
            new ShapeFormatWriter(host).Register(seams);
            new PicWriter(host, _pictures).Register(seams);
            _ = seams.RegisterChild(ShapeElementKind.Sp, "style", WriteStyle);
            _ = seams.RegisterChild(ShapeElementKind.Pic, "style", WriteStyle);
            _ = seams.RegisterChild(ShapeElementKind.Sp, "txBody", (services, shape) => WriteBody(services, shape, scope));
            var names = new PartNameAllocator();
            CustomXmlPlan items = CustomXmlMapper.Plan(Presentation, names, _items);
            CustomerDataPlan data = CustomerDataMapper.Plan(Content.CustomData, PartName.Parse(PagePart), [.. _node.Part.Relationships], items, names, null);
            using var stream = new MemoryStream();
            CommonSlideDataMapper.Write(
                Content,
                _schema,
                static _ => { },
                stream,
                scope,
                PagePart,
                new PageWriteOptions
                {
                    Layout = _layout,
                    BlipHost = host,
                    CustomerData = data,
                    ShapeTree = new ShapeTreeWriter(seams, new ShapeReadState { NonVisual = _nonVisual, Transforms = _transforms, Geometries = _geometries }),
                });
            codes = [.. sink.Diagnostics.Select(static d => d.Code.Value)];
            return Encoding.UTF8.GetString(stream.ToArray());
        }

        public void Dispose()
        {
            Presentation.Dispose();
            _package.Dispose();
            _source.Dispose();
        }

        private bool ReadStyle(ShapeReadServices services, PptxPartReader reader, Shape shape)
        {
            int depth = reader.Depth;
            while (reader.Read() && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
            {
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "lnRef")
                {
                    Styles[shape] = reader.GetAttribute("idx")!;
                }
            }

            return true;
        }

        private bool WriteStyle(ShapeWriteServices services, Shape shape)
        {
            if (!Styles.TryGetValue(shape, out string? index))
            {
                return false;
            }

            PptxXmlWriter writer = services.Session.Writer;
            writer.StartElement("p", "style");
            writer.StartElement("a", "lnRef");
            writer.WriteAttribute("idx", index);
            writer.EndElement();
            writer.EndElement();
            return true;
        }

        private bool ReadBody(ShapeReadServices services, PptxPartReader reader, Shape shape)
        {
            Bodies[shape] = TextBodyReader.Read(services.Context, reader, new RelationshipHyperlinkHost(_relationships), out TextBodyReadResult details, services.Recorder);
            _textDetails[shape] = details;
            return true;
        }

        private bool WriteBody(ShapeWriteServices services, Shape shape, OperationScope scope)
        {
            if (!Bodies.TryGetValue(shape, out TextBody? body))
            {
                return false;
            }

            TextBodyWriter.Write(
                services.Session.Writer,
                scope,
                PagePart,
                "p",
                body,
                new RelationshipHyperlinkHost(_relationships),
                services.Session.Emitter,
                _textDetails[shape]);
            return true;
        }

        private static byte[] Package()
        {
            var builder = new OpcBuilder();
            builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
            var main = new BuilderPart("/ppt/presentation.xml", Pml + "presentation.main+xml", "<p:presentation xmlns:p=\"" + P + "\"/>");
            main.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId1");
            main.AddRelationship(Odr + "customXml", "../customXml/item1.xml", id: "rId2");
            builder.AddPart(main);
            var page = new BuilderPart(PagePart, Pml + "slide+xml", "<p:sld xmlns:p=\"" + P + "\"/>");
            page.AddRelationship(Odr + "customXml", "../../customXml/item1.xml", id: "rId3");
            builder.AddPart(page);
            builder.AddPart("/customXml/item1.xml", "application/xml", "<one/>");
            return builder.Build();
        }
    }

    internal static Deck Read(string part)
    {
        return new Deck(part, PageSchema.Slide, static presentation => new Slide(presentation), mapStyles: true);
    }

    private static Deck ReadWithoutStyles(string part)
    {
        return new Deck(part, PageSchema.Slide, static presentation => new Slide(presentation), mapStyles: false);
    }

    // ---- comparisons ----

    // The part without its namespace declarations, whose place carries no meaning; the second read checks what the prefixes are bound to.
    private static string Text(string part)
    {
        XElement root = XDocument.Parse(part, System.Xml.Linq.LoadOptions.PreserveWhitespace).Root!;
        return Declarations().Replace(root.ToString(System.Xml.Linq.SaveOptions.DisableFormatting), string.Empty).Replace(" />", "/>", StringComparison.Ordinal);
    }

    [GeneratedRegex(" xmlns(:[A-Za-z0-9]+)?=\"[^\"]*\"")]
    private static partial Regex Declarations();

    private static string Write(string part, Func<string, Deck> read, out string[] codes)
    {
        using Deck deck = read(part);
        return deck.Write(out codes);
    }

    internal static void AssertKept(string part, string message, Func<string, Deck>? read = null)
    {
        read ??= Read;
        string first = Write(part, read, out string[] codes);
        Assert.AreEqual(Text(part), Text(first), message);
        Assert.AreEqual(string.Empty, string.Join(", ", codes), message);
        Assert.AreEqual(first, Write(first, read, out _), "The second write is the first: " + message);
    }

    // An edited part: the root can still declare a prefix that only the block that is gone needed, so the bytes are stable from the second write on.
    internal static void AssertEdited(string part, Action<Deck> edit, string expected, string message, bool blockIsKept = false, Func<string, Deck>? read = null)
    {
        read ??= Read;
        using Deck deck = read(part);
        edit(deck);
        string first = deck.Write(out string[] codes);
        Assert.AreEqual(Text(expected), Text(first), message);
        Assert.AreEqual(blockIsKept ? string.Empty : "PS2112", Codes(codes), message);
        string second = Write(first, read, out _);
        Assert.AreEqual(Text(first), Text(second), message);
        Assert.AreEqual(second, Write(second, read, out _), message);
    }

    // PS0654 is the report of the markup-compatibility writer about the same loss, for a block that it writes with one choice.
    private static string Codes(string[] codes)
    {
        return string.Join(", ", codes.Where(static code => code != "PS0654"));
    }

    private static SolidFill GreenFill()
    {
        return new SolidFill(ColorSpec.FromSrgb(0, 0x80, 0));
    }

    private static void FillGreen(Deck deck)
    {
        deck.Format.Fill = GreenFill();
    }

    private static void WidenLine(Deck deck)
    {
        deck.Format.UpdateLine(static line => line with { Width = new Length(25400) });
    }

    private static void RotateFill(Deck deck)
    {
        deck.Picture.Fill = deck.Picture.Fill with { RotateWithShape = true };
    }

    private static string[] ChildNames(XElement element)
    {
        return [.. element.Elements().Select(static child => child.Name.LocalName)];
    }

    // ---- pages ----

    [TestMethod]
    public void Background_InABlock_IsWrittenOnce()
    {
        const string Before = "<p:bg><p:bgPr>" + Red + "<a:effectLst/></p:bgPr></p:bg>";
        const string After = "<p:bg><p:bgPr>" + Green + "<a:effectLst/></p:bgPr></p:bg>";
        foreach (string kind in s_kinds)
        {
            string part = Page(Block(kind, Before) + EmptyTree);
            AssertKept(part, kind);
            AssertEdited(part, static deck => deck.Content.Background.Properties = deck.Content.Background.Properties! with { Fill = GreenFill() }, Page(Edited(kind, After) + EmptyTree), kind);
        }
    }

    private const string ColorMapXml = "<p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>";

    [TestMethod]
    public void HeaderFooterFlags_InABlock_AreWrittenOnce()
    {
        (string Root, PageSchema Schema, Func<Presentation, SlideBase> Create)[] pages =
        [
            ("sldLayout", PageSchema.Layout, static presentation => new SlideLayout(presentation)),
            ("sldMaster", PageSchema.Master, static presentation => new SlideMaster(presentation)),
            ("notesMaster", PageSchema.NotesMaster, static presentation => new NotesMaster(presentation)),
            ("handoutMaster", PageSchema.HandoutMaster, static presentation => new HandoutMaster(presentation)),
        ];
        foreach ((string root, PageSchema schema, Func<Presentation, SlideBase> create) in pages)
        {
            // A master is always written with its color map.
            string map = root == "sldLayout" ? string.Empty : ColorMapXml;
            Deck ReadPage(string text)
            {
                return new Deck(text, schema, create, mapStyles: true);
            }

            foreach (string kind in s_kinds)
            {
                string part = Page(EmptyTree, map + Block(kind, "<p:hf hdr=\"0\"/>"), root);
                AssertKept(part, root + " " + kind, ReadPage);
                AssertEdited(
                    part,
                    static deck => HeaderFooterMapper.SetFlags(deck.Content, new HeaderFooterFlags(Header: false, DateTime: false)),
                    Page(EmptyTree, map + Edited(kind, "<p:hf hdr=\"0\" dt=\"0\"/>"), root),
                    root + " " + kind,
                    read: ReadPage);
            }
        }
    }

    [TestMethod]
    [Requirement("SR-THM-031")]
    public void ColorMapOverride_InABlock_IsWrittenOnce()
    {
        const string Rest = "accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/></p:clrMapOvr>";
        const string Before = "<p:clrMapOvr><a:overrideClrMapping bg1=\"dk1\" tx1=\"lt1\" bg2=\"dk2\" tx2=\"lt2\" " + Rest;
        const string After = "<p:clrMapOvr><a:overrideClrMapping bg1=\"dk2\" tx1=\"lt1\" bg2=\"dk2\" tx2=\"lt2\" " + Rest;
        foreach (string kind in s_kinds)
        {
            string part = Page(EmptyTree, Block(kind, Before));
            AssertKept(part, kind);
            AssertEdited(part, static deck => ((Slide)deck.Content).ColorMapOverride!.Background1 = ThemeColorSlot.Dark2, Page(EmptyTree, Edited(kind, After)), kind);
        }
    }
    [TestMethod]
    public void CustomerData_InABlock_AreWrittenOnce()
    {
        foreach (string kind in s_kinds)
        {
            string part = Page(EmptyTree + Block(kind, "<p:custDataLst><p:custData r:id=\"rId3\"/></p:custDataLst>"));
            AssertKept(part, kind);

            // The second item gets a relationship that the page of the test package does not have, so the result is not read again.
            using Deck deck = Read(part);
            deck.Content.CustomData.AddPart(deck.Presentation.CustomXmlParts.Add("<two/>"));
            string written = deck.Write(out string[] codes);
            Assert.AreEqual(Text(Page(EmptyTree + Edited(kind, "<p:custDataLst><p:custData r:id=\"rId3\"/><p:custData r:id=\"rId4\"/></p:custDataLst>"))), Text(written), kind);
            Assert.AreEqual("PS2112", Codes(codes), kind);
        }
    }

    // ---- pictures ----

    [TestMethod]
    public void PictureFill_WithAPdfAndAPngFallback_IsWrittenOnce()
    {
        // The markup that PowerPoint for Mac is said to write for a PDF picture: the choice has the PDF, and the fallback, which other programs read, a PNG.
        const string Both = "<mc:AlternateContent><mc:Choice Requires=\"ma\">" + Pdf + "</mc:Choice><mc:Fallback>" + Png + "</mc:Fallback></mc:AlternateContent>";
        string part = Pic(Both + ShapeProperties);
        using (Deck deck = Read(part))
        {
            Assert.AreEqual(PngPart, deck.Picture.Image!.Value.PartName, "The frame shows the fallback.");
        }

        AssertKept(part, "unchanged");
        AssertEdited(part, RotateFill, Pic(RotatedPng + ShapeProperties), "The fill is edited.");
        AssertEdited(part, FillGreen, Pic(Both + GreenProperties), "An edit beside the block leaves it alone.", blockIsKept: true);
    }

    [TestMethod]
    public void PictureChildren_InABlock_AreWrittenOnce()
    {
        foreach (string kind in s_kinds)
        {
            string fill = Pic(Block(kind, Png) + ShapeProperties);
            AssertKept(fill, kind);
            AssertEdited(fill, RotateFill, Pic(Edited(kind, RotatedPng) + ShapeProperties), kind);

            string properties = Pic(Png + Block(kind, ShapeProperties));
            AssertKept(properties, kind);
            AssertEdited(properties, FillGreen, Pic(Png + Edited(kind, GreenProperties)), kind);

            string style = Pic(Png + ShapeProperties + Block(kind, Style("1")));
            AssertKept(style, kind);
            AssertKept(style, "A style without a mapper, " + kind, ReadWithoutStyles);
            AssertEdited(style, static deck => deck.Styles[deck.Shape] = "2", Pic(Png + ShapeProperties + Edited(kind, Style("2"))), kind);

            AssertKept(Pic(Block(kind, Png + ShapeProperties + Style("1"))), "One block around all, " + kind);
        }
    }

    // ---- shapes ----

    [TestMethod]
    public void ShapeChildren_InABlock_AreWrittenOnce()
    {
        foreach (string kind in s_kinds)
        {
            string properties = Sp(Block(kind, ShapeProperties) + Style("1") + Body("one"));
            AssertKept(properties, kind);
            AssertEdited(properties, FillGreen, Sp(Edited(kind, GreenProperties) + Style("1") + Body("one")), kind);

            string style = Sp(ShapeProperties + Block(kind, Style("1")) + Body("one"));
            AssertKept(style, kind);
            AssertKept(style, "A style without a mapper, " + kind, ReadWithoutStyles);
            AssertEdited(style, static deck => deck.Styles[deck.Shape] = "2", Sp(ShapeProperties + Edited(kind, Style("2")) + Body("one")), kind);

            string body = Sp(ShapeProperties + Style("1") + Block(kind, Body("one")));
            AssertKept(body, kind);
            AssertEdited(body, static deck => deck.Bodies[deck.Shape].Paragraphs[0].Runs.First().Text = "two", Sp(ShapeProperties + Style("1") + Edited(kind, Body("two"))), kind);

            AssertKept(Sp(Block(kind, ShapeProperties + Style("1")) + Block(kind, Body("one"))), "Two blocks, " + kind);
        }
    }

    [TestMethod]
    public void ChildrenOfShapeProperties_InABlock_AreWrittenOnceAndInPlace()
    {
        string[] children = [Xfrm, Rect, Red, ThinLine, Effects, Scene, Bevel, Extensions];
        foreach (string kind in s_kinds)
        {
            for (int first = 0; first < children.Length; first++)
            {
                for (int count = 1; first + count <= children.Length; count++)
                {
                    string content = string.Concat(children[..first]) + Block(kind, string.Concat(children[first..(first + count)])) + string.Concat(children[(first + count)..]);
                    AssertKept(SpPr(content), kind + " around " + count + " from " + first);
                    AssertKept(Pic(Png + "<p:spPr>" + content + "</p:spPr>"), kind + " around " + count + " from " + first + " in a picture");
                }
            }

            AssertKept(SpPr(string.Concat(children.Select(child => Block(kind, child)))), "A block around each child, " + kind);
            AssertKept(SpPr(Xfrm + Block(kind, Rect + Block(kind, Red)) + ThinLine), "A block at the end of another, " + kind);
            AssertKept(SpPr(Xfrm + Block(kind, Block(kind, Rect) + Red) + ThinLine), "A block at the start of another, " + kind);
            AssertKept(SpPr(Xfrm + Rect + Block(kind, Block(kind, Red)) + ThinLine), "Nothing but a block in another, " + kind);
            AssertKept(SpPr(Block(kind, string.Empty) + Xfrm + Rect + Block(kind, string.Empty) + Red + ThinLine), "Blocks without content, " + kind);
        }
    }

    [TestMethod]
    public void ChildrenOfShapeProperties_InABlock_AreRegeneratedWhenEdited()
    {
        foreach (string kind in s_kinds)
        {
            string fill = SpPr(Xfrm + Rect + Block(kind, Red) + ThinLine);
            AssertEdited(fill, FillGreen, SpPr(Xfrm + Rect + Edited(kind, Green) + ThinLine), kind);
            AssertEdited(fill, static deck => deck.Format.Fill = null, SpPr(Xfrm + Rect + ThinLine), kind + ", removed");
            AssertEdited(fill, WidenLine, SpPr(Xfrm + Rect + Block(kind, Red) + WideLine), kind + ", an edit behind the block", blockIsKept: true);

            string line = SpPr(Xfrm + Rect + Block(kind, ThinLine) + Effects);
            AssertEdited(line, FillGreen, SpPr(Xfrm + Rect + Green + Block(kind, ThinLine) + Effects), kind + ", a new child in front of the block", blockIsKept: true);
            AssertEdited(line, WidenLine, SpPr(Xfrm + Rect + Edited(kind, WideLine) + Effects), kind + ", line");

            AssertEdited(SpPr(Xfrm + Rect + Red + Block(kind, ThinLine + Effects)), WidenLine, SpPr(Xfrm + Rect + Red + Edited(kind, WideLine + Effects)), kind + ", one of two children");
        }
    }

    [TestMethod]
    public void ChildrenOfGroupProperties_InABlock_AreWrittenOnceAndInPlace()
    {
        string[] children = [GroupXfrm, Red, Effects, Scene, Extensions];
        foreach (string kind in s_kinds)
        {
            for (int first = 0; first < children.Length; first++)
            {
                for (int count = 1; first + count <= children.Length; count++)
                {
                    AssertKept(
                        GrpSpPr(string.Concat(children[..first]) + Block(kind, string.Concat(children[first..(first + count)])) + string.Concat(children[(first + count)..])),
                        kind + " around " + count + " from " + first);
                }
            }

            string part = GrpSpPr(GroupXfrm + Block(kind, Red) + Effects);
            AssertEdited(part, static deck => deck.GroupFormat.Fill = GreenFill(), GrpSpPr(GroupXfrm + Edited(kind, Green) + Effects), kind);
            AssertEdited(part, static deck => deck.GroupFormat.Fill = null, GrpSpPr(GroupXfrm + Effects), kind + ", removed");

            string properties = "<p:grpSpPr>" + GroupXfrm + Red + "</p:grpSpPr>";
            const string Child = "<p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"S\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>";
            AssertKept(Shapes("<p:grpSp>" + GroupNames + Block(kind, properties) + "</p:grpSp>"), "Around p:grpSpPr, " + kind);
            AssertKept(Shapes("<p:grpSp>" + Block(kind, GroupNames) + properties + Block(kind, Child) + "</p:grpSp>"), "Around p:nvGrpSpPr and a shape, " + kind);
            AssertKept(Shapes("<p:grpSp>" + Block(kind, GroupNames + properties + Child) + "</p:grpSp>"), "Around all children, " + kind);
            AssertKept(Page("<p:spTree>" + TreeHeader.Replace("<p:grpSpPr/>", Block(kind, "<p:grpSpPr/>"), StringComparison.Ordinal) + Child + "</p:spTree>"), "Around p:grpSpPr of the tree, " + kind);
            AssertEdited(
                Shapes("<p:grpSp>" + GroupNames + Block(kind, properties) + Child + "</p:grpSp>"),
                static deck => deck.GroupFormat.Fill = GreenFill(),
                Shapes("<p:grpSp>" + GroupNames + Edited(kind, "<p:grpSpPr>" + GroupXfrm + Green + "</p:grpSpPr>") + Child + "</p:grpSp>"),
                "Edited, around p:grpSpPr, " + kind);
        }
    }

    [TestMethod]
    public void BlocksAndIgnorableElements_OfPropertyElements_StayInTheirParentAndOrder()
    {
        // The children of DrawingML in the order of the schema, and what markup compatibility leaves out where the file has it.
        string[] outsideShape = ["nvSpPr", "spPr"];
        string[] outsideGroup = ["nvGrpSpPr", "grpSpPr"];
        string[] inShape = ["note", "xfrm", "prstGeom", "AlternateContent", "note", "ln", "note"];
        string[] inGroup = ["note", "xfrm", "AlternateContent", "note", "effectLst", "note"];
        foreach (string kind in s_kinds)
        {
            string part = Shapes(
                "<p:sp>" + ShapeNames + "<p:spPr><x:note n=\"0\"/>" + Xfrm + Rect + Block(kind, Red) + "<x:note n=\"1\"/>" + ThinLine + "<x:note n=\"2\"/></p:spPr></p:sp>"
                + "<p:grpSp>" + GroupNames.Replace("id=\"2\"", "id=\"3\"", StringComparison.Ordinal) + "<p:grpSpPr><x:note n=\"0\"/>" + GroupXfrm + Block(kind, Red) + "<x:note n=\"1\"/>" + Effects + "<x:note n=\"2\"/></p:grpSpPr></p:grpSp>",
                " mc:Ignorable=\"x\"");
            XElement tree = XDocument.Parse(Write(part, Read, out _)).Descendants(XName.Get("spTree", P)).Single();

            XElement shape = tree.Element(XName.Get("sp", P))!;
            CollectionAssert.AreEqual(outsideShape, ChildNames(shape), kind);
            CollectionAssert.AreEqual(inShape, ChildNames(shape.Element(XName.Get("spPr", P))!), kind);
            XElement group = tree.Element(XName.Get("grpSp", P))!;
            CollectionAssert.AreEqual(outsideGroup, ChildNames(group), kind);
            CollectionAssert.AreEqual(inGroup, ChildNames(group.Element(XName.Get("grpSpPr", P))!), kind);

            AssertKept(part, kind);
        }
    }
}

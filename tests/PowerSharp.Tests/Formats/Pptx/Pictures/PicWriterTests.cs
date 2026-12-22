// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Pictures;

/// <summary>
/// Tests of the writer of <c>p:pic</c> (T14.01.04, SR-IMG-001 to SR-IMG-008, FR-IMG-020, FR-IMG-022, FR-IMG-023): the written XML of pictures made through the API against markup written out here from
/// ECMA-376 Part 1 and spec 14 section 5.1, a read-write-read identity check on the documents of the reader tests (T14.01.03), and pictures with media kept intact. The expected markup is not produced by the
/// writer under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-IMG-001")]
[Requirement("SR-IMG-002")]
[Requirement("SR-IMG-003")]
[Requirement("SR-IMG-004")]
[Requirement("SR-IMG-005")]
[Requirement("SR-IMG-006")]
[Requirement("SR-IMG-007")]
[Requirement("SR-IMG-008")]
[Requirement("FR-IMG-020")]
[Requirement("FR-IMG-022")]
[Requirement("FR-IMG-023")]
public sealed class PicWriterTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";
    private const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
    private const string ImagePart = "/ppt/media/image1.png";
    private const string UnknownA = "{11111111-2222-3333-4444-555555555555}";
    private const string UnknownB = "{AAAAAAAA-2222-3333-4444-555555555555}";
    private const string MediaUri = "{DAA4B4D4-6D71-4841-9C94-3DE7FCFB9230}";

    private const string Namespaces = " xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:p14=\"" + P14 + "\" xmlns:a14=\"" + A14 + "\"";

    private const string Header =
        "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
        + "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>";

    private static readonly Guid s_seed = new("7a1c4e92-5b3d-4f08-9c6a-2d8e1f0b3a47");

    // ---- harness ----

    private sealed class Reading
    {
        public required ShapeTree Tree { get; init; }

        public required NonVisualPropertiesReader NonVisual { get; init; }

        public required PicReader Pictures { get; init; }

        public required ShapeTransformTable Transforms { get; init; }

        public required Presentation Presentation { get; init; }

        public required BlobId ImageId { get; init; }

        public required RelationshipCollection Relationships { get; init; }

        public required string[] Codes { get; init; }

        public PictureFrame Frame(int index)
        {
            return (PictureFrame)Tree.Shapes[index];
        }

        public ShapeReadState State => new() { NonVisual = NonVisual, Transforms = Transforms };

        public RelationshipBlipWriteHost WriteHost => new(Relationships, image => image.Id == ImageId ? PartName.Parse(ImagePart) : null);
    }

    // A PNG header: signature, IHDR (8-bit RGBA) and IEND. The sniffer does not check CRCs.
    private static byte[] Png(int width, int height)
    {
        var bytes = new List<byte>([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        byte[] ihdr = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr, (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(4), (uint)height);
        ihdr[8] = 8;
        ihdr[9] = 6;
        AddChunk(bytes, "IHDR", ihdr);
        AddChunk(bytes, "IEND", []);
        return [.. bytes];
    }

    private static void AddChunk(List<byte> bytes, string type, byte[] body)
    {
        byte[] length = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(length, (uint)body.Length);
        bytes.AddRange(length);
        bytes.AddRange(Encoding.ASCII.GetBytes(type));
        bytes.AddRange(body);
        bytes.AddRange(new byte[4]);
    }

    private static OperationScope NewScope(CollectingDiagnosticsSink? sink = null)
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink()));
    }

    // Reads a tree made of the header and the content. The relationships of the part are rId2 (the image), rId9 (a relationship whose target is missing); the write uses the same collection.
    private static Reading Read(string content, bool transformReader = false, RelationshipCollection? relationships = null, Presentation? presentation = null, BlobId? imageId = null)
    {
        string xml = "<p:sld" + Namespaces + "><p:cSld><p:spTree>" + Header + content + "</p:spTree></p:cSld></p:sld>";
        presentation ??= Presentation.Create(new CreateOptions { IdSeed = s_seed });
        BlobId image = imageId ?? presentation.Blobs.Add(Png(200, 100));
        if (relationships is null)
        {
            relationships = new RelationshipCollection(PartName.Parse(SlidePart));
            _ = relationships.Add(ImageType, "../media/image1.png", TargetMode.Internal, "rId2");
            _ = relationships.Add(ImageType, "../media/missing.png", TargetMode.Internal, "rId9");
        }

        var host = new RelationshipBlipHost(
            relationships,
            part => string.Equals(part.Value, ImagePart, StringComparison.Ordinal) ? new ImageReference(image, "image/png", ImagePart) : null);

        var sink = new CollectingDiagnosticsSink();
        OperationScope scope = NewScope(sink);
        var context = new PptxReadContext(scope);
        var tree = new ShapeTree();
        tree.AttachTo(presentation);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, tree, scope);
        while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "spTree"))
        {
        }

        var nonVisual = new NonVisualPropertiesReader();
        var pictures = new PicReader(nonVisual, host);
        var transforms = new ShapeTransformTable();
        var seams = new ShapeTreeSeams();
        nonVisual.Register(seams);
        pictures.Register(seams);
        if (transformReader)
        {
            _ = seams.RegisterChild(ShapeElementKind.Pic, "spPr", TransformOnlyReader(transforms));
        }

        _ = new ShapeTreeReader(context, reader, recorder, preserver: null, seams).Read(tree);
        while (reader.Read())
        {
        }

        recorder.Complete();
        return new Reading
        {
            Tree = tree,
            NonVisual = nonVisual,
            Pictures = pictures,
            Transforms = transforms,
            Presentation = presentation,
            ImageId = image,
            Relationships = relationships,
            Codes = [.. sink.Diagnostics.Select(static d => d.Code.Value)],
        };
    }

    // A reader of the p:spPr of a picture for these tests: it reads the transform into the table and drops the rest of the element.
    private static ShapeChildReader TransformOnlyReader(ShapeTransformTable table)
    {
        return (services, reader, shape) =>
        {
            if (reader.IsEmptyElement)
            {
                return true;
            }

            int depth = reader.Depth;
            _ = reader.Read();
            while (!(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
            {
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "xfrm" && reader.NamespaceURI == A)
                {
                    table.SetRead(shape, TransformReader.ReadTransform(services.Context, reader, services.Recorder));
                    _ = reader.Read();
                }
                else if (reader.NodeType == XmlNodeType.Element)
                {
                    reader.Skip();
                }
                else
                {
                    _ = reader.Read();
                }
            }

            return true;
        };
    }

    private static PicWriter NewWriter(Reading reading, Func<Shape, ShapeFrame?>? inheritedFrame = null)
    {
        return new PicWriter(reading.WriteHost, reading.Pictures, inheritedFrame);
    }

    private static ShapeTreeWriter NewTreeWriter(PicWriter pictures, ShapeReadState state, Action<ShapeTreeWriteSeams>? configure = null)
    {
        var seams = new ShapeTreeWriteSeams();
        configure?.Invoke(seams);
        pictures.Register(seams);
        return new ShapeTreeWriter(seams, state);
    }

    private static XElement Write(Reading reading, Func<Shape, ShapeFrame?>? inheritedFrame = null, Action<ShapeTreeWriteSeams>? configure = null)
    {
        return Write(reading.Tree, NewTreeWriter(NewWriter(reading, inheritedFrame), reading.State, configure));
    }

    private static XElement Write(ShapeTree tree, ShapeTreeWriter shapeTreeWriter, PicWriter? pictures = null)
    {
        return XElement.Parse(WriteText(tree, shapeTreeWriter, pictures)).Descendants(XName.Get("spTree", P)).Single();
    }

    private static string WriteText(ShapeTree tree, ShapeTreeWriter shapeTreeWriter, PicWriter? pictures = null)
    {
        OperationScope scope = NewScope();
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart))
        {
            PagePartLayout layout = PagePartLayout.Empty;
            var emitter = new PreservedXmlEmitter(scope, layout.MceContext, SlidePart);
            AlternateContentSave save = layout.AlternateContent.PrepareSave(CommonSlideDataMapper.DefaultCanonical, scope, SlidePart);
            var session = new PageWriteSession(writer, emitter, save, ExtensionListHandler.Default, layout, shapeTreeWriter);
            shapeTreeWriter.Plan(session, tree);
            var namespaces = new NamespaceOrder("p", P);
            _ = namespaces.UseKnown("a");
            _ = namespaces.UseKnown("r");
            shapeTreeWriter.RegisterNamespaces(namespaces, tree);
            pictures?.RegisterNamespaces(namespaces, tree);
            emitter.StartRoot(writer, "sld", namespaces);
            writer.StartElement("p", "cSld");
            session.WriteShapeTree(tree);
            writer.EndElement();
            writer.EndElement();
            writer.Complete();
        }

        stream.Position = 0;
        using var text = new StreamReader(stream, Encoding.UTF8);
        return text.ReadToEnd();
    }

    // The shape elements of a written tree, without its root properties.
    private static XElement[] Shapes(XElement tree)
    {
        return [.. tree.Elements().Skip(2)];
    }

    private static XElement Element(string xml)
    {
        return XElement.Parse("<root" + Namespaces + ">" + xml + "</root>").Elements().Single();
    }

    // Compares markup with namespace declarations left out and attributes in name order: neither carries meaning in XML.
    private static void AssertXml(XElement expected, XElement actual, string message)
    {
        XElement left = Normalize(expected);
        XElement right = Normalize(actual);
        Assert.IsTrue(XNode.DeepEquals(left, right), message + ": expected\n" + left + "\nbut was\n" + right);
    }

    private static XElement Normalize(XElement element)
    {
        var copy = new XElement(element.Name, element.Attributes()
            .Where(static attribute => !attribute.IsNamespaceDeclaration)
            .OrderBy(static attribute => attribute.Name.NamespaceName, StringComparer.Ordinal)
            .ThenBy(static attribute => attribute.Name.LocalName, StringComparer.Ordinal)
            .Select(static attribute => new XAttribute(attribute.Name, attribute.Value)));
        foreach (XNode node in element.Nodes())
        {
            copy.Add(node is XElement child ? Normalize(child) : node);
        }

        return copy;
    }

    private static void AssertSequence(IEnumerable<string> actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    private static string[] LocalNames(XElement element)
    {
        return [.. element.Elements().Select(static child => child.Name.LocalName)];
    }

    // ---- markup helpers ----

    private static string Fill(string content = "<a:blip r:embed=\"rId2\"/><a:stretch><a:fillRect/></a:stretch>", string attributes = "")
    {
        return "<p:blipFill" + attributes + ">" + content + "</p:blipFill>";
    }

    private static string NvPicPr(string cNvPr = "<p:cNvPr id=\"4\" name=\"Picture 3\"/>", string cNvPicPr = "<p:cNvPicPr/>", string nvPr = "<p:nvPr/>")
    {
        return "<p:nvPicPr>" + cNvPr + cNvPicPr + nvPr + "</p:nvPicPr>";
    }

    private static string Pic(string? nonVisual = null, string? fill = null, string spPr = "<p:spPr/>", string extra = "", string attributes = "")
    {
        return "<p:pic" + attributes + ">" + (nonVisual ?? NvPicPr()) + (fill ?? Fill()) + spPr + extra + "</p:pic>";
    }

    private static string Ext(string uri, string content = "<x:k xmlns:x=\"urn:x\"/>", string prefix = "a")
    {
        return "<" + prefix + ":ext uri=\"" + uri + "\">" + content + "</" + prefix + ":ext>";
    }

    private static Point2D Point(long x, long y)
    {
        return new Point2D(new Length(x), new Length(y));
    }

    private static Size2D Emu(long width, long height)
    {
        return new Size2D(new Length(width), new Length(height));
    }

    private static ShapeFrame Frame(long x, long y, long width, long height)
    {
        return new ShapeFrame(new Length(x), new Length(y), new Length(width), new Length(height), Angle.Zero, false, false);
    }

    // The values of a picture that a second read must find again.
    private static string Describe(Reading reading)
    {
        var builder = new StringBuilder();
        foreach (Shape shape in reading.Tree.Descendants())
        {
            _ = builder.Append(CultureInfo.InvariantCulture, $"{shape.GetType().Name}|{shape.Id}|{shape.Name}|{shape.AltText}|{shape.Locks}|{shape.IsPhoto}|{shape.Placeholder?.TypeToken}");
            if (shape is PictureFrame frame)
            {
                reading.Pictures.TryGetPreservation(frame, out PicPreservation? kept);
                _ = builder.Append(CultureInfo.InvariantCulture, $"|{frame.PreferRelativeResize}|{frame.Image?.Id.GetHashCode()}|{frame.Fill.SourceRect}|{frame.Fill.Mode}|{frame.Fill.Dpi}|{frame.Fill.RotateWithShape}")
                    .Append(CultureInfo.InvariantCulture, $"|{kept?.Media}|{kept?.IsBlipFillMissing}|{frame.PreservedOrNull?.Count ?? 0}");
            }

            _ = builder.Append('\n');
        }

        return builder.ToString();
    }

    // ---- read, write, read ----

    private const string Locks =
        "<a:picLocks noGrp=\"1\" noSelect=\"1\" noRot=\"1\" noChangeAspect=\"1\" noMove=\"1\" noResize=\"1\" noEditPoints=\"1\" noAdjustHandles=\"1\" noChangeArrowheads=\"1\" noChangeShapeType=\"1\" noCrop=\"1\"/>";

    public static IEnumerable<object[]> Fixtures()
    {
        // name, markup, whether the document also holds only what a transform-only reader of p:spPr keeps
        yield return ["plain", Pic(), true];
        yield return [
            "all children",
            Pic(
                NvPicPr("<p:cNvPr id=\"4\" name=\"Picture 3\" descr=\"A cat\"/>"),
                Fill("<a:blip r:embed=\"rId2\"/><a:srcRect l=\"10000\" t=\"20000\"/><a:stretch><a:fillRect/></a:stretch>"),
                "<p:spPr><a:xfrm><a:off x=\"100\" y=\"200\"/><a:ext cx=\"3810000\" cy=\"1905000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr>"),
            false,
        ];
        yield return ["transform only", Pic(spPr: "<p:spPr><a:xfrm rot=\"5400000\"><a:off x=\"100\" y=\"200\"/><a:ext cx=\"3810000\" cy=\"1905000\"/></a:xfrm></p:spPr>"), true];
        yield return ["every lock", Pic(NvPicPr(cNvPicPr: "<p:cNvPicPr>" + Locks + "</p:cNvPicPr>")), true];
        yield return ["one lock", Pic(NvPicPr(cNvPicPr: "<p:cNvPicPr><a:picLocks noChangeAspect=\"1\"/></p:cNvPicPr>")), true];
        yield return ["lock declared false", Pic(NvPicPr(cNvPicPr: "<p:cNvPicPr><a:picLocks noMove=\"0\" noCrop=\"1\"/></p:cNvPicPr>")), true];
        yield return ["empty lock element", Pic(NvPicPr(cNvPicPr: "<p:cNvPicPr><a:picLocks/></p:cNvPicPr>")), true];
        yield return ["relative resize declared true", Pic(NvPicPr(cNvPicPr: "<p:cNvPicPr preferRelativeResize=\"1\"/>")), true];
        yield return ["relative resize false", Pic(NvPicPr(cNvPicPr: "<p:cNvPicPr preferRelativeResize=\"0\"><a:picLocks noMove=\"1\"/></p:cNvPicPr>")), true];
        yield return ["is photo", Pic(NvPicPr(nvPr: "<p:nvPr isPhoto=\"1\"/>")), true];
        yield return ["placeholder", Pic(NvPicPr(nvPr: "<p:nvPr><p:ph type=\"pic\" idx=\"13\"/></p:nvPr>")), true];
        yield return ["unknown child and attribute", Pic(extra: "<f:later xmlns:f=\"urn:f\"/>", attributes: " f:note=\"1\" xmlns:f=\"urn:f\""), true];
        yield return ["repeated blipFill", Pic(extra: "<p:blipFill><a:blip r:embed=\"rId9\"/><a:stretch/></p:blipFill>"), true];
        yield return ["style kept", Pic(extra: "<p:style><a:lnRef idx=\"0\"/></p:style>"), true];
        yield return ["blip attributes", Pic(fill: Fill("<a:blip r:embed=\"rId2\" cstate=\"print\"/><a:srcRect r=\"5000\"/><a:stretch><a:fillRect l=\"1000\"/></a:stretch>", " dpi=\"72\" rotWithShape=\"1\"")), true];
        yield return ["blip without a target", Pic(fill: Fill("<a:blip r:embed=\"rId9\"/><a:stretch><a:fillRect/></a:stretch>")), true];
        yield return ["empty blip fill", Pic(fill: "<p:blipFill/>"), true];
        yield return [
            "extension lists",
            Pic(
                NvPicPr(
                    "<p:cNvPr id=\"4\" name=\"Picture 3\"><a:extLst>" + Ext(UnknownA) + Ext(UnknownB) + "</a:extLst></p:cNvPr>",
                    "<p:cNvPicPr><a:picLocks noMove=\"1\"><a:extLst>" + Ext(UnknownB) + "</a:extLst></a:picLocks><a:extLst>" + Ext(UnknownA) + "</a:extLst></p:cNvPicPr>",
                    "<p:nvPr><p:extLst>" + Ext(UnknownA, prefix: "p") + "</p:extLst></p:nvPr>"),
                extra: "<p:extLst>" + Ext(UnknownB, prefix: "p") + Ext(UnknownA, prefix: "p") + "</p:extLst>"),
            true,
        ];
        yield return ["legacy video", Pic(NvPicPr(nvPr: "<p:nvPr><a:videoFile r:link=\"rId5\"/></p:nvPr>")), true];
        yield return ["legacy audio", Pic(NvPicPr(nvPr: "<p:nvPr><a:wavAudioFile r:embed=\"rId6\" name=\"ding.wav\"/></p:nvPr>")), true];
        yield return [
            "media extension",
            Pic(NvPicPr(nvPr: "<p:nvPr><a:videoFile r:link=\"rId5\"/><p:extLst>" + Ext(MediaUri, "<p14:media r:embed=\"rId7\"/>", "p") + "</p:extLst></p:nvPr>")),
            true,
        ];
        yield return ["media extension alone", Pic(NvPicPr(nvPr: "<p:nvPr><p:extLst>" + Ext(MediaUri, "<p14:media r:embed=\"rId7\"/>", "p") + "</p:extLst></p:nvPr>")), true];
    }

    [TestMethod]
    [DynamicData(nameof(Fixtures))]
    public void RoundTrip_WritesTheDocumentBackAndReadsTheSameModel(string name, string pic, bool transformReaderToo)
    {
        AssertRoundTrip(name, pic, transformReader: false);
        if (transformReaderToo)
        {
            AssertRoundTrip(name + " (transform reader)", pic, transformReader: true);
        }
    }

    private static void AssertRoundTrip(string name, string pic, bool transformReader)
    {
        Reading first = Read(pic, transformReader);
        XElement written = Write(first);

        XElement[] shapes = Shapes(written);
        Assert.AreEqual(1, shapes.Length, name);
        AssertXml(Element(pic), shapes[0], name + ": the written picture");

        // The second read, with the relationships of the first write and the same image.
        string content = string.Concat(shapes.Select(static node => node.ToString(System.Xml.Linq.SaveOptions.DisableFormatting)));
        Reading second = Read(content, transformReader, first.Relationships, first.Presentation, first.ImageId);
        Assert.AreEqual(Describe(first), Describe(second), name + ": the model of the second read");
        CollectionAssert.AreEqual(first.Codes.Where(static code => code != "PS1423").ToArray(), second.Codes, name + ": the diagnostics of the second read");
    }

    // ---- SR-IMG-001: schema order ----

    [TestMethod]
    public void Write_ChildrenReadInAnyOrderAreWrittenInSchemaOrder()
    {
        const string Late = "<p:pic><p:style><a:lnRef idx=\"0\"/></p:style><p:spPr/><p:blipFill><a:blip r:embed=\"rId2\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>"
            + "<p:nvPicPr><p:cNvPr id=\"7\" name=\"Late\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:extLst><p:ext uri=\"" + UnknownA + "\"><x:k xmlns:x=\"urn:x\"/></p:ext></p:extLst></p:pic>";
        Reading reading = Read(Late);

        XElement written = Shapes(Write(reading)).Single();

        AssertSequence(LocalNames(written), "nvPicPr", "blipFill", "spPr", "style", "extLst");
        Assert.AreEqual("Late", (string?)written.Descendants(XName.Get("cNvPr", P)).Single().Attribute("name"));
    }

    [TestMethod]
    public void Write_AMissingSpPrIsAddedAndAMissingBlipFillIsWrittenEmpty()
    {
        Reading reading = Read("<p:pic>" + NvPicPr() + "</p:pic>");
        Assert.IsTrue(reading.Pictures.TryGetPreservation(reading.Frame(0), out PicPreservation? kept));
        Assert.IsTrue(kept.IsBlipFillMissing);
        AssertSequence(reading.Codes, "PS1423");

        XElement written = Shapes(Write(reading)).Single();

        // SR-IMG-002: <p:blipFill/> keeps the output schema-valid.
        AssertXml(Element("<p:pic>" + NvPicPr() + "<p:blipFill/><p:spPr/></p:pic>"), written, "The repaired picture");
        Reading again = Read("<p:pic>" + NvPicPr() + "<p:blipFill/><p:spPr/></p:pic>");
        Assert.AreEqual(0, again.Codes.Length, "The repaired picture reads without PS1423.");
    }

    [TestMethod]
    public void Write_ThePayloadsOfThePicStayAtTheirAnchors()
    {
        Reading reading = Read(Pic(extra: "<f:late xmlns:f=\"urn:f\"/>").Replace("</p:nvPicPr>", "</p:nvPicPr><f:early xmlns:f=\"urn:f\"/>", StringComparison.Ordinal));

        XElement written = Shapes(Write(reading)).Single();

        AssertSequence(LocalNames(written), "nvPicPr", "early", "blipFill", "spPr", "late");
    }

    // ---- SR-IMG-007, FR-IMG-009: a new picture ----

    private static (Presentation Presentation, ShapeTree Tree, ImageReference Image, RelationshipCollection Relationships) NewPictureTree()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        BlobId id = presentation.Blobs.Add(Png(200, 100));
        var tree = new ShapeTree();
        tree.AttachTo(presentation);
        return (presentation, tree, new ImageReference(id, "image/png", ImagePart), new RelationshipCollection(PartName.Parse(SlidePart)));
    }

    private static PicWriter NewPictureWriter(ImageReference image, RelationshipCollection relationships, Func<Shape, ShapeFrame?>? inheritedFrame = null)
    {
        return new PicWriter(new RelationshipBlipWriteHost(relationships, candidate => candidate.Id == image.Id ? PartName.Parse(ImagePart) : null), null, inheritedFrame);
    }

    [TestMethod]
    public void Write_ANewPicture_StretchesItsImageAndHasRectGeometry()
    {
        (_, ShapeTree tree, ImageReference image, RelationshipCollection relationships) = NewPictureTree();
        var frame = PictureFrame.CreateNew(new Blip(image));
        tree.Shapes.Add(frame);
        frame.ApplyDefaultName();
        frame.CreationId = null;
        var transforms = new ShapeTransformTable();
        transforms.Set(frame, new DeclaredTransform(Point(914_400, 457_200), Emu(1_905_000, 952_500), null, null, null));
        PicWriter pictures = NewPictureWriter(image, relationships);

        XElement written = Write(tree, NewTreeWriter(pictures, new ShapeReadState { Transforms = transforms }), pictures);

        // ECMA-376 19.3.1.37 and what PowerPoint writes for an inserted picture: SR-IMG-007 and FR-IMG-009.
        AssertXml(
            Element(
                "<p:pic><p:nvPicPr><p:cNvPr id=\"2\" name=\"Picture 1\"/><p:cNvPicPr><a:picLocks noChangeAspect=\"1\"/></p:cNvPicPr><p:nvPr/></p:nvPicPr>"
                + "<p:blipFill><a:blip r:embed=\"rId1\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>"
                + "<p:spPr><a:xfrm><a:off x=\"914400\" y=\"457200\"/><a:ext cx=\"1905000\" cy=\"952500\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>"),
            Shapes(written).Single(),
            "A new picture");
        Relationship relationship = relationships.GetByType(ImageType).Single();
        Assert.AreEqual("rId1", relationship.Id);
        Assert.AreEqual(PartName.Parse(ImagePart), relationship.ResolvedTarget);
    }

    [TestMethod]
    public void Write_TwoPicturesOfOneImageShareTheirRelationship()
    {
        (_, ShapeTree tree, ImageReference image, RelationshipCollection relationships) = NewPictureTree();
        tree.Shapes.Add(PictureFrame.CreateNew(new Blip(image)));
        tree.Shapes.Add(PictureFrame.CreateNew(new Blip(image)));
        PicWriter pictures = NewPictureWriter(image, relationships);

        XElement[] written = Shapes(Write(tree, NewTreeWriter(pictures, ShapeReadState.Empty), pictures));

        Assert.AreEqual(2, written.Length);
        Assert.AreEqual("rId1", (string?)written[0].Descendants(XName.Get("blip", A)).Single().Attribute(XName.Get("embed", R)));
        Assert.AreEqual("rId1", (string?)written[1].Descendants(XName.Get("blip", A)).Single().Attribute(XName.Get("embed", R)));
        Assert.AreEqual(1, relationships.GetByType(ImageType).Count());
    }

    [TestMethod]
    public void Write_ANewPictureWithoutAnImage_HasNoBlip()
    {
        (_, ShapeTree tree, ImageReference image, RelationshipCollection relationships) = NewPictureTree();
        tree.Shapes.Add(PictureFrame.CreateNew(new Blip()));
        PicWriter pictures = NewPictureWriter(image, relationships);

        XElement written = Shapes(Write(tree, NewTreeWriter(pictures, ShapeReadState.Empty), pictures)).Single();

        Assert.AreEqual(0, written.Descendants(XName.Get("blip", A)).Count());
        AssertXml(Element("<p:blipFill><a:stretch><a:fillRect/></a:stretch></p:blipFill>"), written.Element(XName.Get("blipFill", P))!, "The fill of a picture without an image");
    }

    // ---- SR-IMG-003, SR-IMG-004, FR-IMG-020: locks and relative resize ----

    [TestMethod]
    public void Write_ALockedPicture_WritesOnlyItsTrueLocksInSchemaOrder()
    {
        (_, ShapeTree tree, ImageReference image, RelationshipCollection relationships) = NewPictureTree();
        var frame = PictureFrame.CreateNew(new Blip(image));
        tree.Shapes.Add(frame);
        frame.Locks = new PictureLocks(NoCrop: true, NoMove: true, NoGrouping: true, NoChangeAspect: true, NoChangeShapeType: true);
        frame.PreferRelativeResize = false;
        PicWriter pictures = NewPictureWriter(image, relationships);

        XElement written = Shapes(Write(tree, NewTreeWriter(pictures, ShapeReadState.Empty), pictures)).Single();

        // CT_PictureLocking declares noGrp, noSelect, noRot, noChangeAspect, noMove, noResize, noEditPoints, noAdjustHandles, noChangeArrowheads, noChangeShapeType, noCrop in this order.
        AssertXml(
            Element("<p:cNvPicPr preferRelativeResize=\"0\"><a:picLocks noGrp=\"1\" noChangeAspect=\"1\" noMove=\"1\" noChangeShapeType=\"1\" noCrop=\"1\"/></p:cNvPicPr>"),
            written.Element(XName.Get("nvPicPr", P))!.Element(XName.Get("cNvPicPr", P))!,
            "SR-IMG-003 and SR-IMG-004");
        XElement picLocks = written.Descendants(XName.Get("picLocks", A)).Single();
        AssertSequence(picLocks.Attributes().Select(static attribute => attribute.Name.LocalName).ToArray(), "noGrp", "noChangeAspect", "noMove", "noChangeShapeType", "noCrop");
    }

    [TestMethod]
    public void Write_APictureWithoutLocksOrRelativeResize_HasAnEmptyCNvPicPr()
    {
        (_, ShapeTree tree, ImageReference image, RelationshipCollection relationships) = NewPictureTree();
        var frame = PictureFrame.CreateNew(new Blip(image));
        tree.Shapes.Add(frame);
        frame.Locks = new PictureLocks();
        PicWriter pictures = NewPictureWriter(image, relationships);

        XElement written = Shapes(Write(tree, NewTreeWriter(pictures, ShapeReadState.Empty), pictures)).Single();

        // The default of preferRelativeResize is true, so the attribute is left out, and no lock is true, so is the element (SR-IMG-003, SR-IMG-004).
        AssertXml(Element("<p:cNvPicPr/>"), written.Element(XName.Get("nvPicPr", P))!.Element(XName.Get("cNvPicPr", P))!, "No attributes and no lock");
    }

    [TestMethod]
    public void Write_ALoadedLockElementAndRelativeResizeSurviveAChange()
    {
        Reading reading = Read(Pic(NvPicPr(cNvPicPr: "<p:cNvPicPr preferRelativeResize=\"1\"><a:picLocks noMove=\"1\"/></p:cNvPicPr>")));
        PictureFrame frame = reading.Frame(0);
        frame.Locks = new PictureLocks(NoResize: true);

        XElement written = Shapes(Write(reading)).Single();

        // The explicit true was on load, so it stays; noMove is not set any more but was declared, so it is written as false and the element stays.
        AssertXml(
            Element("<p:cNvPicPr preferRelativeResize=\"1\"><a:picLocks noMove=\"0\" noResize=\"1\"/></p:cNvPicPr>"),
            written.Element(XName.Get("nvPicPr", P))!.Element(XName.Get("cNvPicPr", P))!,
            "FR-IMG-020");
    }

    [TestMethod]
    public void Write_ClearingTheLocksOfALoadedPictureKeepsTheEmptyElement()
    {
        Reading reading = Read(Pic(NvPicPr(cNvPicPr: "<p:cNvPicPr><a:picLocks/></p:cNvPicPr>")));
        reading.Frame(0).Locks = new PictureLocks();

        XElement written = Shapes(Write(reading)).Single();

        AssertXml(Element("<p:cNvPicPr><a:picLocks/></p:cNvPicPr>"), written.Descendants(XName.Get("cNvPicPr", P)).Single(), "SR-IMG-004: the element was present on load");
    }

    [TestMethod]
    public void Write_IsPhotoIsWrittenWhenTrue()
    {
        Reading reading = Read(Pic());
        reading.Frame(0).IsPhoto = true;

        XElement written = Shapes(Write(reading)).Single();

        AssertXml(Element("<p:nvPr isPhoto=\"1\"/>"), written.Descendants(XName.Get("nvPr", P)).Single(), "SR-IMG-005");
    }

    // ---- SR-IMG-008: placeholder pictures ----

    private const string PlaceholderPicture = "<p:pic><p:nvPicPr><p:cNvPr id=\"5\" name=\"Content Placeholder 4\"/><p:cNvPicPr><a:picLocks noGrp=\"1\"/></p:cNvPicPr><p:nvPr><p:ph idx=\"1\"/></p:nvPr></p:nvPicPr>"
        + "<p:blipFill><a:blip r:embed=\"rId2\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill><p:spPr/></p:pic>";

    [TestMethod]
    public void Write_APlaceholderPictureAtTheInheritedBounds_HasNoXfrm()
    {
        Reading reading = Read(PlaceholderPicture, transformReader: true);
        PictureFrame frame = reading.Frame(0);
        reading.Transforms.Set(frame, new DeclaredTransform(Point(838_200, 365_125), Emu(10_515_600, 4_351_338), null, null, null));

        XElement written = Shapes(Write(reading, _ => Frame(838_200, 365_125, 10_515_600, 4_351_338))).Single();

        AssertXml(Element(PlaceholderPicture), written, "A placeholder picture at the inherited bounds has an empty spPr");
    }

    [TestMethod]
    public void Write_APlaceholderPictureAtOtherBounds_HasAnXfrm()
    {
        Reading reading = Read(PlaceholderPicture, transformReader: true);
        reading.Transforms.Set(reading.Frame(0), new DeclaredTransform(Point(838_200, 365_125), Emu(5_000_000, 4_351_338), null, null, null));

        XElement written = Shapes(Write(reading, _ => Frame(838_200, 365_125, 10_515_600, 4_351_338))).Single();

        AssertXml(
            Element("<p:spPr><a:xfrm><a:off x=\"838200\" y=\"365125\"/><a:ext cx=\"5000000\" cy=\"4351338\"/></a:xfrm></p:spPr>"),
            written.Element(XName.Get("spPr", P))!,
            "SR-IMG-008: otherwise a:xfrm is written");
    }

    [TestMethod]
    public void Write_APlaceholderPictureWithARotationKeepsItsXfrm()
    {
        Reading reading = Read(PlaceholderPicture, transformReader: true);
        reading.Transforms.Set(reading.Frame(0), new DeclaredTransform(Point(838_200, 365_125), Emu(10_515_600, 4_351_338), Angle.FromDegrees(90), null, null));

        XElement written = Shapes(Write(reading, _ => Frame(838_200, 365_125, 10_515_600, 4_351_338))).Single();

        Assert.AreEqual(1, written.Element(XName.Get("spPr", P))!.Elements(XName.Get("xfrm", A)).Count());
        Assert.AreEqual("5400000", (string?)written.Descendants(XName.Get("xfrm", A)).Single().Attribute("rot"));
    }

    [TestMethod]
    public void Write_APlaceholderPictureWithoutAnInheritedFrame_KeepsItsXfrm()
    {
        Reading reading = Read(PlaceholderPicture, transformReader: true);
        reading.Transforms.Set(reading.Frame(0), new DeclaredTransform(Point(1, 2), Emu(3, 4), null, null, null));

        XElement written = Shapes(Write(reading)).Single();

        AssertXml(
            Element("<p:spPr><a:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></a:xfrm></p:spPr>"),
            written.Element(XName.Get("spPr", P))!,
            "The writer cannot tell the inherited bounds");
    }

    [TestMethod]
    public void Write_AnXfrmThatWasReadAtTheInheritedBoundsIsWrittenAsRead()
    {
        const string Xfrm = "<p:spPr><a:xfrm><a:off x=\"838200\" y=\"365125\"/><a:ext cx=\"10515600\" cy=\"4351338\"/></a:xfrm></p:spPr>";
        string pic = PlaceholderPicture.Replace("<p:spPr/>", Xfrm, StringComparison.Ordinal);
        Reading reading = Read(pic, transformReader: true);

        XElement written = Shapes(Write(reading, _ => Frame(838_200, 365_125, 10_515_600, 4_351_338))).Single();

        AssertXml(Element(pic), written, "An unchanged transform is not rewritten");
    }

    [TestMethod]
    public void Write_APlaceholderPictureWithAnEmptyTransform_HasNoXfrm()
    {
        Reading reading = Read(PlaceholderPicture, transformReader: true);
        reading.Transforms.Set(reading.Frame(0), new DeclaredTransform(null, null, null, null, null));

        XElement written = Shapes(Write(reading)).Single();

        AssertXml(Element(PlaceholderPicture), written, "Everything is inherited");
    }

    // ---- media pictures stay intact (FR-IMG-023) ----

    [TestMethod]
    public void Write_AMediaPictureKeepsItsMediaElementsAndPoster()
    {
        string pic = Pic(NvPicPr(nvPr: "<p:nvPr><a:videoFile r:link=\"rId5\" contentType=\"video/mp4\"/><p:extLst>" + Ext(MediaUri, "<p14:media r:embed=\"rId7\"/>", "p") + "</p:extLst></p:nvPr>"));
        Reading reading = Read(pic);
        Assert.IsTrue(reading.Pictures.TryGetPreservation(reading.Frame(0), out PicPreservation? kept));
        Assert.AreEqual(PictureMediaKind.Video, kept.Media);

        XElement written = Shapes(Write(reading)).Single();

        AssertXml(Element(pic), written, "FR-IMG-023: the media elements and the poster frame go back");
    }

    // ---- seams ----

    [TestMethod]
    public void Register_AWriterThatIsRegisteredFirstIsAskedFirst()
    {
        Reading reading = Read(Pic() + "<p:sp><p:nvSpPr><p:cNvPr id=\"9\" name=\"S\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>");
        var asked = new List<string>();

        XElement[] written = Shapes(Write(reading, configure: seams => seams.Element = (services, shape) =>
        {
            asked.Add(shape.GetType().Name);
            if (shape is PictureFrame { Name: "Taken" })
            {
                services.Writer.StartElement("p", "pic");
                services.Writer.EndElement();
                return true;
            }

            return false;
        }));

        AssertSequence(asked, "PictureFrame", "AutoShape");
        Assert.AreEqual(2, written.Length);
        Assert.AreEqual("pic", written[0].Name.LocalName);
        Assert.AreEqual("sp", written[1].Name.LocalName);
        Assert.IsTrue(written[0].Elements().Any(), "The picture was not taken by the first writer, so this one wrote it.");
    }

    [TestMethod]
    public void Register_TheFirstWriterKeepsTheShapesItWrites()
    {
        Reading reading = Read(Pic(NvPicPr("<p:cNvPr id=\"4\" name=\"Taken\"/>")));
        PicWriter pictures = NewWriter(reading);

        XElement written = Shapes(Write(reading.Tree, NewTreeWriter(pictures, reading.State, seams => seams.Element = (services, shape) =>
        {
            if (shape is PictureFrame { Name: "Taken" })
            {
                services.Writer.StartElement("p", "pic");
                services.Writer.WriteAttribute("owner", "other");
                services.Writer.EndElement();
                return true;
            }

            return false;
        }), pictures)).Single();

        Assert.AreEqual("other", (string?)written.Attribute("owner"));
        Assert.IsFalse(written.HasElements);
    }

    [TestMethod]
    public void Write_RegisteredWritersForSpPrAndStyleAreUsedInSchemaOrder()
    {
        Reading reading = Read(Pic(spPr: string.Empty));
        var calls = new List<string>();

        XElement written = Shapes(Write(reading, configure: seams => seams
            .RegisterChild(ShapeElementKind.Pic, "spPr", (services, shape) =>
            {
                calls.Add("spPr");
                services.Writer.StartElement("p", "spPr");
                services.Writer.EndElement();
                return true;
            })
            .RegisterChild(ShapeElementKind.Pic, "style", (services, shape) =>
            {
                calls.Add("style");
                services.Writer.StartElement("p", "style");
                services.Writer.EndElement();
                return true;
            }))).Single();

        AssertSequence(calls, "spPr", "style");
        AssertSequence(LocalNames(written), "nvPicPr", "blipFill", "spPr", "style");
    }

    [TestMethod]
    public void Write_TheShapePropertiesContentWriterReplacesTheFallbackGeometry()
    {
        (_, ShapeTree tree, ImageReference image, RelationshipCollection relationships) = NewPictureTree();
        tree.Shapes.Add(PictureFrame.CreateNew(new Blip(image)));
        PicWriter pictures = NewPictureWriter(image, relationships);

        XElement written = Shapes(Write(tree, NewTreeWriter(pictures, ShapeReadState.Empty, seams => seams.ShapePropertiesContent = (services, shape) =>
        {
            services.Writer.StartElement("a", "prstGeom");
            services.Writer.WriteAttribute("prst", "ellipse");
            services.Writer.EndElement();
            return true;
        }), pictures)).Single();

        AssertXml(Element("<p:spPr><a:prstGeom prst=\"ellipse\"/></p:spPr>"), written.Element(XName.Get("spPr", P))!, "The geometry comes from the content writer, once");
    }

    [TestMethod]
    public void Write_ThePresetGeometryOfTheTableIsWritten()
    {
        (_, ShapeTree tree, ImageReference image, RelationshipCollection relationships) = NewPictureTree();
        var frame = PictureFrame.CreateNew(new Blip(image));
        tree.Shapes.Add(frame);
        var geometries = new ShapeGeometryTable();
        geometries.Set(frame, PresetGeometry.Create(PresetShape.RoundRectangle));
        PicWriter pictures = NewPictureWriter(image, relationships);

        XElement written = Shapes(Write(tree, NewTreeWriter(pictures, new ShapeReadState { Geometries = geometries }), pictures)).Single();

        AssertXml(
            Element("<p:spPr><a:prstGeom prst=\"roundRect\"><a:avLst/></a:prstGeom></p:spPr>"),
            written.Element(XName.Get("spPr", P))!,
            "CropToShape replaces the geometry (FR-IMG-006)");
    }

    [TestMethod]
    public void Write_APictureOfAReadTreeWithoutGeometryKeepsItWithoutGeometry()
    {
        Reading reading = Read(Pic(), transformReader: true);

        XElement written = Shapes(Write(reading)).Single();

        Assert.AreEqual(0, written.Descendants(XName.Get("prstGeom", A)).Count(), "A picture that was read is not given geometry it did not have.");
    }

    // ---- namespaces ----

    [TestMethod]
    public void RegisterNamespaces_DeclaresTheOfficeNamespacesOfTheBlip()
    {
        (_, ShapeTree tree, ImageReference image, RelationshipCollection relationships) = NewPictureTree();
        tree.Shapes.Add(PictureFrame.CreateNew(new Blip(image, useLocalDpi: false)));
        PicWriter pictures = NewPictureWriter(image, relationships);

        string text = WriteText(tree, NewTreeWriter(pictures, ShapeReadState.Empty), pictures);

        var root = XElement.Parse(text);
        Assert.IsTrue(root.Attributes().Any(static attribute => attribute.IsNamespaceDeclaration && attribute.Value == A14), "a14 is declared on the root, not on the element.");
        Assert.AreEqual(1, Regex.Count(text, "xmlns:a14="));
    }

    // ---- guards ----

    [TestMethod]
    public void Write_ChecksItsArguments()
    {
        Reading reading = Read(Pic());
        PicWriter pictures = NewWriter(reading);

        Assert.ThrowsExactly<ArgumentNullException>(() => new PicWriter(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => pictures.Register(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => pictures.Write(null!, reading.Frame(0)));
    }
}

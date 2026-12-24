// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Drawing;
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
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.DrawingML;

/// <summary>
/// Tests of <see cref="ShapeFormatReader"/> and <see cref="ShapeFormatWriter"/> (T10.26.02, IR-FMT-003, FR-FMT-003, FR-FMT-004, SR-FMT-110, SR-FMT-111): the fill, line, effects, scene and shape 3D of <c>p:sp</c>, <c>p:cxnSp</c>,
/// <c>p:pic</c> and <c>p:grpSp</c>, read and written through the seams of chapter 09. The expected markup is written out here from ECMA-376 Part 1: <c>CT_ShapeProperties</c> (section 20.1.2.2.35) has <c>a:xfrm</c>, the geometry,
/// the fill, <c>a:ln</c>, the effects, <c>a:scene3d</c>, <c>a:sp3d</c> and <c>a:extLst</c> in this order, and <c>CT_GroupShapeProperties</c> (section 19.3.1.23) <c>a:xfrm</c>, the fill, the effects, <c>a:scene3d</c> and
/// <c>a:extLst</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-FMT-003")]
[Requirement("FR-FMT-003")]
[Requirement("SR-FMT-110")]
[Requirement("SR-FMT-111")]
public sealed class ShapeFormatMappingTests
{
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";
    private const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string ImagePart = "/ppt/media/image1.png";

    private const string Namespaces = " xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:a14=\"" + A14 + "\" xmlns:x=\"urn:test:x\"";

    private const string Header =
        "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
        + "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>";

    private const string Xfrm = "<a:xfrm><a:off x=\"100\" y=\"200\"/><a:ext cx=\"3000\" cy=\"4000\"/></a:xfrm>";
    private const string GroupXfrm = "<a:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/><a:chOff x=\"5\" y=\"6\"/><a:chExt cx=\"7\" cy=\"8\"/></a:xfrm>";
    private const string Geometry = "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>";
    private const string SolidRed = "<a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill>";
    private const string LineBlue = "<a:ln w=\"25400\" cap=\"rnd\"><a:solidFill><a:srgbClr val=\"0000FF\"/></a:solidFill><a:prstDash val=\"dash\"/><a:round/><a:tailEnd type=\"triangle\"/></a:ln>";
    private const string Shadow = "<a:effectLst><a:outerShdw blurRad=\"50800\" dist=\"38100\" dir=\"2700000\" algn=\"tl\" rotWithShape=\"0\"><a:prstClr val=\"black\"><a:alpha val=\"40000\"/></a:prstClr></a:outerShdw></a:effectLst>";
    private const string Scene = "<a:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d>";
    private const string Bevel = "<a:sp3d extrusionH=\"76200\"><a:bevelT w=\"63500\" h=\"25400\"/></a:sp3d>";

    private const string HiddenFill = "<a:ext uri=\"{909E8E84-426E-40DD-AFC4-6F175D3DCCD1}\"><a14:hiddenFill><a:solidFill><a:srgbClr val=\"FFFFFF\"/></a:solidFill></a14:hiddenFill></a:ext>";
    private const string HiddenLine = "<a:ext uri=\"{91240B29-F687-4F45-9708-019B960494DF}\"><a14:hiddenLine w=\"9525\"><a:noFill/></a14:hiddenLine></a:ext>";
    private const string Unknown = "<a:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000001}\"><x:thing v=\"1\"/></a:ext>";
    private const string Extensions = "<a:extLst>" + HiddenFill + Unknown + HiddenLine + "</a:extLst>";

    private const string Picture = "<a:blipFill dpi=\"0\" rotWithShape=\"1\"><a:blip r:embed=\"rId2\"/><a:srcRect/><a:stretch><a:fillRect/></a:stretch></a:blipFill>";

    private const string Full = Xfrm + Geometry + SolidRed + LineBlue + Shadow + Scene + Bevel + Extensions;
    private const string FullGroup = GroupXfrm + SolidRed + Shadow + Scene + "<a:extLst>" + Unknown + "</a:extLst>";

    private static readonly string[] s_owners = ["sp", "cxnSp", "pic"];

    // The content of p:spPr that is written as it was read: the model holds it and, beside the model, what the file had.
    private static readonly string[] s_roundTrips =
    [
        string.Empty,
        Xfrm,
        Xfrm + Geometry,
        Full,
        Geometry + "<a:noFill/><a:ln><a:noFill/></a:ln><a:effectLst/>",
        Geometry + "<a:grpFill/><a:ln/>",
        Xfrm + Geometry + "<a:gradFill flip=\"none\" rotWithShape=\"1\"><a:gsLst><a:gs pos=\"0\"><a:schemeClr val=\"accent1\"/></a:gs><a:gs pos=\"100000\"><a:schemeClr val=\"accent2\"/></a:gs></a:gsLst><a:lin ang=\"5400000\" scaled=\"0\"/><a:tileRect/></a:gradFill>",
        Geometry + "<a:pattFill prst=\"pct5\"><a:fgClr><a:srgbClr val=\"FF0000\"/></a:fgClr><a:bgClr><a:srgbClr val=\"FFFFFF\"/></a:bgClr></a:pattFill>",
        Geometry + Picture,
        Geometry + "<a:effectDag><a:cont type=\"tree\"><a:effect ref=\"fillLine\"/></a:cont></a:effectDag>",
        Geometry + LineBlue + "<a:extLst><a:ext uri=\"{53640926-AAD7-44D8-BBD7-CCE9431645EC}\"><a14:shadowObscured val=\"1\"/></a:ext></a:extLst>",

        // Extensions and unknown content inside the line, a token outside the schema, and a declared default.
        Geometry + "<a:ln cap=\"future\"><a:solidFill><a:srgbClr val=\"0000FF\"/></a:solidFill><a:headEnd type=\"none\"/><a:extLst>" + Unknown + "</a:extLst></a:ln>",

        // Children that are not in the schema, and repeated ones, between the children that are read.
        Xfrm + "<a:future n=\"0\"/>" + Geometry + SolidRed + "<a:future n=\"1\"/>" + LineBlue + "<a:future n=\"2\"/>" + Shadow + Scene + Bevel + "<a:future n=\"3\"/>",
        Xfrm + Geometry + "<a:future n=\"1\"/>" + SolidRed,
        Xfrm + "<a:future n=\"1\"/>" + SolidRed,
        Geometry + SolidRed + "<a:noFill/>" + LineBlue + "<a:ln w=\"1\"/>" + Extensions,
    ];

    // ---- harness ----

    private sealed class Reading
    {
        public required ShapeTree Tree { get; init; }

        public required Presentation Presentation { get; init; }

        public required PagePartLayout Layout { get; init; }

        public required ShapeReadState State { get; init; }

        public required PicReader Pictures { get; init; }

        public required RelationshipCollection Relationships { get; init; }

        public required string[] Codes { get; init; }

        public Shape Shape => Tree.Shapes[0];
    }

    private static byte[] Png(byte seed)
    {
        return
        [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0, seed, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, (byte)'I', (byte)'E', (byte)'N', (byte)'D', 0, 0, 0, 0,
        ];
    }

    private static string Element(string owner, string spPr, string attributes = "")
    {
        string properties = "<p:spPr" + attributes + ">" + spPr + "</p:spPr>";
        return owner switch
        {
            "sp" => "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"S\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>" + properties + "</p:sp>",
            "cxnSp" => "<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"2\" name=\"C\"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr>" + properties + "</p:cxnSp>",
            _ => "<p:pic><p:nvPicPr><p:cNvPr id=\"2\" name=\"P\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"rId2\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>" + properties + "</p:pic>",
        };
    }

    private static string Group(string grpSpPr, string attributes = "", string children = "")
    {
        return "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"2\" name=\"G\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr" + attributes + ">" + grpSpPr + "</p:grpSpPr>" + children + "</p:grpSp>";
    }

    private static Reading Read(string shapes, string rootAttributes = " mc:Ignorable=\"a14\"")
    {
        string xml = "<p:sld" + Namespaces + rootAttributes + "><p:cSld><p:spTree>" + Header + shapes + "</p:spTree></p:cSld></p:sld>";
        var presentation = new Presentation(new DeterministicIds(new Guid("8f0a3c52-7b1d-4e96-a5c4-0d2e6f8b1a37")));
        BlobId image = presentation.Images.Add(Png(1)).Id;
        BlobId second = presentation.Images.Add(Png(2)).Id;
        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
        _ = relationships.Add(ImageType, "../media/image1.png", TargetMode.Internal, "rId2");
        _ = relationships.Add(ImageType, "../media/image2.png", TargetMode.Internal, "rId3");
        var host = new RelationshipBlipHost(
            relationships,
            part => part.Value switch
            {
                ImagePart => new ImageReference(image, "image/png", ImagePart),
                "/ppt/media/image2.png" => new ImageReference(second, "image/png", "/ppt/media/image2.png"),
                _ => null,
            },
            recordPreserved: presentation.Images.AddPreservedUsage);
        var sink = new CollectingDiagnosticsSink();
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        ShapeTree tree = slide.Shapes;
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, tree, scope);
        var preserver = new AlternateContentPreserver(recorder, reader);
        while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "spTree"))
        {
        }

        var seams = new ShapeTreeSeams();
        var transforms = new ShapeTransformTable();
        var geometries = new ShapeGeometryTable();
        var nonVisual = new NonVisualPropertiesReader(null);
        nonVisual.Register(seams);
        var pictures = new PicReader(nonVisual, host);
        pictures.Register(seams);
        new ShapeFormatReader(host).Register(seams, transforms, geometries, reportMissingTransform: false);

        ShapeTreeReadResult result = new ShapeTreeReader(context, reader, recorder, preserver, seams).Read(tree);
        while (reader.Read())
        {
        }

        AlternateContentLayout blocks = preserver.Complete(CommonSlideDataMapper.DefaultCanonical);
        return new Reading
        {
            Tree = tree,
            Presentation = presentation,
            Layout = new PagePartLayout(reader.Mce.PartContext, blocks, [], null, null, result.ExtensionLists, result.DeclaredBackgroundFill),
            State = new ShapeReadState { NonVisual = nonVisual, Transforms = transforms, Geometries = geometries },
            Pictures = pictures,
            Relationships = relationships,
            Codes = [.. sink.Diagnostics.Select(static d => d.Code.Value)],
        };
    }

    private static XElement Write(Reading reading, bool seams = true)
    {
        return Write(reading.Tree, reading.Layout, reading.State, reading.Relationships, reading.Pictures, seams);
    }

    // Writes the tree and gives its p:spTree. Without the seams of the formatting, only pictures write theirs.
    private static XElement Write(ShapeTree tree, PagePartLayout layout, ShapeReadState state, RelationshipCollection relationships, PicReader? pictures, bool seams = true, bool hasHost = true)
    {
        var host = new RelationshipBlipWriteHost(relationships, static image => PartName.Parse(image.Id == BlobId.Compute(Png(2)) ? "/ppt/media/image2.png" : ImagePart));
        var writeSeams = new ShapeTreeWriteSeams();
        if (seams)
        {
            new ShapeFormatWriter(hasHost ? host : null).Register(writeSeams);
        }

        new PicWriter(host, pictures).Register(writeSeams);
        var shapeTreeWriter = new ShapeTreeWriter(writeSeams, state);
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart))
        {
            var emitter = new PreservedXmlEmitter(scope, layout.MceContext, SlidePart);
            AlternateContentSave save = layout.AlternateContent.PrepareSave(CommonSlideDataMapper.DefaultCanonical, scope, SlidePart);
            var session = new PageWriteSession(writer, emitter, save, ExtensionListHandler.Default, layout, shapeTreeWriter);
            shapeTreeWriter.Plan(session, tree);
            var namespaces = new NamespaceOrder("p", P);
            _ = namespaces.UseKnown("a");
            _ = namespaces.UseKnown("r");
            shapeTreeWriter.RegisterNamespaces(namespaces, tree);
            emitter.StartRoot(writer, "sld", namespaces);
            writer.StartElement("p", "cSld");
            session.WriteShapeTree(tree);
            writer.EndElement();
            writer.EndElement();
            writer.Complete();
        }

        return XDocument.Parse(Encoding.UTF8.GetString(stream.ToArray())).Descendants(XName.Get("spTree", P)).Single();
    }

    private static XElement Properties(XElement tree, string name = "spPr")
    {
        return tree.Elements().Skip(2).First().Element(XName.Get(name, P))!;
    }

    private static void AssertProperties(string expected, XElement actual, string message, string name = "spPr", string attributes = "")
    {
        XElement left = Normalize(XElement.Parse("<root" + Namespaces + "><p:" + name + attributes + ">" + expected + "</p:" + name + "></root>").Elements().Single());
        XElement right = Normalize(actual);
        Assert.IsTrue(XNode.DeepEquals(left, right), message + ": expected\n" + left + "\nbut was\n" + right);
    }

    // Markup without namespace declarations and with the attributes in name order: neither carries meaning in XML.
    private static XElement Normalize(XElement element)
    {
        var copy = new XElement(element.Name, element.Attributes()
            .Where(static attribute => !attribute.IsNamespaceDeclaration)
            .OrderBy(static attribute => attribute.Name.ToString(), StringComparer.Ordinal)
            .Select(static attribute => new XAttribute(attribute.Name, attribute.Value)));
        foreach (XNode node in element.Nodes())
        {
            copy.Add(node is XElement child ? Normalize(child) : node);
        }

        return copy;
    }

    private static ShapeFormat FormatOf(Shape shape)
    {
        return shape switch
        {
            AutoShape auto => auto.Format,
            Connector connector => connector.Format,
            _ => ((PictureFrame)shape).Format,
        };
    }

    // ---- read ----

    [TestMethod]
    public void Read_MapsEveryMember_OfShapesConnectorsAndPictures()
    {
        foreach (string owner in s_owners)
        {
            Reading reading = Read(Element(owner, Full));
            using (reading.Presentation)
            {
                ShapeFormat format = FormatOf(reading.Shape);

                Assert.AreEqual(Fill.Solid(ColorSpec.FromSrgb(0xFF, 0, 0)), format.Fill, owner);
                Assert.AreEqual(new Length(25400), format.Line!.Width, owner);
                Assert.AreEqual(LineCap.Round, format.Line.Cap, owner);
                Assert.AreEqual(Fill.Solid(ColorSpec.FromSrgb(0, 0, 0xFF)), format.Line.Fill, owner);
                Assert.AreEqual(LineEndType.Triangle, format.Line.Tail!.Type, owner);
                Assert.AreEqual(new Length(50800), ((EffectList)format.Effects!).OuterShadow!.BlurRadius, owner);
                Assert.AreEqual(PresetCamera.OrthographicFront, format.Scene3D!.Camera.Preset, owner);
                Assert.AreEqual(new Length(76200), format.Shape3D!.ExtrusionHeight, owner);
                Assert.AreEqual(new Length(63500), format.Shape3D.Top!.Width, owner);
                Assert.AreEqual(string.Empty, string.Join(", ", reading.Codes), owner);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-FMT-004")]
    public void Read_KeepsTheExtensionsInOrder_AndExposesTheHiddenFormatting()
    {
        Reading reading = Read(Element("sp", Full));
        using (reading.Presentation)
        {
            ShapeFormat format = FormatOf(reading.Shape);

            CollectionAssert.AreEqual(
                (string[])["{909E8E84-426E-40DD-AFC4-6F175D3DCCD1}", "{AAAAAAAA-0000-0000-0000-000000000001}", "{91240B29-F687-4F45-9708-019B960494DF}"],
                format.Preserved.Select(static payload => payload.ExtensionUri).ToArray());
            Assert.AreSame(format.Preserved[0], format.Hidden!.Fill);
            Assert.AreSame(format.Preserved[2], format.Hidden.Line);
            Assert.IsNull(format.Hidden.Effects);
        }
    }

    [TestMethod]
    [Requirement("IR-FMT-002")]
    public void Read_TellsAnAbsentMemberFromAnExplicitAbsence()
    {
        Reading absent = Read(Element("sp", Xfrm + Geometry));
        Reading explicitNone = Read(Element("sp", Xfrm + Geometry + "<a:noFill/><a:ln><a:noFill/></a:ln><a:effectLst/>"));
        using (absent.Presentation)
        using (explicitNone.Presentation)
        {
            ShapeFormat nothing = FormatOf(absent.Shape);
            Assert.IsNull(nothing.Fill);
            Assert.IsNull(nothing.Line);
            Assert.IsNull(nothing.Effects);
            Assert.IsNull(nothing.Scene3D);
            Assert.IsNull(nothing.Shape3D);
            Assert.IsTrue(nothing.IsEmpty);

            ShapeFormat none = FormatOf(explicitNone.Shape);
            Assert.AreEqual(Fill.None, none.Fill);
            Assert.AreEqual(Fill.None, none.Line!.Fill);
            Assert.IsNull(none.Line.Width);
            Assert.AreEqual(EffectList.Empty, none.Effects);
        }
    }

    [TestMethod]
    public void Read_MapsTheGroup_WithItsModeAndTransform()
    {
        Reading reading = Read(Group(FullGroup, " bwMode=\"gray\""));
        using (reading.Presentation)
        {
            var group = (GroupShape)reading.Shape;

            Assert.AreEqual(BlackWhiteMode.Gray, group.BlackWhiteMode);
            Assert.AreEqual(new Length(7), group.DeclaredGroupTransform!.ChildExtent!.Value.Width);
            Assert.AreEqual(Fill.Solid(ColorSpec.FromSrgb(0xFF, 0, 0)), group.Format.Fill);
            Assert.AreEqual(new Length(38100), ((EffectList)group.Format.Effects!).OuterShadow!.Distance);
            Assert.AreEqual(PresetCamera.OrthographicFront, group.Format.Scene3D!.Camera.Preset);
            Assert.AreEqual("{AAAAAAAA-0000-0000-0000-000000000001}", group.Format.Preserved.Single().ExtensionUri);
        }
    }

    // ---- round trip ----

    [TestMethod]
    public void RoundTrip_UneditedProperties_AreWrittenAsRead()
    {
        foreach (string owner in s_owners)
        {
            foreach (string content in s_roundTrips)
            {
                Reading reading = Read(Element(owner, content));
                using (reading.Presentation)
                {
                    AssertProperties(content, Properties(Write(reading)), owner);
                    if (owner == "pic")
                    {
                        AssertProperties(content, Properties(Write(reading, seams: false)), "A picture writer without the seams of the formatting");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void RoundTrip_UneditedGroupProperties_AreWrittenAsRead()
    {
        string[] contents =
        [
            string.Empty,
            GroupXfrm,
            FullGroup,
            SolidRed,
            GroupXfrm + Picture,
            GroupXfrm + "<a:noFill/><a:effectLst/>",
            "<a:future n=\"0\"/>" + GroupXfrm + "<a:future n=\"1\"/>" + SolidRed + "<a:future n=\"2\"/>" + Shadow + "<a:future n=\"3\"/>",

            // A line and a shape 3D are not children of CT_GroupShapeProperties: they are kept in place.
            GroupXfrm + SolidRed + LineBlue + Scene + Bevel,

            // The transform keeps what it does not know.
            "<a:xfrm rot=\"60000\" custom=\"1\"><a:off x=\"1\" y=\"2\"/><a:future/><a:ext cx=\"3\" cy=\"4\"/><a:chOff x=\"5\" y=\"6\"/><a:chExt cx=\"7\" cy=\"8\"/></a:xfrm>" + SolidRed,
        ];
        foreach (string content in contents)
        {
            Reading reading = Read(Group(content, " bwMode=\"clr\" custom=\"7\""));
            using (reading.Presentation)
            {
                XElement tree = Write(reading);
                AssertProperties(content, Properties(tree, "grpSpPr"), "group", "grpSpPr", " bwMode=\"clr\" custom=\"7\"");
                Assert.AreEqual(2, tree.Elements(XName.Get("grpSp", P)).Single().Elements().Count(), "Nothing of p:grpSpPr lands among the children of p:grpSp.");
            }
        }
    }

    [TestMethod]
    public void RoundTrip_AttributesOfTheProperties_StayOnTheElement()
    {
        Reading reading = Read(Element("sp", Full, " bwMode=\"gray\" custom=\"7\""));
        using (reading.Presentation)
        {
            AssertProperties(Full, Properties(Write(reading)), "attributes", attributes: " bwMode=\"gray\" custom=\"7\"");
        }
    }

    [TestMethod]
    public void RoundTrip_IgnorableAttributesOfTheProperties_StayOnTheElement()
    {
        const string Attributes = " bwMode=\"gray\" custom=\"7\" x:mark=\"1\" x:other=\"2\"";
        const string Ignorable = " mc:Ignorable=\"a14 x\"";
        foreach (string owner in s_owners)
        {
            // With the formatting behind it, with the geometry only, and with nothing: the attributes do not depend on the content.
            foreach (string content in (string[])[Full, Geometry, string.Empty])
            {
                Reading reading = Read(Element(owner, content, Attributes), Ignorable);
                using (reading.Presentation)
                {
                    XElement tree = Write(reading);
                    AssertProperties(content, Properties(tree), owner, attributes: Attributes);
                    Assert.AreEqual(2, tree.Descendants().Attributes().Count(static attribute => attribute.Name.NamespaceName == "urn:test:x"), owner + ": each is written once.");
                    if (owner == "pic")
                    {
                        AssertProperties(content, Properties(Write(reading, seams: false)), "A picture writer without the seams of the formatting", attributes: Attributes);
                    }
                }
            }
        }

        foreach (string content in (string[])[FullGroup, GroupXfrm, string.Empty])
        {
            Reading group = Read(Group(content, Attributes), Ignorable);
            using (group.Presentation)
            {
                XElement tree = Write(group);
                AssertProperties(content, Properties(tree, "grpSpPr"), "grpSp", "grpSpPr", Attributes);
                Assert.AreEqual(2, tree.Descendants().Attributes().Count(static attribute => attribute.Name.NamespaceName == "urn:test:x"), "grpSp: each is written once.");
            }
        }
    }

    [TestMethod]
    public void Read_IgnorableAttributesOfAnEarlierElement_AreNotThoseOfTheProperties()
    {
        Reading reading = Read(Element("pic", Geometry, " x:mark=\"1\"").Replace("<p:blipFill>", "<p:blipFill x:earlier=\"2\">", StringComparison.Ordinal), " mc:Ignorable=\"x\"");
        using (reading.Presentation)
        {
            AssertProperties(Geometry, Properties(Write(reading)), "pic", attributes: " x:mark=\"1\"");
        }
    }

    [TestMethod]
    public void RoundTrip_IgnorableContentInsideChildren_StaysInTheProperties()
    {
        // Two children with the same ignorable attribute: each keeps its own (FR-PPTX-100), and the element stays where it was.
        Reading reading = Read(
            Element("sp", Geometry + "<a:solidFill x:mark=\"1\"><a:srgbClr val=\"FF0000\"/></a:solidFill><a:ln x:mark=\"2\"><x:note/><a:noFill/></a:ln>"),
            " mc:Ignorable=\"x\"");
        using (reading.Presentation)
        {
            XElement tree = Write(reading);

            AssertProperties(Geometry + "<a:solidFill x:mark=\"1\"><a:srgbClr val=\"FF0000\"/></a:solidFill><a:ln x:mark=\"2\"><x:note/><a:noFill/></a:ln>", Properties(tree), "ignorable content");
        }
    }

    [TestMethod]
    public void Read_AlternateContentInsideAChild_IsReadAsTheSelectedBranch()
    {
        Reading reading = Read(Element(
            "sp",
            Geometry + "<a:ln w=\"100\"><mc:AlternateContent><mc:Choice Requires=\"x\"><a:noFill/></mc:Choice><mc:Fallback><a:solidFill><a:srgbClr val=\"0000FF\"/></a:solidFill></mc:Fallback></mc:AlternateContent></a:ln>"));
        using (reading.Presentation)
        {
            Assert.AreEqual(Fill.Solid(ColorSpec.FromSrgb(0, 0, 0xFF)), FormatOf(reading.Shape).Line!.Fill);
            AssertProperties(
                Geometry + "<a:ln w=\"100\"><mc:AlternateContent><mc:Choice Requires=\"x\"><a:noFill/></mc:Choice><mc:Fallback><a:solidFill><a:srgbClr val=\"0000FF\"/></a:solidFill></mc:Fallback></mc:AlternateContent></a:ln>",
                Properties(Write(reading)),
                "The fill is written once, in its block");
        }
    }

    [TestMethod]
    public void Write_PutsChildrenThatTheFileHadOutOfOrder_InSchemaOrder()
    {
        Reading reading = Read(Element("sp", Bevel + Scene + LineBlue + SolidRed + Xfrm + Geometry + Shadow));
        using (reading.Presentation)
        {
            AssertProperties(Xfrm + Geometry + SolidRed + LineBlue + Shadow + Scene + Bevel, Properties(Write(reading)), "schema order");
        }
    }

    // ---- edits ----

    [TestMethod]
    public void Write_AfterAnEdit_ChangesOnlyTheEditedMember()
    {
        foreach (string owner in s_owners)
        {
            Reading reading = Read(Element(owner, Full));
            using (reading.Presentation)
            {
                ShapeFormat format = FormatOf(reading.Shape);

                format.Fill = Fill.None;
                AssertProperties(Full.Replace(SolidRed, "<a:noFill/>", StringComparison.Ordinal), Properties(Write(reading)), owner + " fill");

                format.Fill = null;
                AssertProperties(Full.Replace(SolidRed, string.Empty, StringComparison.Ordinal), Properties(Write(reading)), owner + " inherited fill");

                format.UpdateLine(static line => line with { Width = new Length(12700) });
                format.Effects = null;
                format.Scene3D = null;
                format.Shape3D = null;
                AssertProperties(
                    Xfrm + Geometry + LineBlue.Replace("25400", "12700", StringComparison.Ordinal) + Extensions,
                    Properties(Write(reading)),
                    owner + " line, effects and 3D");
            }
        }
    }

    [TestMethod]
    public void Write_AnEditedLine_KeepsItsExtensions_AndARemovedOneDoesNot()
    {
        const string Line = "<a:ln w=\"100\"><a:noFill/><a:future/><a:extLst>" + Unknown + "</a:extLst></a:ln>";
        Reading reading = Read(Element("cxnSp", Geometry + Line));
        using (reading.Presentation)
        {
            ShapeFormat format = FormatOf(reading.Shape);
            format.UpdateLine(static line => line with { Width = new Length(200) });
            AssertProperties(Geometry + Line.Replace("100", "200", StringComparison.Ordinal), Properties(Write(reading)), "edited");

            format.Line = null;
            AssertProperties(Geometry, Properties(Write(reading)), "removed");

            format.Line = new LineProperties(width: new Length(300));
            AssertProperties(Geometry + "<a:ln w=\"300\"/>", Properties(Write(reading)), "A new line has nothing of the old one");
        }
    }

    [TestMethod]
    public void Write_KeepsTheUnknownChildren_WhenMembersComeAndGo()
    {
        Reading reading = Read(Element("sp", Geometry + SolidRed + "<a:future n=\"1\"/>" + Shadow + "<a:future n=\"2\"/>"));
        using (reading.Presentation)
        {
            ShapeFormat format = FormatOf(reading.Shape);
            format.Fill = null;
            AssertProperties(Geometry + "<a:future n=\"1\"/>" + Shadow + "<a:future n=\"2\"/>", Properties(Write(reading)), "fill removed");

            format.Effects = null;
            format.Scene3D = new Scene3D(new Camera3D(PresetCamera.OrthographicFront, null, null, null), new LightRig3D(LightRigType.ThreePoint, LightRigDirection.Top, null), null);
            AssertProperties(Geometry + "<a:future n=\"1\"/>" + Scene + "<a:future n=\"2\"/>", Properties(Write(reading)), "Each stays behind the place of the child that it followed, also when that child is gone");
        }
    }

    [TestMethod]
    public void Write_AfterAnEditOfAGroup_KeepsTheRest()
    {
        Reading reading = Read(Group(FullGroup, children: Element("sp", "<a:grpFill/>").Replace("id=\"2\"", "id=\"3\"", StringComparison.Ordinal)));
        using (reading.Presentation)
        {
            var group = (GroupShape)reading.Shape;
            group.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(0, 0xFF, 0));
            group.Format.Effects = EffectList.Empty;

            XElement tree = Write(reading);

            AssertProperties(
                GroupXfrm + "<a:solidFill><a:srgbClr val=\"00FF00\"/></a:solidFill><a:effectLst/>" + Scene + "<a:extLst>" + Unknown + "</a:extLst>",
                Properties(tree, "grpSpPr"),
                "group",
                "grpSpPr");
            Assert.AreEqual(Fill.Group, ((AutoShape)group.Shapes[0]).Format.Fill);
        }
    }

    // ---- shapes made in memory ----

    [TestMethod]
    public void Write_ShapesMadeInMemory_WriteWhatTheyDeclare_InSchemaOrder()
    {
        using var presentation = new Presentation();
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        ShapeTree tree = slide.Shapes;
        var shape = new AutoShape { Name = "S" };
        tree.Shapes.Add(shape);
        shape.Format.Shape3D = new Shape3D(null, new Length(76200), null, null, new Bevel3D(new Length(63500), new Length(25400), null), null, null, null);
        shape.Format.Effects = EffectList.Empty;
        shape.Format.Line = new LineProperties(fill: Fill.None);
        shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(0xFF, 0, 0));
        var geometries = new ShapeGeometryTable();
        geometries.Set(shape, PresetGeometry.Create(PresetShape.Rectangle));
        var plain = new AutoShape { Name = "T" };
        tree.Shapes.Add(plain);
        var group = new GroupShape { Name = "G" };
        tree.Shapes.Add(group);
        group.Format.Effects = EffectList.Empty;
        group.Format.Fill = Fill.None;

        XElement written = Write(tree, PagePartLayout.Empty, new ShapeReadState { Geometries = geometries }, new RelationshipCollection(PartName.Parse(SlidePart)), null);

        XElement[] shapes = [.. written.Elements().Skip(2)];
        AssertProperties(Geometry + SolidRed + "<a:ln><a:noFill/></a:ln><a:effectLst/>" + Bevel, shapes[0].Element(XName.Get("spPr", P))!, "declared");
        Assert.IsFalse(shapes[1].Element(XName.Get("spPr", P))!.Elements().Any(static element => element.Name.LocalName is not ("xfrm" or "prstGeom")), "A shape that declares no formatting gets none.");
        AssertProperties("<a:noFill/><a:effectLst/>", shapes[2].Element(XName.Get("grpSpPr", P))!, "group", "grpSpPr");
    }

    [TestMethod]
    public void Write_ASketchedLine_DeclaresTheNamespaceOfItsExtension()
    {
        using var presentation = new Presentation();
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        var shape = new AutoShape { Name = "S" };
        slide.Shapes.Shapes.Add(shape);
        shape.Format.Line = new LineProperties(sketch: new LineSketch(LineSketchType.Curved, null));

        XElement written = Write(slide.Shapes, PagePartLayout.Empty, ShapeReadState.Empty, new RelationshipCollection(PartName.Parse(SlidePart)), null);

        Assert.AreEqual(1, Properties(written).Descendants().Count(static element => element.Name.LocalName == "lineSketchStyleProps"));
    }

    // ---- images ----

    [TestMethod]
    public void PictureFill_CreatesItsRelationshipInThePartThatIsWritten()
    {
        foreach (string owner in s_owners)
        {
            Reading reading = Read(Element(owner, Geometry + Picture));
            using (reading.Presentation)
            {
                var other = new RelationshipCollection(PartName.Parse("/ppt/slides/slide7.xml"));

                XElement written = Write(reading.Tree, reading.Layout, reading.State, other, reading.Pictures);

                string id = (string)Properties(written).Descendants(XName.Get("blip", A)).Single().Attribute(XName.Get("embed", R))!;
                Assert.AreEqual(ImagePart, other.GetById(id)!.ResolvedTarget!.Value.Value, owner);
            }
        }
    }

    [TestMethod]
    public void PictureFill_WithoutAHost_IsReadWithADanglingReference_AndCannotBeWrittenWithAnImage()
    {
        Reading reading = Read(Element("sp", Geometry + Picture));
        using (reading.Presentation)
        {
            InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(
                () => Write(reading.Tree, reading.Layout, reading.State, reading.Relationships, reading.Pictures, hasHost: false));
            StringAssert.Contains(error.Message, "blip host");
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-047")]
    [Requirement("FR-IMG-049")]
    public void PictureFill_ImagesOfPreservedExtensions_AreUsedAndReplaced()
    {
        const string Extension = "<a:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000009}\"><x:ref r:embed=\"rId3\"/></a:ext>";
        Reading reading = Read(Element("sp", Geometry + "<a:blipFill><a:blip r:embed=\"rId2\"><a:extLst>" + Extension + "</a:extLst></a:blip><a:stretch><a:fillRect/></a:stretch></a:blipFill>"));
        using (reading.Presentation)
        {
            ImageCollection images = reading.Presentation.Images;
            PresentationImage first = images[0];
            PresentationImage second = images.Single(image => !ReferenceEquals(image, first));
            PresentationImage preserved = first.Usages.Any(static usage => usage.Kind == ImageUsageKind.Preserved) ? first : second;
            Assert.AreSame(reading.Shape, preserved.Usages.Single().Node);

            PresentationImage replacement = images.Add(Png(9));
            images.ReplaceEverywhere(preserved, replacement);
            var written = new List<BlobId>();
            var host = new RecordingHost(written);
            FillReadDetails details = FormatOf(reading.Shape).ReadDetails.Fill!;
            Assert.AreNotEqual(replacement.Id, details.Blip!.Extensions.SelectMany(static extension => extension.Relationships).Single().Image!.Value.Id, "The records of the read do not change.");

            _ = WriteWith(reading, host);

            CollectionAssert.Contains(written, replacement.Id);
            CollectionAssert.DoesNotContain(written, preserved.Id);
        }
    }

    private static XElement WriteWith(Reading reading, IBlipWriteHost host)
    {
        var seams = new ShapeTreeWriteSeams();
        new ShapeFormatWriter(host).Register(seams);
        var shapeTreeWriter = new ShapeTreeWriter(seams, reading.State);
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart))
        {
            var emitter = new PreservedXmlEmitter(scope, reading.Layout.MceContext, SlidePart);
            AlternateContentSave save = reading.Layout.AlternateContent.PrepareSave(CommonSlideDataMapper.DefaultCanonical, scope, SlidePart);
            var session = new PageWriteSession(writer, emitter, save, ExtensionListHandler.Default, reading.Layout, shapeTreeWriter);
            shapeTreeWriter.Plan(session, reading.Tree);
            var namespaces = new NamespaceOrder("p", P);
            _ = namespaces.UseKnown("a");
            _ = namespaces.UseKnown("r");
            shapeTreeWriter.RegisterNamespaces(namespaces, reading.Tree);
            emitter.StartRoot(writer, "sld", namespaces);
            session.WriteShapeTree(reading.Tree);
            writer.EndElement();
            writer.Complete();
        }

        return XDocument.Parse(Encoding.UTF8.GetString(stream.ToArray())).Root!;
    }

    private sealed class RecordingHost(List<BlobId> written) : IBlipWriteHost
    {
        public string? AddImageRelationship(ImageReference image, BlipImageRole role)
        {
            written.Add(image.Id);
            return "rId" + written.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        public string AddLinkRelationship(Uri link)
        {
            return "rId0";
        }

        public string? KeepUnresolvedRelationship(string id)
        {
            return null;
        }
    }

    // ---- seams ----

    [TestMethod]
    public void Register_TakesTheSeamsOnce_AndReadersDeclineOtherShapes()
    {
        var seams = new ShapeTreeSeams();
        var transforms = new ShapeTransformTable();
        var geometries = new ShapeGeometryTable();
        var reader = new ShapeFormatReader();
        reader.Register(seams, transforms, geometries);
        Assert.IsTrue(seams.TryGetChild(ShapeElementKind.GrpSp, "grpSpPr", out _));
        Assert.IsTrue(seams.TryGetChild(ShapeElementKind.Pic, "spPr", out _));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => reader.Register(seams, transforms, geometries));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => reader.Register(null!, transforms, geometries));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => reader.CreateChildReader(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => reader.CreateGroupReader(null!));

        var writeSeams = new ShapeTreeWriteSeams();
        var writer = new ShapeFormatWriter();
        writer.Register(writeSeams);
        Assert.IsNotNull(writeSeams.ShapePropertiesContent);
        Assert.IsTrue(writeSeams.TryGetChild(ShapeElementKind.GrpSp, "grpSpPr", out _));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.Register(writeSeams));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => writer.Register(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => writer.WriteContent(null!, new AutoShape()));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => writer.WriteGroup(null!, new GroupShape()));
    }
}

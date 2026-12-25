// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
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
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Shapes;

/// <summary>
/// Tests of the one mapping of the geometry of <c>p:spPr</c> for <c>p:sp</c>, <c>p:cxnSp</c> and <c>p:pic</c> (T09.05.04, SR-SHP-061, SR-SHP-050, SR-SHP-052): a bent connector and a picture cropped to an ellipse
/// read, written and read again, the same markup for the same geometry on all three elements, the rest of <c>p:spPr</c> kept in place with a seam for chapter 10, and <c>p:graphicFrame</c> that never receives geometry.
/// The expected markup is written out here from ECMA-376 Part 1 (<c>CT_ShapeProperties</c>, section 20.1.2.2.35: <c>a:xfrm</c>, then <c>a:custGeom</c> or <c>a:prstGeom</c>, then fill, line, effects and
/// extensions) and spec 09 section 3.5, not produced by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-SHP-061")]
[Requirement("SR-SHP-050")]
[Requirement("SR-SHP-052")]
public sealed class GeometryMappingTests
{
    private const string P = GeometryTreeHarness.P;
    private const string A = GeometryTreeHarness.A;
    private const string R = GeometryTreeHarness.R;

    private const string Xfrm = "<a:xfrm><a:off x=\"100\" y=\"200\"/><a:ext cx=\"3000\" cy=\"4000\"/></a:xfrm>";
    private const string Bent = "<a:prstGeom prst=\"bentConnector3\"><a:avLst><a:gd name=\"adj1\" fmla=\"val 25000\"/></a:avLst></a:prstGeom>";
    private const string Ellipse = "<a:prstGeom prst=\"ellipse\"><a:avLst/></a:prstGeom>";
    private const string Line = "<a:ln w=\"9525\"><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill></a:ln>";
    private const string Triangle = "<a:custGeom><a:avLst/><a:gdLst/><a:ahLst/><a:cxnLst/><a:rect l=\"l\" t=\"t\" r=\"r\" b=\"b\"/><a:pathLst><a:path w=\"10\" h=\"10\"><a:moveTo><a:pt x=\"0\" y=\"10\"/></a:moveTo><a:lnTo><a:pt x=\"5\" y=\"0\"/></a:lnTo><a:lnTo><a:pt x=\"10\" y=\"10\"/></a:lnTo><a:close/></a:path></a:pathLst></a:custGeom>";

    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string ImagePart = "/ppt/media/image1.png";
    private const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
    private static readonly bool[] s_seamModes = [true, false];
    private static readonly Guid s_seed = new("5d2f9a40-81c6-4b73-a0e9-3c17f4d68b25");

    private static string Spec(XElement spPr)
    {
        return GeometryTreeHarness.Content(spPr);
    }

    private static void AssertSpPr(string expectedContent, XElement spPr, string message)
    {
        GeometryTreeHarness.AssertSameXml(GeometryTreeHarness.Parse("<p:spPr>" + expectedContent + "</p:spPr>").Elements().Single(), spPr, message);
    }

    // ---- connectors ----

    [TestMethod]
    public void Connector_BentConnector_IsReadIntoTheGeometryTable()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Cxn(2, Xfrm + Bent + Line));

        var connector = (Connector)reading.Tree.Shapes.Single();
        var geometry = (PresetGeometry)reading.Geometries.Get(connector)!;
        Assert.AreEqual(PresetShape.BentConnector3, geometry.Preset);
        Assert.AreEqual(1, geometry.Adjustments.Count);
        Assert.AreEqual("adj1", geometry.Adjustments[0].Name);
        Assert.AreEqual("val 25000", geometry.Adjustments[0].Formula.Text);
        Assert.AreEqual(string.Empty, string.Join(", ", reading.Codes));
    }

    [TestMethod]
    public void Connector_BentConnector_RoundTripsWithTheLineInPlace()
    {
        string input = Xfrm + Bent + Line;
        GeometryTreeHarness.Reading first = GeometryTreeHarness.Read(GeometryTreeHarness.Cxn(2, input));

        XElement written = GeometryTreeHarness.Write(first, out string[] codes);

        Assert.AreEqual(string.Empty, string.Join(", ", codes));
        AssertSpPr(input, GeometryTreeHarness.ShapePropertiesOf(written, "cxnSp").Single(), "The connector is written as read, the line behind the geometry");

        // Read the written markup again: the same geometry, written again the same.
        GeometryTreeHarness.Reading second = GeometryTreeHarness.Read(string.Concat(written.Elements(XName.Get("cxnSp", P))));
        var geometry = (PresetGeometry)second.Geometries.Get(second.Tree.Shapes.Single())!;
        Assert.AreEqual(PresetShape.BentConnector3, geometry.Preset);
        GeometryTreeHarness.AssertSameXml(written, GeometryTreeHarness.Write(second, out _), "The second write is the first");
    }

    [TestMethod]
    public void Connector_AdjustmentSetThroughTheApi_IsWrittenAsAValue()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Cxn(2, Xfrm + Bent));
        Shape connector = reading.Tree.Shapes.Single();
        reading.Geometries.Set(connector, ((PresetGeometry)reading.Geometries.Get(connector)!).WithAdjustment("adj1", 75000));

        XElement written = GeometryTreeHarness.Write(reading, out _);

        AssertSpPr(
            Xfrm + "<a:prstGeom prst=\"bentConnector3\"><a:avLst><a:gd name=\"adj1\" fmla=\"val 75000\"/></a:avLst></a:prstGeom>",
            GeometryTreeHarness.ShapePropertiesOf(written, "cxnSp").Single(),
            "The adjusted connector");
    }

    [TestMethod]
    public void Connector_CustomGeometry_RoundTrips()
    {
        string input = Xfrm + Triangle;
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Cxn(2, input));

        Assert.IsInstanceOfType<CustomGeometry>(reading.Geometries.Get(reading.Tree.Shapes.Single()));
        AssertSpPr(input, GeometryTreeHarness.ShapePropertiesOf(GeometryTreeHarness.Write(reading, out _), "cxnSp").Single(), "The custom outline of a connector");
    }

    // Found by the custom-geometry fuzz target: what a command held was also written behind p:spPr, once more with every save.
    [TestMethod]
    [DataRow("<a:custGeom><a:pathLst><a:path><a:lnTo><a:pt x=\"0\" y=\"0\"/><z/></a:lnTo></a:path></a:pathLst></a:custGeom>", DisplayName = "in a command")]
    [DataRow("<a:custGeom><a:pathLst><a:path><a:lnTo z=\"1\"><a:pt x=\"0\" y=\"0\" z=\"2\"><z/></a:pt></a:lnTo></a:path></a:pathLst></a:custGeom>", DisplayName = "attributes and in a point")]
    [DataRow("<a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"val 1\" z=\"1\"><z/></a:gd></a:avLst></a:prstGeom>", DisplayName = "in a guide of a preset")]
    public void Geometry_WithUnknownContentInAnElementOfIt_IsWrittenInThatElementOnly(string geometry)
    {
        GeometryTreeHarness.Reading first = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, Xfrm + geometry));

        XElement written = GeometryTreeHarness.Write(first, out _);

        XElement shape = written.Elements(XName.Get("sp", P)).Single();
        Assert.AreEqual(1, shape.Descendants("z").Count());
        Assert.IsTrue(shape.Descendants("z").Single().Ancestors(XName.Get("spPr", P)).Any(), "It is in the geometry.");
        Assert.IsNull(shape.Attribute("z"));
        GeometryTreeHarness.Reading second = GeometryTreeHarness.Read(shape.ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
        GeometryTreeHarness.AssertSameXml(written, GeometryTreeHarness.Write(second, out _), "The second write is the first");
    }

    // ---- one mapping for the three elements ----

    [TestMethod]
    public void Geometry_OnAutoShapeConnectorAndPicture_IsWrittenAsTheSameMarkup()
    {
        const string Content = Xfrm + "<a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"val 12000\"/></a:avLst></a:prstGeom>";

        string sp = Spec(GeometryTreeHarness.ShapeProperties(GeometryTreeHarness.Write(GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, Content)), out _)).Single());
        string cxn = Spec(GeometryTreeHarness.ShapePropertiesOf(GeometryTreeHarness.Write(GeometryTreeHarness.Read(GeometryTreeHarness.Cxn(2, Content)), out _), "cxnSp").Single());
        PictureRun picture = ReadPicture(Pic(Content));
        string pic = Spec(GeometryTreeHarness.ShapePropertiesOf(WritePictures(picture, useContentSeam: true), "pic").Single());
        string picDirect = Spec(GeometryTreeHarness.ShapePropertiesOf(WritePictures(picture, useContentSeam: false), "pic").Single());

        Assert.AreEqual(Content, sp);
        Assert.AreEqual(sp, cxn);
        Assert.AreEqual(sp, pic);
        Assert.AreEqual(sp, picDirect, "The picture writer reaches the same mapping with and without the content seam.");
    }

    [TestMethod]
    public void Allows_NamesTheElementsThatHoldGeometry()
    {
        Assert.IsTrue(GeometryMapping.Allows(ShapeElementKind.Sp));
        Assert.IsTrue(GeometryMapping.Allows(ShapeElementKind.CxnSp));
        Assert.IsTrue(GeometryMapping.Allows(ShapeElementKind.Pic));
        Assert.IsFalse(GeometryMapping.Allows(ShapeElementKind.GraphicFrame));
        Assert.IsFalse(GeometryMapping.Allows(ShapeElementKind.GrpSp));
        Assert.IsFalse(GeometryMapping.Allows(ShapeElementKind.SpTree));
        Assert.IsFalse(GeometryMapping.Allows(ShapeElementKind.ContentPart));

        Assert.IsTrue(GeometryMapping.Allows(new AutoShape()));
        Assert.IsTrue(GeometryMapping.Allows(new Connector()));
        Assert.IsTrue(GeometryMapping.Allows(new PictureFrame()));
        Assert.IsFalse(GeometryMapping.Allows(new GroupShape()));
    }

    // ---- p:graphicFrame ----

    private const string Frame =
        "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"5\" name=\"Frame\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
        + "<p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"10\" cy=\"10\"/></p:xfrm><a:graphic><a:graphicData uri=\"urn:test:frame\"><k/></a:graphicData></a:graphic></p:graphicFrame>";

    [TestMethod]
    public void GraphicFrame_HasNoReaderOfShapeProperties()
    {
        var seams = new ShapeTreeSeams();
        GeometryMapping.Register(seams, new ShapeTransformTable(), new ShapeGeometryTable());

        Assert.IsTrue(seams.TryGetChild(ShapeElementKind.Sp, "spPr", out _));
        Assert.IsTrue(seams.TryGetChild(ShapeElementKind.CxnSp, "spPr", out _));
        Assert.IsTrue(seams.TryGetChild(ShapeElementKind.Pic, "spPr", out _));
        Assert.IsFalse(seams.TryGetChild(ShapeElementKind.GraphicFrame, "spPr", out _));
        Assert.IsFalse(seams.TryGetChild(ShapeElementKind.GrpSp, "spPr", out _));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => GeometryMapping.CreatePropertiesReader(ShapeElementKind.GraphicFrame, new ShapeTransformTable(), new ShapeGeometryTable()));
    }

    [TestMethod]
    public void GraphicFrame_ReadWithAStraySpPr_HoldsNoGeometry()
    {
        // A p:spPr is not a child of p:graphicFrame in the schema: it is kept as it is and its geometry is not read.
        string stray = Frame.Replace("<a:graphic>", "<p:spPr><a:prstGeom prst=\"ellipse\"><a:avLst/></a:prstGeom></p:spPr><a:graphic>", StringComparison.Ordinal);
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(stray);

        Shape frame = reading.Tree.Shapes.Single();
        Assert.AreEqual(0, reading.Geometries.Count);
        Assert.IsNull(reading.Geometries.Get(frame));

        XElement written = GeometryTreeHarness.Write(reading, out _);
        XElement writtenFrame = written.Elements(XName.Get("graphicFrame", P)).Single();
        Assert.AreEqual(1, writtenFrame.Descendants(XName.Get("prstGeom", A)).Count(), "The stray element is written back once, as read.");
        Assert.AreEqual("ellipse", (string?)writtenFrame.Descendants(XName.Get("prstGeom", A)).Single().Attribute("prst"));
    }

    [TestMethod]
    public void GraphicFrame_WithGeometryInTheTable_IsWrittenWithoutIt()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(Frame);
        Shape frame = reading.Tree.Shapes.Single();
        reading.Geometries.Set(frame, PresetGeometry.Create(PresetShape.Ellipse));

        XElement written = GeometryTreeHarness.Write(reading, out string[] codes);

        XElement writtenFrame = written.Elements(XName.Get("graphicFrame", P)).Single();
        Assert.IsFalse(GeometryMapping.Allows(frame));
        Assert.AreEqual(0, writtenFrame.Descendants(XName.Get("prstGeom", A)).Count());
        Assert.AreEqual(0, writtenFrame.Descendants(XName.Get("custGeom", A)).Count());
        Assert.IsNull(writtenFrame.Element(XName.Get("spPr", P)));
        Assert.AreEqual(string.Empty, string.Join(", ", codes));
    }

    // ---- the rest of p:spPr ----

    [TestMethod]
    public void Properties_KeepTheContentOfChapter10InPlace()
    {
        // A fill and a line behind the geometry, effects and an extension list behind them, and an element between the transform and the geometry.
        const string Input = Xfrm + "<a:solidFill><a:srgbClr val=\"00FF00\"/></a:solidFill>" + Ellipse + Line + "<a:effectLst/><a:extLst><a:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000001}\"/></a:extLst>";
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, Input));

        XElement written = GeometryTreeHarness.Write(reading, out _);

        AssertSpPr(Input, GeometryTreeHarness.ShapeProperties(written).Single(), "Every child comes back between the neighbours it had");
        Assert.AreEqual(1, GeometryTreeHarness.ShapeProperties(written).Single().Descendants(XName.Get("srgbClr", A)).Count(static e => (string?)e.Attribute("val") == "00FF00"));
        Assert.IsNull(written.Elements(XName.Get("sp", P)).Single().Element(XName.Get("effectLst", A)), "Nothing of p:spPr lands among the children of p:sp.");
    }

    [TestMethod]
    public void Properties_KeepTheContentWhenTheGeometryIsReplaced()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, Xfrm + Ellipse + Line));
        reading.Geometries.Set(reading.Tree.Shapes.Single(), PresetGeometry.Create(PresetShape.Triangle));

        AssertSpPr(
            Xfrm + "<a:prstGeom prst=\"triangle\"><a:avLst/></a:prstGeom>" + Line,
            GeometryTreeHarness.ShapeProperties(GeometryTreeHarness.Write(reading, out _)).Single(),
            "The line stays behind the new geometry");
    }

    [TestMethod]
    public void Properties_KeepTheContentWhenTheGeometryIsRemoved()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, Xfrm + Ellipse + Line));
        reading.Geometries.Set(reading.Tree.Shapes.Single(), null);

        // The shape is a rectangle without it (FR-SHP-061).
        AssertSpPr(
            Xfrm + "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>" + Line,
            GeometryTreeHarness.ShapeProperties(GeometryTreeHarness.Write(reading, out _)).Single(),
            "The default geometry, the rest as read");
    }

    [TestMethod]
    public void Properties_ASecondGeometryIsNotOneOfTheSchemaAndIsKept()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, Xfrm + Ellipse + "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>"));

        Assert.AreEqual(PresetShape.Ellipse, ((PresetGeometry)reading.Geometries.Get(reading.Tree.Shapes.Single())!).Preset);
        AssertSpPr(
            Xfrm + Ellipse + "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>",
            GeometryTreeHarness.ShapeProperties(GeometryTreeHarness.Write(reading, out _)).Single(),
            "The first is the geometry, the second is kept behind it");
    }

    [TestMethod]
    public void Properties_ReadTheBlackWhiteModeAndKeepOtherAttributes()
    {
        string markup = "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"S2\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr bwMode=\"gray\" custom=\"7\">" + Xfrm + Ellipse + "</p:spPr></p:sp>";
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(markup);

        Assert.AreEqual(BlackWhiteMode.Gray, reading.Tree.Shapes.Single().BlackWhiteMode);

        XElement spPr = GeometryTreeHarness.ShapeProperties(GeometryTreeHarness.Write(reading, out _)).Single();
        Assert.AreEqual("gray", (string?)spPr.Attribute("bwMode"));
        Assert.AreEqual("7", (string?)spPr.Attribute("custom"));
        Assert.AreEqual(2, spPr.Attributes().Count(static a => !a.IsNamespaceDeclaration));
    }

    [TestMethod]
    public void Properties_AnEmptyElementReadsAndWritesWithoutGeometry()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, string.Empty));

        Assert.IsNull(reading.Geometries.Get(reading.Tree.Shapes.Single()));
        AssertSpPr(string.Empty, GeometryTreeHarness.ShapeProperties(GeometryTreeHarness.Write(reading, out _)).Single(), "Nothing is invented");
    }

    // ---- the seam of chapter 10 ----

    [TestMethod]
    public void ContentSeam_AChildThatIsReadCountsAsKnownAndIsNotKeptByTheMapping()
    {
        var offered = new List<string>();
        ShapePropertiesChildReader content = (services, reader, shape) =>
        {
            offered.Add(reader.LocalName);
            if (reader.LocalName != "ln")
            {
                return false;
            }

            _ = reader.ReadRawElement(out _);
            return true;
        };

        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(
            GeometryTreeHarness.Sp(2, Xfrm + Ellipse + Line + "<a:effectLst/>"),
            content: content);

        CollectionAssert.AreEqual((string[])["ln", "effectLst"], offered, "The transform and the geometry are the mapping's; the others are offered to chapter 10.");
        PreservedPayload[] kept = [.. reading.Tree.Shapes.Single().Preserved.Where(static p => p.Kind == PreservedKind.Element && p.LocalName is "ln" or "effectLst")];
        Assert.AreEqual(1, kept.Length, "The line was taken by chapter 10; only the effects were kept.");
        Assert.AreEqual("effectLst", kept[0].LocalName);
        Assert.AreEqual(PreservedAnchor.BeforeChild(3), kept[0].Anchor, "Transform, geometry and line are the three known children in front of it.");
    }

    [TestMethod]
    public void ContentSeam_AChildThatIsDeclinedIsKeptAtItsAnchor()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(
            GeometryTreeHarness.Sp(2, Xfrm + Ellipse + Line),
            content: static (_, _, _) => false);

        PreservedPayload line = reading.Tree.Shapes.Single().Preserved.Single(static p => p.Kind == PreservedKind.Element && p.LocalName == "ln");
        Assert.AreEqual(PreservedAnchor.BeforeChild(2), line.Anchor);
    }

    [TestMethod]
    public void ContentSeam_TheWriterOfChapter10RunsBehindTheGeometryAndBeforeTheKeptChildren()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, Xfrm + Ellipse + "<a:effectLst/>"));

        XElement written = GeometryTreeHarness.Write(
            reading,
            static (services, shape) =>
            {
                services.Writer.StartElement("a", "ln");
                services.Writer.EndElement();
                return true;
            },
            out _);

        AssertSpPr(Xfrm + Ellipse + "<a:ln/><a:effectLst/>", GeometryTreeHarness.ShapeProperties(written).Single(), "Transform, geometry, the content of chapter 10, then what was kept");
    }

    // ---- reports ----

    [TestMethod]
    public void MissingTransform_IsReportedForAShapeThatIsNotAPlaceholder()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, Ellipse) + GeometryTreeHarness.Sp(3, Xfrm + Ellipse), reportMissingTransform: true);

        CollectionAssert.AreEqual((string[])["PS0903"], reading.Codes, "One shape has no a:xfrm; the other has one.");
    }

    [TestMethod]
    public void MissingTransform_IsNotReportedForAPlaceholder()
    {
        const string Placeholder = "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Title\"/><p:cNvSpPr/><p:nvPr><p:ph type=\"title\"/></p:nvPr></p:nvSpPr><p:spPr/></p:sp>";
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(Placeholder, reportMissingTransform: true);

        Assert.AreEqual(string.Empty, string.Join(", ", reading.Codes), "A placeholder inherits its frame.");
    }

    // ---- pictures ----

    private static string Pic(string spPr, string nvPr = "<p:nvPr/>")
    {
        return "<p:pic><p:nvPicPr><p:cNvPr id=\"4\" name=\"Picture 3\"/><p:cNvPicPr/>" + nvPr + "</p:nvPicPr>"
            + "<p:blipFill><a:blip r:embed=\"rId2\"/><a:srcRect l=\"10000\" t=\"10000\" r=\"10000\" b=\"10000\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill><p:spPr>" + spPr + "</p:spPr></p:pic>";
    }

    [TestMethod]
    public void Picture_CroppedToAnEllipse_IsReadAndWrittenThroughTheMapping()
    {
        string input = Xfrm + Ellipse;
        PictureRun first = ReadPicture(Pic(input));

        var frame = (PictureFrame)first.Tree.Shapes.Single();
        Assert.AreEqual(PresetShape.Ellipse, ((PresetGeometry)first.Geometries.Get(frame)!).Preset);
        Assert.IsNotNull(frame.Fill.SourceRect, "The crop is the fill's; the geometry is the outline.");

        foreach (bool seam in s_seamModes)
        {
            XElement written = WritePictures(first, seam);
            XElement pic = written.Elements(XName.Get("pic", P)).Single();
            AssertSpPr(input, pic.Element(XName.Get("spPr", P))!, "The picture outline, seam " + seam);

            Assert.IsNotNull(pic.Element(XName.Get("blipFill", P))!.Element(XName.Get("srcRect", A)), "The crop is written too.");

            // The second read finds the same ellipse.
            PictureRun second = ReadPicture(string.Concat(written.Elements(XName.Get("pic", P))), first.Relationships, first.Presentation, first.ImageId);
            Assert.AreEqual(PresetShape.Ellipse, ((PresetGeometry)second.Geometries.Get(second.Tree.Shapes.Single())!).Preset);
            Assert.AreEqual(string.Empty, string.Join(", ", second.Codes.Where(static code => code != "PS0903")));
        }
    }

    [TestMethod]
    public void Picture_WithCustomGeometry_KeepsIt()
    {
        string input = Xfrm + Triangle;
        PictureRun run = ReadPicture(Pic(input));

        Assert.IsInstanceOfType<CustomGeometry>(run.Geometries.Get(run.Tree.Shapes.Single()));
        foreach (bool seam in s_seamModes)
        {
            AssertSpPr(input, GeometryTreeHarness.ShapePropertiesOf(WritePictures(run, seam), "pic").Single(), "The custom outline of a picture, seam " + seam);
        }
    }

    [TestMethod]
    public void Picture_KeepsTheContentOfChapter10InPlace()
    {
        string input = Xfrm + Ellipse + Line + "<a:effectLst/>";
        PictureRun run = ReadPicture(Pic(input));

        foreach (bool seam in s_seamModes)
        {
            XElement pic = WritePictures(run, seam).Elements(XName.Get("pic", P)).Single();
            AssertSpPr(input, pic.Element(XName.Get("spPr", P))!, "seam " + seam);
            Assert.IsNull(pic.Element(XName.Get("effectLst", A)), "Nothing of p:spPr lands among the children of p:pic.");
        }
    }

    [TestMethod]
    public void Picture_ReadWithoutGeometry_IsWrittenWithoutIt()
    {
        PictureRun run = ReadPicture(Pic(Xfrm));

        foreach (bool seam in s_seamModes)
        {
            AssertSpPr(Xfrm, GeometryTreeHarness.ShapePropertiesOf(WritePictures(run, seam), "pic").Single(), "A file that had no geometry keeps none, seam " + seam);
        }
    }

    [TestMethod]
    public void Picture_MadeInMemory_GetsARectangle()
    {
        foreach (bool seam in s_seamModes)
        {
            PictureRun run = ReadPicture(string.Empty);
            _ = NewPicture(run);

            XElement spPr = GeometryTreeHarness.ShapePropertiesOf(WritePictures(run, seam), "pic").Single();

            AssertSpPr("<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>", spPr, "A new picture is a rectangle, seam " + seam);
        }
    }

    [TestMethod]
    public void Picture_MadeInMemory_KeepsTheGeometryItWasGiven()
    {
        PictureRun run = ReadPicture(string.Empty);
        PictureFrame frame = NewPicture(run);
        run.Geometries.Set(frame, PresetGeometry.Create(PresetShape.Ellipse));

        AssertSpPr(Ellipse, GeometryTreeHarness.ShapePropertiesOf(WritePictures(run, useContentSeam: true), "pic").Single(), "The ellipse of the table, not the default");
    }

    [TestMethod]
    public void Picture_InAPlaceholder_WithoutGeometry_InheritsItsOutline()
    {
        PictureRun run = ReadPicture(Pic(string.Empty, "<p:nvPr><p:ph type=\"pic\" idx=\"13\"/></p:nvPr>"));

        foreach (bool seam in s_seamModes)
        {
            AssertSpPr(string.Empty, GeometryTreeHarness.ShapePropertiesOf(WritePictures(run, seam), "pic").Single(), "A placeholder picture has no outline of its own, seam " + seam);
        }

    }

    // ---- picture harness ----

    private sealed class PictureRun
    {
        public required ShapeTree Tree { get; init; }

        public required NonVisualPropertiesReader NonVisual { get; init; }

        public required PicReader Pictures { get; init; }

        public required ShapeTransformTable Transforms { get; init; }

        public required ShapeGeometryTable Geometries { get; init; }

        public required Presentation Presentation { get; init; }

        public required BlobId ImageId { get; init; }

        public required RelationshipCollection Relationships { get; init; }

        public required string[] Codes { get; init; }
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

    private static string Namespaces()
    {
        return " xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\"";
    }

    private const string Header =
        "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
        + "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>";

    // Reads pictures with the reader of p:spPr of the mapping registered for p:pic, as production registers it.
    private static PictureRun ReadPicture(string content, RelationshipCollection? relationships = null, Presentation? presentation = null, BlobId? imageId = null)
    {
        string xml = "<p:sld" + Namespaces() + "><p:cSld><p:spTree>" + Header + content + "</p:spTree></p:cSld></p:sld>";
        presentation ??= Presentation.Create(new CreateOptions { IdSeed = s_seed });
        BlobId image = imageId ?? presentation.Blobs.Add(Png(200, 100));
        if (relationships is null)
        {
            relationships = new RelationshipCollection(PartName.Parse(SlidePart));
            _ = relationships.Add(ImageType, "../media/image1.png", TargetMode.Internal, "rId2");
        }

        var host = new RelationshipBlipHost(
            relationships,
            part => string.Equals(part.Value, ImagePart, StringComparison.Ordinal) ? new ImageReference(image, "image/png", ImagePart) : null);

        var sink = new CollectingDiagnosticsSink();
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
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
        var geometries = new ShapeGeometryTable();
        var seams = new ShapeTreeSeams();
        nonVisual.Register(seams);
        pictures.Register(seams);
        GeometryMapping.Register(seams, transforms, geometries, reportMissingTransform: false);

        _ = new ShapeTreeReader(context, reader, recorder, preserver: null, seams).Read(tree);
        while (reader.Read())
        {
        }

        recorder.Complete();
        return new PictureRun
        {
            Tree = tree,
            NonVisual = nonVisual,
            Pictures = pictures,
            Transforms = transforms,
            Geometries = geometries,
            Presentation = presentation,
            ImageId = image,
            Relationships = relationships,
            Codes = [.. sink.Diagnostics.Select(static d => d.Code.Value)],
        };
    }

    // A picture that was not read: it has a fill with an image and nothing else.
    private static PictureFrame NewPicture(PictureRun run)
    {
        var frame = PictureFrame.CreateNew(new Blip(new ImageReference(run.ImageId, "image/png", ImagePart)));
        run.Tree.Shapes.Add(frame);
        frame.ApplyDefaultName();
        return frame;
    }

    private static XElement WritePictures(PictureRun run, bool useContentSeam)
    {
        var host = new RelationshipBlipWriteHost(run.Relationships, image => image.Id == run.ImageId ? PartName.Parse(ImagePart) : null);
        var pictures = new PicWriter(host, run.Pictures);
        var seams = new ShapeTreeWriteSeams();
        if (useContentSeam)
        {
            seams.ShapePropertiesContent = GeometryMapping.CreateContentWriter();
        }

        pictures.Register(seams);
        var state = new ShapeReadState { NonVisual = run.NonVisual, Transforms = run.Transforms, Geometries = run.Geometries };
        var shapeTreeWriter = new ShapeTreeWriter(seams, state);

        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart))
        {
            PagePartLayout layout = PagePartLayout.Empty;
            var emitter = new PreservedXmlEmitter(scope, layout.MceContext, SlidePart);
            AlternateContentSave save = layout.AlternateContent.PrepareSave(CommonSlideDataMapper.DefaultCanonical, scope, SlidePart);
            var session = new PageWriteSession(writer, emitter, save, ExtensionListHandler.Default, layout, shapeTreeWriter);
            shapeTreeWriter.Plan(session, run.Tree);
            var namespaces = new NamespaceOrder("p", P);
            _ = namespaces.UseKnown("a");
            _ = namespaces.UseKnown("r");
            shapeTreeWriter.RegisterNamespaces(namespaces, run.Tree);
            pictures.RegisterNamespaces(namespaces, run.Tree);
            emitter.StartRoot(writer, "sld", namespaces);
            writer.StartElement("p", "cSld");
            session.WriteShapeTree(run.Tree);
            writer.EndElement();
            writer.EndElement();
            writer.Complete();
        }

        stream.Position = 0;
        using var text = new StreamReader(stream, Encoding.UTF8);
        return XElement.Parse(text.ReadToEnd()).Descendants(XName.Get("spTree", P)).Single();
    }
}

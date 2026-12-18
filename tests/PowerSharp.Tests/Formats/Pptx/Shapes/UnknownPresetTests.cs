// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Shapes;

/// <summary>
/// Tests of unknown preset tokens (T09.05.03, FR-SHP-087): an <c>a:prstGeom@prst</c> that is not one of the 187 tokens of ECMA-376 Part 1 section 20.1.10.56 reads as <see cref="PresetShape.Unknown"/> with
/// <see cref="PresetGeometry.RawToken"/> and PS0906, evaluates as <c>rect</c> (a closed path from the corner (0, 0) to (w, 0), (w, h) and (0, h), definition of <c>rect</c> in ECMA-376
/// <c>presetShapeDefinitions.xml</c>) and is written back with the token unchanged.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-087")]
public sealed class UnknownPresetTests
{
    private static string RoundTrip(string prstGeom, out string[] readCodes, out string[] writeCodes)
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, prstGeom));
        readCodes = reading.Codes;
        XElement written = GeometryTreeHarness.Write(reading, out writeCodes);
        return GeometryTreeHarness.Content(GeometryTreeHarness.ShapeProperties(written).Single());
    }

    private static PresetGeometry ReadGeometry(string prstGeom)
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, prstGeom));
        Shape shape = reading.Tree.Descendants().OfType<Shape>().Single();
        return (PresetGeometry)reading.Geometries.Get(shape)!;
    }

    // ---- read, write ----

    [TestMethod]
    public void RoundTrip_FutureShape_IsWrittenBackWithItsTokenAndItsAdjustValues()
    {
        string written = RoundTrip(
            "<a:prstGeom prst=\"futureShape\"><a:avLst><a:gd name=\"adj\" fmla=\"val 7\"/><a:gd name=\"adj2\" fmla=\"val  -9\"/></a:avLst></a:prstGeom>",
            out string[] readCodes,
            out string[] writeCodes);

        Assert.AreEqual("<a:prstGeom prst=\"futureShape\"><a:avLst><a:gd name=\"adj\" fmla=\"val 7\"/><a:gd name=\"adj2\" fmla=\"val  -9\"/></a:avLst></a:prstGeom>", written);
        Assert.AreEqual("PS0906", string.Join(", ", readCodes), "The read reports the unknown token once.");
        Assert.IsEmpty(writeCodes, "The write has nothing to report.");
    }

    [TestMethod]
    public void RoundTrip_TheModelOfTheRead_IsUnknownWithTheRawToken()
    {
        PresetGeometry geometry = ReadGeometry("<a:prstGeom prst=\"futureShape\"/>");

        Assert.AreEqual(PresetShape.Unknown, geometry.Preset);
        Assert.AreEqual("futureShape", geometry.RawToken);
    }

    [TestMethod]
    [DataRow("RoundRect")]
    [DataRow("rect ")]
    [DataRow("")]
    [DataRow("a&amp;b&lt;c&gt;&quot;d")]
    [DataRow("caf\u00E9")]
    public void RoundTrip_TokensThatAreNotInTheSchema_AreWrittenBackAsTheyWere(string tokenMarkup)
    {
        // The markup is the escaped text of the attribute: the token as the XML parser delivers it must come back as the same text.
        string written = RoundTrip("<a:prstGeom prst=\"" + tokenMarkup + "\"/>", out string[] readCodes, out _);

        Assert.AreEqual("<a:prstGeom prst=\"" + tokenMarkup + "\"><a:avLst/></a:prstGeom>", written);
        Assert.AreEqual("PS0906", string.Join(", ", readCodes));
    }

    [TestMethod]
    public void RoundTrip_TwoUnknownTokensInOnePart_AreEachWrittenBack()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(
            GeometryTreeHarness.Sp(2, "<a:prstGeom prst=\"alpha\"/>") + GeometryTreeHarness.Sp(3, "<a:prstGeom prst=\"beta\"/>") + GeometryTreeHarness.Sp(4, "<a:prstGeom prst=\"rect\"/>"));

        XElement written = GeometryTreeHarness.Write(reading, out _);

        string[] tokens = [.. GeometryTreeHarness.ShapeProperties(written)
            .Select(static spPr => (string)spPr.Element(XName.Get("prstGeom", GeometryTreeHarness.A))!.Attribute("prst")!)];
        Assert.AreEqual("alpha|beta|rect", string.Join("|", tokens));
        Assert.AreEqual("PS0906, PS0906", string.Join(", ", reading.Codes));
    }

    [TestMethod]
    public void RoundTrip_AdjustingAnUnknownPreset_KeepsTheTokenAndWritesTheValue()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, "<a:prstGeom prst=\"futureShape\"><a:avLst/></a:prstGeom>"));
        Shape shape = reading.Tree.Descendants().OfType<Shape>().Single();
        reading.Geometries.Set(shape, ((PresetGeometry)reading.Geometries.Get(shape)!).WithAdjustment("depth", 3));

        XElement written = GeometryTreeHarness.Write(reading, out _);

        Assert.AreEqual(
            "<a:prstGeom prst=\"futureShape\"><a:avLst><a:gd name=\"depth\" fmla=\"val 3\"/></a:avLst></a:prstGeom>",
            GeometryTreeHarness.Content(GeometryTreeHarness.ShapeProperties(written).Single()));
    }

    [TestMethod]
    public void RoundTrip_ChangingAnUnknownPresetToAKnownOne_WritesTheKnownToken()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, "<a:prstGeom prst=\"futureShape\"/>"));
        Shape shape = reading.Tree.Descendants().OfType<Shape>().Single();
        reading.Geometries.Set(shape, ((PresetGeometry)reading.Geometries.Get(shape)!).WithPreset(PresetShape.Ellipse));

        XElement written = GeometryTreeHarness.Write(reading, out _);

        Assert.AreEqual("<a:prstGeom prst=\"ellipse\"><a:avLst/></a:prstGeom>", GeometryTreeHarness.Content(GeometryTreeHarness.ShapeProperties(written).Single()));
    }

    [TestMethod]
    public void Write_AnUnknownPresetMadeThroughTheApiWithoutAToken_IsWrittenAsRect()
    {
        // rect is what the geometry is evaluated as, so the written file draws what the model draws.
        var tree = new ShapeTree();
        var shape = new AutoShape();
        tree.Shapes.Add(shape);
        var geometries = new ShapeGeometryTable();
        geometries.Set(shape, PresetGeometry.Create(PresetShape.Unknown));

        XElement written = GeometryTreeHarness.Write(tree, geometries, out _);

        Assert.AreEqual("<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>", GeometryTreeHarness.Content(GeometryTreeHarness.ShapeProperties(written).Single()));
    }

    [TestMethod]
    public void Write_AnUnknownPresetMadeThroughTheApiWithAToken_IsWrittenWithIt()
    {
        var tree = new ShapeTree();
        var shape = new AutoShape();
        tree.Shapes.Add(shape);
        var geometries = new ShapeGeometryTable();
        geometries.Set(shape, new PresetGeometry(PresetShape.Unknown, [], "vendorShape"));

        XElement written = GeometryTreeHarness.Write(tree, geometries, out _);

        Assert.AreEqual("<a:prstGeom prst=\"vendorShape\"><a:avLst/></a:prstGeom>", GeometryTreeHarness.Content(GeometryTreeHarness.ShapeProperties(written).Single()));
    }

    // ---- the model ----

    [TestMethod]
    public void Model_ARawTokenOnAKnownPreset_IsIgnored_SoTheTokenIsTheOnesOwn()
    {
        var geometry = new PresetGeometry(PresetShape.Ellipse, [], "futureShape");

        Assert.IsNull(geometry.RawToken);
        Assert.AreEqual(PresetGeometry.Create(PresetShape.Ellipse), geometry);
        Assert.AreEqual(PresetGeometry.Create(PresetShape.Ellipse).GetHashCode(), geometry.GetHashCode());
    }

    [TestMethod]
    public void Model_UnknownPresetsWithDifferentTokens_AreDifferent()
    {
        Assert.AreNotEqual(new PresetGeometry(PresetShape.Unknown, [], "x"), new PresetGeometry(PresetShape.Unknown, [], "y"));
        Assert.AreEqual(new PresetGeometry(PresetShape.Unknown, [], "x"), new PresetGeometry(PresetShape.Unknown, [], "x"));
    }

    // ---- evaluation ----

    [TestMethod]
    public void Evaluate_AnUnknownTokenFromAFile_IsTheRectangleOfTheFrame()
    {
        PresetGeometry geometry = ReadGeometry("<a:prstGeom prst=\"futureShape\"><a:avLst><a:gd name=\"adj\" fmla=\"val 7\"/></a:avLst></a:prstGeom>");

        EvaluatedGeometry evaluated = GeometryEvaluator.Evaluate(geometry, new Length(2_000), new Length(1_000));

        IReadOnlyList<EvaluatedSegment> segments = evaluated.Paths.Single().Segments;
        Assert.HasCount(5, segments);
        Assert.AreEqual((SegmentKind.MoveTo, 0.0, 0.0), (segments[0].Kind, segments[0].X1, segments[0].Y1));
        Assert.AreEqual((SegmentKind.LineTo, 2_000.0, 0.0), (segments[1].Kind, segments[1].X1, segments[1].Y1));
        Assert.AreEqual((SegmentKind.LineTo, 2_000.0, 1_000.0), (segments[2].Kind, segments[2].X1, segments[2].Y1));
        Assert.AreEqual((SegmentKind.LineTo, 0.0, 1_000.0), (segments[3].Kind, segments[3].X1, segments[3].Y1));
        Assert.AreEqual(SegmentKind.Close, segments[4].Kind);
        Assert.AreEqual(new EvaluatedRect(0, 0, 2_000, 1_000), evaluated.PathBounds);
        Assert.AreEqual(new EvaluatedRect(0, 0, 2_000, 1_000), evaluated.TextRect, "The text rectangle of rect is the whole frame.");
        Assert.IsEmpty(evaluated.Handles, "rect has no adjust handles.");
        Assert.IsEmpty(evaluated.ConnectionSites.Skip(4), "rect has four connection sites.");
        Assert.HasCount(4, evaluated.ConnectionSites);
    }

    [TestMethod]
    public void Evaluate_AnUnknownTokenWithoutAFrame_IsAnEmptyRectangleAtTheOrigin()
    {
        EvaluatedGeometry evaluated = GeometryEvaluator.Evaluate(new PresetGeometry(PresetShape.Unknown, [], "futureShape"), Length.Zero, Length.Zero);

        Assert.AreEqual(new EvaluatedRect(0, 0, 0, 0), evaluated.PathBounds);
    }
}

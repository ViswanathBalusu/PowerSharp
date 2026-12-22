// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of <see cref="ShapeCollection.AddLine"/> (T09.08.03, FR-SHP-252): the line starts and ends at the given points in every direction, which is checked by evaluating the geometry and mapping its path to the slide, and the
/// flips are those that PowerPoint 2019 (16.0 build 20625) wrote for the same directions.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-252")]
public sealed class AddLineTests
{
    private const string LineStyle =
        "<p:style><a:lnRef idx=\"1\"><a:schemeClr val=\"accent1\"/></a:lnRef><a:fillRef idx=\"0\"><a:schemeClr val=\"accent1\"/></a:fillRef><a:effectRef idx=\"0\"><a:schemeClr val=\"accent1\"/></a:effectRef>"
        + "<a:fontRef idx=\"minor\"><a:schemeClr val=\"tx1\"/></a:fontRef></p:style>";

    [TestMethod]
    [DataRow(10L, 10L, 110L, 60L, null, null, DisplayName = "right and down")]
    [DataRow(110L, 60L, 10L, 10L, true, true, DisplayName = "left and up")]
    [DataRow(10L, 60L, 110L, 10L, null, true, DisplayName = "right and up")]
    [DataRow(110L, 10L, 10L, 60L, true, null, DisplayName = "left and down")]
    [DataRow(10L, 10L, 110L, 10L, null, null, DisplayName = "right")]
    [DataRow(110L, 10L, 10L, 10L, true, null, DisplayName = "left")]
    [DataRow(10L, 10L, 10L, 60L, null, null, DisplayName = "down")]
    [DataRow(10L, 60L, 10L, 10L, null, true, DisplayName = "up")]
    [DataRow(-10L, -20L, 30L, 40L, null, null, DisplayName = "from outside the slide")]
    [DataRow(5L, 5L, 5L, 5L, null, null, DisplayName = "a point")]
    public void TheLine_RunsFromTheStartToTheEnd(long fromX, long fromY, long toX, long toY, bool? flipHorizontal, bool? flipVertical)
    {
        var deck = new ShapeDeck();
        long version = deck.Presentation.Version;

        Connector line = deck.Slide.Shapes.Shapes.AddLine(At(fromX, fromY), At(toX, toY));

        Assert.AreEqual(version + 1, deck.Presentation.Version);
        Assert.AreEqual(flipHorizontal, line.Transform!.FlipHorizontal);
        Assert.AreEqual(flipVertical, line.Transform.FlipVertical);
        Assert.IsNull(line.Transform.Rotation);

        Length width = line.Transform.Extent!.Value.Width;
        Length height = line.Transform.Extent.Value.Height;
        EvaluatedPath path = GeometryEvaluator.Evaluate(line.Geometry, width, height).Paths.Single();
        Assert.AreEqual(2, path.Segments.Count);
        ShapeTransform toSlide = line.GetLocalToSlideTransform();
        Assert.AreEqual(((double)fromX, (double)fromY), toSlide.TransformPoint(path.Segments[0].X1, path.Segments[0].Y1), "start");
        Assert.AreEqual(((double)toX, (double)toY), toSlide.TransformPoint(path.Segments[1].X1, path.Segments[1].Y1), "end");
    }

    [TestMethod]
    public void ItIsAConnectorWithFreeEnds_WrittenAsPowerPointWritesALine()
    {
        var deck = new ShapeDeck();

        Connector line = deck.Slide.Shapes.Shapes.AddLine(At(127_000, 762_000), At(1_397_000, 127_000));

        Assert.AreEqual("Straight Connector 1", line.Name);
        Assert.AreEqual(2u, line.Id);
        Assert.IsNull(line.Start);
        Assert.IsNull(line.End);
        XElement written = NewShapeXml.WriteShapes(deck.Slide.Shapes).Single();
        Assert.AreEqual(XName.Get("cxnSp", NewShapeXml.P), written.Name);
        NewShapeXml.Child(written, "nvCxnSpPr").Remove();
        NewShapeXml.AssertContent(
            "<p:spPr><a:xfrm flipV=\"1\"><a:off x=\"127000\" y=\"127000\"/><a:ext cx=\"1270000\" cy=\"635000\"/></a:xfrm><a:prstGeom prst=\"line\"><a:avLst/></a:prstGeom></p:spPr>" + LineStyle,
            written,
            "The line");
    }

    [TestMethod]
    public void PointsOutsideTheCoordinateRange_AreRefused()
    {
        var deck = new ShapeDeck();
        ShapeCollection shapes = deck.Slide.Shapes.Shapes;
        long version = deck.Presentation.Version;
        long max = Length.MaxCoordinate.Emu;

        Assert.AreEqual("from", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shapes.AddLine(At(max + 1, 0), At(0, 0))).ParamName);
        Assert.AreEqual("to", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shapes.AddLine(At(0, 0), At(0, max + 1))).ParamName);
        Assert.AreEqual("to", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shapes.AddLine(At(-max, 0), At(max, 0))).ParamName, "Both points are valid and their distance is not.");

        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.AreEqual(0, shapes.Count);
    }
}

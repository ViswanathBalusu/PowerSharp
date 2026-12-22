// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.History;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of <see cref="ShapeCollection.AddConnector"/> (T09.29.02, FR-SHP-183). The connection sites of a rectangle are top, left, bottom, right (ECMA-376 presetShapeDefinitions), so the
/// frames below are worked out by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-183")]
public sealed class AddConnectorTests
{
    private const int Left = 1;
    private const int Right = 3;

    [TestMethod]
    [DataRow(ConnectorRouting.Straight, PresetShape.StraightConnector1)]
    [DataRow(ConnectorRouting.Elbow, PresetShape.BentConnector3)]
    [DataRow(ConnectorRouting.Curved, PresetShape.CurvedConnector3)]
    public void AddConnector_BetweenTwoSites_PassesThroughThem(ConnectorRouting routing, PresetShape preset)
    {
        (Slide slide, Shape a, Shape b) = TwoRectangles();

        Connector connector = slide.Shapes.Shapes.AddConnector(routing, ConnectorEndpoint.To(a, Right), ConnectorEndpoint.To(b, Left));

        Assert.AreSame(connector, slide.Shapes.Shapes[^1]);
        Assert.AreEqual(preset, ((PresetGeometry)connector.Geometry).Preset);
        Assert.AreEqual(new ConnectionEnd(a.Id, Right), connector.Start);
        Assert.AreEqual(new ConnectionEnd(b.Id, Left), connector.End);
        AssertFrame(connector, 1_000_000, 500_000, 2_000_000, 2_000_000, flipHorizontal: false, flipVertical: false);
    }

    [TestMethod]
    public void AddConnector_BetweenFreePointsGoingBack_IsFlippedAndUnglued()
    {
        (Slide slide, _, _) = TwoRectangles();

        Connector connector = slide.Shapes.Shapes.AddConnector(ConnectorRouting.Straight, ConnectorEndpoint.At(At(900, 700)), ConnectorEndpoint.At(At(100, 200)));

        Assert.IsNull(connector.Start);
        Assert.IsNull(connector.End);
        AssertFrame(connector, 100, 200, 800, 500, flipHorizontal: true, flipVertical: true);
    }

    [TestMethod]
    public void AddConnector_FromASiteToAPoint_EndsAtBoth()
    {
        (Slide slide, Shape a, _) = TwoRectangles();

        Connector connector = slide.Shapes.Shapes.AddConnector(ConnectorRouting.Straight, ConnectorEndpoint.To(a, Right), ConnectorEndpoint.At(At(2_000_000, 900_000)));

        Assert.IsNotNull(connector.Start);
        Assert.IsNull(connector.End);
        AssertFrame(connector, 1_000_000, 500_000, 1_000_000, 400_000, flipHorizontal: false, flipVertical: false);
    }

    [TestMethod]
    public void AddConnector_IsOneUndoStep()
    {
        (Slide slide, Shape a, Shape b) = TwoRectangles();
        PresentationHistory history = slide.HomePresentation.EnableHistory(HistoryOptions.Default);

        _ = slide.Shapes.Shapes.AddConnector(ConnectorRouting.Elbow, ConnectorEndpoint.To(a, Right), ConnectorEndpoint.To(b, Left));

        Assert.AreEqual(1, history.ChangeSets.Count);
        _ = history.Undo();
        Assert.AreEqual(2, slide.Shapes.Shapes.Count);
    }

    [TestMethod]
    public void AddConnector_WrongEnds_ThrowAndAddNothing()
    {
        (Slide slide, Shape a, _) = TwoRectangles();
        (_, Shape other, _) = TwoRectangles();
        var free = ConnectorEndpoint.At(At(0, 0));
        ShapeCollection shapes = slide.Shapes.Shapes;

        _ = Assert.ThrowsExactly<ArgumentException>(() => shapes.AddConnector(ConnectorRouting.Straight, ConnectorEndpoint.To(other, 0), free));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shapes.AddConnector(ConnectorRouting.Straight, free, ConnectorEndpoint.To(a, 4)));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shapes.AddConnector((ConnectorRouting)9, free, free));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ConnectorEndpoint.To(a, -1));
        Assert.AreEqual(2, shapes.Count);
    }

    private static Point2D At(long x, long y)
    {
        return new Point2D(new Length(x), new Length(y));
    }

    // Rectangles of 1,000,000 EMU at (0, 0) and (3,000,000, 2,000,000).
    private static (Slide Slide, Shape A, Shape B) TwoRectangles()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = new Guid("7d0c6a3e-5f0d-4a3b-9a55-2b1f4c6d8e90") });
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        var size = new Size2D(new Length(1_000_000), new Length(1_000_000));
        Shape a = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(At(0, 0), size));
        Shape b = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(At(3_000_000, 2_000_000), size));
        return (slide, a, b);
    }

    private static void AssertFrame(Connector connector, long x, long y, long width, long height, bool flipHorizontal, bool flipVertical)
    {
        DeclaredTransform frame = connector.DeclaredTransform!;
        Assert.AreEqual(At(x, y), frame.Offset);
        Assert.AreEqual(new Size2D(new Length(width), new Length(height)), frame.Extent);
        Assert.AreEqual(flipHorizontal, frame.FlipHorizontal ?? false);
        Assert.AreEqual(flipVertical, frame.FlipVertical ?? false);
    }
}

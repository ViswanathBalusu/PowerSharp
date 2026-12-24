// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Images.Compression;
using PowerSharp.Rendering.Tests.Scene.Tables;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Tests.Charts;

/// <summary>The shapes on a chart (T17.34.01). The charts are at (100, 50) and 500 by 300 points large.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-216")]
public sealed class ChartUserShapeRendererTests
{
    private static ChartShapeAnchor Relative(double left, double top, double right, double bottom)
    {
        return new ChartShapeAnchor(ChartShapeAnchorKind.RelativeSize, left, top, right, bottom, null, null);
    }

    private static T Plain<T>(T shape, byte red)
        where T : Shape
    {
        ShapeFormat format = shape switch
        {
            AutoShape one => one.Format,
            Connector one => one.Format,
            _ => throw new ArgumentException("No format", nameof(shape)),
        };
        format.Fill = ChartTestDeck.Solid(red);
        format.Line = new LineProperties(fill: Fill.None);
        return shape;
    }

    private static AutoShape AddBox(Chart chart, byte red, ChartShapeAnchor anchor)
    {
        ChartUserShapes drawing = chart.GetOrCreateUserShapes();
        AutoShape box = Plain(drawing.Shapes.AddAutoShape(PresetShape.Rectangle, default), red);
        drawing.SetAnchor(box, anchor);
        return box;
    }

    [TestMethod]
    public void RelativeAndAbsoluteAnchors_AreAboveTheChart()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        _ = chart.SetTitle("Sales");
        string[] before = TableDrawing.List(deck.Build());
        _ = AddBox(chart, 1, Relative(0.1, 0.2, 0.5, 0.4));
        _ = AddBox(chart, 2, new ChartShapeAnchor(ChartShapeAnchorKind.AbsoluteSize, 0.5, 0.5, null, null, Length.FromPoints(40), Length.FromPoints(20)));

        string[] after = TableDrawing.List(deck.Build());

        // The clip keeps the shapes in the chart.
        CollectionAssert.AreEqual((string[])[.. before, "clip", "fill 150 110 200 60 r1", "fill 350 200 40 20 r2"], after);
        deck.Sink.AssertNone();
    }

    [TestMethod]
    public void AChartWithoutShapes_GivesTheSameList()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        string before = TestSceneEnvironment.Text(deck.Build());

        _ = chart.GetOrCreateUserShapes();

        Assert.AreEqual(before, TestSceneEnvironment.Text(deck.Build()));
    }

    [TestMethod]
    public void AnotherSizeOfTheChart_MovesWhatIsRelative()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        _ = AddBox(chart, 1, Relative(0.1, 0.2, 0.5, 0.4));
        _ = AddBox(chart, 2, new ChartShapeAnchor(ChartShapeAnchorKind.AbsoluteSize, 0.5, 0.5, null, null, Length.FromPoints(40), Length.FromPoints(20)));
        chart.Frame.Transform = new DeclaredTransform(null, new Primitives.Geometry.Size2D(Length.FromPoints(250), Length.FromPoints(150)), null, null, null);

        string[] list = TableDrawing.List(deck.Build());

        CollectionAssert.AreEqual((string[])["fill 125 80 100 30 r1", "fill 225 125 40 20 r2"], list[^2..]);
    }

    [TestMethod]
    public void AGroup_ScalesItsShapesIntoItsAnchor()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        ChartUserShapes drawing = chart.GetOrCreateUserShapes();
        AutoShape left = Plain(drawing.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(0, 0, 100, 50)), 1);
        AutoShape right = Plain(drawing.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(100, 50, 100, 50)), 2);
        GroupShape group = drawing.Shapes[0].Tree!.Group([left, right]);
        drawing.SetAnchor(group, Relative(0.2, 0, 0.4, 0.5));

        string[] list = TableDrawing.List(deck.Build());

        // 200 by 100 points become 100 by 150.
        CollectionAssert.AreEqual((string[])["fill 200 50 50 75 r1", "fill 250 125 50 75 r2"], list[^2..]);
        deck.Sink.AssertNone();
    }

    [TestMethod]
    public void AHiddenShape_IsNotDrawn_AndADamagedOneStopsNoOther()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        AddBox(chart, 1, Relative(0, 0, 0.1, 0.1)).IsHidden = true;
        _ = AddBox(chart, 2, Relative(0, 0, 0.1, 0.1));

        string[] list = TableDrawing.List(deck.Build());

        Assert.DoesNotContain("fill 100 50 50 30 r1", list);
        Assert.AreEqual("fill 100 50 50 30 r2", list[^1]);
    }

    [TestMethod]
    public void TheThemeOfTheChart_ColorsItsShapes()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        chart.LoadThemeOverride(new ThemeOverride { Colors = new ColorScheme { Accent2 = ColorSpec.FromSrgb(77, 0, 0) } });
        AddBox(chart, 1, Relative(0, 0, 0.1, 0.1)).Format.Fill = Fill.Solid(ColorSpec.FromScheme(SchemeColor.Accent2));

        Assert.AreEqual("fill 100 50 50 30 r77", TableDrawing.List(deck.Build())[^1]);
    }

    [TestMethod]
    public void AChartInATurnedGroup_StaysUprightWithItsShapes()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        _ = AddBox(chart, 1, Relative(0, 0, 0.1, 0.1));
        AutoShape other = TestSceneEnvironment.AddBox(deck.Slide.Shapes.Shapes, "other", 100, 50, 500, 300);
        GroupShape group = deck.Slide.Shapes.Group([other, chart.Frame]);
        group.Transform = group.Transform! with { Rotation = Angle.FromDegrees(90) };

        Assert.Contains("fill 100 50 50 30 r1", TableDrawing.List(deck.Build()));
    }

    [TestMethod]
    public void EveryKind_IsTheCommittedList()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        chart.Format.Fill = ChartTestDeck.Solid(9);
        ChartUserShapes drawing = chart.GetOrCreateUserShapes();
        AutoShape note = Plain(drawing.Shapes.AddTextBox(default, "Best quarter"), 1);
        drawing.SetAnchor(note, Relative(0.1, 0.1, 0.4, 0.2));
        Connector line = drawing.Shapes.AddLine(new Primitives.Geometry.Point2D(Length.FromPoints(200), Length.FromPoints(150)), new Primitives.Geometry.Point2D(Length.FromPoints(100), Length.FromPoints(60)));
        line.Format.Line = new LineProperties(width: Length.FromPoints(2), fill: ChartTestDeck.Solid(2));
        drawing.SetAnchor(line, Relative(0.2, 0.2, 0.4, 0.5));
        PictureFrame picture = drawing.Shapes.AddPicture(deck.Presentation.Images.Add(CompressionDeck.Png(2, 2)).Reference, TestSceneEnvironment.Box(0, 0, 30, 30));
        drawing.SetAnchor(picture, new ChartShapeAnchor(ChartShapeAnchorKind.AbsoluteSize, 0.8, 0.8, null, null, Length.FromPoints(30), Length.FromPoints(30)));
        AutoShape turned = Plain(drawing.Shapes.AddAutoShape(PresetShape.Rectangle, default), 3);
        turned.Transform = new DeclaredTransform(null, null, Angle.FromDegrees(90), null, null);
        drawing.SetAnchor(turned, Relative(0.5, 0.5, 0.7, 0.6));

        ScenePage page = deck.Build(new RenderOptions { Structure = StructureMode.Tagged });

        TestSceneEnvironment.AssertSnapshot(page, "kinds");
        deck.Sink.AssertNone();

        // The layout has an element of its own.
        Assert.ContainsSingle(static element => element.Ref.ToString().StartsWith("slide:", StringComparison.Ordinal), page.Metrics.Elements, "The shapes are a part of the chart.");
    }
}

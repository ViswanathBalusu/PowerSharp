// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Tables;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Tables;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;

namespace PowerSharp.Rendering.Tests.Scene.Metrics;

/// <summary>The bounds of the elements of a page (T24.16.01, FR-SCN-450, FR-SCN-454). The expected values follow from spec 24 section 6.18.</summary>
[TestClass]
public sealed class ElementMetricsTests
{
    private static readonly ColorSpec s_color = ColorSpec.FromSrgb(200, 0, 0);

    [TestMethod]
    public void TurnedRectangle_HasTheBoundsOfItsCorners()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AddBox(scene, 100, 100, 200, 100);
        shape.Transform = shape.Transform! with { Rotation = Angle.FromDegrees(30) };

        ElementMetrics metrics = Get(scene, shape);

        // Around the center (200, 150): 200 cos 30 + 100 sin 30 wide and 200 sin 30 + 100 cos 30 high.
        double width = (200 * Math.Cos(Math.PI / 6)) + 50;
        double height = 100 + (100 * Math.Cos(Math.PI / 6));
        AssertBounds(200 - (width / 2), 150 - (height / 2), width, height, metrics.GeometryBounds);
        AssertBounds(200 - (width / 2), 150 - (height / 2), width, height, metrics.VisualBounds);
        Assert.AreEqual(metrics.GeometryBounds, metrics.Outline!.Bounds);
        Assert.AreEqual(ElementKind.Shape, metrics.Kind);
    }

    /// <summary>Half of 8 points, times the miter limit up to 10.</summary>
    [TestMethod]
    [DataRow(null, 4)]
    [DataRow(3.0, 12)]
    [DataRow(20.0, 40)]
    public void Line_ReachesOutByHalfOfItsWidth(double? miterLimit, double around)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AddBox(scene, 100, 100, 200, 100);
        shape.Format.Line = new LineProperties
        {
            Width = Length.FromPoints(8),
            Fill = Fill.Solid(s_color),
            Join = miterLimit is { } limit ? new MiterJoin(Ratio.FromFraction(limit)) : new RoundJoin(),
        };

        ElementMetrics metrics = Get(scene, shape);

        AssertBounds(100, 100, 200, 100, metrics.GeometryBounds);
        AssertBounds(100 - around, 100 - around, 200 + (2 * around), 100 + (2 * around), metrics.VisualBounds);
    }

    /// <summary>A long and wide head of a 6 point line is 5 widths long and wide.</summary>
    [TestMethod]
    public void Arrowhead_WidensALevelLine()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Connector line = scene.Presentation.Slides[0].Shapes.Shapes.AddConnector(ConnectorRouting.Straight, ConnectorEndpoint.At(new Point2D(Length.FromPoints(100), Length.FromPoints(100))), ConnectorEndpoint.At(new Point2D(Length.FromPoints(300), Length.FromPoints(100))));
        line.Format.Line = new LineProperties
        {
            Width = Length.FromPoints(6),
            Fill = Fill.Solid(s_color),
            Join = new RoundJoin(),
            Tail = new LineEnd(LineEndType.Triangle, LineEndSize.Large, LineEndSize.Large),
        };

        ElementMetrics metrics = Get(scene, line);

        AssertBounds(100, 100, 200, 0, metrics.GeometryBounds);
        AssertBounds(97, 85, 206, 30, metrics.VisualBounds);
        Assert.AreEqual(ElementKind.Connector, metrics.Kind);
    }

    [TestMethod]
    public void OuterShadow_ReachesAsFarAsItsOffsetAndBlur()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AddBox(scene, 100, 100, 200, 100);
        shape.Format.Effects = new EffectList(OuterShadow: new OuterShadow(s_color, Length.FromPoints(4), Length.FromPoints(10), default, Ratio.FromPercent(100), Ratio.FromPercent(100), default, default, RectAlignment.TopLeft, false));

        // Moved right by 10 and grown by its blur of 4.
        AssertBounds(100, 96, 214, 108, Get(scene, shape).VisualBounds);
    }

    [TestMethod]
    public void Group_ComesBeforeItsChildren_AndReachesAsFar()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape first = AddBox(scene, 0, 0, 100, 50);
        AutoShape second = AddBox(scene, 200, 100, 100, 50);
        second.Format.Line = new LineProperties { Width = Length.FromPoints(10), Fill = Fill.Solid(s_color), Join = new RoundJoin() };
        AutoShape hidden = AddBox(scene, 0, 0, 10, 10);
        hidden.IsHidden = true;
        GroupShape group = scene.Presentation.Slides[0].Shapes.Group([first, second]);

        SceneMetrics metrics = scene.BuildSlide(0).Metrics;

        string[] expected = [ElementRef.Of(group).ToString(), ElementRef.Of(first).ToString(), ElementRef.Of(second).ToString()];
        CollectionAssert.AreEqual(expected, metrics.Elements.Select(static element => element.Ref.ToString()).ToArray());
        Assert.AreEqual("0 1 2", string.Join(' ', metrics.Elements.Select(static element => element.ZIndex)));
        AssertBounds(0, 0, 300, 150, metrics.Elements[0].GeometryBounds);
        AssertBounds(0, 0, 305, 155, metrics.Elements[0].VisualBounds);
        Assert.IsNull(metrics.Find(ElementRef.Of(hidden)));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => metrics.Find(null!));
    }

    [TestMethod]
    public void Table_HasTheSizeOfItsCells_WhichFollowIt()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100, 50], [40], frameWidth: 400);

        SceneMetrics metrics = TableDrawing.Build(deck).Metrics;

        ElementMetrics[] elements = [.. metrics.Elements.SkipWhile(static element => element.Kind != ElementKind.Table)];
        AssertBounds(100, 50, 150, 40, elements[0].GeometryBounds);
        Assert.AreEqual("Table Part Part", string.Join(' ', elements.Select(static element => element.Kind)));
        AssertBounds(200, 50, 50, 40, metrics.Find(ElementRef.Of(table[0, 1]))!.GeometryBounds);
    }

    /// <summary>The second slide draws the shapes of the layout from the cache.</summary>
    [TestMethod]
    public void Cache_ChangesNoMetrics()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        _ = TestSceneEnvironment.AddBox(scene.Presentation.Layouts[0].Shapes.Shapes, "decoration", 10, 10);
        _ = AddBox(scene, 100, 100, 200, 100);
        using var cached = RenderSession.Create(scene.Presentation, null, scene.Fonts);
        using var plain = RenderSession.Create(scene.Presentation, null, scene.Fonts, null, CacheSwitch.Disabled);

        foreach (PageRef page in cached.GetPages(PageSelection.AllSlides))
        {
            ElementMetrics[] expected = [.. plain.BuildPage(page).Metrics.Elements];
            CollectionAssert.AreEqual(expected, cached.BuildPage(page).Metrics.Elements.ToArray());
            Assert.HasCount(page.Index == 0 ? 2 : 1, expected);
        }
    }

    /// <summary>Checkers and the PDF export need the place of figures and tables.</summary>
    [TestMethod]
    public void Figures_HaveTheVisualBoundsInTheirTags()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AddBox(scene, 100, 100, 200, 100);
        shape.Format.Line = new LineProperties { Width = Length.FromPoints(10), Fill = Fill.Solid(s_color), Join = new RoundJoin() };

        ScenePage page = scene.BuildSlide(0, new RenderOptions { Structure = StructureMode.Tagged });

        var tag = (Graphics.Tags.StructureTag)page.DisplayList.Resources[page.Commands(Graphics.Commands.Opcode.BeginTag).Last().AsBeginTag().Tag];
        AssertBounds(95, 95, 210, 110, tag.BoundingBox!.Value);
    }

    private static AutoShape AddBox(TestSceneEnvironment scene, double x, double y, double width, double height)
    {
        AutoShape shape = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box", x, y, width, height);
        shape.Format.Line = new LineProperties { Fill = new NoFill() };
        return shape;
    }

    private static ElementMetrics Get(TestSceneEnvironment scene, Shape shape)
    {
        return scene.BuildSlide(0).Metrics.Find(ElementRef.Of(shape))!;
    }

    private static void AssertBounds(double x, double y, double width, double height, RectangleF actual)
    {
        Assert.AreEqual(x, actual.X, 0.01, actual.ToString());
        Assert.AreEqual(y, actual.Y, 0.01, actual.ToString());
        Assert.AreEqual(width, actual.Width, 0.01, actual.ToString());
        Assert.AreEqual(height, actual.Height, 0.01, actual.ToString());
    }
}

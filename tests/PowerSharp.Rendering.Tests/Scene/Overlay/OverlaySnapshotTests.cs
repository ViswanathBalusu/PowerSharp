// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formatting;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Overlay;

/// <summary>An overlay with numbered marks (T24.17.03, FR-SCN-432, FR-SCN-525).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-432")]
[Requirement("FR-SCN-525")]
public sealed class OverlaySnapshotTests
{
    [TestMethod]
    [DataRow("group")]
    [DataRow("rotated")]
    [DataRow("offPage")]
    [DataRow("all")]
    public void Badges_AreAtTheCornersOfTheVisualBounds(string name)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ShapeCollection shapes = scene.Presentation.Slides[0].Shapes.Shapes;
        bool all = name == "all";
        if (all || name == "group")
        {
            AddGroup(shapes);
        }

        if (all || name == "rotated")
        {
            AutoShape turned = AddOutlined(shapes, "rotated", x: 300, y: 200);
            turned.Transform = turned.Transform! with { Rotation = Angle.FromDegrees(30) };
        }

        if (all || name == "offPage")
        {
            _ = AddOutlined(shapes, "off the page", x: -40, y: 510);
        }

        ScenePage page = scene.BuildSlide(0, new RenderOptions { Overlay = new FakeMarkOverlay() });

        TestSceneEnvironment.AssertSnapshot(page, name);
        AssertBadges(page);
        scene.Sink.AssertNone("PS2405");

        // The marks are no elements themselves.
        Assert.AreEqual(all ? 5 : name == "group" ? 3 : 1, page.Metrics.Elements.Count);
        ScenePage plain = scene.BuildSlide(0);
        CollectionAssert.AreEqual(plain.Metrics.Elements.ToList(), page.Metrics.Elements.ToList());
    }

    [TestMethod]
    public void TheFixture_HasTheCasesThatMatter()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ShapeCollection shapes = scene.Presentation.Slides[0].Shapes.Shapes;
        AddGroup(shapes);
        AutoShape turned = AddOutlined(shapes, "rotated", x: 300, y: 200);
        turned.Transform = turned.Transform! with { Rotation = Angle.FromDegrees(30) };
        _ = AddOutlined(shapes, "off the page", x: -40, y: 510);

        IReadOnlyList<ElementMetrics> elements = scene.BuildSlide(0).Metrics.Elements;

        Assert.AreEqual(ElementKind.Group, elements[0].Kind);
        Assert.AreNotEqual(elements[3].GeometryBounds, elements[3].VisualBounds, "The line reaches out of the outline.");
        Assert.IsGreaterThan(100f, elements[3].GeometryBounds.Width);
        Assert.IsGreaterThan(0f, elements[4].OffPageFraction);
        Assert.IsLessThan(1f, elements[4].OffPageFraction);
    }

    // Reads the badges back from the commands of the page.
    private static void AssertBadges(ScenePage page)
    {
        Command draw = page.Commands(Opcode.DrawList)[^1];
        SubList marks = page.DisplayList.Resources.SubLists[draw.AsDrawList(page.DisplayList.Payloads).SubList];
        var corners = new List<PointF>();
        var numbers = new List<string>();
        foreach (Command command in marks.Commands)
        {
            if (command.Opcode == Opcode.FillPath)
            {
                RectangleF box = page.DisplayList.Resources.Paths[command.AsFillPath().Path].Bounds;
                Assert.AreEqual(FakeMarkOverlay.Height, box.Height, 1e-3f);
                corners.Add(new PointF(box.Left, box.Top));
            }
            else if (command.Opcode == Opcode.DrawGlyphRun)
            {
                numbers.Add(((GlyphRun)page.DisplayList.Resources.GlyphRuns[command.AsDrawGlyphRun(marks.Payloads).GlyphRun]).SourceText);
            }
        }

        CollectionAssert.AreEqual(page.Metrics.Elements.Select(static element => new PointF(element.VisualBounds.Left, element.VisualBounds.Top)).ToList(), corners);
        CollectionAssert.AreEqual(Enumerable.Range(1, corners.Count).Select(static i => i.ToString(CultureInfo.InvariantCulture)).ToList(), numbers);
    }

    private static void AddGroup(ShapeCollection shapes)
    {
        var group = new GroupShape();
        shapes.Add(group);
        _ = TestSceneEnvironment.AddBox(group.Shapes, "first child", x: 20, y: 30, width: 60, height: 40);
        _ = AddOutlined(group.Shapes, "second child", x: 110, y: 60);
        Rect2D child = TestSceneEnvironment.Box(20, 30, 190, 80);
        Rect2D box = TestSceneEnvironment.Box(40, 40, 380, 160);
        group.Transform = new DeclaredGroupTransform(new Point2D(box.X, box.Y), new Size2D(box.Width, box.Height), new Point2D(child.X, child.Y), new Size2D(child.Width, child.Height), null, null, null);
    }

    private static AutoShape AddOutlined(ShapeCollection shapes, string name, double x, double y)
    {
        AutoShape shape = TestSceneEnvironment.AddBox(shapes, name, x, y);
        shape.Format.Line = new LineProperties(Length.FromPoints(6), fill: Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)));
        return shape;
    }
}

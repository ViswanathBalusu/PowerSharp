// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Vision;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Vision;

/// <summary>What changed between two images of a slide (T38.05.08).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-175")]
public sealed class RenderDiffTests
{
    private static readonly VisionRenderOptions s_plain = new() { Marks = false };

    [TestMethod]
    public void AMovedShape_IsOutlinedWhereItWasAndWhereItIs()
    {
        using TestSceneEnvironment scene = MarkMapTests.CreateDeck(boxes: 2);
        Shape moved = scene.Presentation.Slides[0].Shapes.Shapes[1];
        VisionImage before = scene.Render(s_plain);
        PixelBounds old = before.Marks.Entries[1].Bounds;

        moved.Transform = moved.Transform! with { Offset = TestSceneEnvironment.Box(700, 400, 0, 0).Location };
        VisionImage after = scene.Render(s_plain);
        VisionDiff diff = before.RenderDiff(after);

        Assert.AreEqual(ElementRef.Of(moved), Assert.ContainsSingle(diff.ChangedRefs));
        Assert.HasCount(2, diff.Regions);
        AssertNear(old, diff.Regions[0]);
        AssertNear(after.Marks.Entries[1].Bounds, diff.Regions[1]);
        Assert.AreEqual(after.DeckVersion, diff.Image.DeckVersion);

        // The outline begins two pixels away from the region: a white line and then the color.
        using RasterImage pixels = VisionScene.Decode(diff.Image);
        PixelBounds region = diff.Regions[1];
        Assert.AreEqual((255, 0, 0), VisionScene.Pixel(pixels, region.X + 5, region.Y + 5));
        Assert.AreEqual((0xE6, 0x00, 0x7E), VisionScene.Pixel(pixels, region.X - 4, region.Y + 20));
    }

    [TestMethod]
    public void EqualImages_HaveNoRegion()
    {
        using TestSceneEnvironment scene = MarkMapTests.CreateDeck(boxes: 3);

        VisionDiff diff = scene.Render(s_plain).RenderDiff(scene.Render(s_plain));

        Assert.AreEqual(0, diff.ChangedPixels);
        Assert.IsEmpty(diff.Regions);
        Assert.IsEmpty(diff.ChangedRefs);
    }

    [TestMethod]
    public void TheTolerance_LeavesSmallDifferencesOut()
    {
        using TestSceneEnvironment scene = MarkMapTests.CreateDeck(boxes: 1);
        var box = (AutoShape)scene.Presentation.Slides[0].Shapes.Shapes[0];
        VisionImage before = scene.Render(s_plain);
        box.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(250, 0, 0));
        VisionImage after = scene.Render(s_plain);

        Assert.IsEmpty(before.RenderDiff(after).Regions);
        Assert.HasCount(1, before.RenderDiff(after, new VisionDiffOptions { Tolerance = 4 }).Regions);

        // The model did change.
        Assert.HasCount(1, before.RenderDiff(after).ChangedRefs);
    }

    [TestMethod]
    public void AddedRemovedAndGroupedShapes_AreListed()
    {
        using TestSceneEnvironment scene = MarkMapTests.CreateDeck(boxes: 4);
        ShapeTree tree = scene.Presentation.Slides[0].Shapes;
        Shape removed = tree.Shapes[0];
        Shape member = tree.Shapes[2];
        _ = tree.Group([tree.Shapes[1], member]);
        var removedRef = ElementRef.Of(removed);
        VisionImage before = scene.Render(s_plain);

        _ = tree.Shapes.Remove(removed);
        member.Transform = member.Transform! with { Rotation = Angle.FromDegrees(45) };
        AutoShape added = VisionScene.AddBox(scene.Presentation.Slides[0], "new", 600, 400, 50, 50);
        VisionDiff diff = before.RenderDiff(scene.Render(s_plain));

        Assert.AreEqual(string.Join(' ', ElementRef.Of(member), ElementRef.Of(added), removedRef), string.Join(' ', diff.ChangedRefs));
    }

    [TestMethod]
    public void ImagesThatCannotBeCompared_AreRefused()
    {
        using TestSceneEnvironment scene = MarkMapTests.CreateDeck(boxes: 1);
        VisionImage plain = scene.Render(s_plain);

        _ = Assert.Throws<ArgumentException>(() => plain.RenderDiff(scene.Render()));
        _ = Assert.Throws<ArgumentException>(() => plain.RenderDiff(scene.Render(s_plain with { MaxLongEdge = 100 })));
        _ = Assert.Throws<ArgumentException>(() => plain.RenderDiff(plain, new VisionDiffOptions { Tolerance = 255 }));
    }

    // The map rounds outward and pixels at an edge can differ by less than the tolerance.
    private static void AssertNear(PixelBounds expected, PixelBounds actual)
    {
        Assert.IsTrue(
            Math.Abs(expected.X - actual.X) <= 1 && Math.Abs(expected.Y - actual.Y) <= 1 && Math.Abs(expected.Right - actual.Right) <= 1 && Math.Abs(expected.Bottom - actual.Bottom) <= 1,
            expected + " and " + actual);
    }
}

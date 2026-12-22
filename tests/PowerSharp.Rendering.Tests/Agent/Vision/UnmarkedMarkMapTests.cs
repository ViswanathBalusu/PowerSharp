// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Vision;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Vision;

/// <summary>Images without marks and their maps (T38.05.09).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-178")]
public sealed class UnmarkedMarkMapTests
{
    [TestMethod]
    public void TheImage_IsThePlainSlide()
    {
        using TestSceneEnvironment scene = MarkMapTests.CreateDeck(boxes: 7);

        VisionImage image = scene.Render(new VisionRenderOptions { Marks = false });

        using RenderedImage plain = scene.Presentation.Slides[0].RenderToImage(new RasterOptions { Width = 1429, Height = 804, PreserveAspectRatio = false });
        using RasterImage pixels = VisionScene.Decode(image);
        for (int y = 0; y < pixels.Height; y++)
        {
            Assert.IsTrue(plain.Pixels.GetRowSpan(y)[..(4 * 1429)].SequenceEqual(pixels.GetRowSpan(y)[..(4 * 1429)]), "row " + y);
        }
    }

    [TestMethod]
    public void TheMap_IsThatOfTheMarkedImageWithoutBadges()
    {
        using TestSceneEnvironment scene = MarkMapTests.CreateDeck(boxes: 7);
        Shape turned = scene.Presentation.Slides[0].Shapes.Shapes[2];
        turned.Transform = turned.Transform! with { Rotation = Angle.FromDegrees(30) };

        MarkMap marked = scene.Render().Marks;
        MarkMap plain = scene.Render(new VisionRenderOptions { Marks = false }).Marks;

        Assert.IsTrue(marked.Entries.All(static entry => entry.Badge is not null));
        CollectionAssert.AreEqual(marked.Entries.Select(static entry => entry with { Badge = null }).ToArray(), plain.Entries.ToArray());
    }

    [TestMethod]
    public void TheLastEntryAtAPoint_IsTheElementOnTop()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Slide slide = scene.Presentation.Slides[0];
        AutoShape back = VisionScene.AddBox(slide, "back", 100, 100, 300, 300);
        AutoShape low = VisionScene.AddBox(slide, "low", 200, 200, 100, 100);
        AutoShape high = VisionScene.AddBox(slide, "high", 250, 250, 100, 100);
        GroupShape group = slide.Shapes.Group([low, high]);

        MarkMap map = scene.Render(new VisionRenderOptions { Marks = false, MarkScope = MarkScope.AllShapes }).Marks;

        CollectionAssert.AreEqual(new Shape[] { back, group, low, high }.Select(ElementRef.Of).ToArray(), map.Entries.Select(static entry => entry.Ref).ToArray());

        // The point at 275 points is in both members.
        var point = new PixelBounds((int)(275 * 1429 / 960.0), (int)(275 * 804 / 540.0), 1, 1);
        Assert.AreEqual(ElementRef.Of(high), map.Entries.Last(entry => entry.Bounds.Intersects(point)).Ref);
    }
}

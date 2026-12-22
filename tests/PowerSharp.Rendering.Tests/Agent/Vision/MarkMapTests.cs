// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Vision;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Vision;

/// <summary>The map from marks to elements and the pixels it describes (T38.05.04, T38.05.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MarkMapTests
{
    [TestMethod]
    [Requirement("FR-AIX-060")]
    [Requirement("FR-AIX-171")]
    public void Badges_AreWhereTheMapSays()
    {
        using TestSceneEnvironment scene = CreateDeck(boxes: 12);

        VisionImage plain = scene.Render(new VisionRenderOptions { Marks = false });
        VisionImage marked = scene.Render(new VisionRenderOptions { MarkOutlines = false });

        using RasterImage before = VisionScene.Decode(plain);
        using RasterImage after = VisionScene.Decode(marked);
        Assert.HasCount(12, marked.Marks.Entries);
        foreach (MarkMapEntry entry in marked.Marks.Entries)
        {
            PixelBounds badge = entry.Badge!.Value;
            Rgba32 color = MarkOverlay.GetColor(entry.Mark);
            Assert.AreEqual((color.R, color.G, color.B), VisionScene.Pixel(after, badge.X + 3, badge.Y + (badge.Height / 2)));

            // The digits are white.
            int white = 0;
            for (int y = badge.Y + 4; y < badge.Bottom - 4; y++)
            {
                for (int x = badge.X + 4; x < badge.Right - 4; x++)
                {
                    white += VisionScene.Pixel(after, x, y) == (255, 255, 255) ? 1 : 0;
                }
            }

            Assert.IsGreaterThan(8, white, "mark " + entry.Mark);
        }

        for (int y = 0; y < after.Height; y++)
        {
            for (int x = 0; x < after.Width; x++)
            {
                if (VisionScene.Pixel(before, x, y) != VisionScene.Pixel(after, x, y))
                {
                    var pixel = new PixelBounds(x, y, 1, 1);
                    Assert.IsTrue(marked.Marks.Entries.Any(entry => entry.Badge!.Value.Intersects(pixel)), pixel + " is outside of the badges");
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-AIX-171")]
    public void AnOutline_SurroundsTheElement()
    {
        using TestSceneEnvironment scene = CreateDeck(boxes: 1);

        VisionImage marked = scene.Render();

        using RasterImage pixels = VisionScene.Decode(marked);
        PixelBounds bounds = marked.Marks.Entries[0].Bounds;
        Rgba32 color = MarkOverlay.GetColor(1);
        Assert.AreEqual((color.R, color.G, color.B), VisionScene.Pixel(pixels, bounds.X + (bounds.Width / 2), bounds.Y));
        Assert.AreEqual((color.R, color.G, color.B), VisionScene.Pixel(pixels, bounds.Right - 1, bounds.Y + (bounds.Height / 2)));
        Assert.AreEqual((255, 0, 0), VisionScene.Pixel(pixels, bounds.X + (bounds.Width / 2), bounds.Y + 6));
    }

    /// <summary>The scale is 1,429 / 960 across and 804 / 540 down; rectangles grow to whole pixels.</summary>
    [TestMethod]
    [Requirement("FR-AIX-060")]
    public void Json_HasThePublishedForm()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Slide slide = scene.Presentation.Slides[0];
        Shapes.AutoShape box = VisionScene.AddBox(slide, "red", 96, 54, 192, 108);

        string marked = scene.Render().Marks.ToJson();
        string plain = scene.Render(new VisionRenderOptions { Marks = false }).Marks.ToJson();

        string start = "{\"scope\":\"topLevelShapes\",\"width\":1429,\"height\":804,\"entries\":[{\"mark\":1,\"ref\":\"slide:" + slide.Id + "/shape:" + box.Id
            + "\",\"kind\":\"autoShape\",\"bounds\":{\"x\":142,\"y\":80,\"width\":287,\"height\":162}";
        Assert.AreEqual(start + ",\"badge\":{\"x\":131,\"y\":69,\"width\":22,\"height\":22}}]}", marked);
        Assert.AreEqual(start + "}]}", plain);
    }

    internal static TestSceneEnvironment CreateDeck(int boxes)
    {
        var scene = new TestSceneEnvironment(slides: 1);
        for (int i = 0; i < boxes; i++)
        {
            _ = VisionScene.AddBox(scene.Presentation.Slides[0], "box " + i, 60 + (i % 4 * 200), 60 + (i / 4 * 150), 160, 100);
        }

        return scene;
    }
}

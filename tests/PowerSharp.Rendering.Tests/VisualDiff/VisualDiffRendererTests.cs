// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Diffing;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Agent.Vision;
using PowerSharp.Rendering.Vision;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.VisualDiff;

/// <summary>The slides side by side (T40.03.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-005")]
public sealed class VisualDiffRendererTests
{
    [TestMethod]
    public void AMovedShape_IsHighlightedOnBothSidesWithOneNumber()
    {
        using DiffPair pair = Moved();

        VisionImage image = Assert.ContainsSingle(pair.Render());

        Assert.AreEqual(ElementRef.Of(pair.After.Slides[0]), image.Slide);
        Assert.AreEqual(pair.After.Version, image.DeckVersion);
        Assert.HasCount(2, image.Marks.Entries);
        MarkMapEntry before = image.Marks.Entries[0];
        MarkMapEntry after = image.Marks.Entries[1];
        Assert.AreEqual((1, 1), (before.Mark, after.Mark));
        Assert.AreEqual(ElementRef.Of(pair.Before.Slides[0].Shapes.Shapes[0]), before.Ref);
        Assert.AreEqual(ShapeKind.AutoShape, after.Kind);
        Assert.StartsWith("changed " + after.Ref, after.Summary!);

        // The box is 100 by 40 points on both sides, and the after slide begins in the right half.
        Assert.IsLessThan(image.Width / 2, before.Bounds.Right);
        Assert.IsGreaterThan(image.Width / 2, after.Bounds.X);
        Assert.AreEqual(100 * image.Scale, after.Bounds.Width, 2f);
        Assert.AreEqual(40 * image.Scale, after.Bounds.Height, 2f);
    }

    [TestMethod]
    public void TheMarks_AreWhereTheOverlayIs()
    {
        using DiffPair pair = Moved();

        VisionImage image = pair.Render()[0];

        using RasterImage pixels = VisionScene.Decode(image);
        foreach (MarkMapEntry entry in image.Marks.Entries)
        {
            // The middle of the box has the fill of the highlight over its own color; the outline runs around it.
            (byte Red, byte Green, byte Blue) inside = VisionScene.Pixel(pixels, entry.Bounds.X + (entry.Bounds.Width * 3 / 4), entry.Bounds.Y + (entry.Bounds.Height * 3 / 4));
            Assert.AreNotEqual(((byte)0x30, (byte)0x90, (byte)0xD0), inside);
            Assert.AreEqual(0x30 + (0.16 * (0x15 - 0x30)), inside.Red, 3.0);
            bool isLine = Enumerable.Range(0, 5).Any(i => IsNear(VisionScene.Pixel(pixels, entry.Bounds.X + (entry.Bounds.Width / 2), entry.Bounds.Bottom + i), (0x15, 0x58, 0xC0), 30))
                || Enumerable.Range(0, 5).Any(i => IsNear(VisionScene.Pixel(pixels, entry.Bounds.X + (entry.Bounds.Width / 2) + 4, entry.Bounds.Bottom + i), (0x15, 0x58, 0xC0), 30));
            Assert.IsTrue(isLine);
            Assert.IsNotNull(entry.Badge);
        }

        // Outside of the region the slide is as white as it was.
        PixelBounds region = image.Marks.Entries[1].Bounds;
        Assert.AreEqual((255, 255, 255), VisionScene.Pixel(pixels, region.X + (region.Width / 2), region.Bottom + 8));
    }

    [TestMethod]
    [DataRow(1568, 1_150_000L)]
    [DataRow(800, 1_150_000L)]
    [DataRow(1568, 60_000L)]
    [DataRow(200, 100_000L)]
    public void TheBudget_HoldsForTheWholeImage(int edge, long most)
    {
        using DiffPair pair = Moved();

        VisionImage image = pair.Render(new VisionRenderOptions { MaxLongEdge = edge, MaxPixels = most })[0];

        Assert.IsLessThanOrEqualTo(edge, Math.Max(image.Width, image.Height));
        Assert.IsLessThanOrEqualTo(most, (long)image.Width * image.Height);
        Assert.AreEqual((image.Width, image.Height), (image.Marks.Width, image.Marks.Height));
        using RasterImage pixels = VisionScene.Decode(image);
        Assert.AreEqual((image.Width, image.Height), (pixels.Width, pixels.Height));
    }

    [TestMethod]
    public void ABudgetThatIsTooSmall_AndOptionsThatDoNotApply_AreRefused()
    {
        using DiffPair pair = Moved();

        _ = Assert.ThrowsExactly<ArgumentException>(() => pair.Render(new VisionRenderOptions { MaxLongEdge = 100 }));
        _ = Assert.ThrowsExactly<ArgumentException>(() => pair.Render(new VisionRenderOptions { Crop = ElementRef.Of(pair.After.Slides[0].Shapes.Shapes[0]) }));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => pair.Diff.RenderVisualDiff(null!, pair.After));
    }

    [TestMethod]
    public void AnAddedSlide_HasAnEmptyPlaceOnTheLeft()
    {
        using var pair = new DiffPair(static deck => DiffPair.AddBox(deck.Slide, 0, 0, 100, 100), static deck => DiffPair.AddBox(deck.Slides.Add(deck.Layouts[0]), 100, 100, 200, 100));

        VisionImage image = Assert.ContainsSingle(pair.Render());

        MarkMapEntry entry = Assert.ContainsSingle(image.Marks.Entries);
        Assert.AreEqual(ElementRef.Of(pair.After.Slides[1]), entry.Ref);
        Assert.AreEqual(ShapeKind.Group, entry.Kind);
        using RasterImage pixels = VisionScene.Decode(image);
        Assert.AreEqual((219, 219, 219), VisionScene.Pixel(pixels, 40, 60));
    }

    [TestMethod]
    public void ARemovedSlide_IsNamedByItsRefInTheBeforeDeck()
    {
        using var pair = new DiffPair(
            static deck => DiffPair.AddBox(deck.Presentation.Slides.Add(deck.Presentation.Layouts[0]), 100, 100, 200, 100),
            static deck => deck.Slides[1].Remove());

        VisionImage image = Assert.ContainsSingle(pair.Render());

        Assert.AreEqual(ElementRef.Of(pair.Before.Slides[1]), image.Slide);
        Assert.IsLessThan(image.Width / 2, Assert.ContainsSingle(image.Marks.Entries).Bounds.Right);
    }

    [TestMethod]
    public void ManyChanges_CutTheLegendAndNotTheMarks()
    {
        using var pair = new DiffPair(
            static deck =>
            {
                for (int i = 0; i < 60; i++)
                {
                    _ = DiffPair.AddBox(deck.Slide, 10 + (90 * (i % 10)), 10 + (80 * (i / 10)), 40, 40);
                }
            },
            static deck =>
            {
                foreach (Shape shape in deck.Slides[0].Shapes.Shapes)
                {
                    shape.AltText = "New";
                }
            });

        VisionImage image = pair.Render()[0];

        Assert.HasCount(120, image.Marks.Entries);
        Assert.AreEqual(60, image.Marks.Entries.Max(static entry => entry.Mark));
        Assert.IsLessThanOrEqualTo(1_150_000L, (long)image.Width * image.Height);
    }

    [TestMethod]
    [Requirement("FR-ENH-008")]
    public void TheSameDiff_GivesTheSameBytes_AndTheDecksStayAsTheyWere()
    {
        using DiffPair pair = Moved();
        (long, long) versions = (pair.Before.Version, pair.After.Version);

        byte[] first = pair.Render()[0].Data.ToArray();

        CollectionAssert.AreEqual(first, pair.Render()[0].Data.ToArray());
        Assert.AreEqual(versions, (pair.Before.Version, pair.After.Version));
    }

    [TestMethod]
    public void NoChange_GivesNoImage_AndADiffOfOtherDecksIsRefused()
    {
        using DiffPair pair = Moved();
        using var other = Presentation.Create();

        Assert.IsEmpty(DeckDiff.Empty.RenderVisualDiff(pair.Before, pair.After));
        _ = Assert.ThrowsExactly<ArgumentException>(() => pair.Diff.RenderVisualDiff(other, other).ToArray());
    }

    [TestMethod]
    public void Jpeg_IsWritten()
    {
        using DiffPair pair = Moved();

        VisionImage image = pair.Render(new VisionRenderOptions { Format = VisionImageFormat.Jpeg })[0];

        Assert.AreEqual("image/jpeg", image.MediaType);
        CollectionAssert.AreEqual(new byte[] { 0xFF, 0xD8 }, image.Data[..2].ToArray());
    }

    private static DiffPair Moved()
    {
        return new DiffPair(static deck => DiffPair.AddBox(deck.Slide, 50, 60, 100, 40), static deck => DiffPair.Move(deck.Slides[0].Shapes.Shapes[0], 400, 300));
    }

    private static bool IsNear((byte Red, byte Green, byte Blue) pixel, (int Red, int Green, int Blue) color, int by)
    {
        return Math.Abs(pixel.Red - color.Red) <= by && Math.Abs(pixel.Green - color.Green) <= by && Math.Abs(pixel.Blue - color.Blue) <= by;
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Rendering.Vision;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Vision;

/// <summary>Where badges go (T38.05.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-171")]
public sealed class MarkPlacerTests
{
    private const int Width = 1429;
    private const int Height = 804;

    [TestMethod]
    public void WithRoom_TheBadgeIsOnTheTopLeftCorner()
    {
        MarkMapEntry[] placed = Place([new PixelBounds(300, 200, 400, 300)], []);

        // A badge is a sixty-fourth of 1,429 pixels high.
        Assert.AreEqual(new PixelBounds(289, 189, 22, 22), placed[0].Badge);
    }

    [TestMethod]
    public void TextAtTheCorner_StaysReadable()
    {
        var text = new PixelBounds(295, 190, 200, 40);

        MarkMapEntry[] placed = Place([new PixelBounds(300, 200, 400, 300)], [text]);

        Assert.AreEqual(0, placed[0].Badge!.Value.GetOverlap(text));
        Assert.IsLessThanOrEqualTo(1.0, MarkPlacer.GetDistance(placed[0].Badge!.Value, placed[0].Bounds));
    }

    /// <summary>A table-like slide: 160 boxes that touch, each with text in the middle.</summary>
    [TestMethod]
    public void OnACrowdedSlide_NoBadgeTouchesAnotherOneOrText()
    {
        var boxes = new List<PixelBounds>();
        var text = new List<PixelBounds>();
        for (int i = 0; i < 160; i++)
        {
            var box = new PixelBounds(10 + (i % 16 * 88), 4 + (i / 16 * 79), 88, 79);
            boxes.Add(box);
            text.Add(new PixelBounds(box.X + 20, box.Y + 30, 48, 20));
        }

        MarkMapEntry[] placed = Place(boxes, text);

        AssertApart(placed);
        Assert.IsTrue(placed.All(static entry => entry.Badge is not null));
        Assert.AreEqual(0, placed.Sum(entry => text.Sum(run => entry.Badge!.Value.GetOverlap(run))));
    }

    [TestMethod]
    public void ElementsOnOneSpot_GetBadgesSideBySide()
    {
        MarkMapEntry[] placed = Place([.. Enumerable.Repeat(new PixelBounds(700, 400, 10, 10), 120)], []);

        AssertApart(placed);
        Assert.IsTrue(placed.All(static entry => entry.Badge is not null));
    }

    [TestMethod]
    public void AnImageWithoutRoom_LeavesBadgesOut()
    {
        MarkMapEntry[] entries = [.. Enumerable.Range(1, 9).Select(static i => Entry(i, new PixelBounds(0, 0, 40, 40)))];

        MarkMapEntry[] placed = MarkPlacer.Place(entries, [], 40, 40);

        AssertApart(placed, 40, 40);
        Assert.IsNotNull(placed[0].Badge);
        Assert.IsTrue(placed.Any(static entry => entry.Badge is null));
    }

    /// <summary>An outline ends 1.75 pixels before text and goes on 1.75 pixels after it; pieces of less than 4 pixels are left out.</summary>
    [TestMethod]
    public void AnOutline_LeavesTextFree()
    {
        PixelBounds[] text = [new(100, 0, 50, 20), new(155, 0, 45, 20), new(500, 90, 10, 10)];

        List<(float From, float To)> parts = MarkOverlay.GetFreeParts(0, 300, text, static run => (run.Y < 10, run.X, run.Right));

        CollectionAssert.AreEquivalent(new[] { (0f, 98.25f), (201.75f, 300f) }, parts);
    }

    private static MarkMapEntry[] Place(IReadOnlyList<PixelBounds> elements, IReadOnlyList<PixelBounds> text)
    {
        return MarkPlacer.Place([.. elements.Select(static (bounds, i) => Entry(i + 1, bounds))], text, Width, Height);
    }

    private static MarkMapEntry Entry(int mark, PixelBounds bounds)
    {
        return new MarkMapEntry(mark, ElementRef.Parse("slide:256/shape:" + mark), ShapeKind.AutoShape, bounds, null);
    }

    private static void AssertApart(MarkMapEntry[] placed, int width = Width, int height = Height)
    {
        PixelBounds[] badges = [.. placed.Where(static entry => entry.Badge is not null).Select(static entry => entry.Badge!.Value)];
        for (int i = 0; i < badges.Length; i++)
        {
            Assert.IsTrue(badges[i].X >= 0 && badges[i].Y >= 0 && badges[i].Right <= width && badges[i].Bottom <= height, badges[i].ToString());
            for (int k = 0; k < i; k++)
            {
                Assert.IsFalse(badges[i].Intersects(badges[k]), badges[i] + " and " + badges[k]);
            }
        }
    }
}

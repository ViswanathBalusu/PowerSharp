// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.SmartArt.Algorithms;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Algorithms;

/// <summary>The outline of a subtree, compared with the boxes that it stands for (NFR-SMA-007: boxes are added in place).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-SMA-007")]
public sealed class HierarchyOutlineTests
{
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void Offset_IsThatOfTheBoxes(bool isRow, bool isReversed)
    {
        Random random = TestRandom.Create(nameof(Offset_IsThatOfTheBoxes) + isRow + isReversed);
        for (int run = 0; run < 200; run++)
        {
            var outline = HierarchyOutline.Create();
            var boxes = new List<BlockBounds>();
            for (int i = 0; i < 12; i++)
            {
                BlockBounds box = Box(random);
                (int x, int y) = (random.Next(-20, 20), random.Next(-20, 20));
                outline.Add(HierarchyOutline.Of(box), x, y);
                boxes.Add(HierarchyBlock.Move(box, x, y));

                BlockBounds next = Box(random);
                int shift = random.Next(-20, 20);
                double? expected = Expected(boxes, next, isRow, isReversed, shift);
                Assert.AreEqual(expected, outline.FindOffset(HierarchyOutline.Of(next), isRow, isReversed, shift, 2), $"run {run}, {string.Join(' ', boxes)}, next {next} moved by {shift}");
            }
        }
    }

    [TestMethod]
    public void Outline_OfASubtree_IsNotChangedByItsParent()
    {
        var child = HierarchyOutline.Of(new BlockBounds(0, 0, 10, 10));
        var parent = HierarchyOutline.Create();

        parent.Add(child, 0, 0);
        parent.Add(HierarchyOutline.Of(new BlockBounds(0, 0, 30, 10)), 0, 0);

        Assert.AreEqual(10, child.FindOffset(HierarchyOutline.Of(new BlockBounds(0, 0, 5, 5)), isRow: true, isReversed: false, 0, 0));
        Assert.AreEqual(30, parent.FindOffset(HierarchyOutline.Of(new BlockBounds(0, 0, 5, 5)), isRow: true, isReversed: false, 0, 0));
    }

    private static BlockBounds Box(Random random)
    {
        (int left, int top) = (random.Next(-10, 10), random.Next(-10, 10));
        return new BlockBounds(left, top, left + random.Next(1, 12), top + random.Next(1, 12));
    }

    // The distance that keeps the next box 2 away from every box that stands at its height, or at its width.
    private static double? Expected(List<BlockBounds> boxes, BlockBounds next, bool isRow, bool isReversed, int shift)
    {
        double? offset = null;
        foreach (BlockBounds box in boxes)
        {
            bool isBeside = isRow
                ? Math.Min(box.Bottom, next.Bottom + shift) > Math.Max(box.Top, next.Top + shift)
                : Math.Min(box.Right, next.Right + shift) > Math.Max(box.Left, next.Left + shift);
            if (!isBeside)
            {
                continue;
            }

            double needed = isRow
                ? (isReversed ? box.Left - next.Right - 2 : box.Right - next.Left + 2)
                : (isReversed ? box.Top - next.Bottom - 2 : box.Bottom - next.Top + 2);
            offset = offset is not { } known ? needed : isReversed ? Math.Min(known, needed) : Math.Max(known, needed);
        }

        return offset;
    }
}

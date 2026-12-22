// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Metafiles;

/// <summary>
/// Tests of clips (T14.05.04, spec 14 section 6.7.5): the coverage of every pixel of a picture is compared with the set operation on the
/// shapes, which is computed here for each pixel.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-400")]
public sealed class ClipRegionTests
{
    private const int And = 1;
    private const int Or = 2;
    private const int Xor = 3;
    private const int Difference = 4;
    private const int Copy = 5;

    private static readonly int[] s_first = [10, 10, 60, 60];
    private static readonly int[] s_second = [30, 20, 90, 50, 30, 50, 50, 90];

    private static bool In(int[] boxes, float x, float y)
    {
        for (int i = 0; i < boxes.Length; i += 4)
        {
            if (x > boxes[i] && y > boxes[i + 1] && x < boxes[i + 2] && y < boxes[i + 3])
            {
                return true;
            }
        }

        return false;
    }

    // The circle around (55, 55) with a radius of 30; pixels near its edge are left out.
    private static bool? InCircle(float x, float y)
    {
        float distance = MathF.Sqrt(((x - 55) * (x - 55)) + ((y - 55) * (y - 55))) - 30;
        return MathF.Abs(distance) < 0.5f ? null : distance < 0;
    }

    private static bool Combine(int mode, bool a, bool b)
    {
        return mode switch { And => a && b, Or => a || b, Xor => a != b, Difference => a && !b, _ => b };
    }

    private static EmfBuilder Region(EmfBuilder builder, int mode, params int[] boxes)
    {
        byte[] region = EmfBuilder.Region(boxes);
        return builder.Record(75, region.Length, mode, region);
    }

    private static EmfBuilder Circle(EmfBuilder builder, int mode)
    {
        return builder.Record(59).Record(42, 25, 25, 85, 85).Record(60).Record(67, mode);
    }

    private static void AssertCoverage(EmfBuilder builder, Func<float, float, bool?> expected)
    {
        using var image = new MetafileSampler(builder.Rectangle(-10, -10, 110, 110).ToArray());
        for (float y = 1.5f; y < 100; y += 3)
        {
            for (float x = 1.5f; x < 100; x += 3)
            {
                if (expected(x, y) is { } inside)
                {
                    Assert.AreEqual(inside ? 1f : 0f, image.AlphaAt(x, y), 1e-4f, $"({x}, {y})");
                }
            }
        }
    }

    private static EmfBuilder Start()
    {
        return new EmfBuilder().NoPen().Brush(1, 0);
    }

    [TestMethod]
    [DataRow(And)]
    [DataRow(Or)]
    [DataRow(Xor)]
    [DataRow(Difference)]
    [DataRow(Copy)]
    public void RectangleRegions(int mode)
    {
        AssertCoverage(Region(Region(Start(), Copy, s_first), mode, s_second), (x, y) => Combine(mode, In(s_first, x, y), In(s_second, x, y)));
    }

    [TestMethod]
    [DataRow(And)]
    [DataRow(Or)]
    [DataRow(Xor)]
    [DataRow(Difference)]
    [DataRow(Copy)]
    public void RegionWithPath(int mode)
    {
        AssertCoverage(
            Circle(Region(Start(), Copy, s_first), mode), (x, y) => InCircle(x, y) is { } circle ? Combine(mode, In(s_first, x, y), circle) : null);
    }

    [TestMethod]
    [DataRow(And)]
    [DataRow(Or)]
    [DataRow(Xor)]
    [DataRow(Difference)]
    public void ThreeOperands(int mode)
    {
        // (first XOR circle) mode second.
        AssertCoverage(
            Region(Circle(Region(Start(), Copy, s_first), Xor), mode, s_second),
            (x, y) => InCircle(x, y) is { } circle ? Combine(mode, In(s_first, x, y) != circle, In(s_second, x, y)) : null);
    }

    [TestMethod]
    public void IntersectExcludeAndOffset()
    {
        AssertCoverage(
            Start().Record(30, 10, 10, 60, 60).Record(29, 20, 20, 40, 40).Record(26, 20, 5),
            (x, y) => In([30, 15, 80, 65], x, y) && !In([40, 25, 60, 45], x, y));
    }

    [TestMethod]
    public void EmptyRegionWithCopy_RemovesTheClip()
    {
        AssertCoverage(Region(Start(), Copy, s_first).Record(75, 0, Copy), (_, _) => true);
    }

    [TestMethod]
    public void SetMetaRegion_IsAnOuterClip()
    {
        // The clip becomes the meta region and starts anew; both count, and removing the clip leaves the meta region.
        AssertCoverage(Region(Region(Start(), Copy, s_first).Record(28), Copy, s_second), (x, y) => In(s_first, x, y) && In(s_second, x, y));
        AssertCoverage(Region(Region(Start(), Copy, s_first).Record(28), Copy, s_second).Record(75, 0, Copy), (x, y) => In(s_first, x, y));
    }

    [TestMethod]
    public void RestoreDc_BringsTheClipBack()
    {
        AssertCoverage(
            Region(Region(Start(), Copy, s_first).Record(33), Xor, s_second).Record(28).Record(34, -1), (x, y) => In(s_first, x, y));
    }

    [TestMethod]
    [Requirement("TR-IMG-010")]
    public void ExtSelectClipRgn_IsInDeviceUnits_AndIntersectClipRectInLogicalOnes()
    {
        // [MS-EMF] section 2.3.2.2 says logical units for the region; GDI uses device units (measured).
        EmfBuilder doubled = Start().Record(35, 0.5f, 0f, 0f, 0.5f, 0f, 0f);
        using var region = new MetafileSampler(Region(doubled, Copy, 10, 10, 60, 60).Rectangle(-10, -10, 210, 210).ToArray());
        Assert.AreEqual(1f, region.AlphaAt(59, 59));
        Assert.AreEqual(0f, region.AlphaAt(61, 61));

        EmfBuilder again = Start().Record(35, 0.5f, 0f, 0f, 0.5f, 0f, 0f).Record(30, 20, 20, 120, 120);
        using var logical = new MetafileSampler(again.Rectangle(-10, -10, 210, 210).ToArray());
        Assert.AreEqual(1f, logical.AlphaAt(59, 59));
        Assert.AreEqual(0f, logical.AlphaAt(61, 61));
    }
}

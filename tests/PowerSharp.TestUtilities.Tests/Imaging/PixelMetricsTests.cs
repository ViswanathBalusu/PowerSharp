// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing.Imaging;

namespace PowerSharp.Testing.Tests.Imaging;

/// <summary>Tests of the pixel metrics, the heatmap and the side-by-side picture (T36.04.03; FR-TST-142, FR-TST-143, TR-TST-003).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-142")]
[Requirement("FR-TST-143")]
[Requirement("TR-TST-003")]
public sealed class PixelMetricsTests
{
    // 20 x 10 pixels of (100, 100, 100, 255) with six changed ones.
    private static readonly (int X, int Y, (byte, byte, byte, byte) Color)[] s_changes =
    [
        (0, 0, (102, 100, 100, 255)), // 2: within the tolerance
        (1, 0, (100, 97, 100, 255)), // 3
        (2, 0, (100, 100, 116, 255)), // 16
        (3, 0, (100, 100, 83, 255)), // 17
        (4, 0, (100, 100, 100, 191)), // 64, in alpha only
        (5, 0, (200, 97, 100, 255)), // 100
    ];

    [TestMethod]
    public void KnownDifferences_AreCounted()
    {
        (RgbaImage baseline, RgbaImage changed) = Pair();

        var metrics = PixelMetrics.Compute(baseline, changed);

        Assert.AreEqual(5 / 200.0, metrics.ShareAbove2);
        Assert.AreEqual(3 / 200.0, metrics.ShareAbove16);
        Assert.AreEqual(100, metrics.MaxChannelDifference);
        Assert.AreEqual(new ChannelStats(102 / 200.0, 100), metrics.Red);
        Assert.AreEqual(new ChannelStats(6 / 200.0, 3), metrics.Green);
        Assert.AreEqual(new ChannelStats(33 / 200.0, 17), metrics.Blue);
        Assert.AreEqual(new ChannelStats(64 / 200.0, 64), metrics.Alpha);
    }

    [TestMethod]
    public void EqualImages_HaveNoDifference()
    {
        (RgbaImage baseline, _) = Pair();
        var none = new ChannelStats(0, 0);

        ImageComparison comparison = ImageComparer.Compare(new RgbaImage(20, 20), new RgbaImage(20, 20));

        Assert.AreEqual(new PixelMetrics(0, 0, 0, none, none, none, none), PixelMetrics.Compute(baseline, baseline.Clone()));
        Assert.AreEqual(new ImageComparison(1, new PixelMetrics(0, 0, 0, none, none, none, none)), comparison);
    }

    [TestMethod]
    public void Mask_LeavesRegionsOut()
    {
        (RgbaImage baseline, RgbaImage changed) = Pair();

        var metrics = PixelMetrics.Compute(baseline, changed, new ImageMask([new MaskRegion(3, 0, 100, 1, "the date")]));

        Assert.AreEqual(2 / 200.0, metrics.ShareAbove2);
        Assert.AreEqual(16, metrics.MaxChannelDifference);
    }

    [TestMethod]
    public void Heatmap_HasTheColorsOfTheScale()
    {
        (RgbaImage baseline, RgbaImage changed) = Pair();

        RgbaImage heatmap = Heatmap.Draw(baseline, changed);

        (byte, byte, byte, byte) black = (0, 0, 0, 255), blue = (0, 0, 139, 255), yellow = (255, 255, 0, 255), red = (255, 0, 0, 255), white = (255, 255, 255, 255);
        CollectionAssert.AreEqual(new[] { blue, yellow, yellow, red, red, white, black }, Enumerable.Range(0, 7).Select(x => heatmap[x, 0]).ToArray());
        Assert.AreEqual(black, heatmap[19, 9]);
        Assert.AreEqual(black, Heatmap.Draw(baseline, changed, new ImageMask([new MaskRegion(5, 0, 1, 1, "x")]))[5, 0]);
    }

    [TestMethod]
    public void SideBySide_PlacesTheImages()
    {
        var first = new RgbaImage(2, 3);
        var second = new RgbaImage(4, 1);
        first[1, 2] = (1, 2, 3, 4);
        second[3, 0] = (5, 6, 7, 8);

        RgbaImage picture = SideBySide.Compose(first, second);

        Assert.AreEqual((2 + SideBySide.Gap + 4, 3), (picture.Width, picture.Height));
        Assert.AreEqual(((byte)1, (byte)2, (byte)3, (byte)4), picture[1, 2]);
        Assert.AreEqual(((byte)5, (byte)6, (byte)7, (byte)8), picture[2 + SideBySide.Gap + 3, 0]);
        Assert.AreEqual(((byte)128, (byte)128, (byte)128, (byte)255), picture[2, 0]);
        Assert.AreEqual(((byte)128, (byte)128, (byte)128, (byte)255), picture[2 + SideBySide.Gap, 2]);
    }

    [TestMethod]
    public void DifferentSizes_AreRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => _ = PixelMetrics.Compute(new RgbaImage(2, 2), new RgbaImage(2, 3)));
        _ = Assert.ThrowsExactly<ArgumentException>(() => _ = Heatmap.Draw(new RgbaImage(2, 2), new RgbaImage(3, 2)));
    }

    private static (RgbaImage Baseline, RgbaImage Changed) Pair()
    {
        var baseline = new RgbaImage(20, 10);
        for (int i = 0; i < baseline.Pixels.Length; i++)
        {
            baseline.Pixels[i] = i % 4 == 3 ? (byte)255 : (byte)100;
        }

        RgbaImage changed = baseline.Clone();
        foreach ((int x, int y, (byte, byte, byte, byte) color) in s_changes)
        {
            changed[x, y] = color;
        }

        return (baseline, changed);
    }
}

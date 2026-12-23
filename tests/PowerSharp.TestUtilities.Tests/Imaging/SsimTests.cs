// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing.Imaging;

namespace PowerSharp.Testing.Tests.Imaging;

/// <summary>Tests of the structural similarity (T36.04.02; FR-TST-141, TR-TST-002).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-141")]
[Requirement("TR-TST-002")]
public sealed class SsimTests
{
    private const int Width = 64;
    private const int Height = 48;

    [TestMethod]
    public void EqualImages_GiveOne()
    {
        RgbaImage image = Gray(Texture);

        Assert.AreEqual(1.0, Ssim.Compute(image, image.Clone()));
    }

    // The values come from a direct two-dimensional port of the published ssim_index.m (fspecial('gaussian', 11, 1.5), filter2 'valid') to Python, run on the same pixels.
    [TestMethod]
    [DataRow("noise", 0.995273)]
    [DataRow("contrast", 0.854205)]
    [DataRow("shift", 0.700121)]
    [DataRow("negative", -0.021018)]
    [DataRow("bright", 0.970857)]
    [DataRow("color", 0.990265)]
    public void ReferencePair_GivesThePublishedValue(string pair, double expected)
    {
        (RgbaImage first, RgbaImage second) = pair switch
        {
            "noise" => (Gray(Texture), Gray(static (x, y) => Math.Clamp(Texture(x, y) + (((x * 31) + (y * 17)) % 21) - 10, 0, 255))),
            "contrast" => (Gray(static (x, _) => x * 4), Gray(static (x, _) => (x * 4 / 2) + 64)),
            "shift" => (Gray(static (x, y) => Disc(x, y, 32)), Gray(static (x, y) => Disc(x, y, 34))),
            "negative" => (Gray(static (x, y) => Disc(x, y, 32)), Gray(static (x, y) => 255 - Disc(x, y, 32))),
            "bright" => (Gray(static (x, _) => x * 4), Gray(static (x, _) => Math.Min((x * 4) + 20, 255))),
            _ => (
                Color(static (x, y) => (Texture(x, y), x * 4, Disc(x, y, 32))),
                Color(static (x, y) => (Texture(x, y), Math.Min((x * 4) + 6, 255), Disc((x + Width - 1) % Width, y, 32)))),
        };

        // The requirement allows 1e-3; both computations are the same formula, so rounding of the six digits is all that is left.
        Assert.AreEqual(expected, Ssim.Compute(first, second), 1e-6);
        Assert.AreEqual(expected, Ssim.Compute(second, first), 1e-6);
    }

    [TestMethod]
    public void MaskedRegion_DoesNotCount()
    {
        RgbaImage baseline = Gray(Texture);
        RgbaImage changed = baseline.Clone();
        for (int y = 10; y < 20; y++)
        {
            for (int x = 30; x < 45; x++)
            {
                changed[x, y] = (255, 0, 0, 255);
            }
        }

        Assert.IsLessThan(0.95, Ssim.Compute(baseline, changed));
        Assert.AreEqual(1.0, Ssim.Compute(baseline, changed, new ImageMask([new MaskRegion(30, 10, 15, 10, "the date")])));
        Assert.IsLessThan(1.0, Ssim.Compute(baseline, changed, new ImageMask([new MaskRegion(30, 10, 14, 10, "one column too few")])));
        _ = Assert.ThrowsExactly<ArgumentException>(() => _ = new ImageMask([new MaskRegion(0, 0, 5, 5, " ")]));
    }

    // White under half-transparent white is hidden over white and shows over black (RR-TST-005).
    [TestMethod]
    public void AlphaError_ShowsOverBlack()
    {
        RgbaImage opaque = Color(static (_, _) => (255, 255, 255));
        RgbaImage holes = opaque.Clone();
        for (int i = 3; i < holes.Pixels.Length; i += 28)
        {
            holes.Pixels[i] = 0;
        }

        Assert.AreEqual(1.0, Ssim.Compute(opaque, holes, 255));
        Assert.IsLessThan(0.5, Ssim.Compute(opaque, holes, 0));
    }

    [TestMethod]
    public void WrongSizes_AreRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => _ = Ssim.Compute(new RgbaImage(20, 20), new RgbaImage(20, 21)));
        _ = Assert.ThrowsExactly<ArgumentException>(() => _ = Ssim.Compute(new RgbaImage(10, 20), new RgbaImage(10, 20)));
        Assert.AreEqual(1.0, Ssim.Compute(new RgbaImage(11, 11), new RgbaImage(11, 11)));
    }

    private static int Texture(int x, int y)
    {
        return ((x * 7) + (y * 13) + (x * y % 31 * 5)) % 256;
    }

    private static int Disc(int x, int y, int center)
    {
        return ((x - center) * (x - center)) + ((y - 24) * (y - 24)) < 200 ? 30 : 220;
    }

    private static RgbaImage Gray(Func<int, int, int> value)
    {
        return Color((x, y) => (value(x, y), value(x, y), value(x, y)));
    }

    private static RgbaImage Color(Func<int, int, (int R, int G, int B)> value)
    {
        var image = new RgbaImage(Width, Height);
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                (int r, int g, int b) = value(x, y);
                image[x, y] = ((byte)r, (byte)g, (byte)b, 255);
            }
        }

        return image;
    }
}

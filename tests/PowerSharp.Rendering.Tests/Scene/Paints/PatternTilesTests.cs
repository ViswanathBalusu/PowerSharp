// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Tests.Scene.Paints;

/// <summary>The pictures of pattern tiles (T10.07.06, FR-FMT-043).</summary>
[TestClass]
public sealed class PatternTilesTests
{
    private static readonly ColorF s_red = new(1, 0, 0, 1);
    private static readonly ColorF s_clear = new(0, 0, 1, 0);

    /// <summary>Half of the cells of <c>pct50</c> are set, each beside empty ones.</summary>
    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    public void Percent50_IsACheckerboard(int pixelsPerCell)
    {
        using RasterImage image = PatternTiles.Render(PresetPattern.Percent50, s_red, s_clear, pixelsPerCell);

        Assert.AreEqual(8 * pixelsPerCell, image.Width);
        Assert.AreEqual(8 * pixelsPerCell, image.Height);
        byte first = Pixel(image, 0, 0)[3];
        for (int row = 0; row < 8; row++)
        {
            for (int column = 0; column < 8; column++)
            {
                byte[] pixel = Pixel(image, ((column + 1) * pixelsPerCell) - 1, row * pixelsPerCell);
                Assert.AreEqual((row + column) % 2 == 0 ? first : 255 - first, (int)pixel[3]);
                CollectionAssert.AreEqual(pixel[3] == 255 ? [255, 0, 0, 255] : new byte[] { 0, 0, 255, 0 }, pixel);
            }
        }
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => PatternTiles.Render(PresetPattern.Unknown, s_red, s_clear));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => PatternTiles.Render(PresetPattern.Cross, s_red, s_clear, 0));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => PatternTiles.Render(PresetPattern.Cross, s_red, s_clear, PatternTiles.MaxPixelsPerCell + 1));
    }

    private static byte[] Pixel(RasterImage image, int x, int y)
    {
        return image.GetRowSpan(y).Slice(4 * x, 4).ToArray();
    }
}

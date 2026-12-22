// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Images;
using PowerSharp.Rendering.Tests.Images.Compression;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Images;

/// <summary>Dominant colours (T14.16.04, FR-IMG-054).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-054")]
public sealed class DominantColorsTests
{
    [TestMethod]
    public void GetDominantColors_OrdersTheStripesOfAFlagByCoverage()
    {
        // Columns 0 to 15 red, 16 to 47 blue, 48 to 63 white.
        using var deck = new CompressionDeck();
        PresentationImage image = Flag(deck, x => x < 16 ? (200, 0, 0, 255) : x < 48 ? (0, 0, 160, 255) : (255, 255, 255, 255));

        IReadOnlyList<DominantColor> colors = image.GetDominantColors();

        Assert.AreEqual("0.5 0.25 0.25", string.Join(' ', colors.Select(c => c.Fraction.ToString(CultureInfo.InvariantCulture))));
        Assert.AreEqual(new Rgba32(0, 0, 160, 255), colors[0].Color);
        Assert.IsTrue(colors.Skip(1).Any(c => c.Color == new Rgba32(200, 0, 0, 255)) && colors.Skip(1).Any(c => c.Color == new Rgba32(255, 255, 255, 255)));
        CollectionAssert.AreEqual(colors.ToArray(), image.GetDominantColors().ToArray());
        Assert.HasCount(1, image.GetDominantColors(1));
    }

    [TestMethod]
    public void GetDominantColors_LeavesOutTransparentPixels()
    {
        using var deck = new CompressionDeck();
        PresentationImage image = Flag(deck, x => x < 48 ? (0, 0, 0, 0) : (0, 128, 0, 255));

        DominantColor only = image.GetDominantColors().Single();

        Assert.AreEqual(new Rgba32(0, 128, 0, 255), only.Color);
        Assert.AreEqual(1.0, only.Fraction);
    }

    private static PresentationImage Flag(CompressionDeck deck, System.Func<int, (int R, int G, int B, int A)> column)
    {
        using var image = RasterImage.Create(64, 64, PixelFormat.Rgba32);
        for (int y = 0; y < 64; y++)
        {
            System.Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < 64; x++)
            {
                (int r, int g, int b, int a) = column(x);
                (row[4 * x], row[(4 * x) + 1], row[(4 * x) + 2], row[(4 * x) + 3]) = ((byte)r, (byte)g, (byte)b, (byte)a);
            }
        }

        return deck.Add(CompressionDeck.Encode(image, new PngEncoderOptions()));
    }
}

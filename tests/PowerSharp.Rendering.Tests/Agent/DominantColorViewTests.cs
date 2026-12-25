// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Tests.Images.Compression;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent;

/// <summary>The dominant colors of the <c>images</c> catalog of the deck view (spec 14 section 12.2).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class DominantColorViewTests
{
    [TestMethod]
    public void TheCatalogAtFullDetail_HasTheColorsWithAnImageService()
    {
        using var deck = new CompressionDeck();
        using (var pixels = RasterImage.Create(8, 8, PixelFormat.Rgb24))
        {
            for (int y = 0; y < 8; y++)
            {
                Span<byte> row = pixels.GetRowSpan(y);
                for (int x = 0; x < 8; x++)
                {
                    row[(x * 3) + 0] = 0xC0;
                }
            }

            _ = deck.Picture(deck.Add(CompressionDeck.Encode(pixels, new PngEncoderOptions())), CompressionDeck.Inch, CompressionDeck.Inch);
        }

        var full = new DescribeOptions(DetailLevel.Full);
        string with = deck.Presentation.Describe(full with { Images = RenderingLayoutServices.Default.Images }).ToJson();

        StringAssert.Contains(with, "\"dominantColors\":[{\"color\":\"#C00000\",\"fraction\":1}]", StringComparison.Ordinal);
        Assert.IsFalse(deck.Presentation.Describe(full).ToJson().Contains("dominantColors", StringComparison.Ordinal));
    }
}

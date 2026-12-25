// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Output;

/// <summary>The RIFF container of WebP pages: RFC 9649, section 2 (T25.22.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-RAS-008")]
[Requirement("SR-RAS-007")]
public sealed class WebPContainerTests
{
    private const byte AlphaFlag = 0x10;

    [TestMethod]
    [DataRow(RasterPixelFormat.Rgb24, 100, "VP8L")]
    [DataRow(RasterPixelFormat.Rgba32, 100, "VP8L")]
    [DataRow(RasterPixelFormat.Rgb24, 80, "VP8 ")]
    [DataRow(RasterPixelFormat.Rgba32, 80, "VP8X,ALPH,VP8 ")]
    public void Encode_EachCase_HasOnlyTheChunksItNeeds(RasterPixelFormat pixels, int quality, string expected)
    {
        byte[] file = Encode(40f, 20f, pixels, quality, 0.5f);

        Assert.AreEqual(expected, string.Join(',', Chunks(file).Select(static chunk => chunk.Name)));
    }

    [TestMethod]
    public void Encode_LossyWithAlphaChannelButNoTransparentPixel_HasOneChunk()
    {
        byte[] file = Encode(40f, 20f, RasterPixelFormat.Rgba32, 80, 1f);

        Assert.AreEqual("VP8 ", Chunks(file).Single().Name);
    }

    [TestMethod]
    public void Encode_LossyWithAlpha_DescribesTheCanvas()
    {
        byte[] file = Encode(40f, 20f, RasterPixelFormat.Rgba32, 80, 0.5f);

        byte[] header = Chunks(file)[0].Body;

        // Only the alpha flag: no profile, Exif, XMP or animation. The reserved bytes are zero and the sides are stored minus one.
        CollectionAssert.AreEqual(new byte[] { AlphaFlag, 0, 0, 0, 39, 0, 0, 19, 0, 0 }, header);
    }

    [TestMethod]
    [DataRow(RasterPixelFormat.Rgb24, 100)]
    [DataRow(RasterPixelFormat.Rgba32, 100)]
    [DataRow(RasterPixelFormat.Rgb24, 80)]
    [DataRow(RasterPixelFormat.Rgba32, 80)]
    public void Encode_ManySizes_HasExactSizesAndEvenPadding(RasterPixelFormat pixels, int quality)
    {
        var parities = new HashSet<int>();
        for (int width = 1; width <= 24; width++)
        {
            byte[] file = Encode(width, 7f, pixels, quality, 0.5f);

            // Chunks checks the sizes, the padding and that nothing follows the last chunk.
            parities.UnionWith(Chunks(file).Select(static chunk => chunk.Body.Length & 1));
        }

        Assert.HasCount(2, parities, "Chunks of odd and of even length were seen.");
    }

    [TestMethod]
    [DataRow(RasterPixelFormat.Rgb24, 100)]
    [DataRow(RasterPixelFormat.Rgba32, 100)]
    [DataRow(RasterPixelFormat.Rgb24, 80)]
    [DataRow(RasterPixelFormat.Rgba32, 80)]
    public void Encode_Repeated_GivesTheSameBytes(RasterPixelFormat pixels, int quality)
    {
        byte[] first = Encode(40f, 20f, pixels, quality, 0.5f);

        for (int i = 0; i < 3; i++)
        {
            CollectionAssert.AreEqual(first, Encode(40f, 20f, pixels, quality, 0.5f));
        }
    }

    // A page of one pixel for each point.
    private static byte[] Encode(float width, float height, RasterPixelFormat pixels, int quality, float alpha)
    {
        var options = new RasterOptions
        {
            Format = RasterFormat.WebP,
            Dpi = 72f,
            PixelFormat = pixels,
            JpegQuality = quality,
            Background = pixels == RasterPixelFormat.Rgba32 ? RasterBackground.Transparent : RasterBackground.Page,
        };
        (RectangleF, ColorF)[] boxes =
        [
            (new RectangleF(0f, 0f, width, height), new ColorF(0.1f, 0.3f, 0.9f, alpha)),
            (new RectangleF(width * 0.3f, 1.4f, width * 0.5f, height * 0.4f), new ColorF(0.8f, 0.1f, 0f, 1f)),
        ];
        using RenderedImage image = new ManagedRasterBackend(new RasterBackendOptions()).Render(OutputPages.Page(width, height, new ColorF(1f, 1f, 1f, 1f), boxes), options);
        return image.Encode().ToArray();
    }

    // Reads the container without the library's own reader, and checks every size.
    private static List<(string Name, byte[] Body)> Chunks(byte[] file)
    {
        ReadOnlySpan<byte> rest = file;
        Assert.IsTrue(rest[..4].SequenceEqual("RIFF"u8) && rest[8..12].SequenceEqual("WEBP"u8));
        Assert.AreEqual((uint)(file.Length - 8), BinaryPrimitives.ReadUInt32LittleEndian(rest[4..]));
        Assert.AreEqual(0, file.Length & 1);
        rest = rest[12..];
        var chunks = new List<(string Name, byte[] Body)>();
        while (!rest.IsEmpty)
        {
            string name = Encoding.ASCII.GetString(rest[..4]);
            int size = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(rest[4..]));
            chunks.Add((name, rest.Slice(8, size).ToArray()));
            if ((size & 1) != 0)
            {
                Assert.AreEqual(0, rest[8 + size], "The padding is zero.");
            }

            rest = rest[(8 + size + (size & 1))..];
        }

        return chunks;
    }
}

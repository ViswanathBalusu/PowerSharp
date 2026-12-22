// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Codecs.WebP;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.WebP;

/// <summary>Lossy and animated WebP files against the planes and pixels another decoder gives for them (T14.22.02, FR-IMG-380).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-380")]
public sealed class Vp8Tests
{
    [TestMethod]
    [DataRow("lossy", 35, 23)]
    [DataRow("lossyLow", 33, 41)]
    public void Decode_KeyFrame_GivesTheExactPlanes(string name, int width, int height)
    {
        byte[] file = WebPTestData.File(name == "lossy" ? WebPFixtures.LossyFile : WebPFixtures.LossyLowFile);
        byte[] expected = WebPTestData.Inflate(name == "lossy" ? WebPFixtures.LossyPlanes : WebPFixtures.LossyLowPlanes);

        // A simple lossy file: twelve bytes of RIFF header and eight of chunk header.
        var decoder = new Vp8Decoder(file, 20, BitConverter.ToInt32(file, 16), CancellationToken.None);
        Assert.IsTrue(decoder.TryReadHeader(), decoder.Error);
        Assert.IsTrue(decoder.TryDecode(), decoder.Error);

        Assert.AreEqual(width, decoder.Width);
        Assert.AreEqual(height, decoder.Height);
        var actual = new List<byte>(expected.Length);
        Append(actual, decoder.Luma, decoder.LumaOrigin, decoder.LumaStride, width, height);
        Append(actual, decoder.ChromaBlue, decoder.ChromaOrigin, decoder.ChromaStride, (width + 1) / 2, (height + 1) / 2);
        Append(actual, decoder.ChromaRed, decoder.ChromaOrigin, decoder.ChromaStride, (width + 1) / 2, (height + 1) / 2);
        CollectionAssert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Decode_LossyWithAlpha_MatchesWithinRounding()
    {
        using var image = RasterImage.Decode(WebPTestData.File(WebPFixtures.LossyAlphaFile));

        Assert.AreEqual(PixelFormat.Rgba32, image.PixelFormat);

        // The conversion to RGB and the upsampling of the chroma are left to decoders, so a step of rounding may differ.
        WebPTestData.AssertClose(WebPTestData.Inflate(WebPFixtures.LossyAlphaPixels), WebPTestData.Rgba(image), 1);
    }

    [TestMethod]
    public void Decode_Animation_ComposesEveryFrame()
    {
        byte[] file = WebPTestData.File(WebPFixtures.AnimFile);
        byte[] expected = WebPTestData.Inflate(WebPFixtures.AnimPixels);
        int frameBytes = 40 * 44 * 4;
        for (int frame = 0; frame < 6; frame++)
        {
            using var image = RasterImage.Decode(file, new DecodeOptions { FrameIndex = frame });

            Assert.AreEqual(40, image.Width);
            Assert.AreEqual(44, image.Height);
            WebPTestData.AssertClose(expected.AsSpan(frame * frameBytes, frameBytes).ToArray(), WebPTestData.Rgba(image), 2);
            CollectionAssert.AreEqual(new double[] { 100, 100, 250, 70, 40, 40 }, image.Metadata.FrameDelays.Select(static delay => delay.TotalMilliseconds).ToArray());
            Assert.AreEqual(3, image.Metadata.LoopCount);
        }
    }

    private static void Append(List<byte> target, byte[] plane, int origin, int stride, int width, int height)
    {
        for (int y = 0; y < height; y++)
        {
            target.AddRange(plane.AsSpan(origin + (y * stride), width));
        }
    }
}

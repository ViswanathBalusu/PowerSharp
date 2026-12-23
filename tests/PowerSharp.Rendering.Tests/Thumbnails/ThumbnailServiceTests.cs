// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Formats.Pptx;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Thumbnails;

/// <summary>The segments of the JPEG that the thumbnail service gives (T21.10.03, FR-PPTX-211, RR-PPTX-002).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-PPTX-002")]
public sealed class ThumbnailServiceTests
{
    [TestMethod]
    [Requirement("FR-PPTX-211")]
    [Requirement("RR-PPTX-001")]
    public async Task TheThumbnail_IsABaselineJpeg_Of256Pixels_With420Sampling_AndNoMetadata()
    {
        using var scene = new TestSceneEnvironment(slides: 1);

        byte[] jpeg = (await RenderingLayoutServices.Create(scene.Fonts).Thumbnail!.RenderThumbnailAsync(scene.Presentation.Slides[0], new ThumbnailRequest(), CancellationToken.None)).ToArray();

        var segments = new Dictionary<byte, byte[]>();
        for (int at = 2; at + 3 < jpeg.Length;)
        {
            Assert.AreEqual(0xFF, jpeg[at]);
            byte marker = jpeg[at + 1];
            int length = BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(at + 2));
            segments.TryAdd(marker, jpeg[(at + 4)..(at + 2 + length)]);
            if (marker == 0xDA)
            {
                break;
            }

            at += 2 + length;
        }

        Assert.IsTrue(segments.ContainsKey(0xC0), "A baseline frame");
        for (byte other = 0xE1; other <= 0xEF; other++)
        {
            Assert.IsFalse(segments.ContainsKey(other), FormattableString.Invariant($"APP{other - 0xE0}"));
        }

        Assert.IsFalse(segments.ContainsKey(0xFE), "No comment");
        byte[] frame = segments[0xC0];
        Assert.AreEqual((144, 256, 3), (BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(1)), BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(3)), frame[5]));
        Assert.AreEqual((0x22, 0x11, 0x11), (frame[7], frame[10], frame[13]), "4:2:0");

        // The first quantization value of the luminance table at quality 85: the 16 of the standard table scaled by 30 %.
        Assert.AreEqual(5, segments[0xDB][1]);

        using var decoded = RasterImage.Decode(jpeg);
        Assert.IsGreaterThanOrEqualTo((byte)250, decoded.GetRowSpan(72)[(3 * 128) + 1], "An empty slide is white");
    }
}

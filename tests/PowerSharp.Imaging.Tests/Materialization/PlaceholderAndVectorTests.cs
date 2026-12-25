// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Materialization;

/// <summary>T14.15.06: the placeholder of an undecodable image, vector images on explicit request, animation times and orientation.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PlaceholderAndVectorTests
{
    [TestMethod]
    [Requirement("FR-IMG-635")]
    [Requirement("RR-IMG-040")]
    [DataRow(1, 1)]
    [DataRow(16, 16)]
    [DataRow(40, 24)]
    [DataRow(200, 80)]
    public void AnUndecodableImage_IsThePlaceholderOfTheRequestedSize(int width, int height)
    {
        using var store = new BlobStore();
        var sink = new Sink();
        var materializer = new ImageMaterializer(new ImageMaterializerOptions { Blobs = store, Diagnostics = sink });
        var image = ImageResource.CreateRaster(store.Add("no image"u8), Graphics.Images.ImageFormat.Png, new Size2I(2, 2));

        using MaterializedImage result = materializer.Materialize(image, new Size2I(width, height));

        Assert.AreEqual(new Size2I(width, height), result.Size);
        Assert.Contains("PS1406", sink.Codes);
        for (int x = 0; x < width; x++)
        {
            Assert.AreEqual(0xA6, result.Pixels[x * 4], "top border");
            Assert.AreEqual(0xA6, result.Pixels[((height - 1) * result.Stride) + (x * 4)], "bottom border");
        }

        if (width >= 16 && height >= 16)
        {
            Assert.AreEqual(0xF2, result.Pixels[result.Stride + 4], "fill");

            // The icon is a quarter of the shorter side around the centre, so nothing but the fill lies outside that square.
            double half = Math.Min(width, height) / 8.0;
            bool drawn = false;
            for (int y = 1; y < height - 1; y++)
            {
                for (int x = 1; x < width - 1; x++)
                {
                    byte value = result.Pixels[(y * result.Stride) + (x * 4)];
                    bool near = Math.Abs(x + 0.5 - (width / 2.0)) <= half + 1 && Math.Abs(y + 0.5 - (height / 2.0)) <= half + 1;
                    Assert.IsTrue(near || value == 0xF2, $"{x},{y}");
                    drawn |= value != 0xF2;
                }
            }

            Assert.IsTrue(drawn);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-636")]
    public void AVectorImage_IsRasterizedOnlyOnRequest()
    {
        using var store = new BlobStore();
        var rasterizer = new Counting();
        var materializer = new ImageMaterializer(new ImageMaterializerOptions { Blobs = store, Rasterizer = rasterizer });
        var recorder = new DisplayListBuilder(new SizeF(10, 10));
        DisplayList content = recorder.Build();
        var vector = ImageResource.CreateVector(store.Add("<svg/>"u8), Graphics.Images.ImageFormat.Svg, new SubListId(0), new SizeF(10, 10));

        _ = Assert.ThrowsExactly<NotSupportedException>(() => materializer.Materialize(vector, new Size2I(4, 4)));
        Assert.AreEqual(0, rasterizer.Calls);

        using MaterializedImage result = materializer.MaterializeVector(content, new Size2I(4, 3));
        Assert.AreEqual(1, rasterizer.Calls);
        Assert.AreEqual(new Size2I(4, 3), result.Size);
    }

    [TestMethod]
    [Requirement("RR-IMG-021")]
    [DataRow(0, 0)]
    [DataRow(99, 0)]
    [DataRow(100, 1)]
    [DataRow(349, 1)]
    [DataRow(350, 2)]
    [DataRow(450, 0)]
    public void FrameAtATime_FollowsTheDelaysAndRepeats(int milliseconds, int expected)
    {
        // Frames of 100, 250 and 100 ms (the zero delay), without end.
        var metadata = new ImageMetadata { FrameDelays = [TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(250), TimeSpan.Zero] };
        Assert.AreEqual(expected, ImageMaterializer.FrameAt(metadata, TimeSpan.FromMilliseconds(milliseconds)));
    }

    [TestMethod]
    [Requirement("RR-IMG-021")]
    public void FrameAtATime_AfterTheLastRepetition_IsTheLastFrame()
    {
        var metadata = new ImageMetadata { FrameDelays = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1)], LoopCount = 1 };
        Assert.AreEqual(1, ImageMaterializer.FrameAt(metadata, TimeSpan.FromSeconds(5)));
    }

    private sealed class Sink : IDiagnosticsSink
    {
        public List<string> Codes { get; } = [];

        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            Codes.Add(diagnostic.Code.ToString());
            return DiagnosticAction.Continue;
        }
    }

    private sealed class Counting : IDisplayListRasterizer
    {
        public int Calls { get; private set; }

        public RasterImage Rasterize(DisplayList list, PixelSize size, CancellationToken ct)
        {
            Calls++;
            return RasterImage.Create(size.Width, size.Height, PixelFormat.Rgba32Premultiplied);
        }
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Objects;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests.Objects;

/// <summary>Zoom images from their targets (T15.16.01, FR-MED-166).</summary>
[TestClass]
public sealed class ZoomImageRendererTests
{
    [TestMethod]
    public void RefreshImage_StoresARenderAtTheAspectOfTheFrame()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        Presentation presentation = scene.Presentation;
        presentation.ZoomImageRenderer = ZoomImageRenderer.Instance;
        SlideZoomFrame zoom = presentation.Slides[0].Shapes.Shapes.AddSlideZoom(presentation.Slides[1], TestSceneEnvironment.Box(10, 20, 160, 90));

        zoom.RefreshImage();

        ReadOnlySpan<byte> png = Read(presentation, zoom);
        // 160 by 90 points at two pixels a point; the size stands after the signature and the chunk header.
        Assert.AreEqual((320, 180), (System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png[16..]), System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png[20..])));
    }

    [TestMethod]
    public void RefreshImage_NeedsARenderer()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        SlideZoomFrame zoom = scene.Presentation.Slides[0].Shapes.Shapes.AddSlideZoom(scene.Presentation.Slides[1], TestSceneEnvironment.Box(0, 0, 160, 90));

        _ = Assert.ThrowsExactly<InvalidOperationException>(zoom.RefreshImage);
    }

    private static byte[] Read(Presentation presentation, ZoomFrame zoom)
    {
        using Stream data = presentation.Blobs.Get(zoom.Image!.Blip.Image!.Value.Id).OpenRead();
        using var bytes = new MemoryStream();
        data.CopyTo(bytes);
        return bytes.ToArray();
    }
}

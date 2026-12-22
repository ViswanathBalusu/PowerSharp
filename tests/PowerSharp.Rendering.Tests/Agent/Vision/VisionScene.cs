// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Vision;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Tests.Agent.Vision;

/// <summary>What the tests of the vision renders share. Slides are 960 by 540 points, so a default image is 1429 by 804 pixels.</summary>
internal static class VisionScene
{
    internal static AutoShape AddBox(Slide slide, string name, double x, double y, double width, double height, byte red = 255, byte green = 0, byte blue = 0)
    {
        AutoShape shape = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, name, x, y, width, height);
        shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(red, green, blue));
        shape.Format.Line = new LineProperties(fill: Fill.None);
        return shape;
    }

    internal static VisionImage Render(this TestSceneEnvironment scene, VisionRenderOptions? options = null, int slide = 0)
    {
        return VisionRenderer.Render(scene.Presentation.Slides[slide], options ?? new VisionRenderOptions(), scene.Fonts, CancellationToken.None);
    }

    internal static RasterImage Decode(VisionImage image)
    {
        return RasterImage.Decode(image.Data.Span, new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
    }

    internal static (byte Red, byte Green, byte Blue) Pixel(RasterImage image, int x, int y)
    {
        ReadOnlySpan<byte> pixel = image.GetRowSpan(y).Slice(4 * x, 4);
        return (pixel[0], pixel[1], pixel[2]);
    }
}

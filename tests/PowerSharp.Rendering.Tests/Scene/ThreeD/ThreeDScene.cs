// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Graphics;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Tests.Scene.ThreeD;

/// <summary>Draws a shape with 3D formatting and reads its pixels, one for each point.</summary>
internal sealed class ThreeDScene : IDisposable
{
    /// <summary>The rig legacyFlat3 has the lights (−1, 0, 0.2), 0.58 and (1, 0, 0.2), 0.29 above the ambient light 0.585.</summary>
    internal static readonly Scene3D Front = new(new Camera3D(PresetCamera.OrthographicFront, null, null, null), new LightRig3D(LightRigType.LegacyFlat3, LightRigDirection.Top, null), null);

    internal static readonly ColorSpec Gray = ColorSpec.FromSrgb(128, 128, 128);

    private RasterImage? _image;

    internal ThreeDScene(PresetShape geometry = PresetShape.Rectangle)
    {
        Shape = Environment.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(geometry, TestSceneEnvironment.Box(100, 100, 100, 60), "Shape");
        Shape.Format.Fill = Fill.Solid(Gray);
        Shape.Format.Line = new LineProperties(fill: Fill.None);
        Shape.Format.Scene3D = Front;
    }

    internal TestSceneEnvironment Environment { get; } = new(slides: 1);

    internal AutoShape Shape { get; }

    /// <summary>Gets a 3D format of the matte material.</summary>
    internal static Shape3D Format(BevelPreset? bevel = null, double width = 10, double height = 10, double contour = 0, PresetMaterial material = PresetMaterial.Matte)
    {
        return new Shape3D(
            null,
            null,
            contour > 0 ? Length.FromPoints(contour) : null,
            material,
            bevel is null ? null : new Bevel3D(Length.FromPoints(width), Length.FromPoints(height), bevel),
            null,
            null,
            contour > 0 ? ColorSpec.FromSrgb(0, 0, 255) : null);
    }

    /// <summary>Gets the light of the rig on a surface of the matte material whose normal has the given x and z.</summary>
    internal static double LightOn(double x, double z)
    {
        double length = Math.Sqrt(1.04);
        return 0.585 + (0.58 * Math.Max(0, ((0.2 * z) - x) / length)) + (0.29 * Math.Max(0, ((0.2 * z) + x) / length)) - (0.29 * Math.Max(0, ((-0.2 * z) - x) / length));
    }

    /// <summary>Gets the byte of a gray of 128 under a light.</summary>
    internal static double Lit(double light)
    {
        return Math.Min(255, 128 * light);
    }

    internal ScenePage Build()
    {
        ScenePage page = Environment.BuildSlide(0);
        _image?.Dispose();
        _image = new ManagedRasterBackend().Rasterize(page.DisplayList, new PixelSize(960, 540), CancellationToken.None);
        return page;
    }

    /// <summary>Gets the color of a pixel on a white page; the image is premultiplied and has no background.</summary>
    internal (byte R, byte G, byte B) Pixel(int x, int y)
    {
        ReadOnlySpan<byte> pixel = _image!.GetRowSpan(y).Slice(4 * x, 4);
        int white = 255 - pixel[3];
        return ((byte)(pixel[0] + white), (byte)(pixel[1] + white), (byte)(pixel[2] + white));
    }

    public void Dispose()
    {
        _image?.Dispose();
        Environment.Dispose();
    }
}

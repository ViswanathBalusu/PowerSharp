// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Tests.Animation.Transitions;

/// <summary>Two slides with shapes and the moments of the morph between them.</summary>
internal sealed class MorphProbe : IDisposable
{
    private RenderSession? _session;
    private MorphScene? _morph;

    public TestSceneEnvironment Scene { get; } = new(slides: 2);

    public MorphGranularity Granularity { get; init; } = MorphGranularity.ByObject;

    public ShapeCollection First => Scene.Presentation.Slides[0].Shapes.Shapes;

    public ShapeCollection Second => Scene.Presentation.Slides[1].Shapes.Shapes;

    public RenderOptions? Options { get; init; }

    /// <summary>The moment at which half of the way is done: 1 − √0.375.</summary>
    public const double Middle = 0.38762756430420553;

    /// <summary>Gets the eased progress of a moment, which is written down here anew.</summary>
    public static double Ease(double p)
    {
        return p < 0.25 ? 4 * p * p : 1 - (4 * (1 - p) * (1 - p) / 3);
    }

    /// <summary>Gets the frame at a moment. The slides must not change after the first one.</summary>
    public DisplayList Frame(double progress)
    {
        _session ??= Scene.NewSession(Options);
        _morph ??= MorphScene.Create(_session, Scene.Presentation.Slides[0], Scene.Presentation.Slides[1], Granularity);
        return _morph.Compose(progress);
    }

    /// <summary>Draws the frame at a moment with one pixel for a point.</summary>
    public RasterImage Draw(double progress)
    {
        DisplayList frame = Frame(progress);
        return Draw(frame, new RasterBackendOptions { ImageMaterializer = _session!.ImageMaterializer });
    }

    public static RasterImage Draw(DisplayList frame, RasterBackendOptions? options = null)
    {
        return new ManagedRasterBackend(options ?? new RasterBackendOptions()).Rasterize(frame, new PixelSize((int)frame.PageSize.Width, (int)frame.PageSize.Height), CancellationToken.None);
    }

    /// <summary>Gets the edges of what is not white, in pixels.</summary>
    public static (int Left, int Top, int Right, int Bottom) Bounds(RasterImage image)
    {
        (int left, int top, int right, int bottom) = (int.MaxValue, int.MaxValue, -1, -1);
        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                (byte red, byte green, byte blue) = image.At(x, y);
                if (Math.Min(red, Math.Min(green, blue)) < 128)
                {
                    (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x + 1), Math.Max(bottom, y + 1));
                }
            }
        }

        return (left, top, right, bottom);
    }

    public void Dispose()
    {
        _session?.Dispose();
        Scene.Dispose();
    }
}

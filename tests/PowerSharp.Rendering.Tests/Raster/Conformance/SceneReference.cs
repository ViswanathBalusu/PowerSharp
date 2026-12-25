// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Layers.Reference;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paints.Evaluation;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Backends;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.Raster.Conformance;

/// <summary>
/// The colors of a scene of fills and isolated layers by the reference evaluator and the reference compositor of S03.14 (T25.21.04, T26.19.04), in double precision at the
/// centers of the pixels. PowerSharp.Rendering.Native.Tests compiles this file too.
/// </summary>
internal sealed class SceneReference
{
    // Between the center of a pixel and the positions that its color is compared with, in pixels.
    private const double Near = 0.01;

    private readonly DisplayList _page;
    private readonly double _scale;
    private readonly Dictionary<int, RgbaImage> _coverage = [];
    private readonly Dictionary<int, RgbaImage> _drawn = [];

    /// <summary>Prepares the reference of a scene.</summary>
    /// <param name="page">The scene.</param>
    /// <param name="dpi">The resolution.</param>
    /// <param name="hasDrawnFills">Whether the compositor gets the 8-bit colors that the managed rasterizer draws for each fill, so that only the compositing is compared, and
    /// not those of the reference evaluator, whose difference would add to it.</param>
    public SceneReference(DisplayList page, int dpi, bool hasDrawnFills = false)
    {
        _page = page;
        _scale = dpi / 72.0;
        ReadOnlySpan<Command> commands = page.Commands;
        for (int i = 0; i < commands.Length; i++)
        {
            if (commands[i].Opcode == Opcode.FillPath)
            {
                FillPathView fill = commands[i].AsFillPath();
                var builder = new DisplayListBuilder(page.PageSize);
                builder.FillPath(builder.AddPath(page.Resources[fill.Path]), builder.AddPaint(new SolidPaint(new ColorF(0f, 0f, 0f, 1f))), fill.FillRule);
                _coverage.Add(i, Render(builder.Build(), dpi, null));
                if (hasDrawnFills)
                {
                    builder = new DisplayListBuilder(page.PageSize);
                    builder.FillPath(builder.AddPath(page.Resources[fill.Path]), builder.AddPaint(page.Resources[fill.Paint]), fill.FillRule);
                    _drawn.Add(i, Render(builder.Build(), dpi, null));
                }
            }
        }
    }

    /// <summary>Draws a page without its background, with the managed rasterizer or the one of a factory.</summary>
    /// <param name="page">The page.</param>
    /// <param name="dpi">The resolution.</param>
    /// <param name="factory">The factory; <see langword="null"/> for the managed rasterizer.</param>
    /// <returns>The premultiplied pixels.</returns>
    public static RgbaImage Render(DisplayList page, int dpi, IRasterBackendFactory? factory)
    {
        var raster = new RasterOptions { Dpi = dpi, Background = RasterBackground.Transparent, PixelFormat = RasterPixelFormat.Rgba32 };
        using RasterParityResult result = RasterParityRenderer.RenderBoth(page, new RasterParityOptions { Raster = raster }, factory);
        RasterImage surface = factory is null ? result.ManagedSurface : result.NativeSurface ?? throw new InvalidOperationException(result.FallbackReason);
        var image = new RgbaImage(surface.Width, surface.Height);
        for (int y = 0; y < surface.Height; y++)
        {
            surface.GetRowSpan(y)[..(surface.Width * 4)].CopyTo(image.Pixels.AsSpan(y * surface.Width * 4));
        }

        return image;
    }

    /// <summary>Gets the largest difference of a channel of a pixel from the reference, whose color is rounded to 8 bits too.</summary>
    /// <param name="image">The pixels of <see cref="Render"/>.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The difference; <see langword="null"/> on the edge of a path and where the color jumps within a hundredth of a pixel, where the reference tells nothing.</returns>
    public int? Difference(RgbaImage image, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (Color(x, y, 0, 0) is not { } color)
        {
            return null;
        }

        foreach ((double dx, double dy) in new[] { (-Near, -Near), (Near, -Near), (-Near, Near), (Near, Near) })
        {
            if (Color(x, y, dx, dy) is not { } other || Largest(color, other) > 1.0)
            {
                return null;
            }
        }

        ReadOnlySpan<byte> pixel = image.Pixels.AsSpan(((y * image.Width) + x) * 4, 4);
        int difference = 0;
        foreach ((double expected, byte actual) in new[] { (color.R, pixel[0]), (color.G, pixel[1]), (color.B, pixel[2]), (color.A, pixel[3]) })
        {
            difference = Math.Max(difference, Math.Abs(actual - (int)Math.Floor((Math.Clamp(expected, 0.0, 1.0) * 255.0) + 0.5)));
        }

        return difference;
    }

    private static double Largest(PremultipliedColorD a, PremultipliedColorD b)
    {
        return 255.0 * Math.Max(Math.Max(Math.Abs(a.R - b.R), Math.Abs(a.G - b.G)), Math.Max(Math.Abs(a.B - b.B), Math.Abs(a.A - b.A)));
    }

    private PremultipliedColorD? Color(int x, int y, double dx, double dy)
    {
        var point = new PointF((float)((x + 0.5 + dx) / _scale), (float)((y + 0.5 + dy) / _scale));
        var backdrops = new Stack<(PremultipliedColorD Color, LayerParams Layer)>();
        PremultipliedColorD color = default;
        ReadOnlySpan<Command> commands = _page.Commands;
        for (int i = 0; i < commands.Length; i++)
        {
            switch (commands[i].Opcode)
            {
                case Opcode.FillPath:
                    byte coverage = _coverage[i].Pixels[(((y * _coverage[i].Width) + x) * 4) + 3];
                    if (coverage is not 0 and not 255)
                    {
                        return null;
                    }

                    if (coverage == 255)
                    {
                        PremultipliedColorD source = _drawn.TryGetValue(i, out RgbaImage? drawn)
                            ? Drawn(drawn.Pixels.AsSpan(((y * drawn.Width) + x) * 4, 4))
                            : Evaluated(PaintEvaluator.Evaluate(_page.Resources[commands[i].AsFillPath().Paint], point));
                        color = Compositor.Composite(source, color, BlendMode.Normal, CompositeOperator.SourceOver);
                    }

                    break;
                case Opcode.PushLayer:
                    LayerParams layer = commands[i].AsPushLayer(_page.Payloads).Parameters;
                    if (layer.Bounds is not null || layer.ClipPathId is not null || layer.Mask is not null || layer.Effects is not null)
                    {
                        throw new NotSupportedException("The reference knows layers with an opacity, a blend mode and an operator.");
                    }

                    backdrops.Push((color, layer));
                    color = default;
                    break;
                case Opcode.PopLayer:
                    (PremultipliedColorD backdrop, LayerParams parameters) = backdrops.Pop();
                    color = Compositor.Composite(color, backdrop, parameters.Opacity, parameters.Blend, parameters.Composite);
                    break;
                default:
                    throw new NotSupportedException($"The reference does not know {commands[i].Opcode}.");
            }
        }

        return color;

        static PremultipliedColorD Drawn(ReadOnlySpan<byte> pixel)
        {
            return new PremultipliedColorD(pixel[0] / 255.0, pixel[1] / 255.0, pixel[2] / 255.0, pixel[3] / 255.0);
        }

        static PremultipliedColorD Evaluated(ColorF paint)
        {
            double alpha = paint.A;
            return new PremultipliedColorD(paint.R * alpha, paint.G * alpha, paint.B * alpha, alpha);
        }
    }
}

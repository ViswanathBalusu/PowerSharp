// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Strokes;

/// <summary>
/// A 100 × 100 surface that strokes are drawn on end to end through the command executor, with helpers to read the coverage of an opaque
/// red paint back (the alpha of a pixel is its 8-bit coverage), for the hairline, thin-stroke and dash tests of S25.02.
/// </summary>
internal sealed class StrokeSurface : IDisposable
{
    internal const int Size = 100;

    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);

    internal StrokeSurface(bool antialias = true)
    {
        Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        Pool = new SurfacePool(Budget);
        Target = Pool.Rent(Size, Size);
        Context = new RenderContext(Pool, Target, Budget, RasterLimits.Default, antialias: antialias, simd: RasterSimd.Select(0));
    }

    internal ResourceBudget Budget { get; }

    internal SurfacePool Pool { get; }

    internal Surface Target { get; }

    internal RenderContext Context { get; }

    // A polyline through the points.
    internal static Path Line(params Vector2[] points)
    {
        PathBuilder builder = new PathBuilder().MoveTo(points[0]);
        for (int i = 1; i < points.Length; i++)
        {
            builder.LineTo(points[i]);
        }

        return builder.ToPath();
    }

    // A page that strokes one path with a solid paint, under a transform when one is given.
    internal static DisplayList Page(Path path, StrokeStyle style, Matrix3x2? transform = null, ColorF? color = null)
    {
        var builder = new DisplayListBuilder(new SizeF(Size, Size));
        if (transform is { } matrix)
        {
            builder.PushTransform(matrix);
        }

        builder.StrokePath(builder.AddPath(path), builder.AddStroke(style), builder.AddPaint(new SolidPaint(color ?? s_red)));
        if (transform is not null)
        {
            builder.PopTransform();
        }

        return builder.Build();
    }

    // The area that the rectangle [left, right] x [top, bottom] covers of pixel (x, y), as a coverage in 0..255 (not rounded).
    internal static double ExactCoverage(int x, int y, double left, double top, double right, double bottom)
    {
        double width = Math.Max(0.0, Math.Min(x + 1.0, right) - Math.Max(x, left));
        double height = Math.Max(0.0, Math.Min(y + 1.0, bottom) - Math.Max(y, top));
        return width * height * 255.0;
    }

    // Draws a page into a fresh surface.
    internal void Draw(DisplayList page)
    {
        new CommandExecutor().RenderToSurface(page, Context);
    }

    // The alpha of a pixel; the paint is opaque red, so alpha equals the 8-bit coverage.
    internal int Alpha(int x, int y)
    {
        return Target.GetRow(y)[(4 * x) + 3];
    }

    // The sum of the alpha of the pixels of a column, in 8-bit steps.
    internal int ColumnSum(int x)
    {
        int sum = 0;
        for (int y = 0; y < Size; y++)
        {
            sum += Alpha(x, y);
        }

        return sum;
    }

    // The sum of the coverage of all pixels in units of pixels of area.
    internal double TotalCoverage()
    {
        long sum = 0;
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                sum += Alpha(x, y);
            }
        }

        return sum / 255.0;
    }

    // A copy of all alpha values, row by row.
    internal byte[] AlphaPlane()
    {
        byte[] plane = new byte[Size * Size];
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                plane[(y * Size) + x] = (byte)Alpha(x, y);
            }
        }

        return plane;
    }

    public void Dispose()
    {
        Pool.Dispose();
        Budget.Dispose();
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Execution;

namespace PowerSharp.Rendering.Raster.Images;

/// <summary>
/// The missing-image placeholder of chapter 14 (RR-IMG-040, FR-RAS-178, T25.04.06): a #F2F2F2 fill of the destination parallelogram, a
/// #A6A6A6 border one device pixel wide inside it, and a broken-picture icon in its centre, a quarter of its shorter side in size. The
/// image opacity applies to all three.
/// </summary>
internal static class PlaceholderDrawer
{
    private const byte Background = MissingImagePlaceholder.Background;
    private const byte Line = MissingImagePlaceholder.Line;

    internal static void Draw(RenderContext context, Matrix3x2 device, HandlerGuards.PixelBox box, byte opacity)
    {
        double across = Math.Sqrt(((double)device.M11 * device.M11) + ((double)device.M12 * device.M12));
        double down = Math.Sqrt(((double)device.M21 * device.M21) + ((double)device.M22 * device.M22));
        double area = Math.Abs(((double)device.M11 * device.M22) - ((double)device.M12 * device.M21));
        if (!(area > 0.0))
        {
            return;
        }

        Vector2[] outer = [new(0f, 0f), new(1f, 0f), new(1f, 1f), new(0f, 1f)];
        Fill(context, device, box, outer, [new FlatSubpath(0, 4, true)], FillRule.NonZero, Background, opacity);

        // One device pixel inward from the two pairs of edges, in unit coordinates.
        float u = (float)Math.Min(0.5, down / area);
        float v = (float)Math.Min(0.5, across / area);
        Vector2[] ring = [.. outer, new(u, v), new(1f - u, v), new(1f - u, 1f - v), new(u, 1f - v)];
        Fill(context, device, box, ring, [new FlatSubpath(0, 4, true), new FlatSubpath(4, 4, true)], FillRule.EvenOdd, Line, opacity);

        double side = Math.Min(across, down) / 4.0;
        double width = side / across;
        double height = side / down;
        ReadOnlySpan<Vector2> shape = MissingImagePlaceholder.Icon;
        var icon = new Vector2[shape.Length];
        for (int i = 0; i < icon.Length; i++)
        {
            icon[i] = new Vector2((float)(0.5 + ((shape[i].X - 0.5) * width)), (float)(0.5 + ((shape[i].Y - 0.5) * height)));
        }

        ReadOnlySpan<FlatSubpath> pieces = [new(0, 8, true), new(8, 8, true), new(16, 3, true), new(19, 4, true)];
        Fill(context, device, box, icon, pieces, FillRule.NonZero, Line, opacity);
    }

    private static void Fill(
        RenderContext context,
        Matrix3x2 device,
        HandlerGuards.PixelBox box,
        ReadOnlySpan<Vector2> points,
        ReadOnlySpan<FlatSubpath> contours,
        FillRule rule,
        byte grey,
        byte opacity)
    {
        byte colour = Div255.Multiply(grey, opacity);
        var source = SpanSource.Solid(colour, colour, colour, opacity);
        source = context.Layers.ApplyDirectOpacity(in source, context.Simd.Kernels);
        context.Fills.FillOutline(context, Opcode.DrawImage, points, contours, device, box, rule, in source);
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Rendering.SvgConversion;

/// <summary>What a command covers: a filled path, or a stroked one, in page pixels after its transform.</summary>
/// <param name="Path">The path in user units.</param>
/// <param name="Rule">The rule of a filled path.</param>
/// <param name="Stroke">The stroke, or <see langword="null"/> for a filled path.</param>
/// <param name="Transform">From user units to page pixels.</param>
/// <param name="Box">What it covers at most, in page pixels.</param>
/// <param name="Unit">Commands of one unit, such as the letters of a text, may cover each other.</param>
internal readonly record struct LayerInk(Path Path, FillRule Rule, StrokeStyle? Stroke, Matrix3x2 Transform, RectangleF Box, object Unit);

/// <summary>
/// Tells whether things drawn in a translucent layer cover each other. If they do not, each of them can take the opacity of the layer; if they do, what
/// lies below would show through, which it does not in the layer (FR-IMG-571).
/// </summary>
internal static class LayerOverlap
{
    // More things than these are not compared; they count as covering each other.
    private const int MaxItems = 500;
    private const int MaxDrawn = 100;

    /// <summary>Compares the things of a layer.</summary>
    /// <param name="page">The size of the page in pixels.</param>
    /// <param name="inks">The things, in paint order.</param>
    /// <param name="cancellationToken">Cancels the comparison.</param>
    internal static bool Any(SizeF page, ReadOnlySpan<LayerInk> inks, CancellationToken cancellationToken)
    {
        if (inks.Length > MaxItems)
        {
            return true;
        }

        var meets = new List<int>();
        for (int i = 0; i < inks.Length; i++)
        {
            for (int j = 0; j < inks.Length; j++)
            {
                if (!ReferenceEquals(inks[i].Unit, inks[j].Unit) && Meets(inks[i].Box, inks[j].Box))
                {
                    meets.Add(i);
                    break;
                }
            }
        }

        if (meets.Count == 0)
        {
            return false;
        }

        if (meets.Count > MaxDrawn)
        {
            return true;
        }

        // Each thing is drawn alone in black, and compared with those before it. Neighbors that share an edge share its pixels, but no pixel
        // that both cover for the most part.
        const int Most = 160;
        double scale = Math.Clamp(Math.Max(page.Width, page.Height), 256, 1024) / Math.Max(page.Width, page.Height);
        var size = new PixelSize(Math.Max((int)Math.Ceiling(page.Width * scale), 1), Math.Max((int)Math.Ceiling(page.Height * scale), 1));
        byte[] covered = new byte[size.Width * size.Height];
        var backend = new ManagedRasterBackend();
        for (int at = 0; at < meets.Count;)
        {
            object unit = inks[meets[at]].Unit;
            var builder = new DisplayListBuilder(page);
            for (; at < meets.Count && ReferenceEquals(inks[meets[at]].Unit, unit); at++)
            {
                LayerInk ink = inks[meets[at]];
                PaintId black = builder.AddPaint(new SolidPaint(new ColorF(0, 0, 0, 1)));
                builder.PushTransform(ink.Transform);
                if (ink.Stroke is { } stroke)
                {
                    builder.StrokePath(builder.AddPath(ink.Path), builder.AddStroke(stroke), black);
                }
                else
                {
                    builder.FillPath(builder.AddPath(ink.Path), black, ink.Rule);
                }

                builder.PopTransform();
            }

            using RasterImage drawn = backend.Rasterize(builder.Build(), size, cancellationToken);
            using RasterImage straight = PixelConverter.Convert(drawn, PixelFormat.Rgba32);
            for (int y = 0; y < size.Height; y++)
            {
                ReadOnlySpan<byte> row = straight.GetRowSpan(y);
                for (int x = 0; x < size.Width; x++)
                {
                    int pixel = (y * size.Width) + x;
                    byte alpha = row[(x * 4) + 3];
                    if (alpha >= Most && covered[pixel] >= Most)
                    {
                        return true;
                    }

                    covered[pixel] = Math.Max(covered[pixel], alpha);
                }
            }
        }

        return false;
    }

    private static bool Meets(RectangleF a, RectangleF b)
    {
        return Math.Min(a.Right, b.Right) > Math.Max(a.Left, b.Left) && Math.Min(a.Bottom, b.Bottom) > Math.Max(a.Top, b.Top);
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.SvgConversion;

/// <summary>A picture of one element that shapes cannot express: the element is drawn alone, cut to what it painted (FR-IMG-571).</summary>
internal static class RasterFallbackPieces
{
    private const int MaxSide = 4096;

    /// <summary>Adds the picture of an element.</summary>
    /// <param name="presentation">The presentation that keeps the picture.</param>
    /// <param name="list">The display list of the whole image.</param>
    /// <param name="node">The element.</param>
    /// <param name="popOfPush">The pop command of every push command.</param>
    /// <param name="target">The shapes that the picture is added to.</param>
    /// <param name="space">From page pixels to EMU on the slide.</param>
    /// <param name="scaleX">The pixels of the picture per page pixel.</param>
    /// <param name="scaleY">The same in the other direction.</param>
    /// <param name="cancellationToken">Cancels the drawing.</param>
    internal static void Add(Presentation presentation, DisplayList list, SvgNode node, Dictionary<int, int> popOfPush, ShapeCollection target, Matrix3x2 space, double scaleX, double scaleY, CancellationToken cancellationToken)
    {
        // The element with the transforms, clips and layers around it.
        ReadOnlySpan<Command> all = list.Commands;
        var commands = new List<Command>(node.End - node.Start + 1 + (2 * node.Open.Length));
        foreach (int push in node.Open)
        {
            commands.Add(all[push]);
        }

        for (int i = node.Start; i <= node.End && i < all.Length; i++)
        {
            commands.Add(all[i]);
        }

        for (int i = node.Open.Length - 1; i >= 0; i--)
        {
            commands.Add(all[popOfPush[node.Open[i]]]);
        }

        var alone = new DisplayList(list.PageSize, null, list.Info, [.. commands], [], list.Resources, list.Payloads);
        double fit = Math.Min(1, MaxSide / Math.Max(list.PageSize.Width * scaleX, list.PageSize.Height * scaleY));
        var size = new PixelSize(
            Math.Max((int)Math.Ceiling(list.PageSize.Width * scaleX * fit), 1),
            Math.Max((int)Math.Ceiling(list.PageSize.Height * scaleY * fit), 1));
        using RasterImage drawn = new ManagedRasterBackend().Rasterize(alone, size, cancellationToken);
        using RasterImage straight = PixelConverter.Convert(drawn, PixelFormat.Rgba32);
        int left = size.Width;
        int top = size.Height;
        int right = -1;
        int bottom = -1;
        for (int y = 0; y < size.Height; y++)
        {
            ReadOnlySpan<byte> row = straight.GetRowSpan(y);
            for (int x = 0; x < size.Width; x++)
            {
                if (row[(x * 4) + 3] != 0)
                {
                    (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
                }
            }
        }

        if (right < 0)
        {
            return;
        }

        using var piece = RasterImage.Create(right - left + 1, bottom - top + 1, PixelFormat.Rgba32);
        for (int y = 0; y < piece.Height; y++)
        {
            straight.GetRowSpan(top + y).Slice(left * 4, piece.Width * 4).CopyTo(piece.GetRowSpan(y));
        }

        using var png = new MemoryStream();
        piece.Encode(png, new PngEncoderOptions(), cancellationToken);
        double toPageX = list.PageSize.Width / (double)size.Width;
        double toPageY = list.PageSize.Height / (double)size.Height;
        var from = Vector2.Transform(new Vector2((float)(left * toPageX), (float)(top * toPageY)), space);
        var to = Vector2.Transform(new Vector2((float)((right + 1) * toPageX), (float)((bottom + 1) * toPageY)), space);
        var frame = new Rect2D(
            new Length((long)Math.Round(from.X)),
            new Length((long)Math.Round(from.Y)),
            new Length((long)Math.Round(to.X - from.X)),
            new Length((long)Math.Round(to.Y - from.Y)));
        _ = target.AddPicture(presentation.Images.Add(png.ToArray()).Reference, frame, Pictures.PictureFit.Stretch);
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Runtime.Intrinsics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Layers;

namespace PowerSharp.Rendering.Raster.Images;

/// <summary>
/// Draws a <c>DrawImage</c> command (spec 25 section 4.8, FR-RAS-170, FR-RAS-174, FR-RAS-176, T25.04.01): the destination
/// parallelogram is filled through the coverage, clip and compositing steps of a path fill, with the sampled image as its source.
/// </summary>
/// <remarks>
/// The image is materialized at its destination device size, and only the pixels of the parallelogram within the clip are visited.
/// Where the source rectangle goes beyond the image, the parallelogram stays transparent: only the part that shows the image is filled.
/// Vector resources without effects are drawn by <see cref="VectorImageDrawer"/> through the executor, those with effects from the pixels
/// of <see cref="VectorImageRasterizer"/>, and a failed materialization draws the
/// placeholder of <see cref="PlaceholderDrawer"/>.
/// </remarks>
internal static class ImageDrawer
{
    /// <summary>Draws the image of a command into the target of the context.</summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="command">The command.</param>
    internal static void Draw(RenderContext context, DrawImageView command)
    {
        ArgumentNullException.ThrowIfNull(context);
        DisplayList? page = context.Page;
        if (page is null
            || !page.Resources.Images.TryGet(command.Image, out object? resource)
            || resource is not ImageResource image
            || (image.IsVector && image.Effects.IsEmpty)
            || !HandlerGuards.TryGetImageBox(context, command, out HandlerGuards.PixelBox box))
        {
            return;
        }

        Matrix3x2 device = PaintSpace.Compose(command.Transform, context.State.Transform);
        byte opacity = LayerStack.OpacityFactor(command.Opacity);
        if (opacity == 0 || !ImageMapping.IsDrawable(device, command.SourceRect))
        {
            return;
        }

        Size2I target = TargetSize(context, device, command.SourceRect, image);
        if ((context.Images ??= new ImageSource()).Get(context, image, command.Image, target) is not { } materialized)
        {
            PlaceholderDrawer.Draw(context, device, box, opacity);
            return;
        }

        MaterializedImage pixels = materialized.Pixels;
        if (!ImageMapping.TryCreate(device, command.SourceRect, pixels.Size, out ImageMapping mapping)
            || !(mapping.Left < mapping.Right && mapping.Top < mapping.Bottom))
        {
            return;
        }

        ImageInterpolation mode = Samplers.Resolve(command.Interpolation, context.InterpolationOverride);
        var source = SpanSource.FromShader(Shader(context, materialized, mapping, device, command.SourceRect, mode, opacity));
        source = context.Layers.ApplyDirectOpacity(in source, context.Simd.Kernels);
        ReadOnlySpan<FlatSubpath> contour = [new FlatSubpath(0, 4, true)];
        ReadOnlySpan<Vector2> corners = [new(mapping.Left, mapping.Top), new(mapping.Right, mapping.Top), new(mapping.Right, mapping.Bottom), new(mapping.Left, mapping.Bottom)];
        context.Fills.FillOutline(context, Opcode.DrawImage, corners, contour, device, box, FillRule.NonZero, in source);
    }

    // A HighQuality image that is shrunk to less than half is sampled from the mip level of its source rectangle (FR-RAS-173).
    private static ImageShader Shader(
        RenderContext context,
        PageImage image,
        ImageMapping mapping,
        Matrix3x2 device,
        PowerSharp.Primitives.Geometry.RectangleF sourceRect,
        ImageInterpolation mode,
        byte opacity)
    {
        MaterializedImage pixels = image.Pixels;
        int level = 0;
        if (mode == ImageInterpolation.HighQuality)
        {
            double across = Math.Sqrt(((double)device.M11 * device.M11) + ((double)device.M12 * device.M12));
            double down = Math.Sqrt(((double)device.M21 * device.M21) + ((double)device.M22 * device.M22));
            double scale = Math.Min(across / ((double)sourceRect.Width * pixels.Size.Width), down / ((double)sourceRect.Height * pixels.Size.Height));
            level = MipPyramid.LevelFor(scale);
        }

        if (level == 0)
        {
            return new ImageShader(
                pixels.Memory,
                pixels.Stride,
                (mapping.FirstColumn, mapping.LastColumn),
                (mapping.FirstRow, mapping.LastRow),
                mapping,
                (0, 0, 1.0),
                mode,
                opacity,
                context.Simd.Kernels);
        }

        MipPyramid pyramid = image.Pyramid(
            context,
            mapping.FirstColumn,
            mapping.FirstRow,
            mapping.LastColumn - mapping.FirstColumn + 1,
            mapping.LastRow - mapping.FirstRow + 1);
        (ReadOnlyMemory<byte> texels, int stride, int width, int height) = pyramid.Level(ref level);
        return new ImageShader(
            texels,
            stride,
            (0, width - 1),
            (0, height - 1),
            mapping,
            (mapping.FirstColumn, mapping.FirstRow, 1.0 / (1 << level)),
            mode,
            opacity,
            context.Simd.Kernels);
    }

    // The device lengths of the edges of the parallelogram, rounded up, divided by the visible fraction of the source and capped by
    // the size of the image and by the render limits.
    internal static Size2I TargetSize(RenderContext context, Matrix3x2 device, PowerSharp.Primitives.Geometry.RectangleF sourceRect, ImageResource image)
    {
        // A vector image has as many pixels as asked for (VectorImage.RasterFallbackSize), whatever size its file states.
        Size2I intrinsic = image.IsVector ? default : image.PixelSize;
        double width = Math.Sqrt(((double)device.M11 * device.M11) + ((double)device.M12 * device.M12));
        double height = Math.Sqrt(((double)device.M21 * device.M21) + ((double)device.M22 * device.M22));
        int maximum = Math.Max(1, context.Limits.MaxRenderDimension);
        int w = Side(width, sourceRect.Width, intrinsic.Width, maximum);
        int h = Side(height, sourceRect.Height, intrinsic.Height, maximum);
        long most = Math.Max(1L, context.Limits.MaxRenderPixels);
        if ((long)w * h > most)
        {
            h = (int)Math.Max(1L, most / w);
        }

        return new Size2I(w, h);
    }

    private static int Side(double edge, float fraction, int intrinsic, int maximum)
    {
        // The tolerance keeps an exact size from being rounded up by the rounding of the matrix.
        double wanted = Math.Ceiling((Math.Ceiling(edge - 1e-3) / Math.Min(fraction, 1f)) - 1e-3);
        int cap = intrinsic > 0 ? Math.Min(intrinsic, maximum) : maximum;
        return wanted >= cap ? cap : Math.Max(1, (int)wanted);
    }

    private sealed class ImageShader : ISpanShader
    {
        private readonly ReadOnlyMemory<byte> _pixels;
        private readonly int _stride;
        private readonly TexelAddressing _columns;
        private readonly TexelAddressing _rows;
        private readonly ImageMapping _mapping;
        private readonly (double Column, double Row, double Scale) _level;
        private readonly ImageInterpolation _mode;
        private readonly byte _opacity;
        private readonly SimdKernelSet _kernels;

        internal ImageShader(
            ReadOnlyMemory<byte> pixels,
            int stride,
            (int First, int Last) columns,
            (int First, int Last) rows,
            ImageMapping mapping,
            (double Column, double Row, double Scale) level,
            ImageInterpolation mode,
            byte opacity,
            SimdKernelSet kernels)
        {
            _pixels = pixels;
            _stride = stride;
            _columns = new TexelAddressing(columns.First, columns.Last, TexelAddressMode.Clamp);
            _rows = new TexelAddressing(rows.First, rows.Last, TexelAddressMode.Clamp);
            _mapping = mapping;
            _level = level;
            _mode = mode;
            _opacity = opacity;
            _kernels = kernels;
        }

        public bool IsOpaque => false;

        public void Shade(int x, int y, Span<byte> destination)
        {
            var grid = new TexelGrid(_pixels.Span, _stride, _columns, _rows);
            int i = _kernels >= SimdKernelSet.Vector256 && _mode == ImageInterpolation.Bilinear ? ShadeVector256(in grid, x, y, destination) : 0;
            for (; i < destination.Length / 4; i++)
            {
                Span<byte> pixel = destination.Slice(i * 4, 4);
                _mapping.Map(x + i, y, out double u, out double v);
                Samplers.Sample(_mode, in grid, (u - _level.Column) * _level.Scale, (v - _level.Row) * _level.Scale, pixel);
                if (_opacity != 255)
                {
                    for (int channel = 0; channel < 4; channel++)
                    {
                        pixel[channel] = Div255.Multiply(pixel[channel], _opacity);
                    }
                }
            }
        }

        // Shades the whole vectors of a segment and returns the number of pixels done; the coordinates are those of the loop above.
        private int ShadeVector256(in TexelGrid grid, int x, int y, Span<byte> destination)
        {
            var column = Vector256.Create(_level.Column);
            var row = Vector256.Create(_level.Row);
            var scale = Vector256.Create(_level.Scale);
            int count = destination.Length / 4;
            int i = 0;
            for (; i <= count - SamplerKernels.Lanes; i += SamplerKernels.Lanes)
            {
                _mapping.MapVector256(x + i, y, out Vector256<double> u, out Vector256<double> v);
                SamplerKernels.BilinearVector256(in grid, (u - column) * scale, (v - row) * scale, Vector256<ulong>.AllBitsSet, destination[(i * 4)..]);
            }

            if (_opacity != 255)
            {
                SpanKernels.Multiply(_kernels, destination[..(i * 4)], _opacity);
            }

            return i;
        }
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Paints;

/// <summary>
/// The shader of a <see cref="PatternPaint"/> (spec 25 section 4.7, FR-RAS-137, T25.03.07): a tile surface of whole device pixels that
/// repeats over the plane.
/// </summary>
/// <remarks>
/// <para>
/// <b>Paint space.</b> Tile space is paint space: the matrix from tile space to the device is the pattern transform times the current
/// transform (<see cref="PaintSpaceMapper"/>). The tile rectangle <c>(x, y, w, h)</c> in tile space is one repeat of the pattern.
/// </para>
/// <para>
/// <b>Axis-aligned mappings.</b> When the matrix has no rotation or skew (its off-diagonal entries are zero, up to a relative 10⁻⁶), the
/// device size of a tile is |m11| × w by |m22| × h, rounded to whole pixels (<see cref="PatternTileRenderer.RoundTileSize"/>), so the tile
/// scale changes by at most half a pixel. The tile surface is then repeated with integer wrap: pixel (x, y) shows tile pixel
/// ((x − px) mod W, (y − py) mod H), where (px, py) is the device position of the left and top edge of the tile that holds the tile-space
/// origin of the pattern, rounded half up to a whole pixel. Every repeat is an exact copy of the first, so no seam can appear. The period
/// is W and H pixels, not the exact |m11| × w, which is what the scale adjustment of FR-RAS-137 means.
/// </para>
/// <para>
/// <b>Rotated and skewed mappings.</b> The tile surface has the size of the lengths of the device images of the two tile axes, rounded the
/// same way. Each pixel centre is mapped to tile space, reduced to the tile rectangle with wrap and scaled to the tile surface, whose
/// pixels are then interpolated bilinearly at the pixel centres with 8-bit weights and wrap addressing (so the seam between two repeats is
/// interpolated like the rest). The period of the pattern is exact; only the resolution of the tile is rounded. A mapping that swaps the
/// axes (a rotation by 90 degrees) is also sampled this way.
/// </para>
/// <para>
/// <b>Visible part.</b> Of a large tile only the pixels that the surface can show are rendered (<see cref="TileCoverage"/>): the columns and
/// rows that the integer wrap reads, or, for a sampled mapping, square cells when a pixel in them is first read. The pixels are those of
/// the whole tile. A tile that cannot be drawn in parts and is much larger than what is read of it is drawn at a lower resolution and
/// sampled, whatever its mapping (<see cref="PatternTileRenderer"/>).
/// </para>
/// <para>
/// A pattern whose tile is empty (alpha 0 everywhere) draws nothing; a tile that is opaque everywhere gives an opaque shader, which the
/// compositor writes without reading the surface.
/// </para>
/// </remarks>
internal static class PatternShader
{
    // Entries of a matrix below this fraction of the diagonal are zero for the purpose of choosing the integer wrap.
    private const float AxisAlignedTolerance = 1e-6f;

    /// <summary>Creates the source that draws a pattern paint, rendering its tile when the page has none of that size yet.</summary>
    /// <param name="context">The context of the render, with the page whose resources the pattern uses and the tile cache.</param>
    /// <param name="paint">The pattern.</param>
    /// <param name="transform">The current transform of the render state.</param>
    /// <param name="source">The source when the method returns <see langword="true"/>; the default source otherwise.</param>
    /// <param name="area">The pixels that will be shaded, or <see langword="null"/> for those that the current surface keeps.</param>
    /// <returns>
    /// <see langword="false"/> when the command must draw nothing: the paint space is singular or not finite (FR-DLS-037), the tile is empty,
    /// too large, or its image or sub-list cannot be had.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="paint"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The tile does not fit in the memory budget.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled while the tile was drawn.</exception>
    internal static bool TryCreate(RenderContext context, PatternPaint paint, Matrix3x2 transform, out SpanSource source, LayerRect? area = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(paint);
        source = default;
        if (!PaintSpaceMapper.TryCreate(paint, transform, out PaintSpaceMapper mapper))
        {
            return false;
        }

        Matrix3x2 m = mapper.PaintToDevice;
        RectangleF tileRect = paint.TileRect;
        bool axisAligned = IsAxisAligned(m);
        double extentX = tileRect.Width * (axisAligned ? Math.Abs((double)m.M11) : Length(m.M11, m.M12));
        double extentY = tileRect.Height * (axisAligned ? Math.Abs((double)m.M22) : Length(m.M21, m.M22));
        int width = SizeOf(extentX);
        int height = SizeOf(extentY);

        // A mirrored tile is only needed where the integer wrap repeats the surface; the sampled route follows the matrix itself.
        bool flipX = axisAligned && m.M11 < 0f;
        bool flipY = axisAligned && m.M22 < 0f;
        LayerRect read = area ?? context.State.Target.Window;
        (int phaseX, int phaseY) = axisAligned ? WrapPhase(m, tileRect, width, height, flipX, flipY) : default;
        TileCoverage coverage = axisAligned
            ? TileCoverage.OfWrap(read, phaseX, phaseY, width, height)
            : TileCoverage.OfSampled(width, height, ShapeOf(read, in mapper, tileRect, width, height));
        if (!context.Patterns.TryGetTile(context, paint, width, height, flipX, flipY, out PatternTile? tile, coverage, read.Area) || tile!.IsEmpty)
        {
            return false;
        }

        ISpanShader shader = axisAligned && !tile.IsReduced
            ? new IntegerWrapShader(tile, phaseX, phaseY)
            : new SampledShader(tile, mapper, tileRect);
        source = SpanSource.FromShader(shader);
        return true;
    }

    // The device size of one tile axis: the extent rounded to whole pixels. An extent beyond the range of an int is passed on as the
    // largest int, which the tile renderer refuses against the dimension limit and reports, so that no number outside the range of an
    // int is ever converted.
    private static int SizeOf(double extent)
    {
        return extent >= int.MaxValue - 1.0 ? int.MaxValue : PatternTileRenderer.RoundTileSize(extent);
    }

    private static bool IsAxisAligned(Matrix3x2 m)
    {
        return Math.Abs(m.M12) <= AxisAlignedTolerance * Math.Abs(m.M11) && Math.Abs(m.M21) <= AxisAlignedTolerance * Math.Abs(m.M22);
    }

    private static double Length(float x, float y)
    {
        return Math.Sqrt(((double)x * x) + ((double)y * y));
    }

    // The tile grid of an axis-aligned mapping: the left (or top) edge of the tile that holds the tile-space origin of the pattern, in
    // device pixels. A mirrored axis has its origin at the right (bottom) edge of the tile.
    private static (int X, int Y) WrapPhase(Matrix3x2 m, RectangleF tileRect, int width, int height, bool flipX, bool flipY)
    {
        double originX = ((double)tileRect.X * m.M11) + ((double)tileRect.Y * m.M21) + m.M31;
        double originY = ((double)tileRect.X * m.M12) + ((double)tileRect.Y * m.M22) + m.M32;
        double edgeX = flipX ? originX - width : originX;
        double edgeY = flipY ? originY - height : originY;
        return (PhaseOf(edgeX, width), PhaseOf(edgeY, height));
    }

    // How far a sampled mapping moves in the tile from one device pixel to the next.
    private static SampledArea ShapeOf(LayerRect area, in PaintSpaceMapper mapper, RectangleF tileRect, int width, int height)
    {
        double u = width / (double)tileRect.Width;
        double v = height / (double)tileRect.Height;
        return new SampledArea(area.Width, area.Height, mapper.DxX * u, mapper.DxY * v, mapper.DyX * u, mapper.DyY * v);
    }
    // floor(edge + 1/2) reduced to [0, period), exactly, for any finite edge.
    private static int PhaseOf(double edge, int period)
    {
        double whole = Math.Floor(edge + 0.5);
        double remainder = whole % period;
        if (remainder < 0.0)
        {
            remainder += period;
        }

        return (int)remainder;
    }

    private static int Mod(int value, int modulus)
    {
        int r = value % modulus;
        return r < 0 ? r + modulus : r;
    }

    // Repeats the tile surface with integer wrap: pixel (x, y) is tile pixel ((x - phaseX) mod W, (y - phaseY) mod H).
    private sealed class IntegerWrapShader(PatternTile tile, int phaseX, int phaseY) : ISpanShader
    {
        public bool IsOpaque { get; } = tile.IsOpaque;

        public void Shade(int x, int y, Span<byte> destination)
        {
            int width = tile.Width;
            int row = Mod(y - phaseY, tile.Height);
            int count = destination.Length / Surface.BytesPerPixel;
            int column = Mod(x - phaseX, width);
            int done = 0;
            while (done < count)
            {
                ReadOnlySpan<byte> pixels = tile.GetRun(column, row, Math.Min(width - column, count - done));
                pixels.CopyTo(destination[(done * Surface.BytesPerPixel)..]);
                int run = pixels.Length / Surface.BytesPerPixel;
                done += run;
                column += run;
                if (column == width)
                {
                    column = 0;
                }
            }
        }
    }

    // Samples the tile surface bilinearly at the centre of each pixel, with wrap addressing on both axes. Every operation is a scalar
    // float operation in a fixed order or an integer operation, so the value of a pixel depends on nothing but its position.
    private sealed class SampledShader : ISpanShader
    {
        private readonly PatternTile _tile;
        private readonly PaintSpaceMapper _mapper;
        private readonly float _originX;
        private readonly float _originY;
        private readonly float _scaleX;
        private readonly float _scaleY;

        internal SampledShader(PatternTile tile, PaintSpaceMapper mapper, RectangleF tileRect)
        {
            _tile = tile;
            _mapper = mapper;
            IsOpaque = tile.IsOpaque;
            _originX = tileRect.X;
            _originY = tileRect.Y;
            _scaleX = (float)(tile.Width / (double)tileRect.Width);
            _scaleY = (float)(tile.Height / (double)tileRect.Height);
        }

        public bool IsOpaque { get; }

        public void Shade(int x, int y, Span<byte> destination)
        {
            int count = destination.Length / Surface.BytesPerPixel;
            int width = _tile.Width;
            int height = _tile.Height;
            Surface? whole = _tile.Whole;
            scoped ReadOnlySpan<byte> bytes = whole is null ? default : whole.Bytes;
            int stride = whole?.StrideBytes ?? 0;
            Span<byte> taps = stackalloc byte[4 * Surface.BytesPerPixel];
            for (int i = 0; i < count; i++)
            {
                _mapper.Map(x + i, y, out float paintX, out float paintY);
                float u = Wrap((paintX - _originX) * _scaleX, width) - 0.5f;
                float v = Wrap((paintY - _originY) * _scaleY, height) - 0.5f;
                float floorU = MathF.Floor(u);
                float floorV = MathF.Floor(v);
                int wx = Weight(u - floorU);
                int wy = Weight(v - floorV);
                int x0 = Mod((int)floorU, width);
                int x1 = x0 + 1 == width ? 0 : x0 + 1;
                int y0 = Mod((int)floorV, height);
                int y1 = y0 + 1 == height ? 0 : y0 + 1;
                int p00 = (y0 * stride) + (x0 * Surface.BytesPerPixel);
                int p10 = (y0 * stride) + (x1 * Surface.BytesPerPixel);
                int p01 = (y1 * stride) + (x0 * Surface.BytesPerPixel);
                int p11 = (y1 * stride) + (x1 * Surface.BytesPerPixel);
                if (whole is null)
                {
                    // The four texels can lie in different cells; reading one renders its cell.
                    (p00, p10, p01, p11) = (0, Surface.BytesPerPixel, 2 * Surface.BytesPerPixel, 3 * Surface.BytesPerPixel);
                    _tile.GetRun(x0, y0, 1).CopyTo(taps[p00..]);
                    _tile.GetRun(x1, y0, 1).CopyTo(taps[p10..]);
                    _tile.GetRun(x0, y1, 1).CopyTo(taps[p01..]);
                    _tile.GetRun(x1, y1, 1).CopyTo(taps[p11..]);
                    bytes = taps;
                }

                Span<byte> pixel = destination.Slice(i * Surface.BytesPerPixel, Surface.BytesPerPixel);
                for (int channel = 0; channel < Surface.BytesPerPixel; channel++)
                {
                    int top = (bytes[p00 + channel] * (256 - wx)) + (bytes[p10 + channel] * wx);
                    int bottom = (bytes[p01 + channel] * (256 - wx)) + (bytes[p11 + channel] * wx);
                    pixel[channel] = (byte)((((top * (256 - wy)) + (bottom * wy)) + 32768) >> 16);
                }
            }
        }

        // Reduces a surface coordinate to [0, size) and tames a value that left the range of a float.
        private static float Wrap(float value, int size)
        {
            if (!float.IsFinite(value))
            {
                return 0f;
            }

            float reduced = value - (size * MathF.Floor(value / size));
            return reduced >= size || reduced < 0f ? 0f : reduced;
        }

        // The interpolation weight of the next texel, 0 to 256, rounded half up.
        private static int Weight(float fraction)
        {
            return (int)MathF.Floor((fraction * 256f) + 0.5f);
        }
    }
}

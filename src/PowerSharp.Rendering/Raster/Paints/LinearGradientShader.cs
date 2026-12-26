// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Raster.Compositing;

namespace PowerSharp.Rendering.Raster.Paints;

/// <summary>
/// The shader of a <see cref="LinearGradientPaint"/> (spec 25 section 4.7, FR-RAS-131, RR-RAS-008, T25.03.03): the axial shading of
/// ISO 32000-2 section 8.7.4.5, evaluated at the centre of every pixel.
/// </summary>
/// <remarks>
/// <para>
/// <b>Parameter.</b> With the start s and the end e of the paint and the paint-space point p of a pixel centre
/// (<see cref="PaintSpaceMapper"/>), <c>t = ((p − s) · (e − s)) ÷ ‖e − s‖²</c>. The axis <c>e − s</c> and its squared length are computed
/// once per command in <see cref="double"/> and rounded to <see cref="float"/>; per pixel the parameter is evaluated in <see cref="float"/>
/// in the order <c>(((px − sx) × ax) + ((py − sy) × ay)) ÷ l²</c>, without fused multiply-add. <see cref="ExtendMapping"/> maps it into
/// [0, 1] with the extend mode of the paint, and the pixel takes entry <see cref="GradientLut.IndexOf"/> of the gradient table.
/// </para>
/// <para>
/// <b>Degenerate axis.</b> When the squared length is 0 in <see cref="float"/> (the start and the end coincide, or are too close for the
/// square of their distance to be a <see cref="float"/>), the gradient has no direction and the whole plane takes the colour of the last
/// stop, entry 1,023 of the table, as SVG paints a degenerate gradient vector and as the reference evaluator does. The source is then a
/// constant colour.
/// </para>
/// <para>
/// <b>Kernels.</b> The scalar kernel maps each pixel with <see cref="PaintSpaceMapper.Map"/>. The <see cref="Vector128"/> kernel evaluates
/// four pixels per step with exactly the same operations on the same operands, lane for lane, including the mapping of the pixel centre,
/// so both kernels write the same bytes; the entries are then read from the table one pixel at a time, because <see cref="Vector128"/> has
/// no portable gather. <see cref="GradientKernels"/> does the same with <see cref="Vector256"/> (T25.17.02). The pixels after the last whole vector go through the narrower kernels.
/// </para>
/// </remarks>
internal sealed class LinearGradientShader : ISpanShader
{
    private const int Lanes = 4;

    private readonly PaintSpaceMapper _mapper;
    private readonly GradientLut _table;
    private readonly ExtendMode _extend;
    private readonly SimdKernelSet _kernels;
    private readonly float _startX;
    private readonly float _startY;
    private readonly float _axisX;
    private readonly float _axisY;
    private readonly float _length2;

    private LinearGradientShader(LinearGradientPaint paint, PaintSpaceMapper mapper, GradientLut table, SimdKernelSet kernels, float axisX, float axisY, float length2)
    {
        _mapper = mapper;
        _table = table;
        _extend = paint.Extend;
        _kernels = kernels;
        _startX = paint.Start.X;
        _startY = paint.Start.Y;
        _axisX = axisX;
        _axisY = axisY;
        _length2 = length2;
    }

    /// <inheritdoc/>
    public bool IsOpaque => _table.IsOpaque;

    /// <summary>Creates the source that draws a linear gradient.</summary>
    /// <param name="paint">The paint.</param>
    /// <param name="mapper">The mapper from the device to the paint space of <paramref name="paint"/>.</param>
    /// <param name="table">The gradient table of the stops, space and alpha mode of <paramref name="paint"/>.</param>
    /// <param name="kernels">The kernels that evaluate the parameter; every set writes the same bytes.</param>
    /// <returns>A shader, or a constant colour for a degenerate axis.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> or <paramref name="table"/> is <see langword="null"/>.</exception>
    internal static SpanSource Create(LinearGradientPaint paint, PaintSpaceMapper mapper, GradientLut table, SimdKernelSet kernels)
    {
        ArgumentNullException.ThrowIfNull(paint);
        ArgumentNullException.ThrowIfNull(table);
        double axisX = (double)paint.End.X - paint.Start.X;
        double axisY = (double)paint.End.Y - paint.Start.Y;
        float length2 = (float)((axisX * axisX) + (axisY * axisY));
        if (length2 == 0f)
        {
            Rgba32 last = table[GradientLut.LastIndex];
            return SpanSource.Solid(last.R, last.G, last.B, last.A);
        }

        return SpanSource.FromShader(new LinearGradientShader(paint, mapper, table, kernels, (float)axisX, (float)axisY, length2));
    }

    /// <inheritdoc/>
    public void Shade(int x, int y, Span<byte> destination)
    {
        Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(destination);
        ReadOnlySpan<uint> table = MemoryMarshal.Cast<byte, uint>(_table.Entries);
        int i = 0;
        if (_kernels >= SimdKernelSet.Vector256)
        {
            var axis = new GradientKernels.LinearAxis(_startX, _startY, _axisX, _axisY, _length2);
            i = GradientKernels.LinearVector256(in _mapper, in axis, _extend, x, y, pixels, table);
        }

        if (_kernels != SimdKernelSet.Scalar)
        {
            i += ShadeVector128(x + i, y, pixels[i..], table);
        }

        for (; i < pixels.Length; i++)
        {
            _mapper.Map(x + i, y, out float paintX, out float paintY);
            float t = (((paintX - _startX) * _axisX) + ((paintY - _startY) * _axisY)) / _length2;
            pixels[i] = table[GradientLut.IndexOf(ExtendMapping.Map(t, _extend))];
        }
    }

    // Shades the whole vectors of a segment and returns the number of pixels done. The operations are those of PaintSpaceMapper.Map, of
    // the scalar parameter, of ExtendMapping and of GradientLut.IndexOf (whose clamps the mapped value never needs), in the same order.
    private int ShadeVector128(int x, int y, Span<uint> pixels, ReadOnlySpan<uint> table)
    {
        float cy = y + 0.5f;
        var rowX = Vector128.Create(cy * _mapper.DyX);
        var rowY = Vector128.Create(cy * _mapper.DyY);
        var originX = Vector128.Create(_mapper.OriginX);
        var originY = Vector128.Create(_mapper.OriginY);
        var stepX = Vector128.Create(_mapper.DxX);
        var stepY = Vector128.Create(_mapper.DxY);
        var startX = Vector128.Create(_startX);
        var startY = Vector128.Create(_startY);
        var axisX = Vector128.Create(_axisX);
        var axisY = Vector128.Create(_axisY);
        var length2 = Vector128.Create(_length2);
        var half = Vector128.Create(0.5f);
        var lastIndex = Vector128.Create((float)GradientLut.LastIndex);
        var lanes = Vector128.Create(0, 1, 2, 3);
        int i = 0;
        for (; i <= pixels.Length - Lanes; i += Lanes)
        {
            Vector128<float> cx = Vector128.ConvertToSingle(Vector128.Create(x + i) + lanes) + half;
            Vector128<float> paintX = (originX + (cx * stepX)) + rowX;
            Vector128<float> paintY = (originY + (cx * stepY)) + rowY;
            Vector128<float> t = (((paintX - startX) * axisX) + ((paintY - startY) * axisY)) / length2;
            var index = Vector128.ConvertToInt32((ExtendMapping.Map(t, _extend) * lastIndex) + half);
            pixels[i] = table[index.GetElement(0)];
            pixels[i + 1] = table[index.GetElement(1)];
            pixels[i + 2] = table[index.GetElement(2)];
            pixels[i + 3] = table[index.GetElement(3)];
        }

        return i;
    }
}

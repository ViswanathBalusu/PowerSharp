// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster.Compositing;

namespace PowerSharp.Rendering.Raster.Paints;

/// <summary>
/// The sweep gradient shader (spec 25 section 4.7, FR-RAS-141, FR-DLS-038, T25.21.01): the parameter of a pixel is its angle about the
/// centre in paint space, from the positive x axis toward the positive y axis in [0, 2π), mapped linearly from the start to the end
/// angle. The angle is <see cref="DeterministicMath.Atan2"/>, so every machine gives the same pixels; no dithering is applied.
/// </summary>
/// <remarks>
/// Equal start and end angles follow <c>PaintSweepGradient</c> of OpenType 1.9.1 as the reference evaluator of S03.14 implements it:
/// repeat and reflect paint nothing, pad paints the first stop below the angle and the last one from it on.
/// </remarks>
internal sealed class SweepGradientShader : ISpanShader
{
    private const double TwoPi = 2.0 * Math.PI;
    private const int Lanes = 4;

    private readonly PaintSpaceMapper _mapper;
    private readonly GradientLut _table;
    private readonly ExtendMode _extend;
    private readonly bool _vector;
    private readonly double _centerX;
    private readonly double _centerY;
    private readonly double _start;
    private readonly double _range;
    private readonly uint _below;

    private SweepGradientShader(SweepGradientPaint paint, PaintSpaceMapper mapper, GradientLut table, SimdKernelSet kernels, uint below)
    {
        _mapper = mapper;
        _table = table;
        _extend = paint.Extend;
        _vector = kernels == SimdKernelSet.Vector128;
        _centerX = paint.Center.X;
        _centerY = paint.Center.Y;
        _start = paint.StartAngle;
        _range = (double)paint.EndAngle - paint.StartAngle;
        _below = below;
    }

    public bool IsOpaque => _table.IsOpaque;

    internal static SpanSource Create(SweepGradientPaint paint, PaintSpaceMapper mapper, GradientLut table, SimdKernelSet kernels)
    {
        ArgumentNullException.ThrowIfNull(paint);
        ArgumentNullException.ThrowIfNull(table);
        uint below = 0;
        if (paint.EndAngle == paint.StartAngle)
        {
            if (paint.Extend != ExtendMode.Pad)
            {
                return SpanSource.Solid(0, 0, 0, 0);
            }

            // The table's first entry is the later of two stops at offset 0; below the angle the very first stop paints.
            ColorF first = paint.Stops.AsSpan()[0].Color;
            var stop = GradientLut.Create(GradientStops.Create([new GradientStop(0f, first), new GradientStop(1f, first)]), paint.Space, paint.AlphaInterpolation);
            below = MemoryMarshal.Cast<byte, uint>(stop.Entries)[0];
        }

        return SpanSource.FromShader(new SweepGradientShader(paint, mapper, table, kernels, below));
    }

    public void Shade(int x, int y, Span<byte> destination)
    {
        Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(destination);
        ReadOnlySpan<uint> table = MemoryMarshal.Cast<byte, uint>(_table.Entries);
        if (_range == 0.0)
        {
            for (int p = 0; p < pixels.Length; p++)
            {
                pixels[p] = Angle(x + p, y) < _start ? _below : table[GradientLut.LastIndex];
            }

            return;
        }

        int i = 0;
        if (_vector)
        {
            var half = Vector128.Create(0.5f);
            var lastIndex = Vector128.Create((float)GradientLut.LastIndex);
            for (; i <= pixels.Length - Lanes; i += Lanes)
            {
                var t = Vector128.Create(Parameter(x + i, y), Parameter(x + i + 1, y), Parameter(x + i + 2, y), Parameter(x + i + 3, y));
                var index = Vector128.ConvertToInt32((ExtendMapping.Map(t, _extend) * lastIndex) + half);
                pixels[i] = table[index.GetElement(0)];
                pixels[i + 1] = table[index.GetElement(1)];
                pixels[i + 2] = table[index.GetElement(2)];
                pixels[i + 3] = table[index.GetElement(3)];
            }
        }

        for (; i < pixels.Length; i++)
        {
            pixels[i] = table[GradientLut.IndexOf(ExtendMapping.Map(Parameter(x + i, y), _extend))];
        }
    }

    private float Parameter(int x, int y)
    {
        return (float)((Angle(x, y) - _start) / _range);
    }

    // The angle of the pixel centre about the centre in [0, 2π); 0 at the centre itself.
    private double Angle(int x, int y)
    {
        _mapper.Map(x, y, out float paintX, out float paintY);
        double dx = paintX - _centerX;
        double dy = paintY - _centerY;
        if (dx == 0.0 && dy == 0.0)
        {
            return 0.0;
        }

        double theta = DeterministicMath.Atan2(dy, dx);
        if (theta < 0.0)
        {
            theta += TwoPi;

            // A tiny negative angle rounds to 2π exactly; the interval is half open, so it stays just below.
            if (theta >= TwoPi)
            {
                theta = Math.BitDecrement(TwoPi);
            }
        }

        return theta;
    }
}

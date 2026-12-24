// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Colors.Spaces;

namespace PowerSharp.Rendering.Raster.Paints;

/// <summary>
/// The colour table of a gradient (spec 25 section 4.7 and section 6.4, FR-RAS-135, FR-RAS-136, FR-RAS-139, FR-RAS-140, T25.03.02):
/// 1,024 premultiplied RGBA8 entries, where entry k stands for the gradient parameter t = k ÷ 1023.
/// </summary>
/// <remarks>
/// <para>
/// <b>Building.</b> The stops are interpolated in <see cref="float"/>, in a fixed operation order and without fused multiply-add, in the
/// interpolation space of the paint: <see cref="GradientSpace.Srgb"/> on the encoded components, <see cref="GradientSpace.LinearSrgb"/> by
/// decoding the stops with <see cref="SrgbTransfer"/> (whose power function is <c>DeterministicMath.Pow</c>, FR-RAS-140), interpolating
/// and encoding the result again. With <see cref="AlphaInterpolation.Premultiplied"/> the stop components are multiplied by their alpha
/// before they are interpolated, with <see cref="AlphaInterpolation.Straight"/> the four components are interpolated independently. Between
/// two stops the colour is <c>(1 − f) × c0 + f × c1</c> with <c>f = (t − o0) ÷ (o1 − o0)</c>, which is exact at both stops. The result is
/// premultiplied with the alpha of the entry, and each colour component and the alpha are rounded half up to 8 bits:
/// <c>⌊x × 255 + 0.5⌋</c> (FR-RAS-139: no dithering). A component is clamped to [0, 1] and never exceeds the alpha of its entry, so every
/// entry is a valid premultiplied pixel. An entry whose interpolated alpha is 0 or less is transparent black, because its colour is lost.
/// </para>
/// <para>
/// <b>Stops.</b> The first stop colours every t below the first offset and the last stop every t at or above the last offset. Stops with
/// equal offsets make a hard edge: the later stop wins at that offset and above it, the earlier one below it (FR-RAS-136); with t = k ÷ 1023
/// a hard stop at 0.5 switches between entries 511 and 512. A single stop gives a table of one constant entry.
/// </para>
/// <para>
/// <b>Lookup.</b> The shader maps t into [0, 1] with the extend mode of the paint first and then reads entry <see cref="IndexOf"/>,
/// round(t × 1023) with ties up; the table is never interpolated between entries. A table is immutable and safe to share between threads.
/// </para>
/// </remarks>
internal sealed class GradientLut
{
    /// <summary>The number of entries.</summary>
    internal const int Size = 1024;

    /// <summary>The index of the last entry, which stands for t = 1.</summary>
    internal const int LastIndex = Size - 1;

    private const int Components = 4;
    private const float LastIndexF = LastIndex;

    // Premultiplied RGBA in memory order, 4 bytes per entry.
    private readonly byte[] _entries;

    private GradientLut(byte[] entries, bool isOpaque)
    {
        _entries = entries;
        IsOpaque = isOpaque;
    }

    /// <summary>Gets a value that tells whether every entry has alpha 255, so that a shader that reads the table is opaque.</summary>
    internal bool IsOpaque { get; }

    /// <summary>Gets the entries as 8-bit premultiplied RGBA in memory order: <see cref="Size"/> × 4 bytes, the entry k from byte 4k.</summary>
    internal ReadOnlySpan<byte> Entries => _entries;

    /// <summary>Gets an entry.</summary>
    /// <param name="index">The entry, 0 to <see cref="LastIndex"/>.</param>
    /// <returns>The premultiplied colour of the entry (red, green and blue never exceed alpha).</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is outside the table.</exception>
    internal Rgba32 this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(index, LastIndex);
            int i = index * Components;
            return new Rgba32(_entries[i], _entries[i + 1], _entries[i + 2], _entries[i + 3]);
        }
    }

    /// <summary>Gets the entry that stands for a gradient parameter: round(t × 1023), ties up.</summary>
    /// <param name="t">The parameter after the extend mapping, in [0, 1]. A value outside the range, and NaN, selects the nearest end: 0 for NaN.</param>
    /// <returns>The index of the entry, 0 to <see cref="LastIndex"/>.</returns>
    internal static int IndexOf(float t)
    {
        if (!(t > 0f))
        {
            return 0;
        }

        if (t >= 1f)
        {
            return LastIndex;
        }

        // t × 1023 is below 1023 here, so the sum stays in the float range and the truncation is the floor of a non-negative value.
        return (int)((t * LastIndexF) + 0.5f);
    }

    /// <summary>Builds the table of a gradient.</summary>
    /// <param name="stops">The normalized stops of the paint.</param>
    /// <param name="space">The colour space in which the stops are interpolated.</param>
    /// <param name="alphaInterpolation">Whether the colours are premultiplied before they are interpolated.</param>
    /// <returns>The table; the same bytes for the same arguments on every platform.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stops"/> is <see langword="null"/>.</exception>
    internal static GradientLut Create(GradientStops stops, GradientSpace space, AlphaInterpolation alphaInterpolation)
    {
        ArgumentNullException.ThrowIfNull(stops);
        Ramp ramp = new(stops, space == GradientSpace.LinearSrgb, alphaInterpolation == AlphaInterpolation.Premultiplied);
        byte[] entries = new byte[Size * Components];
        bool opaque = true;
        int last = stops.Count - 1;
        int k = 0;
        if (last > 0)
        {
            float start = ramp.Offset(0);
            while (k < Size && k / LastIndexF < start)
            {
                k++;
            }

            opaque &= ramp.Fill(entries.AsSpan(0, k * Components), 0, 0);

            // The first stop above t ends the segment; stops that share the offset of t are passed, so the later of them starts it. t only grows,
            // so the position of the segment never moves back.
            int next = 1;
            while (k < Size)
            {
                while (next <= last && ramp.Offset(next) <= k / LastIndexF)
                {
                    next++;
                }

                if (next > last)
                {
                    break;
                }

                int from = k;
                float end = ramp.Offset(next);
                while (k < Size && k / LastIndexF < end)
                {
                    k++;
                }

                if (k == from)
                {
                    // An offset that is not a number ends no segment.
                    break;
                }

                opaque &= ramp.Fill(entries.AsSpan(from * Components, (k - from) * Components), next - 1, next, from);
            }
        }

        opaque &= ramp.Fill(entries.AsSpan(k * Components), last, last);
        return new GradientLut(entries, opaque);
    }

    // The stops in the working space: red, green and blue in linear light when the space says so and multiplied by the alpha when the alpha
    // mode says so, then the alpha.
    private readonly struct Ramp
    {
        private readonly float[] _offsets;
        private readonly float[] _values;
        private readonly bool _linear;
        private readonly bool _premultiplied;

        internal Ramp(GradientStops stops, bool linear, bool premultiplied)
        {
            _linear = linear;
            _premultiplied = premultiplied;
            _offsets = new float[stops.Count];
            _values = new float[stops.Count * Components];
            ReadOnlySpan<GradientStop> all = stops.AsSpan();
            for (int i = 0; i < all.Length; i++)
            {
                ColorF color = all[i].Color;
                float r = color.R;
                float g = color.G;
                float b = color.B;
                float a = color.A;
                if (linear)
                {
                    r = (float)SrgbTransfer.Decode(r);
                    g = (float)SrgbTransfer.Decode(g);
                    b = (float)SrgbTransfer.Decode(b);
                }

                if (premultiplied)
                {
                    r *= a;
                    g *= a;
                    b *= a;
                }

                _offsets[i] = all[i].Offset;
                int j = i * Components;
                _values[j] = r;
                _values[j + 1] = g;
                _values[j + 2] = b;
                _values[j + 3] = a;
            }
        }

        internal float Offset(int stop)
        {
            return _offsets[stop];
        }

        // Writes the entries of a part that has one color; returns whether they are opaque.
        internal bool Fill(Span<byte> entries, int from, int to)
        {
            Rgba32 entry = Blend(from, to, 0f);
            MemoryMarshal.Cast<byte, Rgba32>(entries).Fill(entry);
            return entries.IsEmpty || entry.A == byte.MaxValue;
        }

        // Writes the entries between two stops, of which the first has the given index; returns whether they are opaque.
        internal bool Fill(Span<byte> entries, int from, int to, int index)
        {
            Span<Rgba32> target = MemoryMarshal.Cast<byte, Rgba32>(entries);
            float start = _offsets[from];
            float length = _offsets[to] - start;
            bool opaque = true;
            if (_linear)
            {
                for (int k = 0; k < target.Length; k++)
                {
                    target[k] = Blend(from, to, (((index + k) / LastIndexF) - start) / length);
                    opaque &= target[k].A == byte.MaxValue;
                }

                return opaque;
            }

            // What Blend does, with the four components at once.
            var first = Vector128.Create<float>(_values.AsSpan(from * Components, Components));
            var second = Vector128.Create<float>(_values.AsSpan(to * Components, Components));
            for (int k = 0; k < target.Length; k++)
            {
                float fraction = (((index + k) / LastIndexF) - start) / length;
                Vector128<float> value = (first * (1f - fraction)) + (second * fraction);
                float a = value.GetElement(3);
                if (!(a > 0f))
                {
                    target[k] = default;
                    opaque = false;
                    continue;
                }

                a = a > 1f ? 1f : a;
                var limit = Vector128.Create(_premultiplied ? a : 1f);
                value = Vector128.ConditionalSelect(Vector128.GreaterThan(value, Vector128<float>.Zero), value, Vector128<float>.Zero);
                value = Vector128.ConditionalSelect(Vector128.GreaterThan(value, limit), limit, value);
                value = _premultiplied ? value : (value * a).WithElement(3, a);
                Vector128<float> scaled = (value * 255f) + Vector128.Create(0.5f);
                var rounded = Vector128.Min(Vector128.ConvertToInt32(scaled), Vector128.Create(255));
                var entry = new Rgba32((byte)rounded.GetElement(0), (byte)rounded.GetElement(1), (byte)rounded.GetElement(2), (byte)rounded.GetElement(3));
                target[k] = entry;
                opaque &= entry.A == byte.MaxValue;
            }

            return opaque;
        }

        // Interpolates two stops in the working space and converts the result to a premultiplied 8-bit entry.
        internal Rgba32 Blend(int from, int to, float fraction)
        {
            float weightFrom = 1f - fraction;
            int i = from * Components;
            int j = to * Components;
            float r = (_values[i] * weightFrom) + (_values[j] * fraction);
            float g = (_values[i + 1] * weightFrom) + (_values[j + 1] * fraction);
            float b = (_values[i + 2] * weightFrom) + (_values[j + 2] * fraction);
            float a = (_values[i + 3] * weightFrom) + (_values[j + 3] * fraction);
            if (!(a > 0f))
            {
                return default;
            }

            if (a > 1f)
            {
                a = 1f;
            }

            if (_premultiplied && !_linear)
            {
                // The working values are already the premultiplied colour: no division and no second product, so that no rounding error
                // enters between the interpolation and the 8-bit rounding.
                return new Rgba32(Quantize(Clamp(r, a)), Quantize(Clamp(g, a)), Quantize(Clamp(b, a)), Quantize(a));
            }

            if (_premultiplied)
            {
                r /= a;
                g /= a;
                b /= a;
            }

            if (_linear)
            {
                r = (float)SrgbTransfer.Encode(r);
                g = (float)SrgbTransfer.Encode(g);
                b = (float)SrgbTransfer.Encode(b);
            }

            return new Rgba32(
                Quantize(Clamp(r, 1f) * a),
                Quantize(Clamp(g, 1f) * a),
                Quantize(Clamp(b, 1f) * a),
                Quantize(a));
        }

        // Clamps to [0, limit]; NaN becomes 0.
        private static float Clamp(float value, float limit)
        {
            if (!(value > 0f))
            {
                return 0f;
            }

            return value > limit ? limit : value;
        }

        // Rounds a value in [0, 1] half up to 8 bits.
        private static byte Quantize(float value)
        {
            float scaled = (value * 255f) + 0.5f;
            return scaled >= 255f ? (byte)255 : (byte)scaled;
        }
    }
}

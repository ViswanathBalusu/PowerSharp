// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace PowerSharp.Imaging;

/// <summary>
/// A lookup table element of a profile (spec 14 FR-IMG-615): <c>mft1</c> and <c>mft2</c> (ICC.1:2022 sections 10.10 and 10.11), <c>mAB </c> (10.12) and <c>mBA </c> (10.13). It is
/// a chain of stages over values in [0, 1]: curves, a 3 × 4 matrix and a table of colours. Immutable and thread-safe.
/// </summary>
/// <remarks>
/// <see cref="TryRead"/> reads only inside the element that it is given, and refuses one whose tables do not fit it, so that what is allocated stays in proportion to the profile.
/// The table of colours is not copied: it is read from the bytes of the profile.
/// </remarks>
internal sealed class IccLut
{
    /// <summary>The most channels of a side.</summary>
    internal const int MaxChannels = 15;

    private const uint Lut8Type = 0x6D667431; // 'mft1'
    private const uint Lut16Type = 0x6D667432; // 'mft2'
    private const uint LutAToBType = 0x6D414220; // 'mAB '
    private const uint LutBToAType = 0x6D424120; // 'mBA '
    private const int MaxTableEntries = 4096;

    private readonly Stage[] _stages;

    private IccLut(int inputs, int outputs, bool isLut16, List<Stage> stages)
    {
        InputCount = inputs;
        OutputCount = outputs;
        IsLut16 = isLut16;
        _stages = [.. stages];
    }

    /// <summary>Gets the number of channels that go in.</summary>
    internal int InputCount { get; }

    /// <summary>Gets the number of channels that come out.</summary>
    internal int OutputCount { get; }

    /// <summary>Gets a value that tells whether the element is an <c>mft2</c>, in which PCSLAB values have the older 16-bit encoding with L* = 100 at 0xFF00 (section 10.10).</summary>
    internal bool IsLut16 { get; }

    /// <summary>Reads an element.</summary>
    /// <param name="tag">The bytes of the element; they are kept.</param>
    /// <param name="xyzInput">Whether XYZ values go in: only then does the matrix of an <c>mft1</c> or <c>mft2</c> apply.</param>
    /// <returns>The table, or <see langword="null"/> when the element is of another type or damaged.</returns>
    internal static IccLut? TryRead(ReadOnlyMemory<byte> tag, bool xyzInput)
    {
        ReadOnlySpan<byte> data = tag.Span;
        if (data.Length < 32)
        {
            return null;
        }

        int inputs = data[8];
        int outputs = data[9];
        if (inputs is 0 or > MaxChannels || outputs is 0 or > MaxChannels)
        {
            return null;
        }

        return BinaryPrimitives.ReadUInt32BigEndian(data) switch
        {
            Lut8Type => ReadTables(tag, inputs, outputs, xyzInput, wide: false),
            Lut16Type => ReadTables(tag, inputs, outputs, xyzInput, wide: true),
            LutAToBType => ReadElements(tag, inputs, outputs, toDevice: false),
            LutBToAType => ReadElements(tag, inputs, outputs, toDevice: true),
            _ => null,
        };
    }

    /// <summary>Converts one colour in place.</summary>
    /// <param name="values">The input channels, which the output channels replace; at least <see cref="MaxChannels"/> values.</param>
    internal void Evaluate(Span<float> values)
    {
        foreach (Stage stage in _stages)
        {
            stage.Apply(values);
        }
    }

    // mft1 and mft2: matrix, input tables, colours, output tables.
    private static IccLut? ReadTables(ReadOnlyMemory<byte> tag, int inputs, int outputs, bool xyzInput, bool wide)
    {
        ReadOnlySpan<byte> data = tag.Span;
        int start = wide ? 52 : 48;
        if (data.Length < start)
        {
            return null;
        }

        int inputEntries = wide ? BinaryPrimitives.ReadUInt16BigEndian(data[48..]) : 256;
        int outputEntries = wide ? BinaryPrimitives.ReadUInt16BigEndian(data[50..]) : 256;
        if (inputEntries is < 2 or > MaxTableEntries || outputEntries is < 2 or > MaxTableEntries)
        {
            return null;
        }

        int width = wide ? 2 : 1;
        int colors = start + (inputs * inputEntries * width);
        if (colors > data.Length)
        {
            return null;
        }

        Span<byte> grid = stackalloc byte[inputs];
        grid.Fill(data[10]);
        if (ColorTable.TryCreate(tag[colors..], grid, outputs, wide, out int length) is not { } table || data.Length - colors - length < outputs * outputEntries * width)
        {
            return null;
        }

        var stages = new List<Stage>(4);
        if (xyzInput && inputs == 3)
        {
            stages.Add(ReadMatrix(data[12..], offsets: false));
        }

        stages.Add(new Curves(ReadTables(data[start..], inputs, inputEntries, wide)));
        stages.Add(table);
        stages.Add(new Curves(ReadTables(data[(colors + length)..], outputs, outputEntries, wide)));
        return new IccLut(inputs, outputs, wide, stages);
    }

    private static float[][] ReadTables(ReadOnlySpan<byte> data, int count, int entries, bool wide)
    {
        float[][] tables = new float[count][];
        for (int t = 0; t < count; t++)
        {
            tables[t] = new float[entries];
            for (int i = 0; i < entries; i++)
            {
                int at = (t * entries) + i;
                tables[t][i] = wide ? BinaryPrimitives.ReadUInt16BigEndian(data[(at * 2)..]) / 65535f : data[at] / 255f;
            }
        }

        return tables;
    }

    // mAB: A curves, colours, M curves, matrix, B curves. mBA: the same from the end to the start.
    private static IccLut? ReadElements(ReadOnlyMemory<byte> tag, int inputs, int outputs, bool toDevice)
    {
        ReadOnlySpan<byte> data = tag.Span;
        int connection = toDevice ? inputs : outputs;
        int device = toDevice ? outputs : inputs;
        uint matrixAt = BinaryPrimitives.ReadUInt32BigEndian(data[16..]);
        uint colorsAt = BinaryPrimitives.ReadUInt32BigEndian(data[24..]);

        // The matrix and the M curves come together, and so do the colours and the A curves; without colours both sides have the same channels.
        if (connection != 3
            || !TryReadCurves(data, 12, connection, required: true, out Curves? b)
            || !TryReadCurves(data, 20, connection, required: matrixAt != 0, out Curves? m)
            || !TryReadCurves(data, 28, device, required: colorsAt != 0, out Curves? a)
            || (colorsAt == 0 && device != connection)
            || matrixAt > (uint)data.Length
            || colorsAt > (uint)data.Length
            || (matrixAt != 0 && data.Length - (int)matrixAt < 12 * 4)
            || (colorsAt != 0 && data.Length - (int)colorsAt < 20))
        {
            return null;
        }

        var stages = new List<Stage>(5);
        if (a is not null)
        {
            stages.Add(a);
        }

        if (colorsAt != 0)
        {
            ReadOnlyMemory<byte> element = tag[(int)colorsAt..];
            int precision = element.Span[16];
            if (precision is not (1 or 2) || ColorTable.TryCreate(element[20..], element.Span[..inputs], outputs, precision == 2, out _) is not { } table)
            {
                return null;
            }

            stages.Add(table);
        }

        if (m is not null)
        {
            stages.Add(m);
        }

        if (matrixAt != 0)
        {
            stages.Add(ReadMatrix(data[(int)matrixAt..], offsets: true));
        }

        stages.Add(b!);
        if (toDevice)
        {
            stages.Reverse();
        }

        return new IccLut(inputs, outputs, false, stages);
    }

    private static Matrix ReadMatrix(ReadOnlySpan<byte> data, bool offsets)
    {
        float[] values = new float[12];
        for (int i = 0; i < (offsets ? 12 : 9); i++)
        {
            values[i] = (float)IccTagReader.Fixed(data[(i * 4)..]);
        }

        return new Matrix(values);
    }

    // Curves follow each other, each from a multiple of four bytes on.
    private static bool TryReadCurves(ReadOnlySpan<byte> data, int offsetAt, int count, bool required, out Curves? curves)
    {
        curves = null;
        uint offset = BinaryPrimitives.ReadUInt32BigEndian(data[offsetAt..]);
        if (offset == 0)
        {
            return !required;
        }

        float[][] tables = new float[count][];
        long at = offset;
        for (int i = 0; i < count; i++)
        {
            if (at > data.Length || !IccTagReader.TryReadCurve(data[(int)at..], out IccCurve? curve, out int length))
            {
                return false;
            }

            tables[i] = curve!.Tabulate();
            at += (length + 3L) & ~3L;
        }

        curves = new Curves(tables);
        return true;
    }

    private static float Clip(float value)
    {
        return value > 0 ? Math.Min(value, 1f) : 0;
    }

    private abstract class Stage
    {
        internal abstract void Apply(Span<float> values);
    }

    // One table for each channel, whose entries are evenly spaced over [0, 1].
    private sealed class Curves(float[][] tables) : Stage
    {
        internal override void Apply(Span<float> values)
        {
            for (int c = 0; c < tables.Length; c++)
            {
                float[] table = tables[c];
                float position = Clip(values[c]) * (table.Length - 1);
                int low = Math.Min((int)position, table.Length - 2);
                float step = (float)((float)(position - low) * (float)(table[low + 1] - table[low]));
                values[c] = table[low] + step;
            }
        }
    }

    // Nine factors row by row, then three offsets.
    private sealed class Matrix(float[] m) : Stage
    {
        internal override void Apply(Span<float> values)
        {
            (float x, float y, float z) = (values[0], values[1], values[2]);
            for (int row = 0; row < 3; row++)
            {
                int at = row * 3;
                values[row] = (float)((float)((float)(m[at] * x) + (float)(m[at + 1] * y)) + (float)(m[at + 2] * z)) + m[9 + row];
            }
        }
    }

    // The colours of a grid, of which the first channel varies least rapidly.
    private sealed class ColorTable : Stage
    {
        private readonly ReadOnlyMemory<byte> _data;
        private readonly int[] _grid;
        private readonly int[] _strides;
        private readonly int _outputs;
        private readonly bool _wide;

        private ColorTable(ReadOnlyMemory<byte> data, int[] grid, int[] strides, int outputs, bool wide)
        {
            _data = data;
            _grid = grid;
            _strides = strides;
            _outputs = outputs;
            _wide = wide;
        }

        internal static ColorTable? TryCreate(ReadOnlyMemory<byte> data, ReadOnlySpan<byte> grid, int outputs, bool wide, out int length)
        {
            length = 0;
            long available = data.Length / (wide ? 2 : 1);
            int[] points = new int[grid.Length];
            int[] strides = new int[grid.Length];
            long size = outputs;
            for (int c = grid.Length - 1; c >= 0; c--)
            {
                points[c] = grid[c];
                strides[c] = (int)size;
                size *= grid[c];
                if (grid[c] < 2 || size > available)
                {
                    return null;
                }
            }

            length = (int)size * (wide ? 2 : 1);
            return new ColorTable(data[..length], points, strides, outputs, wide);
        }

        internal override void Apply(Span<float> values)
        {
            int channels = _grid.Length;
            Span<float> fractions = stackalloc float[MaxChannels];
            Span<float> result = stackalloc float[MaxChannels];
            result.Clear();
            int origin = 0;
            for (int c = 0; c < channels; c++)
            {
                float position = Clip(values[c]) * (_grid[c] - 1);
                int low = Math.Min((int)position, _grid[c] - 2);
                fractions[c] = position - low;
                origin += low * _strides[c];
            }

            // Three channels take the tetrahedra. Of more, the last three do, and the ones before them are interpolated linearly between the corners of the cell, as colour management
            // systems do: a line along cyan for four inks, and never more than 2^12 corners.
            int lines = Math.Max(channels - 3, 0);
            for (int corner = 0; corner < 1 << lines; corner++)
            {
                int node = origin;
                float weight = 1f;
                for (int c = 0; c < lines; c++)
                {
                    bool upper = ((corner >> c) & 1) != 0;
                    weight = (float)(weight * (upper ? fractions[c] : 1f - fractions[c]));
                    node += upper ? _strides[c] : 0;
                }

                if (weight > 0)
                {
                    Interpolate(node, fractions, lines, channels, weight, result);
                }
            }

            result[.._outputs].CopyTo(values);
        }

        // The tetrahedron of a cell that holds the point (a triangle or a line with fewer channels): from the origin along the channels in the falling order of their fractions.
        private void Interpolate(int node, ReadOnlySpan<float> fractions, int first, int end, float scale, Span<float> result)
        {
            Span<int> order = stackalloc int[MaxChannels];
            int count = 0;
            for (int c = first; c < end; c++)
            {
                int at = count++;
                while (at > 0 && fractions[order[at - 1]] < fractions[c])
                {
                    order[at] = order[at - 1];
                    at--;
                }

                order[at] = c;
            }

            float upper = 1f;
            for (int i = 0; i <= count; i++)
            {
                float lower = i < count ? fractions[order[i]] : 0f;
                float weight = (float)(upper - lower) * scale;
                if (weight > 0)
                {
                    Add(node, weight, result);
                }

                if (i < count)
                {
                    node += _strides[order[i]];
                }

                upper = lower;
            }
        }

        private void Add(int node, float weight, Span<float> result)
        {
            if (_wide)
            {
                ReadOnlySpan<byte> color = _data.Span.Slice(node * 2, _outputs * 2);
                weight /= 65535f;
                for (int c = 0; c < _outputs; c++)
                {
                    result[c] += (float)(weight * BinaryPrimitives.ReadUInt16BigEndian(color[(c * 2)..]));
                }
            }
            else
            {
                ReadOnlySpan<byte> color = _data.Span.Slice(node, _outputs);
                weight /= 255f;
                for (int c = 0; c < _outputs; c++)
                {
                    result[c] += (float)(weight * color[c]);
                }
            }
        }
    }
}

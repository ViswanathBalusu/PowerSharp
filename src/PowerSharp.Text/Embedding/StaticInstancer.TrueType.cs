// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;
using PowerSharp.Text.Fonts.Variations;
using GlyphBox = PowerSharp.Text.Embedding.TrueTypeSubsetWriter.GlyphBox;

namespace PowerSharp.Text.Embedding;

/// <content>The TrueType outlines of an instance: <c>glyf</c> and <c>loca</c> with the <c>gvar</c> deltas applied.</content>
public static partial class StaticInstancer
{
    private const int FlagOnCurve = 0x01;
    private const int FlagXShort = 0x02;
    private const int FlagYShort = 0x04;
    private const int FlagRepeat = 0x08;
    private const int FlagXSameOrPositive = 0x10;
    private const int FlagYSameOrPositive = 0x20;
    private const int FlagOverlapSimple = 0x40;
    private const int ComponentArgsAreWords = 0x0001;
    private const int ComponentArgsAreXY = 0x0002;
    private const int ComponentHaveScale = 0x0008;
    private const int ComponentMoreComponents = 0x0020;
    private const int ComponentHaveXYScale = 0x0040;
    private const int ComponentHaveTwoByTwo = 0x0080;
    private const int ComponentHaveInstructions = 0x0100;
    private const int ComponentScaledOffset = 0x0800;
    private const int ComponentUnscaledOffset = 0x1000;

    /// <summary>Writes the glyphs of a face with TrueType outlines at an instance.</summary>
    private static TrueTypeOutlines InstantiateGlyphs(FontFace face, in VariationCoordinates coordinates, DiagnosticsReporter silent)
    {
        SfntDirectory directory = face.Directory;
        ReadOnlyMemory<byte> source = Table(directory, SfntTag.Glyf);
        int count = face.GlyphCount;
        LocaTable? loca = source.IsEmpty ? null : LocaTable.Load(directory, silent, face.Head, count, source.Length);
        GvarTable? gvar = face.GetVariationTables()?.Gvar;
        int[] normalized = coordinates.Normalized.ToArray();
        var glyphs = new InstancedGlyph?[count];
        var glyf = new ArrayBufferWriter<byte>(Math.Max(source.Length, 16));
        int[] offsets = new int[count + 1];
        for (int glyph = 0; glyph < count; glyph++)
        {
            offsets[glyph] = glyf.WrittenCount;
            if (loca is null || !loca.TryGetRange(glyph, out int offset, out int length) || length < GlyfTable.HeaderLength || (long)offset + length > source.Length)
            {
                continue;
            }

            ReadOnlySpan<byte> data = source.Span.Slice(offset, length);
            int contours = S16(data, 0);
            InstancedGlyph? written = contours > 0
                ? WriteSimple(glyph, data, contours, gvar, normalized, glyf)
                : contours < 0 ? WriteComposite(glyph, data, count, gvar, normalized, glyf) : null;
            if (written is not null)
            {
                glyphs[glyph] = written;
                Pad(glyf);
            }

            CheckSize(face, glyf.WrittenCount);
        }

        offsets[count] = glyf.WrittenCount;
        byte[] glyfBytes = glyf.WrittenCount == 0 ? new byte[4] : glyf.WrittenSpan.ToArray();

        // The box of every glyph from its new points; a composite glyph has the box of its placed components (OpenType 1.9.1, "glyf").
        var boxes = new GlyphBox[count];
        var points = new PointCollector(glyphs);
        for (int glyph = 0; glyph < count; glyph++)
        {
            if (glyphs[glyph] is { } written && points.TryGetBox(glyph, out GlyphBox box))
            {
                boxes[glyph] = box;
                if (written.Composite)
                {
                    int at = offsets[glyph];
                    Put16(glyfBytes, at + 2, box.XMin);
                    Put16(glyfBytes, at + 4, box.YMin);
                    Put16(glyfBytes, at + 6, box.XMax);
                    Put16(glyfBytes, at + 8, box.YMax);
                }
            }
        }

        bool longFormat = offsets[count] > 2 * ushort.MaxValue;
        byte[] locaBytes = new byte[(count + 1) * (longFormat ? 4 : 2)];
        for (int i = 0; i <= count; i++)
        {
            if (longFormat)
            {
                BinaryPrimitives.WriteUInt32BigEndian(locaBytes.AsSpan(i * 4), (uint)offsets[i]);
            }
            else
            {
                Put16(locaBytes, i * 2, offsets[i] / 2);
            }
        }

        return new TrueTypeOutlines(glyfBytes, locaBytes, longFormat, boxes);
    }

    /// <summary>
    /// Writes a simple glyph at the instance: its points moved by their <c>gvar</c> deltas and rounded, without instructions, with its
    /// on-curve and overlap flags; the header holds the box of the new points.
    /// </summary>
    /// <returns>The glyph, or <see langword="null"/> when its data does not hold what its header announces (the glyph is written empty).</returns>
    private static InstancedGlyph? WriteSimple(int glyphId, ReadOnlySpan<byte> data, int contours, GvarTable? gvar, int[] coordinates, ArrayBufferWriter<byte> output)
    {
        int instructionsAt = GlyfTable.HeaderLength + (2 * contours) + 2;
        if (data.Length < instructionsAt)
        {
            return null;
        }

        int[] ends = new int[contours];
        int previous = -1;
        for (int i = 0; i < contours; i++)
        {
            int end = U16(data, GlyfTable.HeaderLength + (2 * i));
            if (end <= previous)
            {
                return null;
            }

            ends[i] = end;
            previous = end;
        }

        int count = previous + 1;
        if (count > GlyfTable.MaxOutlinePoints)
        {
            return null;
        }

        int position = instructionsAt + U16(data, instructionsAt - 2);
        if (position > data.Length || data.Length - position < count)
        {
            // Every point needs at least one flag byte, so the points are not allocated before they can exist.
            return null;
        }

        byte[] flags = new byte[count];
        for (int point = 0; point < count;)
        {
            if (position >= data.Length)
            {
                return null;
            }

            byte flag = data[position++];
            flags[point++] = flag;
            if ((flag & FlagRepeat) != 0)
            {
                if (position >= data.Length)
                {
                    return null;
                }

                int repeat = Math.Min(data[position++], count - point);
                flags.AsSpan(point, repeat).Fill(flag);
                point += repeat;
            }
        }

        int total = count + GvarTable.PhantomPointCount;
        float[] xs = new float[total];
        float[] ys = new float[total];
        if (!ReadCoordinates(data, ref position, flags, FlagXShort, FlagXSameOrPositive, xs)
            || !ReadCoordinates(data, ref position, flags, FlagYShort, FlagYSameOrPositive, ys))
        {
            return null;
        }

        double[] deltaX = new double[total];
        double[] deltaY = new double[total];
        if (gvar is null || !gvar.HasVariations(glyphId) || !gvar.TryGetDeltas(glyphId, coordinates, xs, ys, ends, deltaX, deltaY))
        {
            deltaX.AsSpan().Clear();
            deltaY.AsSpan().Clear();
        }

        int[] x = new int[count];
        int[] y = new int[count];
        int xMin = int.MaxValue;
        int yMin = int.MaxValue;
        int xMax = int.MinValue;
        int yMax = int.MinValue;
        for (int i = 0; i < count; i++)
        {
            x[i] = ClampToInt16(ItemVariationInstance.Round(xs[i] + deltaX[i]));
            y[i] = ClampToInt16(ItemVariationInstance.Round(ys[i] + deltaY[i]));
            xMin = Math.Min(xMin, x[i]);
            yMin = Math.Min(yMin, y[i]);
            xMax = Math.Max(xMax, x[i]);
            yMax = Math.Max(yMax, y[i]);
        }

        var glyph = new List<byte>(GlyfTable.HeaderLength + (2 * contours) + 2 + (count * 5));
        AddU16(glyph, contours);
        AddU16(glyph, xMin);
        AddU16(glyph, yMin);
        AddU16(glyph, xMax);
        AddU16(glyph, yMax);
        foreach (int end in ends)
        {
            AddU16(glyph, end);
        }

        AddU16(glyph, 0);
        EncodePoints(glyph, flags, x, y);
        output.Write<byte>([.. glyph]);
        return new InstancedGlyph(false, x, y, []);
    }

    private static bool ReadCoordinates(ReadOnlySpan<byte> data, ref int position, byte[] flags, int shortFlag, int sameOrPositive, float[] values)
    {
        int value = 0;
        for (int i = 0; i < flags.Length; i++)
        {
            int flag = flags[i];
            if ((flag & shortFlag) != 0)
            {
                if (position >= data.Length)
                {
                    return false;
                }

                int delta = data[position++];
                value += (flag & sameOrPositive) != 0 ? delta : -delta;
            }
            else if ((flag & sameOrPositive) == 0)
            {
                if (data.Length - position < 2)
                {
                    return false;
                }

                value += S16(data, position);
                position += 2;
            }

            values[i] = value;
        }

        return true;
    }

    /// <summary>Encodes the flags and coordinates of points in their shortest form, with repeated flags folded.</summary>
    private static void EncodePoints(List<byte> output, byte[] sourceFlags, int[] x, int[] y)
    {
        int count = x.Length;
        byte[] flags = new byte[count];
        int previousX = 0;
        int previousY = 0;
        for (int i = 0; i < count; i++)
        {
            int flag = sourceFlags[i] & (FlagOnCurve | FlagOverlapSimple);
            flag |= CoordinateFlag(x[i] - previousX, FlagXShort, FlagXSameOrPositive);
            flag |= CoordinateFlag(y[i] - previousY, FlagYShort, FlagYSameOrPositive);
            flags[i] = (byte)flag;
            previousX = x[i];
            previousY = y[i];
        }

        for (int i = 0; i < count;)
        {
            int run = 1;
            while (i + run < count && run < 256 && flags[i + run] == flags[i])
            {
                run++;
            }

            if (run > 1)
            {
                output.Add((byte)(flags[i] | FlagRepeat));
                output.Add((byte)(run - 1));
            }
            else
            {
                output.Add(flags[i]);
            }

            i += run;
        }

        AddCoordinates(output, flags, x, FlagXShort, FlagXSameOrPositive);
        AddCoordinates(output, flags, y, FlagYShort, FlagYSameOrPositive);
    }

    private static int CoordinateFlag(int delta, int shortFlag, int sameOrPositive)
    {
        if (delta == 0)
        {
            return sameOrPositive;
        }

        if (delta is >= -255 and <= 255)
        {
            return shortFlag | (delta > 0 ? sameOrPositive : 0);
        }

        return 0;
    }

    private static void AddCoordinates(List<byte> output, byte[] flags, int[] values, int shortFlag, int sameOrPositive)
    {
        int previous = 0;
        for (int i = 0; i < values.Length; i++)
        {
            int delta = values[i] - previous;
            previous = values[i];
            if ((flags[i] & shortFlag) != 0)
            {
                output.Add((byte)Math.Abs(delta));
            }
            else if ((flags[i] & sameOrPositive) == 0)
            {
                AddU16(output, delta);
            }
        }
    }

    /// <summary>
    /// Writes a composite glyph at the instance: every component placed by x and y offsets moves by its <c>gvar</c> delta, rounded; the
    /// instructions are left out, and so are components that refer to a glyph beyond the glyph count. The header box is written later.
    /// </summary>
    /// <returns>The glyph, or <see langword="null"/> when no component can be read (the glyph is written empty).</returns>
    private static InstancedGlyph? WriteComposite(int glyphId, ReadOnlySpan<byte> data, int glyphCount, GvarTable? gvar, int[] coordinates, ArrayBufferWriter<byte> output)
    {
        var records = new List<ComponentRecord>();
        int position = GlyfTable.HeaderLength;
        bool more = true;
        while (more && records.Count <= GlyfTable.MaxCompositeComponents && TryReadComponent(data, position, out ComponentRecord record, out int length))
        {
            records.Add(record);
            more = (record.Flags & ComponentMoreComponents) != 0;
            position += length;
        }

        // The deltas are one per component record in the order of the records, then the phantom points (OpenType 1.9.1, "gvar").
        double[] deltaX = new double[records.Count + GvarTable.PhantomPointCount];
        double[] deltaY = new double[deltaX.Length];
        if (gvar is null || records.Count == 0 || !gvar.HasVariations(glyphId) || !gvar.TryGetDeltas(glyphId, coordinates, [], [], [], deltaX, deltaY))
        {
            deltaX.AsSpan().Clear();
            deltaY.AsSpan().Clear();
        }

        var kept = new List<ComponentRecord>(records.Count);
        for (int i = 0; i < records.Count; i++)
        {
            ComponentRecord record = records[i];
            if (record.Glyph >= glyphCount)
            {
                continue;
            }

            if ((record.Flags & ComponentArgsAreXY) != 0)
            {
                record = record with
                {
                    Arg1 = ClampToInt16((long)record.Arg1 + ItemVariationInstance.Round(deltaX[i])),
                    Arg2 = ClampToInt16((long)record.Arg2 + ItemVariationInstance.Round(deltaY[i])),
                };
            }

            kept.Add(record);
        }

        if (kept.Count == 0)
        {
            return null;
        }

        var glyph = new List<byte>(GlyfTable.HeaderLength + (kept.Count * 16));
        AddU16(glyph, -1);
        AddU16(glyph, 0);
        AddU16(glyph, 0);
        AddU16(glyph, 0);
        AddU16(glyph, 0);
        for (int i = 0; i < kept.Count; i++)
        {
            ComponentRecord record = kept[i];
            int flags = record.Flags & ~(ComponentMoreComponents | ComponentHaveInstructions | ComponentArgsAreWords);
            bool xy = (record.Flags & ComponentArgsAreXY) != 0;
            bool words = xy
                ? record.Arg1 is < sbyte.MinValue or > sbyte.MaxValue || record.Arg2 is < sbyte.MinValue or > sbyte.MaxValue
                : record.Arg1 > byte.MaxValue || record.Arg2 > byte.MaxValue;
            flags |= (words ? ComponentArgsAreWords : 0) | (i + 1 < kept.Count ? ComponentMoreComponents : 0);
            AddU16(glyph, flags);
            AddU16(glyph, record.Glyph);
            if (words)
            {
                AddU16(glyph, record.Arg1);
                AddU16(glyph, record.Arg2);
            }
            else
            {
                glyph.Add((byte)record.Arg1);
                glyph.Add((byte)record.Arg2);
            }

            glyph.AddRange(record.Transform);
        }

        output.Write<byte>([.. glyph]);
        return new InstancedGlyph(true, [], [], [.. kept]);
    }

    private static bool TryReadComponent(ReadOnlySpan<byte> data, int position, out ComponentRecord record, out int length)
    {
        record = default;
        length = 0;
        if (data.Length - position < 4)
        {
            return false;
        }

        int flags = U16(data, position);
        int glyph = U16(data, position + 2);
        bool words = (flags & ComponentArgsAreWords) != 0;
        bool xy = (flags & ComponentArgsAreXY) != 0;
        int argBytes = words ? 4 : 2;
        int transformBytes = (flags & ComponentHaveScale) != 0 ? 2 : (flags & ComponentHaveXYScale) != 0 ? 4 : (flags & ComponentHaveTwoByTwo) != 0 ? 8 : 0;
        length = 4 + argBytes + transformBytes;
        if (data.Length - position < length)
        {
            return false;
        }

        int at = position + 4;
        int arg1;
        int arg2;
        if (words)
        {
            arg1 = xy ? S16(data, at) : U16(data, at);
            arg2 = xy ? S16(data, at + 2) : U16(data, at + 2);
        }
        else
        {
            arg1 = xy ? (sbyte)data[at] : data[at];
            arg2 = xy ? (sbyte)data[at + 1] : data[at + 1];
        }

        record = new ComponentRecord(flags, glyph, arg1, arg2, data.Slice(at + argBytes, transformBytes).ToArray());
        return true;
    }

    private static void AddU16(List<byte> output, int value)
    {
        output.Add((byte)(value >> 8));
        output.Add((byte)value);
    }

    private static double F2Dot14(byte[] transform, int at)
    {
        return BinaryPrimitives.ReadInt16BigEndian(transform.AsSpan(at)) / 16384.0;
    }

    /// <summary>The written <c>glyf</c> and <c>loca</c> of an instance with the glyph boxes.</summary>
    private sealed record TrueTypeOutlines(byte[] Glyf, byte[] Loca, bool LongLoca, GlyphBox[] Boxes);

    /// <summary>A component record of a written composite glyph: flags, glyph, the arguments (offsets after the deltas, or point numbers) and the transform bytes.</summary>
    private readonly record struct ComponentRecord(int Flags, int Glyph, int Arg1, int Arg2, byte[] Transform);

    /// <summary>A written glyph: the points of a simple glyph, or the component records of a composite glyph.</summary>
    private sealed record InstancedGlyph(bool Composite, int[] X, int[] Y, ComponentRecord[] Components);

    /// <summary>
    /// Places the points of written glyphs as the <c>glyf</c> rules place them (transform, then offset or point matching) to find the box
    /// of every glyph, composites included; nesting is limited to <c>Font.MaxCompositeDepth</c> and the points to the outline limit.
    /// </summary>
    private sealed class PointCollector
    {
        private readonly InstancedGlyph?[] _glyphs;
        private readonly List<double> _x = [];
        private readonly List<double> _y = [];
        private int _visited;

        public PointCollector(InstancedGlyph?[] glyphs)
        {
            _glyphs = glyphs;
        }

        public bool TryGetBox(int glyph, out GlyphBox box)
        {
            box = default;
            _x.Clear();
            _y.Clear();
            _visited = 0;
            if (!Collect(glyph, 0) || _x.Count == 0)
            {
                return false;
            }

            double xMin = double.MaxValue;
            double yMin = double.MaxValue;
            double xMax = double.MinValue;
            double yMax = double.MinValue;
            for (int i = 0; i < _x.Count; i++)
            {
                xMin = Math.Min(xMin, _x[i]);
                yMin = Math.Min(yMin, _y[i]);
                xMax = Math.Max(xMax, _x[i]);
                yMax = Math.Max(yMax, _y[i]);
            }

            box = new GlyphBox(true, ClampToInt16((long)Math.Floor(xMin)), ClampToInt16((long)Math.Floor(yMin)), ClampToInt16((long)Math.Ceiling(xMax)), ClampToInt16((long)Math.Ceiling(yMax)));
            return true;
        }

        private bool Collect(int glyph, int depth)
        {
            if (_glyphs[glyph] is not { } written)
            {
                return true;
            }

            if (!written.Composite)
            {
                if (_x.Count + written.X.Length > GlyfTable.MaxOutlinePoints)
                {
                    return false;
                }

                for (int i = 0; i < written.X.Length; i++)
                {
                    _x.Add(written.X[i]);
                    _y.Add(written.Y[i]);
                }

                return true;
            }

            if (depth >= GlyfTable.MaxCompositeDepth)
            {
                return true;
            }

            int glyphStart = _x.Count;
            foreach (ComponentRecord component in written.Components)
            {
                if (++_visited > GlyfTable.MaxCompositeComponents)
                {
                    return false;
                }

                int start = _x.Count;
                if (!Collect(component.Glyph, depth + 1))
                {
                    return false;
                }

                Place(component, glyphStart, start);
            }

            return true;
        }

        private void Place(in ComponentRecord component, int glyphStart, int start)
        {
            int end = _x.Count;
            double a = 1;
            double b = 0;
            double c = 0;
            double d = 1;
            if ((component.Flags & ComponentHaveScale) != 0)
            {
                a = d = F2Dot14(component.Transform, 0);
            }
            else if ((component.Flags & ComponentHaveXYScale) != 0)
            {
                a = F2Dot14(component.Transform, 0);
                d = F2Dot14(component.Transform, 2);
            }
            else if ((component.Flags & ComponentHaveTwoByTwo) != 0)
            {
                a = F2Dot14(component.Transform, 0);
                b = F2Dot14(component.Transform, 2);
                c = F2Dot14(component.Transform, 4);
                d = F2Dot14(component.Transform, 6);
            }

            bool transformed = component.Transform.Length > 0;
            for (int i = start; transformed && i < end; i++)
            {
                double px = _x[i];
                double py = _y[i];
                _x[i] = (a * px) + (c * py);
                _y[i] = (b * px) + (d * py);
            }

            double dx = 0;
            double dy = 0;
            if ((component.Flags & ComponentArgsAreXY) != 0)
            {
                dx = component.Arg1;
                dy = component.Arg2;
                if (transformed && (component.Flags & ComponentScaledOffset) != 0 && (component.Flags & ComponentUnscaledOffset) == 0)
                {
                    dx *= Math.Sqrt((a * a) + (c * c));
                    dy *= Math.Sqrt((d * d) + (b * b));
                }
            }
            else if (glyphStart + component.Arg1 < start && start + component.Arg2 < end)
            {
                dx = _x[glyphStart + component.Arg1] - _x[start + component.Arg2];
                dy = _y[glyphStart + component.Arg1] - _y[start + component.Arg2];
            }

            for (int i = start; i < end; i++)
            {
                _x[i] += dx;
                _y[i] += dy;
            }
        }
    }
}

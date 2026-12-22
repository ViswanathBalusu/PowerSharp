// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Numerics;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.Variations;

namespace PowerSharp.Text.Fonts.Color;

/// <summary>
/// Reads the paint graph of a glyph from a <c>COLR</c> table of version 1 (OpenType 1.9.1, "COLR — Color Table"; FR-LYT-335, FR-LYT-431).
/// The graph of an untrusted font may have cycles and may reach the same paint along very many ways: a paint that contains itself, is
/// nested deeper than <c>Layout.MaxColorGlyphDepth</c> or comes after <c>Layout.MaxColorGlyphPaints</c> others is left out, as is one that
/// is damaged; the rest of the glyph is drawn.
/// </summary>
internal sealed class ColrV1
{
    private const float F2Dot14 = 1f / 16384f;
    private const float Fixed = 1f / 65536f;
    private const uint NoVariation = 0xFFFFFFFF;

    private readonly ColrTable _table;
    private readonly ReadOnlyMemory<byte> _data;
    private readonly ColorF _textColor;
    private readonly ItemVariationInstance? _instance;
    private readonly CancellationToken _ct;
    private readonly HashSet<long> _path = [];
    private readonly long _baseGlyphList;
    private readonly long _layerList;
    private readonly long _clipList;
    private int _paints;

    private ColrV1(ColrTable table, ColorF textColor, in VariationCoordinates coordinates, CancellationToken ct)
    {
        _table = table;
        _data = table.Data;
        _textColor = textColor;
        _ct = ct;
        var reader = new FontDataReader(_data.Span);
        _ = reader.Skip(14);
        _baseGlyphList = reader.ReadUInt32();
        _layerList = reader.ReadUInt32();
        _clipList = reader.ReadUInt32();
        if (reader.IsFaulted)
        {
            _baseGlyphList = 0;
        }

        _instance = coordinates.IsDefault ? null : table.Variations?.CreateInstance(coordinates.Normalized);
    }

    /// <summary>Reads the graph of a glyph.</summary>
    /// <param name="table">The table with its palette and limits.</param>
    /// <param name="glyphId">The glyph.</param>
    /// <param name="textColor">The color of the text.</param>
    /// <param name="coordinates">The variation instance.</param>
    /// <param name="ct">Cancels the reading.</param>
    /// <returns>The graph, or <see langword="null"/> when the glyph has none or it covers an unlimited area.</returns>
    public static ColrNode? Read(ColrTable table, ushort glyphId, ColorF textColor, in VariationCoordinates coordinates, CancellationToken ct)
    {
        var graph = new ColrV1(table, textColor, coordinates, ct);
        if (graph._baseGlyphList == 0 || !graph.TryFindBaseGlyph(glyphId, out _))
        {
            return null;
        }

        ColrNode root = graph.ReadColorGlyph(glyphId, 1);
        if (!root.IsBounded)
        {
            table.Diagnostics.Fault(graph._baseGlyphList, "A color glyph covers an unlimited area and has no clip box; it is not used.");
            return null;
        }

        return root;
    }

    private bool TryFindBaseGlyph(ushort glyphId, out long paint)
    {
        paint = 0;
        ReadOnlySpan<byte> data = _data.Span;
        if (!FontDataReader.IsRangeValid(data.Length, _baseGlyphList, 4))
        {
            return false;
        }

        uint count = new FontDataReader(data[(int)_baseGlyphList..]).ReadUInt32();
        if (!FontDataReader.IsRangeValid(data.Length, _baseGlyphList + 4, 6L * count))
        {
            return Ignore(_baseGlyphList, "The base glyph list ends outside the table") is null;
        }

        long low = 0;
        long high = (long)count - 1;
        while (low <= high)
        {
            long middle = (low + high) >>> 1;
            var record = new FontDataReader(data.Slice((int)(_baseGlyphList + 4 + (6 * middle)), 6));
            int current = record.ReadUInt16();
            if (current == glyphId)
            {
                paint = _baseGlyphList + record.ReadUInt32();
                return true;
            }

            (low, high) = current < glyphId ? (middle + 1, high) : (low, middle - 1);
        }

        return false;
    }

    private ColrNode ReadColorGlyph(ushort glyphId, int depth)
    {
        if (!TryFindBaseGlyph(glyphId, out long paint))
        {
            return Ignore(_baseGlyphList, "A paint names a color glyph that the table does not have");
        }

        ColrNode content = ReadPaint(paint, depth);
        return TryFindClipBox(glyphId, out RectangleF box) ? new ColrNode.Clip(box, content) : content;
    }

    private bool TryFindClipBox(ushort glyphId, out RectangleF box)
    {
        box = default;
        ReadOnlySpan<byte> data = _data.Span;
        if (_clipList == 0 || !FontDataReader.IsRangeValid(data.Length, _clipList, 5))
        {
            return false;
        }

        var list = new FontDataReader(data[(int)_clipList..]);
        int format = list.ReadByte();
        uint count = list.ReadUInt32();
        if (format != 1 || !FontDataReader.IsRangeValid(data.Length, _clipList + 5, 7L * count))
        {
            return false;
        }

        long low = 0;
        long high = (long)count - 1;
        while (low <= high)
        {
            long middle = (low + high) >>> 1;
            var record = new FontDataReader(data.Slice((int)(_clipList + 5 + (7 * middle)), 7));
            int start = record.ReadUInt16();
            int end = record.ReadUInt16();
            if (glyphId >= start && glyphId <= end)
            {
                var clip = new Cursor(this, _clipList + record.ReadUInt24());
                int clipFormat = clip.Byte();
                clip.Variable(clipFormat == 2, 8);
                float xMin = clip.Word();
                float yMin = clip.Word();
                float xMax = clip.Word();
                float yMax = clip.Word();
                if (clipFormat is not (1 or 2) || clip.IsFaulted || !(xMax > xMin) || !(yMax > yMin))
                {
                    return false;
                }

                box = new RectangleF(xMin, yMin, xMax - xMin, yMax - yMin);
                return true;
            }

            (low, high) = glyphId > end ? (middle + 1, high) : (low, middle - 1);
        }

        return false;
    }

    private ColrNode ReadPaint(long offset, int depth)
    {
        _ct.ThrowIfCancellationRequested();
        if (depth > TextLimits.MaxColorGlyphDepth)
        {
            return Ignore(0, "A paint is nested deeper than Layout.MaxColorGlyphDepth");
        }

        if (_paints >= TextLimits.MaxColorGlyphPaints)
        {
            return Ignore(0, "A color glyph has more paints than Layout.MaxColorGlyphPaints");
        }

        _paints++;
        if (!_path.Add(offset))
        {
            return Ignore(offset, "A paint contains itself");
        }

        ColrNode node = ReadPaintContent(offset, depth);
        _ = _path.Remove(offset);
        return node;
    }

    private ColrNode ReadPaintContent(long offset, int depth)
    {
        var cursor = new Cursor(this, offset);
        int format = cursor.Byte();
        bool variable = format is 3 or 5 or 7 or 9 or 13 or 15 or 17 or 19 or 21 or 23 or 25 or 27 or 29 or 31;
        switch (format)
        {
            case 1:
                int number = cursor.Byte();
                uint first = cursor.UInt32();
                return cursor.IsFaulted ? Damaged(offset) : ReadLayers(offset, number, first, depth);
            case 2 or 3:
                int index = cursor.UInt16();
                cursor.Variable(variable, 2);
                float alpha = cursor.Word() * F2Dot14;
                return cursor.IsFaulted || !_table.Palette.TryGetColor(index, alpha, _textColor, out ColorF color) ? Damaged(offset) : new ColrNode.Fill(ColrFill.Solid(color));
            case >= 4 and <= 9:
                return ReadGradient(offset, format, variable, ref cursor);
            case 10:
                long child = offset + cursor.UInt24();
                int glyph = cursor.UInt16();
                return cursor.IsFaulted || glyph >= _table.GlyphCount ? Damaged(offset) : new ColrNode.Glyph((ushort)glyph, ReadPaint(child, depth + 1));
            case 11:
                glyph = cursor.UInt16();
                return cursor.IsFaulted ? Damaged(offset) : ReadColorGlyph((ushort)glyph, depth + 1);
            case >= 12 and <= 31:
                child = offset + cursor.UInt24();
                Matrix3x2 matrix = ReadTransform(offset, format & ~1, variable, ref cursor);
                return cursor.IsFaulted ? Damaged(offset) : new ColrNode.Transform(matrix, ReadPaint(child, depth + 1));
            case 32:
                long source = offset + cursor.UInt24();
                int mode = cursor.Byte();
                long backdrop = offset + cursor.UInt24();
                return cursor.IsFaulted
                    ? Damaged(offset)
                    : new ColrNode.Composite(mode < ColrCompositeModes.Count ? mode : 0, ReadPaint(source, depth + 1), ReadPaint(backdrop, depth + 1));
            default:
                return Damaged(offset);
        }
    }

    private ColrNode ReadLayers(long offset, int number, uint first, int depth)
    {
        ReadOnlySpan<byte> data = _data.Span;
        if (_layerList == 0 || !FontDataReader.IsRangeValid(data.Length, _layerList, 4))
        {
            return Damaged(offset);
        }

        uint count = new FontDataReader(data[(int)_layerList..]).ReadUInt32();
        if ((long)first + number > count || !FontDataReader.IsRangeValid(data.Length, _layerList + 4 + (4L * first), 4L * number))
        {
            return Damaged(offset);
        }

        var layers = new ColrNode[number];
        for (int i = 0; i < number; i++)
        {
            uint layer = new FontDataReader(data[(int)(_layerList + 4 + (4L * (first + i)))..]).ReadUInt32();
            layers[i] = ReadPaint(_layerList + layer, depth + 1);
        }

        return new ColrNode.Layers(layers);
    }

    private ColrNode ReadGradient(long offset, int format, bool variable, ref Cursor cursor)
    {
        long line = offset + cursor.UInt24();
        cursor.Variable(variable, format is 8 or 9 ? 8 : 12);
        Span<float> v = stackalloc float[6];
        int fields = format is 8 or 9 ? 4 : 6;
        for (int i = 0; i < fields; i++)
        {
            v[i] = format is 6 or 7 && i is 2 or 5 ? cursor.UnsignedWord() : cursor.Word();
        }

        if (cursor.IsFaulted || ReadColorLine(line, variable, out ExtendMode extend) is not { } stops)
        {
            return Damaged(offset);
        }

        ColrFill? fill = format switch
        {
            4 or 5 => ColrFill.Linear(new Vector2(v[0], v[1]), new Vector2(v[2], v[3]), new Vector2(v[4], v[5]), stops, extend),
            6 or 7 => ColrFill.Radial(new Vector2(v[0], v[1]), MathF.Max(v[2], 0f), new Vector2(v[3], v[4]), MathF.Max(v[5], 0f), stops, extend),
            _ => ColrFill.Sweep(new Vector2(v[0], v[1]), SweepAngle(v[2]), SweepAngle(v[3]), stops, extend),
        };

        // Such a gradient draws nothing but still counts as a paint without bounds.
        return new ColrNode.Fill(fill ?? ColrFill.Solid(default));
    }

    // The angles of sweep gradients are stored with a bias: 180 degrees are added.
    private static float SweepAngle(float value)
    {
        return (float)(((value * F2Dot14) + 1.0) * Math.PI);
    }

    private List<GradientStop>? ReadColorLine(long offset, bool variable, out ExtendMode extend)
    {
        var cursor = new Cursor(this, offset);
        extend = cursor.Byte() switch
        {
            1 => ExtendMode.Repeat,
            2 => ExtendMode.Reflect,
            _ => ExtendMode.Pad,
        };
        int count = cursor.UInt16();
        int size = variable ? 10 : 6;
        if (cursor.IsFaulted || !FontDataReader.IsRangeValid(_data.Length, offset + 3, (long)count * size))
        {
            return null;
        }

        // The stops of a line count toward the size of the glyph too.
        _paints += count / 16;
        List<GradientStop> stops = new(count);
        for (int i = 0; i < count; i++)
        {
            var stop = new Cursor(this, offset + 3 + ((long)i * size));
            uint variation = variable ? stop.PeekUInt32(6) : NoVariation;
            float position = (stop.Word() + Delta(variation, 0)) * F2Dot14;
            int index = stop.UInt16();
            float alpha = (stop.Word() + Delta(variation, 1)) * F2Dot14;
            if (!_table.Palette.TryGetColor(index, alpha, _textColor, out ColorF color))
            {
                return null;
            }

            stops.Add(new GradientStop(position, color));
        }

        return stops;
    }

    private Matrix3x2 ReadTransform(long offset, int format, bool variable, ref Cursor cursor)
    {
        if (format == 12)
        {
            var affine = new Cursor(this, offset + cursor.UInt24());
            affine.Variable(variable, 24);
            float xx = affine.Long() * Fixed;
            float yx = affine.Long() * Fixed;
            float xy = affine.Long() * Fixed;
            float yy = affine.Long() * Fixed;
            float dx = affine.Long() * Fixed;
            float dy = affine.Long() * Fixed;
            cursor.Fault(affine.IsFaulted);
            return new Matrix3x2(xx, yx, xy, yy, dx, dy);
        }

        // 16 scale, 20 uniform scale, 24 rotation, 28 skew; the next even format of each has a center.
        bool centered = format is 18 or 22 or 26 or 30;
        int values = format is 20 or 22 or 24 or 26 ? 1 : 2;
        cursor.Variable(variable, 2 * (values + (centered ? 2 : 0)));
        float a = cursor.Word();
        float b = values == 2 ? cursor.Word() : a;
        if (format == 14)
        {
            return Matrix3x2.CreateTranslation(a, b);
        }

        Vector2 center = centered ? new Vector2(cursor.Word(), cursor.Word()) : Vector2.Zero;
        a *= F2Dot14;
        b *= F2Dot14;
        Matrix3x2 matrix;
        if (format < 24)
        {
            matrix = Matrix3x2.CreateScale(a, b);
        }
        else if (format < 28)
        {
            (double sin, double cos) = DeterministicMath.SinCos(a * Math.PI);
            matrix = new Matrix3x2((float)cos, (float)sin, (float)-sin, (float)cos, 0f, 0f);
        }
        else
        {
            matrix = new Matrix3x2(1f, (float)DeterministicMath.Tan(b * Math.PI), (float)-DeterministicMath.Tan(a * Math.PI), 1f, 0f, 0f);
        }

        return centered ? Matrix3x2.CreateTranslation(-center) * matrix * Matrix3x2.CreateTranslation(center) : matrix;
    }

    private float Delta(uint variation, int field)
    {
        if (variation == NoVariation || _instance is null)
        {
            return 0f;
        }

        long index = (long)variation + field;
        if (index >= NoVariation)
        {
            return 0f;
        }

        (int outer, int inner) = _table.VariationMap.IsPresent ? _table.VariationMap.Map((int)Math.Min(index, int.MaxValue)) : ((int)(index >> 16), (int)(index & 0xFFFF));
        return (float)_instance.GetDelta(outer, inner);
    }

    private ColrNode Damaged(long offset)
    {
        return Ignore(offset, "A paint is damaged");
    }

    private ColrNode Ignore(long offset, string fault)
    {
        _table.Diagnostics.Fault(offset, fault + "; it is left out of the color glyph.");
        return ColrNode.Nothing;
    }

    // Reads the fields of one paint and adds the deltas of the variation instance to them.
    private ref struct Cursor
    {
        private readonly ColrV1 _graph;
        private readonly ReadOnlySpan<byte> _bytes;
        private FontDataReader _reader;
        private uint _variation = NoVariation;
        private int _field;
        private bool _faulted;

        public Cursor(ColrV1 graph, long offset)
        {
            _graph = graph;
            ReadOnlySpan<byte> data = graph._data.Span;
            _bytes = offset > 0 && offset < data.Length ? data[(int)offset..] : default;
            _reader = new FontDataReader(_bytes);
        }

        public readonly bool IsFaulted => _faulted || _reader.IsFaulted;

        public void Fault(bool faulted)
        {
            _faulted |= faulted;
        }

        // The variation index follows the fields, whose length is given.
        public void Variable(bool variable, int fieldLength)
        {
            if (variable)
            {
                _variation = PeekUInt32(_reader.Position + fieldLength);
            }
        }

        public uint PeekUInt32(int position)
        {
            if (position + 4 > _bytes.Length)
            {
                _faulted = true;
                return NoVariation;
            }

            return new FontDataReader(_bytes.Slice(position, 4)).ReadUInt32();
        }

        public int Byte()
        {
            return _reader.ReadByte();
        }

        public int UInt16()
        {
            return _reader.ReadUInt16();
        }

        public uint UInt24()
        {
            return _reader.ReadUInt24();
        }

        public uint UInt32()
        {
            return _reader.ReadUInt32();
        }

        public float Word()
        {
            return _reader.ReadInt16() + _graph.Delta(_variation, _field++);
        }

        public float UnsignedWord()
        {
            return _reader.ReadUInt16() + _graph.Delta(_variation, _field++);
        }

        public float Long()
        {
            return (float)(_reader.ReadInt32() + (double)_graph.Delta(_variation, _field++));
        }
    }
}

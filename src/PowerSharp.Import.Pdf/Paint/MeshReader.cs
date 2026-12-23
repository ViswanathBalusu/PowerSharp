// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Runtime.InteropServices;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Pdf.Paint;

/// <summary>
/// Reads the data of mesh shadings (ISO 32000-2 sections 8.7.4.5.5 to 8.7.4.5.8, spec 31 FR-IMP-240). A mesh holds at most as many points as a page may have
/// operators (<see cref="PdfImportLimits.MaxOperatorsPerPage"/>); what follows is left out (PS3119).
/// </summary>
internal static class MeshReader
{
    private const int FreeTriangles = 4;
    private const int Lattice = 5;
    private const int Tensor = 7;
    private const int CoonsPoints = 12;
    private const int Corners = 4;
    private const double MaxCoordinate = 1e9;

    // The places in the matrix of control points, 4 * row + column, in the order of the data (section 8.7.4.5.8).
    private static ReadOnlySpan<byte> Order => [0, 1, 2, 3, 7, 11, 15, 14, 13, 12, 8, 4, 5, 6, 10, 9];

    /// <summary>Reads a mesh.</summary>
    /// <param name="document">The document.</param>
    /// <param name="stream">The shading.</param>
    /// <param name="type">Its type, 4 to 7.</param>
    /// <param name="color">Its colors.</param>
    /// <param name="background">Its background, or <see langword="null"/>.</param>
    /// <param name="box">Its box, or <see langword="null"/>.</param>
    /// <returns>The shading, or <see langword="null"/> when its dictionary cannot be used.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">A limit that throws is exceeded.</exception>
    public static PdfShading? Read(PdfDocument document, PdfStream stream, int type, ShadingColor color, PdfRgb? background, PdfRectangle? box)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(color);
        PdfObjectStore store = document.Store;
        PdfDictionary dictionary = stream.Dictionary;
        long coordinate = Bits("BitsPerCoordinate"u8);
        long component = Bits("BitsPerComponent"u8);
        long flag = type == Lattice ? 0 : Bits("BitsPerFlag"u8);
        double[]? decode = PdfNumbers.Read(dictionary.Get("Decode"u8), store.Resolve);
        if (coordinate is not (1 or 2 or 4 or 8 or 12 or 16 or 24 or 32) || component is not (1 or 2 or 4 or 8 or 12 or 16) || flag is not (0 or 2 or 4 or 8)
            || (flag == 0 && type != Lattice) || decode is null || decode.Length != 4 + (2 * color.ValueCount))
        {
            return null;
        }

        for (int i = 0; i < decode.Length; i++)
        {
            if (!(Math.Abs(decode[i]) <= MaxCoordinate))
            {
                return null;
            }
        }

        var data = new Reader(document.Streams.Decode(stream).Data.Span, (int)coordinate, (int)component, (int)flag, decode, color.ValueCount, store);
        if (type == FreeTriangles)
        {
            return ReadTriangles(ref data, color, background, box);
        }

        if (type == Lattice)
        {
            return store.Resolve(dictionary.Get("VerticesPerRow"u8)).AsInteger() is >= 2 and <= int.MaxValue and { } row
                ? ReadLattice(ref data, (int)row, color, background, box)
                : null;
        }

        return ReadPatches(ref data, type == Tensor ? PatchShading.PointsPerPatch : CoonsPoints, color, background, box);

        long Bits(ReadOnlySpan<byte> key)
        {
            return store.Resolve(dictionary.Get(key)).AsInteger() ?? 0;
        }
    }

    private static TriangleShading ReadTriangles(ref Reader data, ShadingColor color, PdfRgb? background, PdfRectangle? box)
    {
        ImmutableArray<int>.Builder triangles = ImmutableArray.CreateBuilder<int>();
        while (data.TryReadVertex(out int flag))
        {
            int added = data.Count - 1;
            if (flag is 1 or 2 && triangles.Count != 0)
            {
                // The new vertex continues at the side between the last two corners, or between the first and the last.
                int first = triangles[^(flag == 1 ? 2 : 3)];
                int last = triangles[^1];
                triangles.Add(first);
                triangles.Add(last);
                triangles.Add(added);
                continue;
            }

            if (flag != 0)
            {
                data.Recovered();
            }

            if (!data.TryReadVertex(out _) || !data.TryReadVertex(out _))
            {
                break;
            }

            triangles.Add(added);
            triangles.Add(added + 1);
            triangles.Add(added + 2);
        }

        (ImmutableArray<PdfPoint> points, ImmutableArray<float> values) = data.Build();
        return new TriangleShading(color, background, box, points, values, triangles.DrainToImmutable());
    }

    private static TriangleShading ReadLattice(ref Reader data, int row, ShadingColor color, PdfRgb? background, PdfRectangle? box)
    {
        while (data.TryReadVertex(out _))
        {
        }

        int rows = data.Count / row;
        ImmutableArray<int>.Builder triangles = ImmutableArray.CreateBuilder<int>();
        for (int i = 0; i + 1 < rows; i++)
        {
            for (int j = 0; j + 1 < row; j++)
            {
                data.Tick();
                int at = (i * row) + j;
                triangles.AddRange(at, at + 1, at + row);
                triangles.AddRange(at + 1, at + row + 1, at + row);
            }
        }

        (ImmutableArray<PdfPoint> points, ImmutableArray<float> values) = data.Build();
        return new TriangleShading(color, background, box, points, values, triangles.DrainToImmutable());
    }

    private static PatchShading ReadPatches(ref Reader data, int stated, ShadingColor color, PdfRgb? background, PdfRectangle? box)
    {
        int width = color.ValueCount;
        Span<PdfPoint> points = stackalloc PdfPoint[PatchShading.PointsPerPatch];
        Span<PdfPoint> kept = stackalloc PdfPoint[Corners];
        Span<float> values = stackalloc float[Corners * PdfColorSpace.MaxComponents];
        values = values[..(Corners * width)];
        Span<float> keptValues = stackalloc float[2 * PdfColorSpace.MaxComponents];
        bool hasPrevious = false;
        while (data.TryReadFlag(out int flag))
        {
            flag &= 3;
            if (flag != 0 && !hasPrevious)
            {
                data.Recovered();
                flag = 0;
            }

            int shared = 0;
            if (flag != 0)
            {
                // Table 84: the side that starts at point 4, 7 or 10 of the last patch, counted from 1, is the first side of this one.
                for (int i = 0; i < Corners; i++)
                {
                    kept[i] = points[Order[((3 * flag) + i) % CoonsPoints]];
                }

                values.Slice(flag * width, width).CopyTo(keptValues);
                values.Slice((flag + 1) % Corners * width, width).CopyTo(keptValues[width..]);
                for (int i = 0; i < Corners; i++)
                {
                    points[Order[i]] = kept[i];
                }

                keptValues[..(2 * width)].CopyTo(values);
                shared = Corners;
            }

            if (!data.TryReadPatch(points, Order[shared..stated], values[(shared / 2 * width)..]))
            {
                break;
            }

            if (stated == CoonsPoints)
            {
                AddInnerPoints(points);
            }

            hasPrevious = true;
            if (!data.TryAdd(points, values))
            {
                break;
            }
        }

        (ImmutableArray<PdfPoint> all, ImmutableArray<float> allValues) = data.Build();
        return new PatchShading(color, background, box, all, allValues);
    }

    // Section 8.7.4.5.8: the control points inside, with which a tensor-product patch is the Coons patch of its sides.
    private static void AddInnerPoints(Span<PdfPoint> p)
    {
        p[5] = Inner(p[0], p[1], p[4], p[3], p[12], p[13], p[7], p[15]);
        p[6] = Inner(p[3], p[2], p[7], p[0], p[15], p[14], p[4], p[12]);
        p[9] = Inner(p[12], p[13], p[8], p[15], p[0], p[1], p[11], p[3]);
        p[10] = Inner(p[15], p[14], p[11], p[12], p[3], p[2], p[8], p[0]);

        static PdfPoint Inner(PdfPoint corner, PdfPoint near1, PdfPoint near2, PdfPoint next1, PdfPoint next2, PdfPoint far1, PdfPoint far2, PdfPoint opposite)
        {
            return new PdfPoint(
                ((-4 * corner.X) + (6 * (near1.X + near2.X)) - (2 * (next1.X + next2.X)) + (3 * (far1.X + far2.X)) - opposite.X) / 9,
                ((-4 * corner.Y) + (6 * (near1.Y + near2.Y)) - (2 * (next1.Y + next2.Y)) + (3 * (far1.Y + far2.Y)) - opposite.Y) / 9);
        }
    }

    // The bits of the data, and what was read from them. A vertex, or a patch, begins at a byte.
    private ref struct Reader
    {
        private readonly ReadOnlySpan<byte> _data;
        private readonly int _coordinateBits;
        private readonly int _componentBits;
        private readonly int _flagBits;
        private readonly double[] _decode;
        private readonly int _width;
        private readonly PdfObjectStore _store;
        private readonly ImportLimit _limit;
        private readonly ImmutableArray<PdfPoint>.Builder _points;
        private readonly ImmutableArray<float>.Builder _values;
        private long _position;

        public Reader(ReadOnlySpan<byte> data, int coordinateBits, int componentBits, int flagBits, double[] decode, int width, PdfObjectStore store)
        {
            _data = data;
            _coordinateBits = coordinateBits;
            _componentBits = componentBits;
            _flagBits = flagBits;
            _decode = decode;
            _width = width;
            _store = store;
            _limit = store.Limits[PdfLimitKind.MaxOperatorsPerPage];
            _points = ImmutableArray.CreateBuilder<PdfPoint>();
            _values = ImmutableArray.CreateBuilder<float>();
        }

        public readonly int Count => _points.Count;

        public readonly void Tick()
        {
            _store.Guard.Tick();
        }

        public readonly void Recovered()
        {
            _store.Guard.Aggregator?.Report(Diagnostics.DiagnosticDescriptors.PdfSyntaxRecovered);
        }

        public bool TryReadVertex(out int flag)
        {
            Tick();
            flag = 0;
            if (!Has(_flagBits + (2 * _coordinateBits) + ((long)_width * _componentBits)) || !HasRoom(1))
            {
                return false;
            }

            flag = (int)Read(_flagBits) & 3;
            _points.Add(ReadPoint());
            for (int i = 0; i < _width; i++)
            {
                _values.Add(ReadValue(i));
            }

            Align();
            return true;
        }

        public bool TryReadFlag(out int flag)
        {
            Tick();
            flag = 0;
            if (!Has(_flagBits))
            {
                return false;
            }

            flag = (int)Read(_flagBits);
            return true;
        }

        public bool TryReadPatch(scoped Span<PdfPoint> points, scoped ReadOnlySpan<byte> places, scoped Span<float> values)
        {
            if (!Has((2L * _coordinateBits * places.Length) + ((long)_componentBits * values.Length)))
            {
                return false;
            }

            foreach (byte place in places)
            {
                points[place] = ReadPoint();
            }

            for (int i = 0; i < values.Length; i++)
            {
                values[i] = ReadValue(i % _width);
            }

            Align();
            return true;
        }

        public readonly bool TryAdd(scoped ReadOnlySpan<PdfPoint> points, scoped ReadOnlySpan<float> values)
        {
            if (!HasRoom(points.Length))
            {
                return false;
            }

            _points.AddRange(points);
            _values.AddRange(values);
            return true;
        }

        public readonly (ImmutableArray<PdfPoint> Points, ImmutableArray<float> Values) Build()
        {
            return (_points.DrainToImmutable(), _values.DrainToImmutable());
        }

        private readonly bool HasRoom(int points)
        {
            // What is held is charged like decoded data, because a few bits can become a point.
            _ = _store.Guard.Charge(_store.Limits[PdfLimitKind.MaxTotalDecodedBytes], points * (long)Marshal.SizeOf<PdfPoint>());
            return _store.Guard.Check(_limit, (long)_points.Count + points) != LimitDecision.Clamp;
        }

        private readonly bool Has(long bits)
        {
            return _position + bits <= _data.Length * 8L;
        }

        private void Align()
        {
            _position = (_position + 7) & ~7L;
        }

        private PdfPoint ReadPoint()
        {
            double x = Map(Read(_coordinateBits), _coordinateBits, 0);
            return new PdfPoint(x, Map(Read(_coordinateBits), _coordinateBits, 1));
        }

        private float ReadValue(int index)
        {
            return (float)Map(Read(_componentBits), _componentBits, 2 + index);
        }

        private readonly double Map(uint value, int bits, int pair)
        {
            double low = _decode[2 * pair];
            return low + (value * (_decode[(2 * pair) + 1] - low) / ((1UL << bits) - 1));
        }

        private uint Read(int bits)
        {
            ulong value = 0;
            while (bits > 0)
            {
                int offset = (int)(_position & 7);
                int take = Math.Min(bits, 8 - offset);
                int part = (_data[(int)(_position >> 3)] >> (8 - offset - take)) & ((1 << take) - 1);
                value = (value << take) | (uint)part;
                _position += take;
                bits -= take;
            }

            return (uint)value;
        }
    }
}

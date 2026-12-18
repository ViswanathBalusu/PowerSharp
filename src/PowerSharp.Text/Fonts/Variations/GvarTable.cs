// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Fonts.Variations;

/// <summary>
/// The glyph variations table <c>gvar</c> (OpenType 1.9.1, "gvar"; chapter 12 section 4.13, FR-LYT-332): for each glyph of <c>glyf</c>,
/// tuple variations whose deltas move the points of a simple glyph, the offsets of the components of a composite glyph and the four
/// phantom points of both.
/// </summary>
/// <remarks>
/// <para>
/// The header gives the axis count, the shared tuples and an offset per glyph, plus one, to its glyph variation data (16-bit offsets
/// stored halved, or 32-bit offsets by bit 0 of <c>flags</c>). The data of a glyph is a tuple variation store (<see cref="TupleVariations"/>):
/// tuple headers with the size of their data, a peak (shared or embedded) and an optional intermediate region, then optional shared point
/// numbers, then for each tuple its optional private point numbers, its x deltas and its y deltas.
/// </para>
/// <para>
/// <see cref="TryGetDeltas"/> adds, for each tuple whose scalar is not 0 at the instance, the scaled deltas of its points to the net
/// deltas of the glyph; the points are those of the glyph followed by the four phantom points (left side bearing, advance width, top
/// origin, advance height). For a simple glyph the points a tuple does not list get inferred deltas, contour by contour; the phantom
/// points belong to no contour and keep 0. For a composite glyph the numbers are those of the components and nothing is inferred. The
/// deltas stay fractions; the caller rounds only what it finally uses.
/// </para>
/// <para>
/// A table that is cut off, has another major version than 1, or has another axis count than <c>fvar</c> is ignored (<see langword="null"/>,
/// PS1202). Shared tuples that lie outside the table are dropped. The data of a glyph that lies outside the table, a tuple header that is
/// cut off, and a tuple whose points or deltas are malformed are ignored with PS1202, the rest of the glyph still varying. The work for a
/// glyph is bounded by the size of its data and its point count. The table is immutable and thread-safe.
/// </para>
/// </remarks>
internal sealed class GvarTable
{
    /// <summary>The tag <c>gvar</c>.</summary>
    public const uint GvarTag = 0x67766172;

    /// <summary>The number of phantom points after the points of every glyph.</summary>
    public const int PhantomPointCount = 4;

    private const int HeaderLength = 20;

    private readonly ReadOnlyMemory<byte> _data;
    private readonly TableDiagnostics _diagnostics;
    private readonly int _axisCount;
    private readonly int _sharedTupleCount;
    private readonly long _sharedTuples;
    private readonly long _dataArray;
    private readonly bool _longOffsets;

    private GvarTable(ReadOnlyMemory<byte> data, in TableDiagnostics diagnostics, int axisCount, int sharedTupleCount, long sharedTuples, int glyphCount, bool longOffsets, long dataArray)
    {
        _data = data;
        _diagnostics = diagnostics;
        _axisCount = axisCount;
        _sharedTupleCount = sharedTupleCount;
        _sharedTuples = sharedTuples;
        GlyphCount = glyphCount;
        _longOffsets = longOffsets;
        _dataArray = dataArray;
    }

    /// <summary>Gets the number of glyphs that the table has offsets for.</summary>
    public int GlyphCount { get; }

    /// <summary>Gets the number of axes of the tuples.</summary>
    public int AxisCount => _axisCount;

    /// <summary>Reads the <c>gvar</c> table of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <param name="axisCount">The number of axes of <c>fvar</c>.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none or it is unusable (PS1202).</returns>
    public static GvarTable? Load(SfntDirectory directory, DiagnosticsReporter reporter, int axisCount)
    {
        return TableDiagnostics.TryOpen(directory, GvarTag, reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics)
            ? Parse(data, axisCount, diagnostics)
            : null;
    }

    /// <summary>Parses the table.</summary>
    /// <param name="data">The bytes of the table; the table keeps them.</param>
    /// <param name="axisCount">The number of axes of <c>fvar</c>.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <returns>The table, or <see langword="null"/> when it cannot be used (PS1202).</returns>
    public static GvarTable? Parse(ReadOnlyMemory<byte> data, int axisCount, in TableDiagnostics diagnostics)
    {
        if (data.Length < HeaderLength)
        {
            diagnostics.Fault(0, "The gvar table is shorter than its header and is ignored.");
            return null;
        }

        var reader = new FontDataReader(data.Span);
        int major = reader.ReadUInt16();
        reader.ReadUInt16();
        int tableAxisCount = reader.ReadUInt16();
        int sharedTupleCount = reader.ReadUInt16();
        uint sharedTuples = reader.ReadUInt32();
        int glyphCount = reader.ReadUInt16();
        int flags = reader.ReadUInt16();
        uint dataArray = reader.ReadUInt32();
        if (major != 1)
        {
            diagnostics.Fault(0, "The gvar table has a major version other than 1 and is ignored.");
            return null;
        }

        if (tableAxisCount != axisCount)
        {
            diagnostics.Fault(4, "The gvar table is for another number of axes than the fvar table and is ignored.");
            return null;
        }

        bool longOffsets = (flags & 1) != 0;
        if (!reader.CheckCount(glyphCount + 1L, longOffsets ? 4 : 2))
        {
            diagnostics.Fault(HeaderLength, "The glyph variation data offsets of the gvar table are cut off and the table is ignored.");
            return null;
        }

        if (dataArray > data.Length)
        {
            diagnostics.Fault(16, "The glyph variation data of the gvar table lies outside the table and the table is ignored.");
            return null;
        }

        if (sharedTupleCount > 0 && !FontDataReader.IsRangeValid(data.Length, sharedTuples, (long)sharedTupleCount * axisCount * 2))
        {
            diagnostics.Fault(8, "The shared tuples of the gvar table lie outside the table; the variations that use them are ignored.");
            sharedTupleCount = 0;
        }

        return new GvarTable(data, diagnostics, axisCount, sharedTupleCount, sharedTuples, glyphCount, longOffsets, dataArray);
    }

    /// <summary>Tells whether a glyph has variation data.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <returns><see langword="true"/> when the data of the glyph is not empty and lies inside the table.</returns>
    public bool HasVariations(int glyphId)
    {
        return TryGetGlyphRange(glyphId, report: false, out _, out int length) && length > 0;
    }

    /// <summary>
    /// Adds the net deltas of a glyph at an instance to <paramref name="deltaX"/> and <paramref name="deltaY"/>, one entry per point: the
    /// points of a simple glyph or the components of a composite glyph, followed by the four phantom points.
    /// </summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <param name="coordinates">The normalized coordinates of the instance in <c>F2DOT14</c> units; a missing one is 0.</param>
    /// <param name="x">The default x coordinates of the points, for inferred deltas; at least as long as the deltas when <paramref name="contourEnds"/> is not empty.</param>
    /// <param name="y">The default y coordinates of the points.</param>
    /// <param name="contourEnds">The index of the last point of each contour of a simple glyph; empty for a composite glyph, whose unlisted components are not moved.</param>
    /// <param name="deltaX">The net x deltas, added to.</param>
    /// <param name="deltaY">The net y deltas, added to; as long as <paramref name="deltaX"/>.</param>
    /// <returns><see langword="true"/> when a tuple applied at the instance.</returns>
    public bool TryGetDeltas(int glyphId, ReadOnlySpan<int> coordinates, ReadOnlySpan<float> x, ReadOnlySpan<float> y, ReadOnlySpan<int> contourEnds, Span<double> deltaX, Span<double> deltaY)
    {
        if (deltaY.Length != deltaX.Length || IsDefault(coordinates) || !TryGetGlyphRange(glyphId, report: true, out int start, out int length) || length == 0)
        {
            return false;
        }

        ReadOnlySpan<byte> table = _data.Span;
        ReadOnlySpan<byte> glyph = table.Slice(start, length);
        if (length < 4)
        {
            Fault(glyphId, start, "its variation data is shorter than its header, and the glyph does not vary.");
            return false;
        }

        int countField = (glyph[0] << 8) | glyph[1];
        int dataOffset = (glyph[2] << 8) | glyph[3];
        int tupleCount = countField & TupleVariations.CountMask;
        var serialized = new FontDataReader(glyph);
        int[]? sharedPoints = null;
        bool hasSharedPoints = (countField & TupleVariations.SharedPointNumbers) != 0;
        if (!serialized.Seek(dataOffset) || (hasSharedPoints && !TupleVariations.TryReadPointNumbers(ref serialized, out sharedPoints)))
        {
            Fault(glyphId, start, "its serialized variation data lies outside the table or its shared point numbers are malformed, and the glyph does not vary.");
            return false;
        }

        bool infer = !contourEnds.IsEmpty;
        int pointCount = deltaX.Length;
        int tupleSize = _axisCount * 2;
        var scratch = new Scratch();
        long header = 4;
        long tupleData = serialized.Position;
        bool applied = false;
        for (int t = 0; t < tupleCount; t++)
        {
            if (header + 4 > length)
            {
                Fault(glyphId, start, "its tuple variation headers are cut off; the tuples after the cut are ignored.");
                break;
            }

            int size = (glyph[(int)header] << 8) | glyph[(int)header + 1];
            int tupleIndex = (glyph[(int)header + 2] << 8) | glyph[(int)header + 3];
            header += 4;
            ReadOnlySpan<byte> peak = default;
            if ((tupleIndex & TupleVariations.EmbeddedPeakTuple) != 0)
            {
                if (header + tupleSize > length)
                {
                    Fault(glyphId, start, "its tuple variation headers are cut off; the tuples after the cut are ignored.");
                    break;
                }

                peak = glyph.Slice((int)header, tupleSize);
                header += tupleSize;
            }
            else if ((tupleIndex & TupleVariations.TupleIndexMask) < _sharedTupleCount)
            {
                peak = table.Slice((int)(_sharedTuples + ((long)(tupleIndex & TupleVariations.TupleIndexMask) * tupleSize)), tupleSize);
            }

            ReadOnlySpan<byte> startTuple = default;
            ReadOnlySpan<byte> endTuple = default;
            if ((tupleIndex & TupleVariations.IntermediateRegion) != 0)
            {
                if (header + (2L * tupleSize) > length)
                {
                    Fault(glyphId, start, "its tuple variation headers are cut off; the tuples after the cut are ignored.");
                    break;
                }

                startTuple = glyph.Slice((int)header, tupleSize);
                endTuple = glyph.Slice((int)header + tupleSize, tupleSize);
                header += 2L * tupleSize;
            }

            long thisData = tupleData;
            tupleData += size;
            if (tupleData > length)
            {
                Fault(glyphId, start, "the serialized data of a tuple runs past the end of its variation data; the tuples from it on are ignored.");
                break;
            }

            if (peak.IsEmpty && _axisCount > 0)
            {
                Fault(glyphId, start, "a tuple refers to a shared tuple that does not exist, and is ignored.");
                continue;
            }

            double scalar = TupleVariations.Scalar(peak, startTuple, endTuple, coordinates);
            if (scalar == 0)
            {
                continue;
            }

            var reader = new FontDataReader(glyph.Slice((int)thisData, size));
            int[]? points = sharedPoints;
            if ((tupleIndex & TupleVariations.PrivatePointNumbers) != 0)
            {
                if (!TupleVariations.TryReadPointNumbers(ref reader, out points))
                {
                    Fault(glyphId, start, "the point numbers of a tuple are malformed, and the tuple is ignored.");
                    continue;
                }
            }
            else if (!hasSharedPoints)
            {
                Fault(glyphId, start, "a tuple uses shared point numbers that the glyph does not have, and is ignored.");
                continue;
            }

            int count = points?.Length ?? pointCount;
            Span<int> rawX = scratch.RawX(count);
            Span<int> rawY = scratch.RawY(count);
            if (!TupleVariations.TryReadDeltas(ref reader, rawX) || !TupleVariations.TryReadDeltas(ref reader, rawY))
            {
                Fault(glyphId, start, "the deltas of a tuple are cut off or malformed, and the tuple is ignored.");
                continue;
            }

            applied = true;
            if (points is null)
            {
                for (int i = 0; i < pointCount; i++)
                {
                    deltaX[i] += scalar * rawX[i];
                    deltaY[i] += scalar * rawY[i];
                }
            }
            else if (infer)
            {
                ApplyWithInference(points, rawX, rawY, scalar, x, y, contourEnds, deltaX, deltaY, scratch);
            }
            else
            {
                for (int k = 0; k < points.Length; k++)
                {
                    int p = points[k];
                    if (p < pointCount)
                    {
                        deltaX[p] += scalar * rawX[k];
                        deltaY[p] += scalar * rawY[k];
                    }
                }
            }
        }

        return applied;
    }

    private static bool IsDefault(ReadOnlySpan<int> coordinates)
    {
        foreach (int coordinate in coordinates)
        {
            if (coordinate != 0)
            {
                return false;
            }
        }

        return true;
    }

    private static void ApplyWithInference(int[] points, ReadOnlySpan<int> rawX, ReadOnlySpan<int> rawY, double scalar, ReadOnlySpan<float> x, ReadOnlySpan<float> y, ReadOnlySpan<int> contourEnds, Span<double> deltaX, Span<double> deltaY, Scratch scratch)
    {
        int pointCount = deltaX.Length;
        Span<double> tupleX = scratch.TupleX(pointCount);
        Span<double> tupleY = scratch.TupleY(pointCount);
        Span<bool> touched = scratch.Touched(pointCount);
        for (int k = 0; k < points.Length; k++)
        {
            int p = points[k];
            if (p < pointCount)
            {
                // A number that repeats adds its deltas (OpenType 1.9.1, "Packed point numbers").
                tupleX[p] += rawX[k];
                tupleY[p] += rawY[k];
                touched[p] = true;
            }
        }

        int limit = Math.Min(Math.Min(x.Length, y.Length), pointCount);
        TupleVariations.InferDeltas(x[..limit], tupleX[..limit], touched[..limit], contourEnds);
        TupleVariations.InferDeltas(y[..limit], tupleY[..limit], touched[..limit], contourEnds);
        for (int i = 0; i < pointCount; i++)
        {
            deltaX[i] += scalar * tupleX[i];
            deltaY[i] += scalar * tupleY[i];
        }
    }

    private bool TryGetGlyphRange(int glyphId, bool report, out int start, out int length)
    {
        start = 0;
        length = 0;
        if ((uint)glyphId >= (uint)GlyphCount)
        {
            return false;
        }

        ReadOnlySpan<byte> data = _data.Span;
        long first;
        long next;
        if (_longOffsets)
        {
            int position = HeaderLength + (glyphId * 4);
            first = (uint)((data[position] << 24) | (data[position + 1] << 16) | (data[position + 2] << 8) | data[position + 3]);
            next = (uint)((data[position + 4] << 24) | (data[position + 5] << 16) | (data[position + 6] << 8) | data[position + 7]);
        }
        else
        {
            int position = HeaderLength + (glyphId * 2);
            first = 2L * ((data[position] << 8) | data[position + 1]);
            next = 2L * ((data[position + 2] << 8) | data[position + 3]);
        }

        if (next < first || !FontDataReader.IsRangeValid(data.Length, _dataArray + first, next - first))
        {
            if (report)
            {
                Fault(glyphId, HeaderLength, "its variation data lies outside the table, and the glyph does not vary.");
            }

            return false;
        }

        start = (int)(_dataArray + first);
        length = (int)(next - first);
        return true;
    }

    private void Fault(int glyphId, long offset, string text)
    {
        _diagnostics.Fault(offset, string.Create(CultureInfo.InvariantCulture, $"Glyph {glyphId}: {text}"));
    }

    /// <summary>The buffers of one glyph, reused by its tuples; each is cleared when it is handed out.</summary>
    private sealed class Scratch
    {
        private int[] _rawX = [];
        private int[] _rawY = [];
        private double[] _tupleX = [];
        private double[] _tupleY = [];
        private bool[] _touched = [];

        public Span<int> RawX(int count)
        {
            return Take(ref _rawX, count);
        }

        public Span<int> RawY(int count)
        {
            return Take(ref _rawY, count);
        }

        public Span<double> TupleX(int count)
        {
            return Take(ref _tupleX, count);
        }

        public Span<double> TupleY(int count)
        {
            return Take(ref _tupleY, count);
        }

        public Span<bool> Touched(int count)
        {
            return Take(ref _touched, count);
        }

        private static Span<T> Take<T>(ref T[] buffer, int count)
        {
            if (buffer.Length < count)
            {
                buffer = new T[count];
            }

            Span<T> span = buffer.AsSpan(0, count);
            span.Clear();
            return span;
        }
    }
}

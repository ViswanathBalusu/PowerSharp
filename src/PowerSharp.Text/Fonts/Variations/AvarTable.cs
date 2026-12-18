// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Fonts.Variations;

/// <summary>
/// The axis variations table <c>avar</c> (OpenType 1.9.1, "avar"; chapter 12 section 4.13, FR-LYT-331): the piecewise-linear segment maps
/// of version 1 and, for version 2, the item variation store that moves a coordinate depending on the other coordinates.
/// </summary>
/// <remarks>
/// <para>
/// <b>Version 1.</b> Every axis has a segment map: pairs of <c>F2DOT14</c> values, from the coordinate that <c>fvar</c> normalization gives
/// to the coordinate the design wants. A map with no pair is the identity and a map with one pair shifts. Otherwise a coordinate at or
/// below the first pair or at or above the last one is shifted by the difference of that pair; a coordinate between two pairs is
/// interpolated linearly and rounded to the nearest integer, halves away from zero; a coordinate that equals a pair maps to it, and
/// where two pairs have the same input the first is used.
/// </para>
/// <para>
/// <b>Version 2.</b> After the maps, an optional <c>DeltaSetIndexMap</c> assigns each axis a delta set of the store (without a map the
/// outer index is 0 and the inner index is the axis index), and the delta of the set, evaluated at the version 1 result, is added to the
/// coordinate of that axis. The delta is an integer in <c>F2DOT14</c> units, rounded as the store does, and the sum is limited to -1 to 1.
/// </para>
/// <para>
/// A table that is cut off, has another major version than 1 or 2 or has more than <see cref="FvarTable.MaxAxes"/> axes is ignored
/// (<see langword="null"/>, PS1202). A version 2 part that is cut off or lies outside the table is ignored and the version 1 maps
/// are used (PS1202). The table is immutable and thread-safe.
/// </para>
/// </remarks>
internal sealed class AvarTable
{
    /// <summary>The tag <c>avar</c>.</summary>
    public const uint AvarTag = 0x61766172;

    private const int HeaderLength = 8;

    private readonly int[][] _segmentMaps;
    private readonly ItemVariationStore? _store;
    private readonly DeltaSetIndexMap _indexMap;

    private AvarTable(int major, int[][] segmentMaps, ItemVariationStore? store, DeltaSetIndexMap indexMap)
    {
        MajorVersion = major;
        _segmentMaps = segmentMaps;
        _store = store;
        _indexMap = indexMap;
    }

    /// <summary>Gets the major version as read: 1 or 2.</summary>
    public int MajorVersion { get; }

    /// <summary>Gets the number of axes the segment maps are for.</summary>
    public int AxisCount => _segmentMaps.Length;

    /// <summary>Gets a value indicating whether a usable version 2 item variation store follows the segment maps.</summary>
    public bool HasAxisVariations => _store is not null;

    /// <summary>Reads the <c>avar</c> table of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none or it is unusable (PS1202).</returns>
    public static AvarTable? Load(SfntDirectory directory, DiagnosticsReporter reporter)
    {
        return TableDiagnostics.TryOpen(directory, AvarTag, reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics)
            ? Parse(data, diagnostics)
            : null;
    }

    /// <summary>Parses the table.</summary>
    /// <param name="data">The bytes of the table; the table keeps them for its version 2 store.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <returns>The table, or <see langword="null"/> when it cannot be used (PS1202).</returns>
    public static AvarTable? Parse(ReadOnlyMemory<byte> data, in TableDiagnostics diagnostics)
    {
        if (data.Length < HeaderLength)
        {
            diagnostics.Fault(0, "The avar table is shorter than its header and is ignored.");
            return null;
        }

        var reader = new FontDataReader(data.Span);
        int major = reader.ReadUInt16();
        reader.ReadUInt16();
        reader.ReadUInt16();
        int axisCount = reader.ReadUInt16();
        if (major is not (1 or 2))
        {
            diagnostics.Fault(0, "The avar table has a major version other than 1 and 2 and is ignored.");
            return null;
        }

        if (axisCount > FvarTable.MaxAxes)
        {
            diagnostics.Fault(6, "The avar table has more than 64 axes and is ignored.");
            return null;
        }

        int[][] maps = new int[axisCount][];
        bool backwards = false;
        for (int axis = 0; axis < axisCount; axis++)
        {
            int pairCount = reader.ReadUInt16();
            if (!reader.CheckCount(pairCount, 4))
            {
                diagnostics.Fault(reader.Position, "The segment maps of the avar table are cut off and the table is ignored.");
                return null;
            }

            int[] map = new int[pairCount * 2];
            for (int i = 0; i < pairCount; i++)
            {
                map[2 * i] = reader.ReadInt16();
                map[(2 * i) + 1] = reader.ReadInt16();
                backwards |= i > 0 && map[2 * i] < map[2 * (i - 1)];
            }

            maps[axis] = map;
        }

        if (backwards)
        {
            diagnostics.Fault(HeaderLength, "A segment map of the avar table does not ascend in its input values; interpolation of such a map is unspecified.");
        }

        ItemVariationStore? store = null;
        DeltaSetIndexMap indexMap = default;
        if (major == 2 && !TryReadVersion2(data, ref reader, out store, out indexMap, diagnostics))
        {
            store = null;
            indexMap = default;
        }

        return new AvarTable(major, maps, store, indexMap);
    }

    /// <summary>Maps one normalized coordinate through the segment map of its axis (version 1 only).</summary>
    /// <param name="axisIndex">The index of the axis.</param>
    /// <param name="value">The normalized coordinate in <c>F2DOT14</c> units.</param>
    /// <returns>The mapped coordinate, limited to -16384 to 16384; <paramref name="value"/> limited the same way for an axis without a map.</returns>
    public int MapSegment(int axisIndex, int value)
    {
        value = Math.Clamp(value, -VariationCoordinates.One, VariationCoordinates.One);
        if ((uint)axisIndex >= (uint)_segmentMaps.Length)
        {
            return value;
        }

        int[] map = _segmentMaps[axisIndex];
        int count = map.Length / 2;
        if (count == 0)
        {
            return value;
        }

        if (count == 1 || value <= map[0])
        {
            return Limit((long)value - map[0] + map[1]);
        }

        int last = 2 * (count - 1);
        if (value >= map[last])
        {
            return Limit((long)value - map[last] + map[last + 1]);
        }

        int upper = 1;
        while (upper < count && value > map[2 * upper])
        {
            upper++;
        }

        int fromHigh = map[2 * upper];
        int toHigh = map[(2 * upper) + 1];
        if (value == fromHigh)
        {
            return Limit(toHigh);
        }

        int fromLow = map[2 * (upper - 1)];
        int toLow = map[(2 * (upper - 1)) + 1];
        if (fromLow == fromHigh)
        {
            return Limit(toLow);
        }

        double interpolated = toLow + (((double)(toHigh - toLow) * (value - fromLow)) / (fromHigh - fromLow));
        return Limit((long)Math.Round(interpolated, MidpointRounding.AwayFromZero));
    }

    /// <summary>Maps the normalized coordinates of an instance in place: the segment maps, then for version 2 the deltas of the store.</summary>
    /// <param name="coordinates">The normalized coordinates in <c>F2DOT14</c> units, one per axis in <c>fvar</c> order. Axes beyond <see cref="AxisCount"/> are left as they are.</param>
    public void Map(Span<int> coordinates)
    {
        int count = Math.Min(coordinates.Length, _segmentMaps.Length);
        for (int axis = 0; axis < count; axis++)
        {
            coordinates[axis] = MapSegment(axis, coordinates[axis]);
        }

        if (_store is null)
        {
            return;
        }

        // The store is evaluated at the result of the segment maps of every axis; its delta sets then move each axis. The region
        // scalars are computed here, so that the update below does not change the point at which later axes are evaluated.
        ItemVariationInstance deltas = _store.CreateInstance(coordinates);
        if (deltas.IsNeutral)
        {
            return;
        }

        for (int axis = 0; axis < count; axis++)
        {
            (int outer, int inner) = _indexMap.Map(axis);
            coordinates[axis] = Limit((long)coordinates[axis] + deltas.GetRoundedDelta(outer, inner));
        }
    }

    private static int Limit(long value)
    {
        return (int)Math.Clamp(value, -VariationCoordinates.One, VariationCoordinates.One);
    }

    private static bool TryReadVersion2(ReadOnlyMemory<byte> data, ref FontDataReader reader, out ItemVariationStore? store, out DeltaSetIndexMap indexMap, in TableDiagnostics diagnostics)
    {
        store = null;
        indexMap = default;
        if (reader.Remaining < 8)
        {
            diagnostics.Fault(reader.Position, "The avar version 2 offsets are cut off; only the segment maps are used.");
            return false;
        }

        uint mapOffset = reader.ReadUInt32();
        uint storeOffset = reader.ReadUInt32();
        if (storeOffset == 0)
        {
            return false;
        }

        store = ItemVariationStore.Parse(data, storeOffset);
        if (store is null)
        {
            diagnostics.Fault(reader.Position - 4, "The item variation store of the avar table lies outside the table or is malformed; only the segment maps are used.");
            return false;
        }

        if (mapOffset != 0 && !DeltaSetIndexMap.TryParse(data, mapOffset, out indexMap))
        {
            diagnostics.Fault(reader.Position - 8, "The axis index map of the avar table lies outside the table or is malformed; only the segment maps are used.");
            return false;
        }

        return true;
    }
}

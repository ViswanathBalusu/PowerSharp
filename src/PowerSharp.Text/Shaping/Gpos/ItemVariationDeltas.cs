// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Text.Fonts.OpenType.Layout;

namespace PowerSharp.Text.Shaping;

/// <summary>
/// The deltas of the item variation store of a face's <c>GDEF</c> table (OpenType 1.9.1, "Item variation store" and "Algorithm for
/// interpolation of instance values") for one instance, which the variation-index tables of GPOS value records and anchors refer to
/// (chapter 12 FR-LYT-143).
/// </summary>
/// <remarks>
/// <para>
/// The instance is given by normalized coordinates in <c>F2DOT14</c> units (-16384 to 16384), one per axis in <c>fvar</c> order; a missing
/// coordinate is 0, the default. The scalar of each region is the product of its axis scalars: an axis whose peak is 0, or whose start,
/// peak and end are inconsistent (start above peak, peak above end, or start below 0 and end above 0 with a non-zero peak) does not take
/// part; otherwise the scalar is 0 outside start to end, 1 at the peak, and linear in between. A delta is the sum of the deltas of its
/// row, each scaled by the scalar of its region, rounded to the nearest integer (halves away from zero).
/// </para>
/// <para>
/// Every read is checked against the table: an outer index without item variation data, an inner index without a row, a region index
/// beyond the region list, a row that does not fit or the index <c>0xFFFF</c>/<c>0xFFFF</c> (no variation) give 0. The region scalars are
/// computed once, on the first delta asked for, and each delta is computed once; the work is therefore bounded by the size of the table.
/// At the default instance every region whose axes all take part has scalar 0, and no row is read.
/// </para>
/// </remarks>
internal sealed class ItemVariationDeltas
{
    private const int NoVariation = 0xFFFF;
    private const int RegionAxisSize = 6;

    private readonly ReadOnlyMemory<byte> _data;
    private readonly long _store;
    private readonly int[] _coordinates;
    private double[]? _scalars;
    private bool _allScalarsZero;
    private Dictionary<int, int>? _cache;

    private ItemVariationDeltas(ReadOnlyMemory<byte> data, long store, int[] coordinates)
    {
        _data = data;
        _store = store;
        _coordinates = coordinates;
    }

    /// <summary>Makes the deltas of the item variation store of a <c>GDEF</c> table (version 1.3) for an instance.</summary>
    /// <param name="gdef">The <c>GDEF</c> table, or <see langword="null"/>.</param>
    /// <param name="coordinates">The normalized coordinates of the instance in <c>F2DOT14</c> units; empty for the default instance.</param>
    /// <returns>The deltas, or <see langword="null"/> when the face has no usable item variation store.</returns>
    public static ItemVariationDeltas? Create(GdefTable? gdef, ReadOnlySpan<int> coordinates)
    {
        if (gdef is null || gdef.ItemVariationStorePosition == LayoutData.None)
        {
            return null;
        }

        return new ItemVariationDeltas(gdef.Data, gdef.ItemVariationStorePosition, coordinates.ToArray());
    }

    /// <summary>Makes the deltas of an item variation store that lies at a position of any table, such as the <c>avar</c> version 2 table.</summary>
    /// <param name="data">The bytes of the table that holds the store.</param>
    /// <param name="store">The position of the store from the start of <paramref name="data"/>.</param>
    /// <param name="coordinates">The normalized coordinates of the instance in <c>F2DOT14</c> units; empty for the default instance.</param>
    /// <returns>The deltas, or <see langword="null"/> when the store header does not fit in the table.</returns>
    public static ItemVariationDeltas? Create(ReadOnlyMemory<byte> data, long store, ReadOnlySpan<int> coordinates)
    {
        if (store < 0 || !LayoutData.Fits(data.Span, store, 8))
        {
            return null;
        }

        return new ItemVariationDeltas(data, store, coordinates.ToArray());
    }

    /// <summary>Gets the delta of a device or variation-index table: 0 for a device table (device tables are ignored) or none.</summary>
    /// <param name="device">The table.</param>
    /// <returns>The delta in font units.</returns>
    public int GetDelta(in DeviceTable device)
    {
        return device.Kind == DeviceTableKind.VariationIndex ? GetDelta(device.OuterIndex, device.InnerIndex) : 0;
    }

    /// <summary>Gets the delta of a delta set.</summary>
    /// <param name="outer">The outer index: the item variation data subtable.</param>
    /// <param name="inner">The inner index: the row of that subtable.</param>
    /// <returns>The delta in font units; 0 for a delta set that does not exist.</returns>
    public int GetDelta(int outer, int inner)
    {
        if (outer == NoVariation && inner == NoVariation)
        {
            return 0;
        }

        double[] scalars = GetScalars();
        if (_allScalarsZero)
        {
            return 0;
        }

        int key = (outer << 16) | inner;
        _cache ??= new();
        if (!_cache.TryGetValue(key, out int delta))
        {
            delta = Compute(scalars, outer, inner);
            _cache.Add(key, delta);
        }

        return delta;
    }

    /// <summary>Computes the scalar of one region for normalized coordinates (OpenType 1.9.1, "Algorithm for interpolation of instance values").</summary>
    /// <param name="data">The table.</param>
    /// <param name="region">The position of the region record.</param>
    /// <param name="axisCount">The number of axes of each region.</param>
    /// <param name="coordinates">The coordinates; a missing one is 0.</param>
    /// <returns>The scalar, from 0 to 1.</returns>
    internal static double RegionScalar(ReadOnlySpan<byte> data, long region, int axisCount, ReadOnlySpan<int> coordinates)
    {
        double scalar = 1;
        for (int axis = 0; axis < axisCount; axis++)
        {
            long record = region + ((long)axis * RegionAxisSize);
            int start = LayoutData.S16(data, record);
            int peak = LayoutData.S16(data, record + 2);
            int end = LayoutData.S16(data, record + 4);
            int coordinate = axis < coordinates.Length ? coordinates[axis] : 0;
            if (start > peak || peak > end || (start < 0 && end > 0 && peak != 0) || peak == 0 || coordinate == peak)
            {
                continue;
            }

            if (coordinate <= start || coordinate >= end)
            {
                return 0;
            }

            scalar *= coordinate < peak
                ? (double)(coordinate - start) / (peak - start)
                : (double)(end - coordinate) / (end - peak);
        }

        return scalar;
    }

    private static int Round(double value)
    {
        double rounded = Math.Round(value, MidpointRounding.AwayFromZero);
        return rounded >= int.MaxValue ? int.MaxValue : rounded <= int.MinValue ? int.MinValue : (int)rounded;
    }

    private double[] GetScalars()
    {
        if (_scalars is not null)
        {
            return _scalars;
        }

        ReadOnlySpan<byte> data = _data.Span;
        long list = LayoutData.Offset32(data, _store, _store + 2);
        int axisCount = LayoutData.U16(data, list);
        int regionCount = LayoutData.U16(data, list + 2);
        long regionSize = (long)axisCount * RegionAxisSize;
        if (list == LayoutData.None || !LayoutData.Fits(data, list, 4) || !LayoutData.Fits(data, list + 4, regionCount * regionSize))
        {
            regionCount = 0;
        }

        // At most 65,535 regions, whose records the check above found inside the table.
        double[] scalars = new double[regionCount];
        bool allZero = true;
        for (int r = 0; r < regionCount; r++)
        {
            scalars[r] = RegionScalar(data, list + 4 + (r * regionSize), axisCount, _coordinates);
            allZero &= scalars[r] == 0;
        }

        _allScalarsZero = allZero;
        _scalars = scalars;
        return scalars;
    }

    private int Compute(double[] scalars, int outer, int inner)
    {
        ReadOnlySpan<byte> data = _data.Span;
        if (outer >= LayoutData.U16(data, _store + 6))
        {
            return 0;
        }

        long item = LayoutData.Offset32(data, _store, _store + 8 + (outer * 4L));
        if (item == LayoutData.None || !LayoutData.Fits(data, item, 6))
        {
            return 0;
        }

        int itemCount = LayoutData.U16(data, item);
        int wordDeltaCount = LayoutData.U16(data, item + 2);
        int regionIndexCount = LayoutData.U16(data, item + 4);
        bool longWords = (wordDeltaCount & 0x8000) != 0;
        int wordCount = wordDeltaCount & 0x7FFF;
        if (inner >= itemCount || wordCount > regionIndexCount)
        {
            return 0;
        }

        int wordSize = longWords ? 4 : 2;
        int smallSize = longWords ? 2 : 1;
        long rowSize = ((long)wordCount * wordSize) + ((long)(regionIndexCount - wordCount) * smallSize);
        long indexes = item + 6;
        long row = indexes + (regionIndexCount * 2L) + (inner * rowSize);
        if (!LayoutData.Fits(data, indexes, regionIndexCount * 2L) || !LayoutData.Fits(data, row, rowSize))
        {
            return 0;
        }

        double sum = 0;
        for (int r = 0; r < regionIndexCount; r++)
        {
            int region = LayoutData.U16(data, indexes + (r * 2L));
            double scalar = region < scalars.Length ? scalars[region] : 0;
            if (scalar == 0)
            {
                continue;
            }

            long position = r < wordCount ? row + ((long)r * wordSize) : row + ((long)wordCount * wordSize) + ((long)(r - wordCount) * smallSize);
            int delta = (r < wordCount, longWords) switch
            {
                (true, true) => unchecked((int)LayoutData.U32(data, position)),
                (true, false) => LayoutData.S16(data, position),
                (false, true) => LayoutData.S16(data, position),
                _ => unchecked((sbyte)data[(int)position]),
            };
            sum += scalar * delta;
        }

        return Round(sum);
    }
}

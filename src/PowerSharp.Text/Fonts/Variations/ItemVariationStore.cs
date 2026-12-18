// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Text.Fonts.OpenType.Layout;

namespace PowerSharp.Text.Fonts.Variations;

/// <summary>
/// The item variation store (OpenType 1.9.1, "OpenType Font Variations Common Table Formats", "Item variation store"; chapter 12
/// FR-LYT-332): the regions of a variable font and the rows of deltas that <c>HVAR</c>, <c>VVAR</c>, <c>MVAR</c>, <c>GDEF</c> and
/// <c>avar</c> version 2 refer to by an outer index (the item variation data subtable) and an inner index (the row in it).
/// </summary>
/// <remarks>
/// <para>
/// The store lies inside the bytes of its table, which it keeps; it checks only that its header fits when it is made, and every later
/// read is checked against the table. An outer index without item variation data (or with a null offset), an inner index without a
/// row, a region index beyond the region list, a row that does not fit, a word count above the region count and the index
/// <c>0xFFFF</c>/<c>0xFFFF</c> (no variation) give the delta 0. A store without a region list has no regions, and every delta is 0.
/// </para>
/// <para>
/// The region scalars of an instance are computed by <see cref="CreateInstance"/>, once; a delta is then the sum of the deltas of its row,
/// each scaled by the scalar of its region, kept as a fraction (the specification asks to round only the final value). The store and the
/// instances are immutable and thread-safe.
/// </para>
/// </remarks>
internal sealed class ItemVariationStore
{
    /// <summary>The outer and inner index that mean "no variation".</summary>
    public const int NoVariation = 0xFFFF;

    private const int RegionAxisSize = 6;
    private const int HeaderLength = 8;

    private readonly ReadOnlyMemory<byte> _data;
    private readonly long _position;
    private readonly long _regionList;
    private readonly int _regionAxisCount;
    private readonly int _regionCount;
    private readonly int _dataCount;

    private ItemVariationStore(ReadOnlyMemory<byte> data, long position, long regionList, int regionAxisCount, int regionCount, int dataCount)
    {
        _data = data;
        _position = position;
        _regionList = regionList;
        _regionAxisCount = regionAxisCount;
        _regionCount = regionCount;
        _dataCount = dataCount;
    }

    /// <summary>Gets the number of regions of the region list; 0 when the list is missing or does not fit.</summary>
    public int RegionCount => _regionCount;

    /// <summary>Gets the number of axes of each region.</summary>
    public int RegionAxisCount => _regionAxisCount;

    /// <summary>Gets the number of item variation data subtables (outer indexes).</summary>
    public int DataCount => _dataCount;

    /// <summary>Reads the header of a store that lies at a position of a table.</summary>
    /// <param name="data">The bytes of the table that holds the store; the store keeps them.</param>
    /// <param name="position">The position of the store from the start of <paramref name="data"/>.</param>
    /// <returns>The store, or <see langword="null"/> when its header does not fit in the table or its format is not 1.</returns>
    public static ItemVariationStore? Parse(ReadOnlyMemory<byte> data, long position)
    {
        ReadOnlySpan<byte> span = data.Span;
        if (position < 0 || !LayoutData.Fits(span, position, HeaderLength) || LayoutData.U16(span, position) != 1)
        {
            return null;
        }

        // The offsets of the item variation data subtables that do not fit are dropped; the outer indexes beyond them give 0.
        int dataCount = LayoutData.U16(span, position + 6);
        long available = (span.Length - (position + HeaderLength)) / 4;
        dataCount = (int)Math.Min(dataCount, Math.Max(available, 0));

        long regionList = LayoutData.Offset32(span, position, position + 2);
        int axisCount = 0;
        int regionCount = 0;
        if (regionList != LayoutData.None && LayoutData.Fits(span, regionList, 4))
        {
            axisCount = LayoutData.U16(span, regionList);
            regionCount = LayoutData.U16(span, regionList + 2);
            if (!LayoutData.Fits(span, regionList + 4, (long)regionCount * axisCount * RegionAxisSize))
            {
                regionCount = 0;
            }
        }

        return new ItemVariationStore(data, position, regionList, axisCount, regionCount, dataCount);
    }

    /// <summary>
    /// Computes the scalar of one axis of a region for one normalized coordinate (OpenType 1.9.1, "Algorithm for interpolation of
    /// instance values"); the same rule serves the regions of this store and the tuples of <c>gvar</c>.
    /// </summary>
    /// <param name="start">The start of the region on the axis, in <c>F2DOT14</c> units.</param>
    /// <param name="peak">The peak.</param>
    /// <param name="end">The end.</param>
    /// <param name="coordinate">The coordinate of the instance.</param>
    /// <returns>
    /// 1 when the axis does not take part: its peak is 0, or start, peak and end are inconsistent (start above peak, peak above end, or
    /// start below 0 and end above 0); otherwise 0 outside start to end, 1 at the peak and linear in between.
    /// </returns>
    public static double AxisScalar(int start, int peak, int end, int coordinate)
    {
        if (start > peak || peak > end || (start < 0 && end > 0 && peak != 0) || peak == 0 || coordinate == peak)
        {
            return 1;
        }

        if (coordinate <= start || coordinate >= end)
        {
            return 0;
        }

        return coordinate < peak
            ? (double)(coordinate - start) / (peak - start)
            : (double)(end - coordinate) / (end - peak);
    }

    /// <summary>Computes the scalars of every region for an instance.</summary>
    /// <param name="coordinates">The normalized coordinates in <c>F2DOT14</c> units, one per axis in <c>fvar</c> order; a missing one is 0.</param>
    /// <returns>The deltas of the store at that instance.</returns>
    public ItemVariationInstance CreateInstance(ReadOnlySpan<int> coordinates)
    {
        ReadOnlySpan<byte> data = _data.Span;
        long regionSize = (long)_regionAxisCount * RegionAxisSize;

        // At most 65,535 regions, whose records Parse found inside the table.
        double[] scalars = new double[_regionCount];
        bool anyApplies = false;
        for (int r = 0; r < scalars.Length; r++)
        {
            long region = _regionList + 4 + (r * regionSize);
            double scalar = 1;
            for (int axis = 0; axis < _regionAxisCount && scalar != 0; axis++)
            {
                long record = region + ((long)axis * RegionAxisSize);
                int coordinate = axis < coordinates.Length ? coordinates[axis] : 0;
                scalar *= AxisScalar(LayoutData.S16(data, record), LayoutData.S16(data, record + 2), LayoutData.S16(data, record + 4), coordinate);
            }

            scalars[r] = scalar;
            anyApplies |= scalar != 0;
        }

        return new ItemVariationInstance(this, anyApplies ? scalars : null);
    }

    /// <summary>
    /// Gets the number of regions that an item variation data subtable refers to (its <c>regionIndexCount</c>): the number of deltas per
    /// value of a <c>CFF2</c> <c>blend</c> whose <c>vsindex</c> selects the subtable (chapter 12 FR-LYT-015).
    /// </summary>
    /// <param name="outer">The outer index of the subtable.</param>
    /// <returns>The count; -1 when the store has no such subtable, its offset is null, or its header or region indexes do not fit in the table.</returns>
    internal int GetRegionIndexCount(int outer)
    {
        if ((uint)outer >= (uint)_dataCount)
        {
            return -1;
        }

        ReadOnlySpan<byte> data = _data.Span;
        long item = LayoutData.Offset32(data, _position, _position + HeaderLength + (outer * 4L));
        if (item == LayoutData.None || !LayoutData.Fits(data, item, 6))
        {
            return -1;
        }

        int regionIndexCount = LayoutData.U16(data, item + 4);
        return LayoutData.Fits(data, item + 6, regionIndexCount * 2L) ? regionIndexCount : -1;
    }

    /// <summary>Gets one of the region indexes of an item variation data subtable.</summary>
    /// <param name="outer">The outer index of the subtable, one for which <see cref="GetRegionIndexCount"/> is not -1.</param>
    /// <param name="index">The position in its region index list, below <see cref="GetRegionIndexCount"/>.</param>
    /// <returns>The index of the region in the region list; it may lie beyond <see cref="RegionCount"/>, which gives the scalar 0.</returns>
    internal int GetRegionIndex(int outer, int index)
    {
        ReadOnlySpan<byte> data = _data.Span;
        long item = LayoutData.Offset32(data, _position, _position + HeaderLength + (outer * 4L));
        return item == LayoutData.None ? RegionCount : LayoutData.U16(data, item + 6 + (index * 2L));
    }

    /// <summary>Computes the delta of one row for given region scalars.</summary>
    /// <param name="outer">The outer index.</param>
    /// <param name="inner">The inner index.</param>
    /// <param name="scalars">The scalars of the regions.</param>
    /// <returns>The unrounded delta; 0 for a row that does not exist.</returns>
    internal double ComputeDelta(int outer, int inner, double[] scalars)
    {
        if ((outer == NoVariation && inner == NoVariation) || (uint)outer >= (uint)_dataCount || inner < 0)
        {
            return 0;
        }

        ReadOnlySpan<byte> data = _data.Span;
        long item = LayoutData.Offset32(data, _position, _position + HeaderLength + (outer * 4L));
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

        return sum;
    }
}

/// <summary>The deltas of an <see cref="ItemVariationStore"/> at one instance: the region scalars, computed once. Immutable and thread-safe.</summary>
internal sealed class ItemVariationInstance
{
    private readonly ItemVariationStore _store;
    private readonly double[]? _scalars;

    internal ItemVariationInstance(ItemVariationStore store, double[]? scalars)
    {
        _store = store;
        _scalars = scalars;
    }

    /// <summary>Gets a value indicating whether no region applies at the instance, so that every delta is 0 (the default instance, for one).</summary>
    public bool IsNeutral => _scalars is null;

    /// <summary>Gets the scalar of one region of the store at the instance (for the <c>CFF2</c> <c>blend</c> operator).</summary>
    /// <param name="region">The index of the region in the region list.</param>
    /// <returns>The scalar from 0 to 1; 0 for a region beyond the list and for every region of a neutral instance.</returns>
    public double GetRegionScalar(int region)
    {
        return _scalars is not null && (uint)region < (uint)_scalars.Length ? _scalars[region] : 0;
    }

    /// <summary>Gets the delta of a delta set as a fraction.</summary>
    /// <param name="outer">The outer index: the item variation data subtable.</param>
    /// <param name="inner">The inner index: the row of that subtable.</param>
    /// <returns>The delta in the units of its item; 0 for a delta set that does not exist.</returns>
    public double GetDelta(int outer, int inner)
    {
        return _scalars is null ? 0 : _store.ComputeDelta(outer, inner, _scalars);
    }

    /// <summary>Gets the delta of a delta set rounded to the nearest integer, halves away from zero.</summary>
    /// <param name="outer">The outer index.</param>
    /// <param name="inner">The inner index.</param>
    /// <returns>The rounded delta, limited to the range of <see cref="int"/>.</returns>
    public int GetRoundedDelta(int outer, int inner)
    {
        return Round(GetDelta(outer, inner));
    }

    /// <summary>Rounds a value to the nearest integer, halves away from zero, limited to the range of <see cref="int"/>.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The integer.</returns>
    internal static int Round(double value)
    {
        double rounded = Math.Round(value, MidpointRounding.AwayFromZero);
        return rounded >= int.MaxValue ? int.MaxValue : rounded <= int.MinValue ? int.MinValue : (int)rounded;
    }
}

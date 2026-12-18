// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Text.Fonts.OpenType.Layout;
using PowerSharp.Text.Fonts.Variations;

namespace PowerSharp.Text.Shaping;

/// <summary>
/// The deltas of the item variation store of a face's <c>GDEF</c> table (OpenType 1.9.1, "Item variation store" and "Algorithm for
/// interpolation of instance values") for one instance, which the variation-index tables of GPOS value records and anchors refer to
/// (chapter 12 FR-LYT-143).
/// </summary>
/// <remarks>
/// <para>
/// The store itself is read by <see cref="ItemVariationStore"/>, which this type shares with <c>HVAR</c>, <c>VVAR</c>, <c>MVAR</c> and
/// <c>avar</c>. The instance is given by normalized coordinates in <c>F2DOT14</c> units (-16384 to 16384), one per axis in <c>fvar</c>
/// order; a missing coordinate is 0, the default. A delta is the sum of the deltas of its row, each scaled by the scalar of its region,
/// rounded to the nearest integer (halves away from zero), since GPOS adjusts positions in whole font units.
/// </para>
/// <para>
/// Every read is checked against the table: a delta set that does not exist or the index <c>0xFFFF</c>/<c>0xFFFF</c> (no variation)
/// gives 0. The region scalars are computed once, on the first delta asked for, and each delta is computed once; the work is therefore
/// bounded by the size of the table. At the default instance no region applies and no row is read. An instance belongs to one shaping
/// pass and is not thread-safe.
/// </para>
/// </remarks>
internal sealed class ItemVariationDeltas
{
    private readonly ItemVariationStore _store;
    private readonly int[] _coordinates;
    private ItemVariationInstance? _instance;
    private Dictionary<int, int>? _cache;

    private ItemVariationDeltas(ItemVariationStore store, int[] coordinates)
    {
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

        var store = ItemVariationStore.Parse(gdef.Data, gdef.ItemVariationStorePosition);
        return store is null ? null : new ItemVariationDeltas(store, coordinates.ToArray());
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
        if (outer == ItemVariationStore.NoVariation && inner == ItemVariationStore.NoVariation)
        {
            return 0;
        }

        _instance ??= _store.CreateInstance(_coordinates);
        if (_instance.IsNeutral)
        {
            return 0;
        }

        int key = (outer << 16) | inner;
        _cache ??= new();
        if (!_cache.TryGetValue(key, out int delta))
        {
            delta = _instance.GetRoundedDelta(outer, inner);
            _cache.Add(key, delta);
        }

        return delta;
    }
}

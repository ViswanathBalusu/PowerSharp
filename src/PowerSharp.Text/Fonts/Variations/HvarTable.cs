// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Fonts.Variations;

/// <summary>
/// The metrics variations tables <c>HVAR</c> and <c>VVAR</c> (OpenType 1.9.1, "HVAR" and "VVAR"; chapter 12 section 4.13, FR-LYT-332): an
/// item variation store with the deltas of the advance widths and side bearings of <c>hmtx</c>, or of the advance heights, side bearings
/// and vertical origins of <c>vmtx</c> and <c>VORG</c>.
/// </summary>
/// <remarks>
/// <para>
/// The header holds the offset of the store and of up to three (<c>HVAR</c>: advance, left and right side bearing) or four (<c>VVAR</c>:
/// advance, top and bottom side bearing, vertical origin) delta-set index maps. Without an advance map the delta set of a glyph's advance
/// is outer index 0 and the glyph ID as the inner index; the side bearings and the origin vary only through their maps.
/// </para>
/// <para>
/// A table that is cut off, has another major version than 1, has no usable store, or has an advance map that does not fit is ignored
/// (<see langword="null"/>, PS1202); the face then falls back to the phantom points of <c>gvar</c>. A side bearing or origin map that does
/// not fit is ignored with PS1202. The table is immutable and thread-safe.
/// </para>
/// </remarks>
internal sealed class HvarTable
{
    /// <summary>The tag <c>HVAR</c>.</summary>
    public const uint HvarTag = 0x48564152;

    /// <summary>The tag <c>VVAR</c>.</summary>
    public const uint VvarTag = 0x56564152;

    private readonly DeltaSetIndexMap _advanceMap;
    private readonly DeltaSetIndexMap _startMap;
    private readonly DeltaSetIndexMap _endMap;
    private readonly DeltaSetIndexMap _originMap;

    private HvarTable(bool vertical, ItemVariationStore store, DeltaSetIndexMap advanceMap, DeltaSetIndexMap startMap, DeltaSetIndexMap endMap, DeltaSetIndexMap originMap)
    {
        IsVertical = vertical;
        Store = store;
        _advanceMap = advanceMap;
        _startMap = startMap;
        _endMap = endMap;
        _originMap = originMap;
    }

    /// <summary>Gets a value indicating whether the table is <c>VVAR</c>.</summary>
    public bool IsVertical { get; }

    /// <summary>Gets the item variation store.</summary>
    public ItemVariationStore Store { get; }

    /// <summary>Gets a value indicating whether the left (<c>HVAR</c>) or top (<c>VVAR</c>) side bearings vary through a map.</summary>
    public bool HasStartBearings => _startMap.IsPresent;

    /// <summary>Gets a value indicating whether the right (<c>HVAR</c>) or bottom (<c>VVAR</c>) side bearings vary through a map.</summary>
    public bool HasEndBearings => _endMap.IsPresent;

    /// <summary>Gets a value indicating whether the vertical origins vary through a map (<c>VVAR</c> only).</summary>
    public bool HasOrigins => _originMap.IsPresent;

    /// <summary>Reads the <c>HVAR</c> or <c>VVAR</c> table of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <param name="vertical"><see langword="true"/> for <c>VVAR</c>.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none or it is unusable (PS1202).</returns>
    public static HvarTable? Load(SfntDirectory directory, DiagnosticsReporter reporter, bool vertical)
    {
        return TableDiagnostics.TryOpen(directory, vertical ? VvarTag : HvarTag, reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics)
            ? Parse(data, diagnostics, vertical)
            : null;
    }

    /// <summary>Parses the table.</summary>
    /// <param name="data">The bytes of the table; the table keeps them.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <param name="vertical"><see langword="true"/> for <c>VVAR</c>, whose header has the vertical origin map too.</param>
    /// <returns>The table, or <see langword="null"/> when it cannot be used (PS1202).</returns>
    public static HvarTable? Parse(ReadOnlyMemory<byte> data, in TableDiagnostics diagnostics, bool vertical)
    {
        string name = vertical ? "VVAR" : "HVAR";
        int headerLength = vertical ? 24 : 20;
        if (data.Length < headerLength)
        {
            diagnostics.Fault(0, "The " + name + " table is shorter than its header and is ignored.");
            return null;
        }

        var reader = new FontDataReader(data.Span);
        int major = reader.ReadUInt16();
        reader.ReadUInt16();
        uint storeOffset = reader.ReadUInt32();
        uint advanceOffset = reader.ReadUInt32();
        uint startOffset = reader.ReadUInt32();
        uint endOffset = reader.ReadUInt32();
        uint originOffset = vertical ? reader.ReadUInt32() : 0;
        if (major != 1)
        {
            diagnostics.Fault(0, "The " + name + " table has a major version other than 1 and is ignored.");
            return null;
        }

        ItemVariationStore? store = storeOffset == 0 ? null : ItemVariationStore.Parse(data, storeOffset);
        if (store is null)
        {
            diagnostics.Fault(4, "The item variation store of the " + name + " table is missing, lies outside the table or is malformed; the table is ignored.");
            return null;
        }

        DeltaSetIndexMap advanceMap = default;
        if (advanceOffset != 0 && !DeltaSetIndexMap.TryParse(data, advanceOffset, out advanceMap))
        {
            diagnostics.Fault(8, "The advance map of the " + name + " table lies outside the table or is malformed; the table is ignored.");
            return null;
        }

        DeltaSetIndexMap startMap = ReadOptionalMap(data, startOffset, 12, name, "side bearing", diagnostics);
        DeltaSetIndexMap endMap = ReadOptionalMap(data, endOffset, 16, name, "side bearing", diagnostics);
        DeltaSetIndexMap originMap = ReadOptionalMap(data, originOffset, 20, name, "vertical origin", diagnostics);
        return new HvarTable(vertical, store, advanceMap, startMap, endMap, originMap);
    }

    /// <summary>Gets the delta of the advance of a glyph.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <param name="instance">The deltas of <see cref="Store"/> at the instance.</param>
    /// <returns>The unrounded delta in font units.</returns>
    public double GetAdvanceDelta(int glyphId, ItemVariationInstance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        (int outer, int inner) = _advanceMap.Map(glyphId);
        return instance.GetDelta(outer, inner);
    }

    /// <summary>Gets the delta of the left (<c>HVAR</c>) or top (<c>VVAR</c>) side bearing of a glyph.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <param name="instance">The deltas of <see cref="Store"/> at the instance.</param>
    /// <param name="delta">The unrounded delta in font units; 0 without a map.</param>
    /// <returns><see langword="true"/> when the table has a map for these side bearings.</returns>
    public bool TryGetStartBearingDelta(int glyphId, ItemVariationInstance instance, out double delta)
    {
        return TryGetMapped(_startMap, glyphId, instance, out delta);
    }

    /// <summary>Gets the delta of the right (<c>HVAR</c>) or bottom (<c>VVAR</c>) side bearing of a glyph.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <param name="instance">The deltas of <see cref="Store"/> at the instance.</param>
    /// <param name="delta">The unrounded delta in font units; 0 without a map.</param>
    /// <returns><see langword="true"/> when the table has a map for these side bearings.</returns>
    public bool TryGetEndBearingDelta(int glyphId, ItemVariationInstance instance, out double delta)
    {
        return TryGetMapped(_endMap, glyphId, instance, out delta);
    }

    /// <summary>Gets the delta of the y coordinate of the vertical origin of a glyph (<c>VVAR</c>).</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <param name="instance">The deltas of <see cref="Store"/> at the instance.</param>
    /// <param name="delta">The unrounded delta in font units; 0 without a map.</param>
    /// <returns><see langword="true"/> when the table has a vertical origin map.</returns>
    public bool TryGetOriginDelta(int glyphId, ItemVariationInstance instance, out double delta)
    {
        return TryGetMapped(_originMap, glyphId, instance, out delta);
    }

    private static bool TryGetMapped(in DeltaSetIndexMap map, int glyphId, ItemVariationInstance instance, out double delta)
    {
        ArgumentNullException.ThrowIfNull(instance);
        delta = 0;
        if (!map.IsPresent)
        {
            return false;
        }

        (int outer, int inner) = map.Map(glyphId);
        delta = instance.GetDelta(outer, inner);
        return true;
    }

    private static DeltaSetIndexMap ReadOptionalMap(ReadOnlyMemory<byte> data, uint offset, int field, string table, string what, in TableDiagnostics diagnostics)
    {
        if (offset == 0)
        {
            return default;
        }

        if (!DeltaSetIndexMap.TryParse(data, offset, out DeltaSetIndexMap map))
        {
            diagnostics.Fault(field, "A " + what + " map of the " + table + " table lies outside the table or is malformed; those values do not vary.");
            return default;
        }

        return map;
    }
}

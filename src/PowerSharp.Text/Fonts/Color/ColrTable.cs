// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;
using PowerSharp.Text.Fonts.Variations;

namespace PowerSharp.Text.Fonts.Color;

/// <summary>A <c>COLR</c> table with what its glyphs need: the palette, the variation data and the number of glyphs of the face.</summary>
internal sealed class ColrTable
{
    /// <summary>The tag <c>COLR</c>.</summary>
    public const uint Tag = 0x434F4C52;

    private ColrTable(ReadOnlyMemory<byte> data, CpalTable palette, int glyphCount, TableDiagnostics diagnostics, ItemVariationStore? variations, DeltaSetIndexMap map)
    {
        Data = data;
        Palette = palette;
        GlyphCount = glyphCount;
        Diagnostics = diagnostics;
        Variations = variations;
        VariationMap = map;
    }

    /// <summary>Gets the bytes of the table.</summary>
    public ReadOnlyMemory<byte> Data { get; }

    /// <summary>Gets the palette.</summary>
    public CpalTable Palette { get; }

    /// <summary>Gets the number of glyphs of the face.</summary>
    public int GlyphCount { get; }

    /// <summary>Gets where the faults of the table are reported.</summary>
    public TableDiagnostics Diagnostics { get; }

    /// <summary>Gets the deltas of the variable paints.</summary>
    public ItemVariationStore? Variations { get; }

    /// <summary>Gets the map from the variation indexes of the paints to the deltas; it may be missing.</summary>
    public DeltaSetIndexMap VariationMap { get; }

    /// <summary>Reads the header.</summary>
    /// <param name="directory">The tables of the face.</param>
    /// <param name="reporter">Receives the faults.</param>
    /// <param name="glyphCount">The number of glyphs of the face.</param>
    /// <returns>The table, or <see langword="null"/> when the face has no usable <c>COLR</c> and <c>CPAL</c> tables.</returns>
    public static ColrTable? Load(SfntDirectory directory, DiagnosticsReporter reporter, int glyphCount)
    {
        if (!TableDiagnostics.TryOpen(directory, Tag, reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics))
        {
            return null;
        }

        if (!TableDiagnostics.TryOpen(directory, CpalTable.Tag, reporter, out ReadOnlyMemory<byte> colors, out TableDiagnostics paletteDiagnostics))
        {
            diagnostics.Fault(0, "The font has a COLR table without a CPAL table; its color glyphs are not used.");
            return null;
        }

        if (CpalTable.Parse(colors.Span, paletteDiagnostics) is not { } palette)
        {
            return null;
        }

        var reader = new FontDataReader(data.Span);
        int version = reader.ReadUInt16();
        _ = reader.Skip(version >= 1 ? 24 : 12);
        uint mapOffset = version >= 1 ? reader.ReadUInt32() : 0;
        uint storeOffset = version >= 1 ? reader.ReadUInt32() : 0;
        if (reader.IsFaulted)
        {
            diagnostics.Fault(0, "The COLR table is shorter than its header and is ignored.");
            return null;
        }

        DeltaSetIndexMap map = default;
        ItemVariationStore? store = storeOffset == 0 ? null : ItemVariationStore.Parse(data, storeOffset);
        if (mapOffset != 0 && !DeltaSetIndexMap.TryParse(data, mapOffset, out map))
        {
            store = null;
        }

        if (storeOffset != 0 && store is null)
        {
            diagnostics.Fault(storeOffset, "The variation data of the COLR table is damaged; its color glyphs do not vary.");
        }

        return new ColrTable(data, palette, glyphCount, diagnostics, store, map);
    }
}

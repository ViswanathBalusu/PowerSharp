// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Fonts.OpenType.Tables;

/// <summary>
/// The vertical metrics <c>vmtx</c> (OpenType 1.9.1, "vmtx"; chapter 12 section 4.1, FR-LYT-016). It has the layout of <c>hmtx</c>
/// with the advance height and the top side bearing, so <see cref="HmtxTable"/> reads it (<see cref="HmtxTable.IsVertical"/>); this
/// class is the entry point for the vertical metrics and adds nothing to the parsing. <see cref="VerticalMetrics"/> combines it
/// with <c>vhea</c> and <c>VORG</c> and supplies the fallback of FR-LYT-016.
/// </summary>
internal static class VmtxTable
{
    /// <summary>The tag <c>vmtx</c>.</summary>
    public const uint Tag = HmtxTable.VerticalTag;

    /// <summary>Reads the <c>vmtx</c> table of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <param name="vhea">The vertical header; without it the table is not read.</param>
    /// <param name="glyphCount">The glyph count of <c>maxp</c>.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none or it is unusable (PS1202).</returns>
    public static HmtxTable? Load(SfntDirectory directory, DiagnosticsReporter reporter, HheaTable? vhea, int glyphCount)
    {
        return HmtxTable.LoadVertical(directory, reporter, vhea, glyphCount);
    }

    /// <summary>Parses a <c>vmtx</c> table.</summary>
    /// <param name="data">The bytes of the table; the table keeps them.</param>
    /// <param name="numberOfMetrics"><c>numOfLongVerMetrics</c> of <c>vhea</c>.</param>
    /// <param name="glyphCount">The glyph count of <c>maxp</c>.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <returns>The table, or <see langword="null"/> when no complete metric record is available (PS1202).</returns>
    public static HmtxTable? Parse(ReadOnlyMemory<byte> data, int numberOfMetrics, int glyphCount, in TableDiagnostics diagnostics)
    {
        return HmtxTable.Parse(data, numberOfMetrics, glyphCount, diagnostics, vertical: true);
    }
}

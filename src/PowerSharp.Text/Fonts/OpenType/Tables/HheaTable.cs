// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Fonts.OpenType.Tables;

/// <summary>
/// The horizontal header <c>hhea</c> or the vertical header <c>vhea</c> (OpenType 1.9.1, "hhea" and "vhea"; chapter 12 section 4.1,
/// FR-LYT-005). Both tables have the same 36-byte layout; for <c>vhea</c> the "ascender" and "descender" are the half-heights
/// of the vertical line box (<c>ascent</c>, <c>descent</c> of the specification), the "advance" is the advance height and the
/// "bearings" are the top and bottom side bearings.
/// </summary>
/// <remarks>
/// A table shorter than 36 bytes is ignored (PS1202; the result is <see langword="null"/>), so that layout falls back to the
/// <c>OS/2</c> metrics. <see cref="NumberOfMetrics"/> is read as it is; <see cref="HmtxTable.Parse"/> repairs a count that does not
/// fit. The table is immutable and thread-safe.
/// </remarks>
internal sealed class HheaTable
{
    /// <summary>The length of the table in bytes.</summary>
    public const int Length = 36;

    /// <summary>The tag <c>vhea</c> of the vertical header.</summary>
    public const uint VerticalTag = 0x76686561;

    private HheaTable()
    {
    }

    /// <summary>Gets a value indicating whether this is the vertical header <c>vhea</c>.</summary>
    public bool IsVertical { get; private init; }

    /// <summary>Gets the table version as read: <c>0x00010000</c> for <c>hhea</c>, <c>0x00010000</c> or <c>0x00011000</c> for <c>vhea</c>.</summary>
    public uint Version { get; private init; }

    /// <summary>Gets the typographic ascender in font units (for <c>vhea</c>, the distance from the vertical center to the line start).</summary>
    public short Ascender { get; private init; }

    /// <summary>Gets the typographic descender in font units; negative below the baseline.</summary>
    public short Descender { get; private init; }

    /// <summary>Gets the typographic line gap in font units.</summary>
    public short LineGap { get; private init; }

    /// <summary>Gets the largest advance (width, or height for <c>vhea</c>) of the font.</summary>
    public ushort AdvanceMax { get; private init; }

    /// <summary>Gets the smallest left (or top) side bearing.</summary>
    public short MinLeadingBearing { get; private init; }

    /// <summary>Gets the smallest right (or bottom) side bearing.</summary>
    public short MinTrailingBearing { get; private init; }

    /// <summary>Gets the largest extent (<c>xMaxExtent</c> or <c>yMaxExtent</c>).</summary>
    public short MaxExtent { get; private init; }

    /// <summary>Gets <c>caretSlopeRise</c>.</summary>
    public short CaretSlopeRise { get; private init; }

    /// <summary>Gets <c>caretSlopeRun</c>.</summary>
    public short CaretSlopeRun { get; private init; }

    /// <summary>Gets <c>caretOffset</c>.</summary>
    public short CaretOffset { get; private init; }

    /// <summary>Gets <c>metricDataFormat</c>; 0 in every published version.</summary>
    public short MetricDataFormat { get; private init; }

    /// <summary>Gets <c>numberOfHMetrics</c> (or <c>numOfLongVerMetrics</c>): the number of full metric records in <c>hmtx</c> (or <c>vmtx</c>).</summary>
    public int NumberOfMetrics { get; private init; }

    /// <summary>Reads the <c>hhea</c> table of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none or the table is unusable (PS1202).</returns>
    public static HheaTable? Load(SfntDirectory directory, DiagnosticsReporter reporter)
    {
        return TableDiagnostics.TryOpen(directory, SfntTag.Hhea, reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics)
            ? Parse(data.Span, diagnostics)
            : null;
    }

    /// <summary>Reads the <c>vhea</c> table of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none or the table is unusable (PS1202).</returns>
    public static HheaTable? LoadVertical(SfntDirectory directory, DiagnosticsReporter reporter)
    {
        return TableDiagnostics.TryOpen(directory, VerticalTag, reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics)
            ? ParseVertical(data.Span, diagnostics)
            : null;
    }

    /// <summary>Parses an <c>hhea</c> table.</summary>
    /// <param name="data">The bytes of the table.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <returns>The table, or <see langword="null"/> when it is shorter than <see cref="Length"/> (PS1202).</returns>
    public static HheaTable? Parse(ReadOnlySpan<byte> data, in TableDiagnostics diagnostics)
    {
        return ParseCore(data, diagnostics, vertical: false);
    }

    /// <summary>Parses a <c>vhea</c> table.</summary>
    /// <param name="data">The bytes of the table.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <returns>The table, or <see langword="null"/> when it is shorter than <see cref="Length"/> (PS1202).</returns>
    public static HheaTable? ParseVertical(ReadOnlySpan<byte> data, in TableDiagnostics diagnostics)
    {
        return ParseCore(data, diagnostics, vertical: true);
    }

    private static HheaTable? ParseCore(ReadOnlySpan<byte> data, in TableDiagnostics diagnostics, bool vertical)
    {
        if (data.Length < Length)
        {
            diagnostics.Fault(0, vertical ? "The vhea table is shorter than 36 bytes and is ignored." : "The hhea table is shorter than 36 bytes and is ignored.");
            return null;
        }

        var reader = new FontDataReader(data);
        uint version = reader.ReadUInt32();
        short ascender = reader.ReadInt16();
        short descender = reader.ReadInt16();
        short lineGap = reader.ReadInt16();
        ushort advanceMax = reader.ReadUInt16();
        short minLeading = reader.ReadInt16();
        short minTrailing = reader.ReadInt16();
        short maxExtent = reader.ReadInt16();
        short caretRise = reader.ReadInt16();
        short caretRun = reader.ReadInt16();
        short caretOffset = reader.ReadInt16();
        reader.Skip(8);
        short format = reader.ReadInt16();
        ushort count = reader.ReadUInt16();

        return new HheaTable
        {
            IsVertical = vertical,
            Version = version,
            Ascender = ascender,
            Descender = descender,
            LineGap = lineGap,
            AdvanceMax = advanceMax,
            MinLeadingBearing = minLeading,
            MinTrailingBearing = minTrailing,
            MaxExtent = maxExtent,
            CaretSlopeRise = caretRise,
            CaretSlopeRun = caretRun,
            CaretOffset = caretOffset,
            MetricDataFormat = format,
            NumberOfMetrics = count,
        };
    }
}

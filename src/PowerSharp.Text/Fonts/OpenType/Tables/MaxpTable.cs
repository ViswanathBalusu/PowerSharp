// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Fonts.OpenType.Tables;

/// <summary>
/// The maximum profile <c>maxp</c> (OpenType 1.9.1, "maxp"; chapter 12 section 4.1, FR-LYT-006): the glyph count, which bounds every
/// glyph ID, and for version 1.0 the limits of TrueType outlines and instructions.
/// </summary>
/// <remarks>
/// <para>
/// Versions 0.5 (<c>0x00005000</c>, 6 bytes, CFF and CFF2 outlines) and 1.0 (<c>0x00010000</c>, 32 bytes) are read. A version 1.0
/// table that is shorter than 32 bytes but holds the glyph count, and a table with another version, are read as far as they go with
/// PS1202; the fields that are missing are 0. A table shorter than 6 bytes or with 0 glyphs makes the face unusable (PS1201,
/// chapter 12 section 6.1.1). The table is immutable and thread-safe.
/// </para>
/// </remarks>
internal sealed class MaxpTable
{
    /// <summary>The version of a table for CFF outlines, <c>0x00005000</c>.</summary>
    public const uint Version05 = 0x00005000;

    /// <summary>The version of a table for TrueType outlines, <c>0x00010000</c>.</summary>
    public const uint Version10 = 0x00010000;

    /// <summary>The length of a version 0.5 table.</summary>
    public const int Length05 = 6;

    /// <summary>The length of a version 1.0 table.</summary>
    public const int Length10 = 32;

    private MaxpTable()
    {
    }

    /// <summary>Gets the version as read.</summary>
    public uint Version { get; private init; }

    /// <summary>Gets the number of glyphs; glyph IDs are 0 to <c>GlyphCount - 1</c>. At least 1.</summary>
    public int GlyphCount { get; private init; }

    /// <summary>Gets a value indicating whether the TrueType fields (<see cref="MaxPoints"/> and the following) were read.</summary>
    public bool HasTrueTypeLimits { get; private init; }

    /// <summary>Gets the most points of a simple glyph.</summary>
    public ushort MaxPoints { get; private init; }

    /// <summary>Gets the most contours of a simple glyph.</summary>
    public ushort MaxContours { get; private init; }

    /// <summary>Gets the most points of a composite glyph.</summary>
    public ushort MaxCompositePoints { get; private init; }

    /// <summary>Gets the most contours of a composite glyph.</summary>
    public ushort MaxCompositeContours { get; private init; }

    /// <summary>Gets <c>maxZones</c>.</summary>
    public ushort MaxZones { get; private init; }

    /// <summary>Gets <c>maxTwilightPoints</c>.</summary>
    public ushort MaxTwilightPoints { get; private init; }

    /// <summary>Gets <c>maxStorage</c>.</summary>
    public ushort MaxStorage { get; private init; }

    /// <summary>Gets <c>maxFunctionDefs</c>.</summary>
    public ushort MaxFunctionDefs { get; private init; }

    /// <summary>Gets <c>maxInstructionDefs</c>.</summary>
    public ushort MaxInstructionDefs { get; private init; }

    /// <summary>Gets <c>maxStackElements</c>.</summary>
    public ushort MaxStackElements { get; private init; }

    /// <summary>Gets <c>maxSizeOfInstructions</c>.</summary>
    public ushort MaxSizeOfInstructions { get; private init; }

    /// <summary>Gets the most components of a composite glyph at the top level.</summary>
    public ushort MaxComponentElements { get; private init; }

    /// <summary>Gets the most levels of composite recursion that the font claims.</summary>
    public ushort MaxComponentDepth { get; private init; }

    /// <summary>Reads the <c>maxp</c> table of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none.</returns>
    /// <exception cref="CorruptDocumentException">The table is unusable (PS1201, reported first).</exception>
    public static MaxpTable? Load(SfntDirectory directory, DiagnosticsReporter reporter)
    {
        return TableDiagnostics.TryOpen(directory, SfntTag.Maxp, reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics)
            ? Parse(data.Span, diagnostics)
            : null;
    }

    /// <summary>Parses the table.</summary>
    /// <param name="data">The bytes of the table.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <returns>The table.</returns>
    /// <exception cref="CorruptDocumentException">The table is shorter than 6 bytes or has 0 glyphs (PS1201, reported first).</exception>
    public static MaxpTable Parse(ReadOnlySpan<byte> data, in TableDiagnostics diagnostics)
    {
        if (data.Length < Length05)
        {
            diagnostics.ThrowUnusable(0, "The maxp table is shorter than 6 bytes.");
        }

        var reader = new FontDataReader(data);
        uint version = reader.ReadUInt32();
        int glyphCount = reader.ReadUInt16();
        if (glyphCount == 0)
        {
            diagnostics.ThrowUnusable(4, "The font has no glyphs.");
        }

        if (version != Version05 && version != Version10)
        {
            diagnostics.Fault(0, "The maxp version is neither 0.5 nor 1.0; the glyph count is used.");
        }

        if (version == Version05 || (version != Version10 && data.Length < Length10))
        {
            return new MaxpTable { Version = version, GlyphCount = glyphCount };
        }

        if (data.Length < Length10)
        {
            diagnostics.Fault(data.Length, "The maxp table of version 1.0 is shorter than 32 bytes; the limits that are missing are 0.");
        }

        ushort[] limits = new ushort[13];
        for (int i = 0; i < limits.Length && reader.Remaining >= 2; i++)
        {
            limits[i] = reader.ReadUInt16();
        }

        return new MaxpTable
        {
            Version = version,
            GlyphCount = glyphCount,
            HasTrueTypeLimits = data.Length >= Length10,
            MaxPoints = limits[0],
            MaxContours = limits[1],
            MaxCompositePoints = limits[2],
            MaxCompositeContours = limits[3],
            MaxZones = limits[4],
            MaxTwilightPoints = limits[5],
            MaxStorage = limits[6],
            MaxFunctionDefs = limits[7],
            MaxInstructionDefs = limits[8],
            MaxStackElements = limits[9],
            MaxSizeOfInstructions = limits[10],
            MaxComponentElements = limits[11],
            MaxComponentDepth = limits[12],
        };
    }
}

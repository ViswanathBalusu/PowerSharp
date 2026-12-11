// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Fonts.OpenType.Tables;

/// <summary>
/// The vertical header <c>vhea</c> (OpenType 1.9.1, "vhea"; chapter 12 section 4.1, FR-LYT-016). It has the layout of <c>hhea</c>, so
/// <see cref="HheaTable"/> reads it (<see cref="HheaTable.IsVertical"/>); this class is the entry point for the vertical metrics
/// and adds nothing to the parsing.
/// </summary>
internal static class VheaTable
{
    /// <summary>The tag <c>vhea</c>.</summary>
    public const uint Tag = HheaTable.VerticalTag;

    /// <summary>Reads the <c>vhea</c> table of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none or it is unusable (PS1202).</returns>
    public static HheaTable? Load(SfntDirectory directory, DiagnosticsReporter reporter)
    {
        return HheaTable.LoadVertical(directory, reporter);
    }

    /// <summary>Parses a <c>vhea</c> table.</summary>
    /// <param name="data">The bytes of the table.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <returns>The table, or <see langword="null"/> when it is shorter than <see cref="HheaTable.Length"/> (PS1202).</returns>
    public static HheaTable? Parse(ReadOnlySpan<byte> data, in TableDiagnostics diagnostics)
    {
        return HheaTable.ParseVertical(data, diagnostics);
    }
}

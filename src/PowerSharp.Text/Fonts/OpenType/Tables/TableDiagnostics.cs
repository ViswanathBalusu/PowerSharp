// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Fonts.OpenType.Tables;

/// <summary>
/// Where the diagnostics of one table go (chapter 12 section 8.1): the reporter, the name of the font file, the face and tag for the
/// structure text of PS1202, and the offset of the table in the file, so that a fault is located by its file offset. Every table
/// parser of this namespace receives one; a parser reports a repaired fault with <see cref="Fault"/> and an unusable table with
/// <see cref="ThrowUnusable"/>.
/// </summary>
internal readonly struct TableDiagnostics
{
    private readonly DiagnosticsReporter _reporter;
    private readonly string? _partName;
    private readonly string _structure;
    private readonly long _tableOffset;

    /// <summary>Initializes the diagnostics of a table.</summary>
    /// <param name="reporter">The reporter.</param>
    /// <param name="partName">The name of the font file, or <see langword="null"/>.</param>
    /// <param name="faceIndex">The index of the face in its collection; 0 for a single font.</param>
    /// <param name="tag">The tag of the table, see <see cref="SfntTag"/>.</param>
    /// <param name="tableOffset">The offset of the table from the start of the file; faults add their offset inside the table to it.</param>
    public TableDiagnostics(DiagnosticsReporter reporter, string? partName, int faceIndex, uint tag, long tableOffset)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        _reporter = reporter;
        _partName = partName;
        _structure = "face " + faceIndex.ToString(CultureInfo.InvariantCulture) + "/" + SfntTag.ToText(tag).TrimEnd();
        _tableOffset = tableOffset;
    }

    /// <summary>
    /// Finds a table of a face and makes its diagnostics. The table data is read here, on first use, and shared with the faces that
    /// list the same range.
    /// </summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="tag">The tag of the table.</param>
    /// <param name="reporter">The reporter.</param>
    /// <param name="data">The table data, empty when the face has no such table.</param>
    /// <param name="diagnostics">The diagnostics of the table.</param>
    /// <returns><see langword="true"/> when the face lists the table.</returns>
    public static bool TryOpen(SfntDirectory directory, uint tag, DiagnosticsReporter reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(reporter);
        if (!directory.TryGetRecord(tag, out SfntTableRecord record) || !directory.TryGetTable(tag, out data))
        {
            data = default;
            diagnostics = default;
            return false;
        }

        diagnostics = new TableDiagnostics(reporter, directory.Source.Name, directory.FaceIndex, tag, record.Offset);
        return true;
    }

    /// <summary>Reports PS1202: a fault of the table was repaired, or a part of the table is ignored.</summary>
    /// <param name="offsetInTable">The offset in the table where the fault is.</param>
    /// <param name="fault">The fault and what was done, in one sentence without font text.</param>
    public void Fault(long offsetInTable, string fault)
    {
        FontFaults.ReportFault(_reporter, _partName, _tableOffset + offsetInTable, _structure, fault);
    }

    /// <summary>Reports PS1201 and throws <see cref="CorruptDocumentException"/>: the table is so damaged that the face cannot be used (chapter 12 section 6.1.1).</summary>
    /// <param name="offsetInTable">The offset in the table where the problem is.</param>
    /// <param name="reason">What is wrong, in one sentence without font text.</param>
    [DoesNotReturn]
    public void ThrowUnusable(long offsetInTable, string reason)
    {
        FontFaults.ThrowUnusable(_reporter, _partName, _tableOffset + offsetInTable, _structure + ": " + reason);
    }
}

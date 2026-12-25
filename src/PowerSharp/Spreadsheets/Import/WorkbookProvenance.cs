// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats;
using PowerSharp.Shapes;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>What imported tables and charts remember of the workbook that they came from (spec 31 FR-IMP-007, SR-IMP-116).</summary>
internal static class WorkbookProvenance
{
    // Which workbook a chart was given. What is embedded later does not tell it for sure, because it can be edited in the presentation.
    private const string EmbeddedWorkbookName = ProvenanceTags.NamePrefix + "EmbeddedWorkbook";
    private const string WholeWorkbook = "full";

    /// <summary>Writes the tags of a table or chart: the hash of the workbook, the range or chart, and the version of the importer. Neither a path nor a file name is written.</summary>
    /// <param name="shape">The table or chart.</param>
    /// <param name="workbook">The workbook.</param>
    /// <param name="range">The range of a table.</param>
    /// <param name="chart">The sheet and name of a chart.</param>
    /// <param name="embedded">Which workbook a chart was given, or <see langword="null"/> for a table.</param>
    internal static void Write(Shape shape, Workbook workbook, string? range, string? chart, EmbeddedWorkbookPolicy? embedded = null)
    {
        _ = ProvenanceTags.Write(shape.CustomData, new ImportProvenance(KindOf(workbook), workbook.SourceHash, WorkbookImporter.GetVersion(), range: range, chart: chart), true);
        if (embedded is { } policy)
        {
            shape.CustomData.Tags[EmbeddedWorkbookName] = policy switch
            {
                EmbeddedWorkbookPolicy.Full => WholeWorkbook,
                EmbeddedWorkbookPolicy.ReferencedRangesOnly => "referencedRanges",
                _ => "none",
            };
        }
    }

    /// <summary>Tells whether a chart was given the whole workbook.</summary>
    internal static bool HadWholeWorkbook(Shape shape)
    {
        return shape.ExistingCustomData is { } data && data.Tags.TryGetValue(EmbeddedWorkbookName, out string? text) && text == WholeWorkbook;
    }

    /// <summary>Gets the kind of source that a workbook is.</summary>
    internal static ImportSourceKind KindOf(Workbook workbook)
    {
        return workbook.IsCsv ? ImportSourceKind.Csv : ImportSourceKind.Workbook;
    }

    /// <summary>
    /// Gets the range that a table remembers. A defined name or a table of the workbook is kept as such, because it can grow; everything else is the range with the name of its sheet.
    /// </summary>
    /// <param name="given">The reference that the caller gave.</param>
    /// <param name="resolved">The cells that it stands for now, in A1 notation.</param>
    internal static string RangeOf(string given, string resolved)
    {
        string text = given.StartsWith('=') ? given[1..] : given;
        return CellReferenceReader.TryParse(text, out ParsedReference? parsed, out _) && parsed.Kind != ReferenceKind.Name ? resolved : text;
    }

    /// <summary>Reads what a table or chart remembers, and checks that the workbook is a source of the same kind.</summary>
    /// <param name="shape">The table or chart.</param>
    /// <param name="workbook">The workbook.</param>
    /// <param name="parameter">The name of the parameter that has the shape.</param>
    /// <exception cref="ArgumentException">The shape was not imported from a workbook with provenance, or from the other kind of source.</exception>
    internal static ImportProvenance Read(Shape shape, Workbook workbook, string parameter)
    {
        if (shape.ExistingCustomData is not { } data || !ProvenanceTags.TryRead(data, out ImportProvenance? provenance))
        {
            throw new ArgumentException("The shape does not say where it came from. Import it with RecordProvenance to refresh it later.", parameter);
        }

        if (provenance.Kind != KindOf(workbook))
        {
            throw new ArgumentException("The shape came from a source of the kind '" + provenance.Kind + "', and the given one is '" + KindOf(workbook) + "'.", parameter);
        }

        return provenance;
    }
}

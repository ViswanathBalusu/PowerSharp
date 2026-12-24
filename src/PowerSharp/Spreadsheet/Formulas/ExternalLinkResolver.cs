// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Spreadsheet.Formulas;

/// <summary>
/// Resolves references into other workbooks from the values that the external-link parts cache (FR-CHM-346). They are put into a workbook in memory, so that formulas read them
/// as they read their own cells. Nothing is resolved through files or addresses.
/// </summary>
/// <param name="workbook">The workbook with the formulas.</param>
internal sealed class ExternalLinkResolver(ChartWorkbook workbook) : IExternalReferenceResolver
{
    private readonly Dictionary<int, (ExternalLink? Link, ChartWorkbook? Values)> _links = [];

    /// <inheritdoc/>
    public ReferenceValue Resolve(ExternalReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        (ExternalLink? link, ChartWorkbook? values) = Load(reference.WorkbookIndex);
        if (link is null || values is null)
        {
            return ReferenceValue.ForError(CellError.Ref);
        }

        if (link.IsUnsupported)
        {
            // The formula stays unevaluated and keeps its cached value.
            string index = reference.WorkbookIndex.ToString(CultureInfo.InvariantCulture);
            workbook.Diagnostics.Report(SpreadsheetDiagnostics.UnsupportedFunction, workbook.LocateInWorkbook("x:externalReferences/x:externalReference[" + index + "]"), deduplicationKey: "externalLink|" + index);
            return ReferenceValue.ForExternal(reference);
        }

        if (reference.Name is { } name)
        {
            return ResolveName(link, values, reference.FirstSheet, name);
        }

        int first = IndexOf(link, reference.FirstSheet);
        int last = reference.LastSheet is null ? first : IndexOf(link, reference.LastSheet);
        if (first < 0 || last < 0)
        {
            return ReferenceValue.ForError(CellError.Ref);
        }

        var blocks = new List<ReferenceBlock>();
        for (int sheet = Math.Min(first, last); sheet <= Math.Max(first, last); sheet++)
        {
            foreach (GridRange area in reference.Areas)
            {
                var block = new ReferenceBlock(values.Worksheets[sheet], area.FirstRow, area.FirstColumn, area.LastRow, area.LastColumn);
                if (!link.CachedSheets.Contains(sheet) || !HasValue(block))
                {
                    return ReferenceValue.ForError(CellError.Ref);
                }

                blocks.Add(block);
            }
        }

        return blocks.Count == 0 ? ReferenceValue.ForError(CellError.Ref) : ReferenceValue.ForBlocks(blocks);
    }

    private static int IndexOf(ExternalLink link, string? sheet)
    {
        return sheet is null ? -1 : link.SheetNames.FindIndex(name => string.Equals(name, sheet, StringComparison.OrdinalIgnoreCase));
    }

    private static bool HasValue(ReferenceBlock block)
    {
        if (block.Sheet.UsedRange is not { } used)
        {
            return false;
        }

        for (int row = Math.Max(block.FirstRow, used.Start.Row); row <= Math.Min(block.LastRow, used.End.Row); row++)
        {
            for (int column = Math.Max(block.FirstColumn, used.Start.Column); column <= Math.Min(block.LastColumn, used.End.Column); column++)
            {
                if (!block.Sheet[row, column].Value.IsEmpty)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static ReferenceValue ResolveName(ExternalLink link, ChartWorkbook values, string? sheet, string name)
    {
        int of = IndexOf(link, sheet);
        foreach ((string Name, string RefersTo, int? Sheet) entry in link.Names)
        {
            if (string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase) && (entry.Sheet is null || entry.Sheet == of))
            {
                string text = entry.RefersTo.StartsWith('=') ? entry.RefersTo[1..] : entry.RefersTo;
                if (!CellReferenceReader.TryParse(text, out ParsedReference? parsed, out _) || parsed.Kind != ReferenceKind.Area)
                {
                    break;
                }

                ReferenceArea area = parsed.Areas[0];
                int target = IndexOf(link, area.Range.Start.Sheet ?? parsed.Sheet);
                if (target < 0 || area.Kind is not (ReferenceAreaKind.Cell or ReferenceAreaKind.Range))
                {
                    break;
                }

                var block = new ReferenceBlock(
                    values.Worksheets[target],
                    Math.Min(area.Range.Start.Row, area.Range.End.Row),
                    Math.Min(area.Range.Start.Column, area.Range.End.Column),
                    Math.Max(area.Range.Start.Row, area.Range.End.Row),
                    Math.Max(area.Range.Start.Column, area.Range.End.Column));
                return link.CachedSheets.Contains(target) && HasValue(block) ? ReferenceValue.ForBlocks([block]) : ReferenceValue.ForError(CellError.Ref);
            }
        }

        return ReferenceValue.ForError(CellError.Ref);
    }

    private (ExternalLink? Link, ChartWorkbook? Values) Load(int index)
    {
        if (_links.TryGetValue(index, out (ExternalLink?, ChartWorkbook?) known))
        {
            return known;
        }

        ExternalLink? link = workbook.Source is { } source ? ExternalLinkReader.Read(source, index, workbook.Options.MaxCells) : null;
        ChartWorkbook? values = null;
        if (link is not null)
        {
            values = new ChartWorkbook(workbook.Options);
            for (int sheet = 0; sheet < link.SheetNames.Count; sheet++)
            {
                _ = values.AppendWorksheet(link.SheetNames[sheet]);
            }

            foreach (ExternalCell cached in link.Cells)
            {
                Set(values, cached);
            }
        }

        _links[index] = (link, values);
        return (link, values);
    }

    private static void Set(ChartWorkbook values, ExternalCell cached)
    {
        if (cached.Value is null || cached.SheetIndex >= values.Worksheets.Count
            || !CellReferenceReader.TryParse(cached.Reference, out ParsedReference? parsed, out _) || parsed.Kind != ReferenceKind.Area)
        {
            return;
        }

        CellReference at = parsed.Areas[0].Range.Start;
        Cell cell = values.Worksheets[cached.SheetIndex][at.Row, at.Column];
        switch (cached.Type)
        {
            case "str" or "s" or "inlineStr":
                cell.SetValue(cached.Value);
                break;
            case "b":
                cell.SetValue(cached.Value is "1" or "true");
                break;
            case "e":
                cell.SetError(cached.Value);
                break;
            default:
                if (double.TryParse(cached.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number))
                {
                    cell.SetValue(number);
                }

                break;
        }
    }
}

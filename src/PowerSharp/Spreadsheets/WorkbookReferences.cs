// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>Why a reference does not lead to cells.</summary>
internal enum ReferenceProblem
{
    /// <summary>The text is not a reference, or names something that the workbook does not have.</summary>
    Malformed = 0,

    /// <summary>The workbook has no worksheet with the name.</summary>
    UnknownSheet = 1,

    /// <summary>The reference has more than one area.</summary>
    MultipleAreas = 2,
}

/// <summary>The cells that a reference leads to.</summary>
/// <param name="Sheet">The worksheet.</param>
/// <param name="Range">The rows and columns; the last row is before the first one when a whole row or column has no cell in use.</param>
/// <param name="IsClipped">Whether the reference names whole rows or columns, of which only those in use count.</param>
internal readonly record struct ResolvedReference(WorkbookSheet Sheet, GridRange Range, bool IsClipped)
{
    internal long CellCount => Range.LastRow < Range.FirstRow || Range.LastColumn < Range.FirstColumn
        ? 0
        : (long)(Range.LastRow - Range.FirstRow + 1) * (Range.LastColumn - Range.FirstColumn + 1);
}

/// <summary>
/// Finds the cells of reference text in a workbook (spec 31 FR-IMP-412, FR-IMP-413, FR-IMP-425): A1 cells and ranges, whole rows and columns, names, and structured
/// references to tables. The text itself is read by <see cref="CellReferenceReader"/>, as the workbook of a chart does it.
/// </summary>
internal static class WorkbookReferences
{
    private const string BuiltInPrefix = "_xlnm.";
    private const int MaxNameChain = 8;

    /// <summary>Finds the cells of a reference.</summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="text">The reference; a leading <c>=</c> is allowed.</param>
    /// <param name="defaultSheet">The worksheet of a reference that names none.</param>
    /// <param name="resolved">The cells.</param>
    /// <param name="problem">What is wrong when the method returns <see langword="false"/>.</param>
    /// <param name="reason">The same in words, without a full stop.</param>
    internal static bool TryResolve(
        Workbook workbook, string text, WorkbookSheet? defaultSheet, out ResolvedReference resolved, out ReferenceProblem problem, [NotNullWhen(false)] out string? reason)
    {
        string reference = text.StartsWith('=') ? text[1..] : text;
        return TryResolve(workbook, reference, defaultSheet, 0, out resolved, out problem, out reason);
    }

    /// <summary>Gets the name of a defined name without the prefix that the file gives to the built-in ones.</summary>
    internal static string DisplayName(string name)
    {
        return name.StartsWith(BuiltInPrefix, StringComparison.OrdinalIgnoreCase) ? name[BuiltInPrefix.Length..] : name;
    }

    private static bool TryResolve(
        Workbook workbook, string text, WorkbookSheet? defaultSheet, int depth, out ResolvedReference resolved, out ReferenceProblem problem, [NotNullWhen(false)] out string? reason)
    {
        resolved = default;
        problem = ReferenceProblem.Malformed;
        if (!CellReferenceReader.TryParse(text, out ParsedReference? parsed, out reason))
        {
            if (HasSeveralAreas(text))
            {
                problem = ReferenceProblem.MultipleAreas;
                reason = "it has more than one area";
                return false;
            }

            return TryResolveTable(workbook, text, out resolved, ref reason);
        }

        switch (parsed.Kind)
        {
            case ReferenceKind.Area:
                return TryResolveArea(workbook, parsed.Areas[0], parsed.Sheet, defaultSheet, out resolved, out problem, out reason);

            case ReferenceKind.Union:
                if (parsed.Areas.Count == 1)
                {
                    goto case ReferenceKind.Area;
                }

                problem = ReferenceProblem.MultipleAreas;
                reason = "it has more than one area";
                return false;

            case ReferenceKind.Name:
                return TryResolveName(workbook, parsed, defaultSheet, depth, out resolved, out problem, out reason);

            default:
                reason = "the cells were deleted (#REF!)";
                return false;
        }
    }

    // Areas with commas between them, which can be on several worksheets.
    private static bool HasSeveralAreas(string text)
    {
        bool quoted = false;
        int start = 0;
        int areas = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && text[i] == '\'')
            {
                quoted = !quoted;
            }
            else if (i == text.Length || (text[i] == ',' && !quoted))
            {
                if (!CellReferenceReader.TryParse(text[start..i].Trim(), out ParsedReference? area, out _) || area.Kind != ReferenceKind.Area)
                {
                    return false;
                }

                areas++;
                start = i + 1;
            }
        }

        return areas > 1;
    }

    private static bool TryResolveArea(
        Workbook workbook,
        ReferenceArea area,
        string? sheetName,
        WorkbookSheet? defaultSheet,
        out ResolvedReference resolved,
        out ReferenceProblem problem,
        [NotNullWhen(false)] out string? reason)
    {
        resolved = default;
        if (!TryFindSheet(workbook, area.Range.Start.Sheet ?? sheetName, defaultSheet, out WorkbookSheet? sheet, out problem, out reason))
        {
            return false;
        }

        CellReference start = area.Range.Start;
        CellReference end = area.Range.End;
        var range = new GridRange(
            Math.Min(start.Row, end.Row), Math.Min(start.Column, end.Column), Math.Max(start.Row, end.Row), Math.Max(start.Column, end.Column));
        bool whole = area.Kind is ReferenceAreaKind.Rows or ReferenceAreaKind.Columns;
        if (whole)
        {
            range = sheet.Cells?.UsedRange is { } used
                ? new GridRange(
                    Math.Max(range.FirstRow, used.Start.Row),
                    Math.Max(range.FirstColumn, used.Start.Column),
                    Math.Min(range.LastRow, used.End.Row),
                    Math.Min(range.LastColumn, used.End.Column))
                : range with { LastRow = range.FirstRow - 1 };
        }

        resolved = new ResolvedReference(sheet, range, whole);
        return true;
    }

    private static bool TryResolveName(
        Workbook workbook,
        ParsedReference parsed,
        WorkbookSheet? defaultSheet,
        int depth,
        out ResolvedReference resolved,
        out ReferenceProblem problem,
        [NotNullWhen(false)] out string? reason)
    {
        resolved = default;
        problem = ReferenceProblem.Malformed;
        if (depth >= MaxNameChain)
        {
            reason = "defined names refer to each other more than 8 levels deep";
            return false;
        }

        WorkbookSheet? scope = defaultSheet;
        if (parsed.Sheet is not null && !TryFindSheet(workbook, parsed.Sheet, defaultSheet, out scope, out problem, out reason))
        {
            return false;
        }

        string name = DisplayName(parsed.Name!);
        DefinedName? found = parsed.WorkbookQualified || scope is null ? null : Find(workbook, name, scope.Index);
        found ??= Find(workbook, name, null);
        if (found is null)
        {
            // A name that only one worksheet has is found from the outside too, which Excel asks to qualify.
            DefinedName[] elsewhere = [.. workbook.DefinedNames.Where(other => string.Equals(other.Name, name, StringComparison.OrdinalIgnoreCase))];
            if (elsewhere.Length != 1 || parsed.Sheet is not null || parsed.WorkbookQualified)
            {
                return TryResolveTable(workbook, parsed.Name! + "[]", out resolved, "the workbook has no defined name '" + MessageText.Sanitize(name) + "'", out reason);
            }

            found = elsewhere[0];
        }

        WorkbookSheet? own = found.LocalSheetIndex is { } index ? workbook.Worksheets[index] : defaultSheet;
        if (TryResolve(workbook, found.Formula, own, depth + 1, out resolved, out problem, out reason))
        {
            return true;
        }

        if (problem == ReferenceProblem.Malformed)
        {
            reason = "the defined name '" + MessageText.Sanitize(name) + "' does not refer to cells";
        }

        return false;
    }

    private static DefinedName? Find(Workbook workbook, string name, int? scope)
    {
        return workbook.DefinedNames.FirstOrDefault(candidate => candidate.LocalSheetIndex == scope && string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    private static bool TryFindSheet(
        Workbook workbook, string? name, WorkbookSheet? defaultSheet, [NotNullWhen(true)] out WorkbookSheet? sheet, out ReferenceProblem problem, [NotNullWhen(false)] out string? reason)
    {
        problem = ReferenceProblem.UnknownSheet;
        sheet = name is null ? defaultSheet : workbook.FindWorksheet(name);
        reason = sheet is not null ? null
            : name is null ? "the workbook has no worksheet"
            : "the workbook has no worksheet named '" + MessageText.Sanitize(name) + "'";
        return sheet is not null;
    }

    private static bool TryResolveTable(Workbook workbook, string text, out ResolvedReference resolved, string missing, [NotNullWhen(false)] out string? reason)
    {
        reason = missing;
        return TryResolveTable(workbook, text, out resolved, ref reason);
    }

    // Table1[#All], Table1[Column] and the like. The reason stays as it is when the text is no such reference.
    private static bool TryResolveTable(Workbook workbook, string text, out ResolvedReference resolved, [NotNullWhen(false)] ref string? reason)
    {
        resolved = default;
        reason ??= "it is not a reference";
        int bracket = text.IndexOf('[', StringComparison.Ordinal);
        if (bracket <= 0
            || !StructuredReferences.TryParse(text[bracket..], out _)
            || !StructuredReferences.TryFindTable(workbook.Book, text[..bracket], out Worksheet? sheet, out SpreadsheetTable? table))
        {
            return false;
        }

        if (!StructuredReferences.TrySelect(sheet!, table!, text[bracket..], out GridRange range))
        {
            reason = "the table '" + MessageText.Sanitize(text[..bracket]) + "' does not have what the reference asks for";
            return false;
        }

        resolved = new ResolvedReference(workbook.SheetOf(sheet!), range, false);
        reason = null;
        return true;
    }
}

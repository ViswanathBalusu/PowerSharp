// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Package;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>Makes the workbook that an imported chart keeps for editing its data (spec 31 FR-IMP-454 to FR-IMP-456).</summary>
internal static class EmbeddedWorkbookBuilder
{
    private static readonly PackageReadOptions s_readOptions = new() { NormalizeStrictRelationshipTypes = true };

    // The ends of the relationship types of macros and of links to other workbooks, from the workbook part.
    private static readonly string[] s_dropped = ["/vbaProject", "/xlMacrosheet", "/xlIntlMacrosheet", "/externalLink", "/attachedToolbars"];

    /// <summary>Makes the workbook of a policy. Call it inside <see cref="Workbook.Read{T}"/>.</summary>
    /// <param name="workbook">The workbook that the chart comes from.</param>
    /// <param name="chart">The chart as it is imported.</param>
    /// <param name="policy">The policy.</param>
    /// <returns>An xlsx package, or <see langword="null"/> when the chart keeps none.</returns>
    internal static byte[]? Build(Workbook workbook, Chart chart, EmbeddedWorkbookPolicy policy)
    {
        return policy switch
        {
            EmbeddedWorkbookPolicy.None => null,
            EmbeddedWorkbookPolicy.ReferencedRangesOnly => BuildReferenced(workbook, chart),
            _ => BuildFull(workbook),
        };
    }

    private static byte[] BuildFull(Workbook workbook)
    {
        using OperationScope scope = workbook.Scope.BeginNested();
        if (workbook.Book.Source?.PackageStream is not { } original)
        {
            byte[] written = WorkbookPackageWriter.WriteNew(workbook.Book, scope);
            scope.Complete();
            return written;
        }

        using var copy = new MemoryStream();
        original.Position = 0;
        original.CopyTo(copy);
        copy.Position = 0;
        using var package = OpcPackage.Open(copy, s_readOptions, scope);
        OpcPart part = package.GetPart(workbook.Book.Source.WorkbookPart!.Name)!;
        var removed = new HashSet<string>(StringComparer.Ordinal);
        foreach (Relationship relationship in part.Relationships.Where(static relationship => s_dropped.Any(end => relationship.Type.EndsWith(end, StringComparison.Ordinal))).ToList())
        {
            _ = removed.Add(relationship.Id);
            _ = part.Relationships.Remove(relationship.Id);
        }

        if (removed.Count > 0)
        {
            Clean(part, removed, workbook);
            foreach (OpcPart orphan in package.FindOrphanParts())
            {
                package.DeletePart(orphan.Name);
            }
        }

        part.ContentType = NewWorkbookTemplate.WorkbookContentType;
        using var output = new MemoryStream();
        package.Save(output, new PackageWriteOptions(), null, scope);
        scope.Complete();
        return output.ToArray();
    }

    // Takes the macro sheets and the links out of the workbook part. Names that belong to a sheet count the sheets.
    private static void Clean(OpcPart part, HashSet<string> removed, Workbook workbook)
    {
        XDocument xml;
        using (Stream input = part.OpenRead())
        using (XmlReader reader = SafeXml.CreateReader(input, SafeXmlReaderOptions.Default, workbook.Scope, part.Name.Value))
        {
            xml = XDocument.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        }

        XElement root = xml.Root!;
        XNamespace main = root.Name.Namespace;
        root.Elements(main + "externalReferences").Remove();
        var indexes = new Dictionary<int, int>();
        int before = 0;
        int after = 0;
        foreach (XElement sheet in root.Elements(main + "sheets").Elements(main + "sheet").ToList())
        {
            if (sheet.Attributes().Any(attribute => attribute.Name.LocalName == "id" && attribute.Name.Namespace != XNamespace.None && removed.Contains(attribute.Value)))
            {
                sheet.Remove();
            }
            else
            {
                indexes[before] = after++;
            }

            before++;
        }

        if (after < before)
        {
            foreach (XElement name in root.Elements(main + "definedNames").Elements(main + "definedName").ToList())
            {
                Move(name.Attribute("localSheetId"), indexes, name.Remove);
            }

            foreach (XElement view in root.Elements(main + "bookViews").Elements(main + "workbookView"))
            {
                foreach (string attribute in new[] { "activeTab", "firstSheet" })
                {
                    Move(view.Attribute(attribute), indexes, () => view.Attribute(attribute)!.Remove());
                }
            }
        }

        using Stream output = part.OpenWrite();
        using var writer = XmlWriter.Create(output, new XmlWriterSettings { Encoding = new System.Text.UTF8Encoding(false), Indent = false });
        xml.Save(writer);
    }

    private static void Move(XAttribute? index, Dictionary<int, int> indexes, Action remove)
    {
        if (index is null)
        {
            return;
        }

        if (int.TryParse(index.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int old) && indexes.TryGetValue(old, out int position))
        {
            index.Value = position.ToString(CultureInfo.InvariantCulture);
        }
        else
        {
            remove();
        }
    }

    private static byte[] BuildReferenced(Workbook workbook, Chart chart)
    {
        ChartWorkbook source = workbook.Book;
        var cells = new ChartCacheWriter(chart, source);
        List<string> formulas = [.. ChartReferences.GetAll(chart).Select(ChartReferences.GetFormula).OfType<string>().Distinct(StringComparer.Ordinal)];
        var blocks = new List<ReferenceBlock>();
        foreach (string formula in formulas)
        {
            if (cells.TryResolve(formula, out IReadOnlyList<ReferenceBlock>? found))
            {
                blocks.AddRange(found);
            }
        }

        long count = blocks.Sum(static block => block.CellCount);
        if (count > workbook.Limits.MaxCellsRead)
        {
            workbook.Diagnostics.ThrowLimitExceeded(workbook.Limits[WorkbookLimitKind.MaxCellsRead].Id, workbook.Limits.MaxCellsRead, count);
        }

        var target = new ChartWorkbook(source.Options) { DateSystem = source.DateSystem };
        var sheets = new Dictionary<Worksheet, Worksheet>(ReferenceEqualityComparer.Instance);
        foreach (Worksheet sheet in source.Worksheets.Where(sheet => blocks.Exists(block => ReferenceEquals(block.Sheet, sheet))))
        {
            sheets.Add(sheet, target.AppendWorksheet(sheet.Name));
        }

        if (sheets.Count == 0)
        {
            // The chart refers to nothing in the workbook, and a workbook needs a worksheet.
            _ = target.AppendWorksheet(source.Worksheets.Count > 0 ? source.Worksheets[0].Name : NewWorkbookTemplate.SheetName);
        }

        foreach (ReferenceBlock block in blocks)
        {
            workbook.Scope.Cancellation.ThrowIfCancellationRequested();
            Copy(block, sheets[block.Sheet]);
        }

        foreach (DefinedName name in source.DefinedNames)
        {
            int? scope = name.LocalSheetIndex is { } index ? FindSheet(target, source.Worksheets[index].Name) : null;
            if (scope >= 0 || name.LocalSheetIndex is null)
            {
                AddName(name, scope);
            }
        }

        using OperationScope nested = workbook.Scope.BeginNested();
        byte[] bytes = WorkbookPackageWriter.WriteNew(target, nested);
        nested.Complete();
        return bytes;

        // The name stands for the cells that it refers to now, because what a formula computes them from is not in the workbook.
        void AddName(DefinedName name, int? scope)
        {
            string text = scope is { } index ? SheetNameQuoting.Format(target.Worksheets[index].Name) + "!" + name.Name : name.Name;
            if (!name.IsMacro && formulas.Exists(formula => Uses(formula, name.Name)) && cells.TryResolve(text, out IReadOnlyList<ReferenceBlock>? found)
                && found.All(block => sheets.ContainsKey(block.Sheet)))
            {
                string address = string.Join(',', found.Select(static block => new DataBlock(block.Sheet.Name, block.FirstRow, block.FirstColumn, block.LastRow, block.LastColumn).Format()));
                target.AppendDefinedName(new DefinedName(name.Name, address, scope, name.Hidden));
            }
        }
    }

    private static int FindSheet(ChartWorkbook workbook, string name)
    {
        for (int i = 0; i < workbook.Worksheets.Count; i++)
        {
            if (string.Equals(workbook.Worksheets[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private static void Copy(in ReferenceBlock block, Worksheet target)
    {
        foreach ((int row, int column) in Workbook.FilledCells(block.Sheet, new GridRange(block.FirstRow, block.FirstColumn, block.LastRow, block.LastColumn)))
        {
            CellValue value = block.Sheet[row, column].Value;
            _ = block.Sheet.Store.TryGet(row, column, out CellRecord record);
            if (value.IsEmpty && record.NumberFormat is null)
            {
                continue;
            }

            target.Store.Put(row, column, new CellRecord { Value = value, NumberFormat = record.NumberFormat, BuiltInNumberFormatId = record.BuiltInNumberFormatId });
            if (block.Sheet.IsRowHidden(row))
            {
                target.SetRowHidden(row, true);
            }
        }

        // The chart leaves hidden cells out, so they must stay hidden.
        for (int column = block.FirstColumn; column <= block.LastColumn; column++)
        {
            if (block.Sheet.IsColumnHidden(column))
            {
                target.SetColumnHidden(column, true);
            }
        }
    }

    // Tells whether a formula has a name as a whole word.
    private static bool Uses(string formula, string name)
    {
        for (int i = formula.IndexOf(name, StringComparison.OrdinalIgnoreCase); i >= 0; i = formula.IndexOf(name, i + 1, StringComparison.OrdinalIgnoreCase))
        {
            int end = i + name.Length;
            if ((i == 0 || !IsPart(formula[i - 1])) && (end == formula.Length || !IsPart(formula[end])))
            {
                return true;
            }
        }

        return false;

        static bool IsPart(char c)
        {
            return char.IsLetterOrDigit(c) || c is '_' or '.' or '\\' or '?';
        }
    }
}

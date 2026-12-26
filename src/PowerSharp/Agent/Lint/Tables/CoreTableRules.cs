// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.Lint.Rules;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.AgentInterface.Operations.Tables;
using PowerSharp.Formatting;
using PowerSharp.RichText;
using PowerSharp.Tables;

namespace PowerSharp.AgentInterface.Lint.Tables;

/// <summary>
/// The table rules that need no layout (spec 13 section 12.5, FR-TBL-440): PSL1301 empty tables, PSL1302 merged header cells, PSL1305 unknown styles, PSL1306 empty header rows and
/// PSL1308 large tables. The rules that need one are in <c>PowerSharp.Rendering</c>.
/// </summary>
internal static class CoreTableRules
{
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () => [new EmptyTableRule(), new HeaderMergeRule(), new UnknownStyleRule(), new EmptyHeaderRowRule(), new LargeTableRule()]);

    // The visible tables of the slide with their refs, those of groups too.
    internal static IEnumerable<(Table Table, ElementRef Reference)> Tables(LintContext context)
    {
        foreach (Table table in ContentRules.Shapes(context.Slide).OfType<Table>())
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (ElementRef.TryOf(table, out ElementRef? reference))
            {
                yield return (table, reference);
            }
        }
    }

    internal static bool HasText(TableCell cell)
    {
        return !cell.IsHorizontalContinuation && !cell.IsVerticalContinuation && cell.TextBody is { } body && !string.IsNullOrWhiteSpace(AgentText.GetText(body));
    }

    // A picture in a cell is content too.
    private static bool HasContent(TableCell cell)
    {
        return HasText(cell) || cell.FormatOrNull?.Fill is PictureFill;
    }

    private static bool IsEmpty(Table table)
    {
        return !table.Rows.SelectMany(static row => row.Cells).Any(HasContent);
    }

    private sealed class EmptyTableRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL1301", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            foreach ((Table table, ElementRef reference) in Tables(context))
            {
                if (IsEmpty(table))
                {
                    context.Report(
                        reference,
                        "Rows: {rows}; columns: {columns}.",
                        [new LintValue("rows", table.Rows.Count), new LintValue("columns", table.Columns.Count)],
                        [new DeleteElementOperation { Targets = [reference.ToString()] }]);
                }
            }
        }
    }

    private sealed class HeaderMergeRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL1302", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            foreach ((Table table, _) in Tables(context))
            {
                if (!table.Options.FirstRow || table.Rows.Count == 0)
                {
                    continue;
                }

                foreach (TableCell cell in table.Rows[0].Cells)
                {
                    if (!cell.IsMergeOrigin || !ElementRef.TryOf(cell, out ElementRef? reference))
                    {
                        continue;
                    }

                    // Splitting by the spans gives the cells of the grid back.
                    context.Report(
                        reference,
                        "The header cell spans {rows} rows and {columns} columns.",
                        [new LintValue("rows", cell.RowSpan), new LintValue("columns", cell.ColumnSpan)],
                        cell.RowSpan <= SplitCellOperations.MaxCount && cell.ColumnSpan <= SplitCellOperations.MaxCount
                            ? [new SplitCellOperation { Target = reference.ToString(), Rows = cell.RowSpan, Columns = cell.ColumnSpan }]
                            : []);
                }
            }
        }
    }

    private sealed class UnknownStyleRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL1305", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            foreach ((Table table, ElementRef reference) in Tables(context))
            {
                if (table.Style is TableStyleIdReference { StyleId: var id } && context.Presentation.TableStyles.Find(id) is null && !BuiltInTableStyleIds.TryFind(id, out _))
                {
                    context.Report(
                        reference,
                        "Style ID: {style}.",
                        [new LintValue("style", id.ToString("B").ToUpperInvariant())],
                        [new SetTableStyleOperation { Target = reference.ToString(), Style = BuiltInTableStyleIds.NameOf(BuiltInTableStyle.MediumStyle2Accent1) }]);
                }
            }
        }
    }

    private sealed class EmptyHeaderRowRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL1306", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            foreach ((Table table, ElementRef reference) in Tables(context))
            {
                // A table without any content is the finding of PSL1301 alone. Header texts cannot be made up, so the fix is to have no header row.
                if (table.Options.FirstRow && table.Rows.Count > 0 && !table.Rows[0].Cells.Any(HasContent) && !IsEmpty(table))
                {
                    context.Report(
                        reference,
                        suggestedOps: [new SetTableStyleOperation { Target = reference.ToString(), Options = new TableOptionsJson { FirstRow = false } }]);
                }
            }
        }
    }

    private sealed class LargeTableRule : ILintRule
    {
        private const string Limit = "maxCells";

        public LintRuleDescriptor Descriptor { get; } = new(
            "PSL1308", LintRuleTarget.Slide, [new LintThreshold(Limit, 100, 1, 1_000_000, "The most cells with text that one table should have.")]);

        public void Check(LintContext context)
        {
            int limit = (int)context.GetThreshold(Limit);
            foreach ((Table table, ElementRef reference) in Tables(context))
            {
                int count = table.Rows.SelectMany(static row => row.Cells).Count(HasText);
                if (count > limit)
                {
                    context.Report(reference, "The table has {count} cells with text and stays readable with {limit}.", [new LintValue("count", count), new LintValue("limit", limit)]);
                }
            }
        }
    }
}

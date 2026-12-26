// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Lint.Tables;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Tables;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tables;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Lint.Tables;

/// <summary>
/// The table rules that read the layout (spec 13 section 12.5, FR-TBL-440): PSL1303 tables that grow beyond the slide, PSL1304 text that does not fit into its cell and PSL1307 narrow columns. All
/// suggest <c>autoFitTable</c>.
/// </summary>
internal static class TableLayoutRules
{
    // Half a point, so that rounding is no finding.
    private const long Tolerance = Length.EmuPerPoint / 2;

    /// <summary>Makes the rules.</summary>
    /// <param name="fonts">The fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</param>
    internal static ILintRule[] Create(IFontProvider? fonts = null)
    {
        return [new OffSlideRule(fonts), new ClippedTextRule(fonts), new NarrowColumnRule()];
    }

    private static TableLayout LayoutOf(Table table, IFontProvider? fonts, LintContext context)
    {
        return TableLayoutEngine.Layout(table, new TableLayoutOptions { Fonts = fonts }, context.CancellationToken);
    }

    private static AutoFitTableOperation FitColumns(ElementRef reference)
    {
        return new AutoFitTableOperation { Target = reference.ToString(), Mode = TableAutoFitMode.Columns };
    }

    private sealed class OffSlideRule(IFontProvider? fonts) : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL1303", LintRuleTarget.Slide, requiresLayout: true);

        public void Check(LintContext context)
        {
            long slide = context.Presentation.SlideSize.Height.Emu;
            foreach ((Table table, ElementRef reference) in CoreTableRules.Tables(context))
            {
                if (table.Rows.Count == 0 || table.Columns.Count == 0)
                {
                    continue;
                }

                // A group can scale its shapes, so the height of the layout counts in the scale of the frame on the slide.
                Rect2D frame = table.GetSlideBounds(BoundsKind.Frame);
                double scale = table.Transform?.Extent is { Height.Emu: > 0 } extent ? frame.Height.Emu / (double)extent.Height.Emu : 1;
                TableLayout layout = LayoutOf(table, fonts, context);
                double bottom = frame.Y.Emu + (layout.Size.Height.Emu * scale);
                if (bottom <= slide + Tolerance)
                {
                    continue;
                }

                // Shrunk text has 10 points at least, so a table with smaller text only, or one that starts below the slide, cannot be fitted.
                double room = scale > 0 ? (slide - frame.Y.Emu) / scale : 0;
                bool shrinks = room >= 1 && table.Rows.SelectMany(static row => row.Cells).Where(CoreTableRules.HasText).Any(static cell => HasTextOver(cell, Length.FromPoints(10)));
                context.Report(
                    reference,
                    "The table ends {excess} points below the slide.",
                    [new LintValue("excess", Math.Round((bottom - slide) / Length.EmuPerPoint, 1, MidpointRounding.ToEven))],
                    shrinks
                        ? [new AutoFitTableOperation { Target = reference.ToString(), Mode = TableAutoFitMode.ShrinkText, MaxHeight = LengthJson.FromEmu((long)Math.Min(room, Length.MaxCoordinate.Emu)) }]
                        : []);
            }
        }

        private static bool HasTextOver(TableCell cell, Length size)
        {
            return cell.TextBody!.Paragraphs.SelectMany(static paragraph => paragraph.Runs).Any(run => run.GetEffective().Size > size);
        }
    }

    private sealed class ClippedTextRule(IFontProvider? fonts) : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL1304", LintRuleTarget.Slide, requiresLayout: true);

        public void Check(LintContext context)
        {
            foreach ((Table table, ElementRef reference) in CoreTableRules.Tables(context))
            {
                if (table.Rows.Count == 0 || table.Columns.Count == 0)
                {
                    continue;
                }

                foreach (CellLayout cell in LayoutOf(table, fonts, context).Cells)
                {
                    TableCell source = table[cell.Row, cell.Column];
                    if (!cell.Overflows || !ElementRef.TryOf(source, out ElementRef? place))
                    {
                        continue;
                    }

                    // Vertical text wraps to the height of the cell, so wider columns do not help it.
                    context.Report(
                        place,
                        "The text does not fit into the cell of {width} by {height} points.",
                        [
                            new LintValue("width", Math.Round(cell.Bounds.Width.ToPoints(), 1, MidpointRounding.ToEven)),
                            new LintValue("height", Math.Round(cell.Bounds.Height.ToPoints(), 1, MidpointRounding.ToEven)),
                        ],
                        source.FormatOrNull?.Vertical is null or VerticalTextKind.Horizontal ? [FitColumns(reference)] : []);
                }
            }
        }
    }

    private sealed class NarrowColumnRule : ILintRule
    {
        private const string Minimum = "minWidth";

        public LintRuleDescriptor Descriptor { get; } = new(
            "PSL1307", LintRuleTarget.Slide, [new LintThreshold(Minimum, 0.3, 0.01, 50, "The smallest width, in inches, of a column with text.")], requiresLayout: true);

        public void Check(LintContext context)
        {
            double minimum = context.GetThreshold(Minimum);
            foreach ((Table table, ElementRef reference) in CoreTableRules.Tables(context))
            {
                var narrow = new List<int>();
                foreach (TableColumn column in table.Columns)
                {
                    if (column.Width.ToInches() < minimum && column.Cells.Any(static cell => cell.ColumnSpan == 1 && CoreTableRules.HasText(cell)))
                    {
                        narrow.Add(column.Index);
                    }
                }

                if (narrow.Count > 0)
                {
                    context.Report(
                        reference,
                        "Columns below {limit} inches: {columns}.",
                        [new LintValue("limit", minimum), new LintValue("columns", string.Join(", ", narrow.Take(20)))],
                        [FitColumns(reference)]);
                }
            }
        }
    }
}

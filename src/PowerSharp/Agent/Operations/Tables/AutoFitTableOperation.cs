// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Tables;
using static PowerSharp.AgentInterface.Operations.Tables.TableOperationErrors;

namespace PowerSharp.AgentInterface.Operations.Tables;

/// <summary>What <c>autoFitTable</c> changes.</summary>
public enum TableAutoFitMode
{
    /// <summary>The column widths.</summary>
    Columns,

    /// <summary>The text sizes, so that the table is not higher than <c>maxHeight</c>.</summary>
    ShrinkText,

    /// <summary>The widths, then the text sizes.</summary>
    Both,
}

/// <summary>Fits a table to its content (spec 13 section 12.3, FR-TBL-420). It needs the layout services of the rendering package.</summary>
public sealed record AutoFitTableOperation() : DeckOperation("autoFitTable")
{
    /// <summary>Gets the ref of the table.</summary>
    public required string Target { get; init; }

    /// <summary>Gets what changes.</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(TableAutoFitModeConverter))]
    public TableAutoFitMode Mode { get; init; }

    /// <summary>Gets the width of the table, or <see langword="null"/> to keep it.</summary>
    public LengthJson? MaxWidth { get; init; }

    /// <summary>Gets the height that the table must not exceed, or <see langword="null"/> for the space down to the bottom of the slide.</summary>
    public LengthJson? MaxHeight { get; init; }

    /// <summary>Gets the smallest size of shrunk text; 10 points by default.</summary>
    public LengthJson? MinFontSize { get; init; }
}

internal static class AutoFitTableOperations
{
    public static void Validate(AutoFitTableOperation operation, ValidationContext context)
    {
        bool found = TryTable(context, operation.Target, out Table? table);
        if (context.Layout.TableFit is not ITableAutoFitter)
        {
            context.Report(
                NeedsLayoutCode,
                string.Empty,
                "autoFitTable needs the layout services of the package PowerSharp.Rendering.",
                hint: "Reference PowerSharp.Rendering and set ApplyOptions.Layout to RenderingLayoutServices.Create().");
        }

        if (!found)
        {
            return;
        }

        Length slideWidth = context.Presentation.SlideSize.Width;
        Length slideHeight = context.Presentation.SlideSize.Height;
        if (operation.MaxWidth is { } w && w.TryResolve(context, "/maxWidth", slideWidth, out Length width))
        {
            _ = TableSizes.Check(context, "/maxWidth", width);
        }

        if (operation.MaxHeight is { } h && h.TryResolve(context, "/maxHeight", slideHeight, out Length height))
        {
            _ = TableSizes.Check(context, "/maxHeight", height);
        }
        else if (operation.MaxHeight is null && operation.Mode != TableAutoFitMode.Columns && HeightToBottom(table!, slideHeight) <= Length.Zero)
        {
            context.Report(SizeOutOfRangeCode, "/maxHeight", "The table starts below the slide; give maxHeight.", hint: "Set maxHeight.");
        }

        if (operation.MinFontSize is { } m && m.TryResolve(context, "/minFontSize", null, out Length size)
            && (size < Length.FromPoints(1) || size > Length.FromPoints(4000)))
        {
            context.Report(SizeOutOfRangeCode, "/minFontSize", "The smallest font size is from 1pt to 4000pt.", hint: "Give a size in points, such as 10pt.");
        }
    }

    public static void Apply(AutoFitTableOperation operation, ApplyContext context)
    {
        Table table = context.ResolveTarget<Table>(operation.Target);
        var fitter = (ITableAutoFitter)context.Layout.TableFit!;
        Length slideWidth = context.Presentation.SlideSize.Width;
        Length slideHeight = context.Presentation.SlideSize.Height;
        if (operation.Mode != TableAutoFitMode.ShrinkText)
        {
            IReadOnlyList<TableRange> overflowing = fitter.FitColumns(table, operation.MaxWidth?.Resolve(slideWidth), context.Scope.Cancellation);
            foreach (TableRange area in overflowing)
            {
                string cell = ElementRef.Of(table[area.Row, area.Column]).ToString();
                context.ReportWarning(
                    StillOverflowsCode,
                    "/target",
                    "A word of the cell is wider than the cell.",
                    target: cell,
                    hint: "Give a larger maxWidth, use the mode both, or shorten the text.");
            }
        }

        if (operation.Mode != TableAutoFitMode.Columns)
        {
            Length height = operation.MaxHeight?.Resolve(slideHeight) ?? HeightToBottom(table, slideHeight);
            Length minimum = operation.MinFontSize?.Resolve(Length.Zero) ?? Length.FromPoints(10);
            if (!fitter.ShrinkText(table, height, minimum, context.Scope.Cancellation))
            {
                context.ReportWarning(
                    StillOverflowsCode,
                    "/maxHeight",
                    "The table is still higher than the target with the smallest text.",
                    target: ElementRef.Of(table).ToString(),
                    hint: "Remove rows, shorten the text or lower minFontSize.");
            }
        }

        context.ReportChanged(ElementRef.Of(table));
    }

    private static Length HeightToBottom(Table table, Length slideHeight)
    {
        Length top = table.Transform?.Offset is { } offset ? offset.Y : Length.Zero;
        return new Length(Math.Min(slideHeight.Emu - top.Emu, Length.MaxCoordinate.Emu));
    }
}

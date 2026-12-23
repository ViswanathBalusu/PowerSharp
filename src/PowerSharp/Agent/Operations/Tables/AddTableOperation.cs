// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using static PowerSharp.AgentInterface.Operations.Tables.TableOperationErrors;

namespace PowerSharp.AgentInterface.Operations.Tables;

/// <summary>The frame of a new table; its rows give the height when none is given.</summary>
public sealed record TableBoundsJson
{
    /// <summary>Gets the horizontal position.</summary>
    public required LengthJson X { get; init; }

    /// <summary>Gets the vertical position.</summary>
    public required LengthJson Y { get; init; }

    /// <summary>Gets the width.</summary>
    public required LengthJson Width { get; init; }

    /// <summary>Gets the height, or <see langword="null"/> for rows with one line of text.</summary>
    public LengthJson? Height { get; init; }

    internal bool TryResolve(ValidationContext context, string pointer, SlideSize slide, out Rect2D result)
    {
        return Whole.TryResolve(context, pointer, slide, out result);
    }

    internal Rect2D Resolve(SlideSize slide)
    {
        return new Rect2D(
            new Point2D(X.Resolve(slide.Width), Y.Resolve(slide.Height)),
            new Size2D(Width.Resolve(slide.Width), Height?.Resolve(slide.Height) ?? Length.Zero));
    }

    private BoundsJson Whole => BoundsJson.Create(X, Y, Width, Height ?? LengthJson.FromEmu(1));
}

/// <summary>The parts of a table style that show; what is left out stays as it is.</summary>
public sealed record TableOptionsJson
{
    /// <summary>Gets whether the first row is the header.</summary>
    public bool? FirstRow { get; init; }

    /// <summary>Gets whether the first column stands out.</summary>
    public bool? FirstColumn { get; init; }

    /// <summary>Gets whether the last row is a total row.</summary>
    public bool? LastRow { get; init; }

    /// <summary>Gets whether the last column stands out.</summary>
    public bool? LastColumn { get; init; }

    /// <summary>Gets whether the rows have bands.</summary>
    public bool? BandedRows { get; init; }

    /// <summary>Gets whether the columns have bands.</summary>
    public bool? BandedColumns { get; init; }

    /// <summary>Gets whether the first column is at the right.</summary>
    public bool? RightToLeft { get; init; }

    internal TableOptions Change(TableOptions options)
    {
        return new TableOptions(
            FirstRow ?? options.FirstRow, FirstColumn ?? options.FirstColumn, LastRow ?? options.LastRow, LastColumn ?? options.LastColumn,
            BandedRows ?? options.BandedRows, BandedColumns ?? options.BandedColumns, RightToLeft ?? options.RightToLeft);
    }
}

/// <summary>Creates a table from a number of rows and columns, or from headers and data (spec 13 section 12.3, FR-TBL-410).</summary>
public sealed record AddTableOperation() : DeckOperation("addTable")
{
    /// <summary>Gets the ref of the slide or group that receives the table.</summary>
    public required string Parent { get; init; }

    /// <summary>Gets the frame, or <see langword="null"/> for the middle of the slide.</summary>
    public TableBoundsJson? Bounds { get; init; }

    /// <summary>Gets the number of rows of an empty table.</summary>
    public int? Rows { get; init; }

    /// <summary>Gets the number of columns of an empty table.</summary>
    public int? Columns { get; init; }

    /// <summary>Gets the cells of the header row.</summary>
    public IReadOnlyList<CellValueJson?>? Headers { get; init; }

    /// <summary>Gets the rows below the header row.</summary>
    public IReadOnlyList<IReadOnlyList<CellValueJson?>>? Data { get; init; }

    /// <summary>Gets the style: a name, a style ID or <c>none</c>. <see langword="null"/> is the default style of the presentation.</summary>
    public string? Style { get; init; }

    /// <summary>Gets the parts of the style that show; by default the header row, unless there is data without headers, and the row bands.</summary>
    public TableOptionsJson? Options { get; init; }

    /// <summary>Gets the width of each column; a percentage is of the width of the table.</summary>
    public IReadOnlyList<LengthJson>? ColumnWidths { get; init; }

    /// <summary>Gets what is fitted to the content.</summary>
    [JsonConverter(typeof(TableFitModeConverter))]
    public TableFitMode Fit { get; init; }

    /// <summary>Gets the name, 1 to 255 characters.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the alternative text, up to 4,000 characters.</summary>
    public string? AltText { get; init; }
}

internal static class AddTableOperations
{
    public static void Validate(AddTableOperation operation, ValidationContext context)
    {
        _ = AddShapeOperations.CheckParent(operation.Parent, "/parent", context);
        AddShapeOperations.CheckNames(context, operation.Name, operation.AltText, null);
        _ = TableStyleNames.Check(context, operation.Style, "/style");
        SlideSize slide = context.Presentation.SlideSize;
        Rect2D frame = default;
        if (operation.Bounds is { } bounds && bounds.TryResolve(context, "/bounds", slide, out frame))
        {
            _ = TableSizes.Check(context, "/bounds/width", frame.Width);
        }

        if (operation.Fit != TableFitMode.None && context.Layout.TableFit is not ITableAutoFitter)
        {
            context.Report(
                NeedsLayoutCode,
                "/fit",
                "fit needs the layout services of the package PowerSharp.Rendering.",
                hint: "Leave fit out, or reference PowerSharp.Rendering and set ApplyOptions.Layout to RenderingLayoutServices.Create().");
        }

        if (!TryCount(operation, context, out int columns))
        {
            return;
        }

        if (operation.ColumnWidths is { } widths)
        {
            if (widths.Count != columns)
            {
                context.Report(PsaCodes.ValueOutOfRange, "/columnWidths", "There is not one width for each column.", expected: [Say($"{columns} widths")], found: Say($"{widths.Count} widths"), hint: "Give one width for each column, or leave columnWidths out for equal ones.");
            }

            Length whole = TableFactory.GetBounds(operation.Bounds is null ? null : frame, 1, context.Presentation).Width;
            for (int i = 0; i < widths.Count; i++)
            {
                string pointer = Say($"/columnWidths/{i}");
                if (widths[i].TryResolve(context, pointer, whole, out Length width))
                {
                    _ = TableSizes.Check(context, pointer, width);
                }
            }
        }

        for (int c = 0; c < (operation.Headers?.Count ?? 0); c++)
        {
            CellValueJson.Validate(operation.Headers![c], context, Say($"/headers/{c}"));
        }

        for (int r = 0; r < (operation.Data?.Count ?? 0); r++)
        {
            for (int c = 0; c < operation.Data![r].Count; c++)
            {
                CellValueJson.Validate(operation.Data[r][c], context, Say($"/data/{r}/{c}"));
            }
        }
    }

    public static void Apply(AddTableOperation operation, ApplyContext context)
    {
        Presentation presentation = context.Presentation;
        ShapeCollection parent = AddShapeOperations.ParentOf(context.ResolveReference<object>(operation.Parent))!;
        Rect2D? bounds = operation.Bounds?.Resolve(presentation.SlideSize);
        List<IReadOnlyList<CellValueJson?>> lines = Lines(operation);
        int rows = operation.Rows ?? lines.Count;
        int columns = operation.Columns ?? lines.Max(static line => line.Count);
        Length whole = TableFactory.GetBounds(bounds, rows, presentation).Width;
        var defaults = new AddTableOptions();
        TableOptions shown = defaults.Options with { FirstRow = operation.Headers is not null || operation.Data is null };
        Table table = parent.AddTable(rows, columns, bounds, defaults with
        {
            Style = operation.Style is { } style ? TableStyleNames.Find(presentation, style) : null,
            Options = operation.Options?.Change(shown) ?? shown,
            ColumnWidths = operation.ColumnWidths is { } widths ? [.. widths.Select(width => width.Resolve(whole))] : null,
        });
        if (operation.Name is { } name)
        {
            table.Name = name;
        }

        if (operation.AltText is { } altText)
        {
            table.AltText = altText;
        }

        for (int r = 0; r < lines.Count; r++)
        {
            for (int c = 0; c < lines[r].Count; c++)
            {
                CellValueJson.Apply(lines[r][c], table[r, c], context);
            }
        }

        if (operation.Fit != TableFitMode.None)
        {
            Length? height = bounds is { } frame && frame.Height > Length.Zero ? frame.Height : null;
            (IReadOnlyList<TableRange> overflowing, bool fits) = TableFactory.Fit(
                table, operation.Fit, (ITableAutoFitter)context.Layout.TableFit!, height, presentation.SlideSize.Height, context.Scope.Cancellation);
            ReportOverflow(context, table, overflowing, fits, "/fit", "/fit");
        }

        context.ReportCreated(ElementRef.Of(table));
    }

    private static List<IReadOnlyList<CellValueJson?>> Lines(AddTableOperation operation)
    {
        var lines = new List<IReadOnlyList<CellValueJson?>>();
        if (operation.Headers is { } headers)
        {
            lines.Add(headers);
        }

        lines.AddRange(operation.Data ?? []);
        return lines;
    }

    // Either the two numbers or the cells; the longest line gives the columns.
    private static bool TryCount(AddTableOperation operation, ValidationContext context, out int columns)
    {
        bool counted = operation.Rows is not null || operation.Columns is not null;
        bool filled = operation.Headers is not null || operation.Data is not null;
        columns = 0;
        if (counted == filled || (counted && (operation.Rows is null || operation.Columns is null)))
        {
            context.Report(
                PsaCodes.SchemaViolation, "/rows", "addTable takes rows and columns, or headers and data.", null, ["rows and columns", "headers and data"], counted ? filled ? "both" : "a part" : "none",
                "Give headers and data for a filled table, or rows and columns for an empty one.");
            return false;
        }

        if (counted)
        {
            columns = operation.Columns!.Value;
            return context.CheckRange<int>(operation.Rows!.Value, 1, null, "/rows")
                & context.CheckRange<int>(columns, 1, null, "/columns")
                && CheckSize(context, "/rows", operation.Rows.Value, columns);
        }

        for (int r = 0; r < (operation.Data?.Count ?? 0); r++)
        {
            if (operation.Data![r] is null)
            {
                context.Report(PsaCodes.SchemaViolation, Say($"/data/{r}"), "A row is null.", expected: ["a list of cell values"], found: "null", hint: "Give a list; [] is an empty row.");
                return false;
            }
        }

        List<IReadOnlyList<CellValueJson?>> lines = Lines(operation);
        columns = lines.Count == 0 ? 0 : lines.Max(static line => line.Count);
        string pointer = operation.Data is null ? "/headers" : "/data";
        if (columns == 0)
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer, "A table needs at least one row and one column.", expected: ["at least one cell"], found: "no cell", hint: "Give at least one cell in headers or data.");
            return false;
        }

        return CheckSize(context, pointer, lines.Count, columns);
    }
}

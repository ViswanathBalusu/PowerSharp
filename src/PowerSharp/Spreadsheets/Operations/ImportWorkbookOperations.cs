// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Importing;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Resources;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet.Import;

namespace PowerSharp.AgentInterface.Operations.Workbooks;

/// <summary>Makes a table of a range of a workbook (<c>importWorkbookTable</c>, spec 31 section 12.3, FR-IMP-473); the same as <see cref="WorkbookImporter.ImportTable"/>.</summary>
public sealed record ImportWorkbookTableOperation() : DeckOperation("importWorkbookTable")
{
    /// <summary>Gets where the workbook or CSV file comes from.</summary>
    public required ImportSourceJson Source { get; init; }

    /// <summary>Gets the range: an A1 reference such as <c>Sheet1!A1:D20</c>, a defined name, or <c>Table1[#All]</c>.</summary>
    public required string Range { get; init; }

    /// <summary>Gets the ref of the slide that gets the table.</summary>
    public required string Slide { get; init; }

    /// <summary>Gets the frame that the table is fitted into, or <see langword="null"/> for the size that it has in the workbook.</summary>
    public BoundsJson? Bounds { get; init; }

    /// <summary>Gets whether the cells look as in the workbook, or <see langword="null"/> for yes. Otherwise the table has the table style of the presentation.</summary>
    public bool? ApplyCellStyles { get; init; }

    /// <summary>Gets whether the first row names the columns, or <see langword="null"/> to find out.</summary>
    public bool? FirstRowIsHeader { get; init; }

    /// <summary>Gets whether hidden rows and columns are imported too.</summary>
    public bool IncludeHidden { get; init; }

    /// <summary>Gets whether the table keeps where it came from, or <see langword="null"/> for yes.</summary>
    public bool? RecordProvenance { get; init; }
}

/// <summary>Imports a chart of a workbook as a chart that can be edited (<c>importWorkbookChart</c>, spec 31 section 12.3, FR-IMP-473); the same as <see cref="WorkbookImporter.ImportChart"/>.</summary>
public sealed record ImportWorkbookChartOperation() : DeckOperation("importWorkbookChart")
{
    /// <summary>Gets where the workbook comes from.</summary>
    public required ImportSourceJson Source { get; init; }

    /// <summary>Gets the name of the worksheet or chart sheet.</summary>
    public required string Sheet { get; init; }

    /// <summary>Gets the name of the chart, or its position on the sheet from 0.</summary>
    public required JsonElement Chart { get; init; }

    /// <summary>Gets the ref of the slide that gets the chart.</summary>
    public required string Slide { get; init; }

    /// <summary>Gets the frame, or <see langword="null"/> for the size that the chart has in the workbook.</summary>
    public BoundsJson? Bounds { get; init; }

    /// <summary>Gets which workbook the chart keeps for editing its data.</summary>
    [JsonConverter(typeof(EmbeddedWorkbookPolicyConverter))]
    public EmbeddedWorkbookPolicy EmbedWorkbook { get; init; }

    /// <summary>Gets which theme the chart takes its colors and fonts from.</summary>
    [JsonConverter(typeof(ThemeColorPolicyConverter))]
    public ThemeColorPolicy ThemeColors { get; init; }

    /// <summary>Gets whether the chart shows the present values of the cells, or <see langword="null"/> for yes. Otherwise it shows those that were saved with it.</summary>
    public bool? RefreshCaches { get; init; }

    /// <summary>Gets whether the chart keeps where it came from, or <see langword="null"/> for yes.</summary>
    public bool? RecordProvenance { get; init; }
}

/// <summary>Reads and writes <see cref="EmbeddedWorkbookPolicy"/> as <c>full</c>, <c>referencedRanges</c> and <c>none</c>.</summary>
internal sealed class EmbeddedWorkbookPolicyConverter : JsonConverter<EmbeddedWorkbookPolicy>
{
    /// <inheritdoc/>
    public override EmbeddedWorkbookPolicy Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return (reader.TokenType == JsonTokenType.String ? reader.GetString() : null) switch
        {
            "full" => EmbeddedWorkbookPolicy.Full,
            "referencedRanges" => EmbeddedWorkbookPolicy.ReferencedRangesOnly,
            "none" => EmbeddedWorkbookPolicy.None,
            _ => throw new JsonException("embedWorkbook is full, referencedRanges or none."),
        };
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, EmbeddedWorkbookPolicy value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value switch
        {
            EmbeddedWorkbookPolicy.Full => "full",
            EmbeddedWorkbookPolicy.ReferencedRangesOnly => "referencedRanges",
            _ => "none",
        });
    }
}

/// <summary>Reads and writes <see cref="ThemeColorPolicy"/> as <c>destination</c> and <c>source</c>.</summary>
internal sealed class ThemeColorPolicyConverter : JsonConverter<ThemeColorPolicy>
{
    /// <inheritdoc/>
    public override ThemeColorPolicy Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return (reader.TokenType == JsonTokenType.String ? reader.GetString() : null) switch
        {
            "destination" => ThemeColorPolicy.UseDestinationTheme,
            "source" => ThemeColorPolicy.KeepSourceColors,
            _ => throw new JsonException("themeColors is destination or source."),
        };
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, ThemeColorPolicy value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value == ThemeColorPolicy.KeepSourceColors ? "source" : "destination");
    }
}

/// <summary>Validates and applies the operations that import from workbooks.</summary>
internal static class ImportWorkbookOperations
{
    // The largest table that one operation makes (PSA3108).
    private const int MaxCells = 10_000;

    // An error names this many sheets or charts.
    private const int MaxListed = 40;

    public static void Validate(ImportWorkbookTableOperation operation, ValidationContext context)
    {
        CheckPlace(context, operation.Slide, operation.Bounds);
        if (!TryOpen(context, operation.Source, out Workbook? workbook))
        {
            return;
        }

        using (workbook)
        {
            CheckRange(context, workbook, "/range", operation.Range, OptionsOf(operation, null));
        }
    }

    /// <summary>Checks that a range can become a table.</summary>
    internal static void CheckRange(ValidationContext context, Workbook workbook, string pointer, string range, WorkbookTableImportOptions options)
    {
        if (!workbook.TryResolve(range, out ResolvedReference resolved, out ReferenceProblem problem, out string? reason))
        {
            bool isSheet = problem == ReferenceProblem.UnknownSheet;
            ImportOperationErrors.Report(
                context, isSheet ? ImportOperationErrors.SheetNotFound : ImportOperationErrors.RangeInvalid, pointer, Sentence(reason!), isSheet ? SheetNames(workbook) : ["Sheet1!A1:D20", "a defined name"], range);
            return;
        }

        long count = workbook.Read(() => (long)Workbook.Shown(resolved.Sheet.Rows, resolved.Range.FirstRow, resolved.Range.LastRow, options.IncludeHidden).Length
            * Workbook.Shown(resolved.Sheet.Columns, resolved.Range.FirstColumn, resolved.Range.LastColumn, options.IncludeHidden).Length);
        if (count is 0 or > MaxCells)
        {
            ImportOperationErrors.Report(
                context, count == 0 ? ImportOperationErrors.RangeInvalid : ImportOperationErrors.RangeTooLarge, pointer, count == 0 ? "The range has no cell that is shown." : null,
                [string.Create(CultureInfo.InvariantCulture, $"1 to {MaxCells} cells")], count.ToString(CultureInfo.InvariantCulture));
            return;
        }

        Try(context, pointer, workbook, () => _ = new TableImport(workbook, resolved, options));
    }

    public static void Apply(ImportWorkbookTableOperation operation, ApplyContext context)
    {
        using Workbook workbook = Open(context.Presentation, ImportSourceResolver.Take(operation.Source), context.Scope);
        ShapeCollection shapes = AddShapeOperations.ParentOf(context.ResolveReference<Slide>(operation.Slide))!;
        WorkbookTableImportResult result = WorkbookImporter.ImportTable(shapes, workbook, operation.Range, OptionsOf(operation, BoundsOf(context, operation.Bounds)));
        context.ReportCreated(ElementRef.Of(result.Table));
        context.ReportData(JsonElement.Parse(result.Report.ToJson()));
    }

    public static void Validate(ImportWorkbookChartOperation operation, ValidationContext context)
    {
        CheckPlace(context, operation.Slide, operation.Bounds);
        if (!TrySelect(operation, out WorkbookChartSelector selector))
        {
            context.Report(
                PsaCodes.SchemaViolation, "/chart", "chart is the name of a chart, or its position on the sheet from 0.", null, ["a string", "an integer from 0"], MessageText.Sanitize(operation.Chart.ToString()),
                "Give the name of the chart, or 0 for the first one.");
            return;
        }

        if (!TryOpen(context, operation.Source, out Workbook? workbook))
        {
            return;
        }

        using (workbook)
        {
            _ = workbook.Read(() =>
            {
                WorkbookChart? chart = WorkbookDrawings.Find(workbook, selector, out WorkbookSheet? sheet);
                if (sheet is null)
                {
                    ImportOperationErrors.Report(context, ImportOperationErrors.SheetNotFound, "/sheet", null, SheetNames(workbook), operation.Sheet);
                }
                else if (chart is null)
                {
                    string[] names = [.. sheet.ReadCharts().Take(MaxListed).Select(static one => MessageText.Sanitize(one.Info.Name))];
                    ImportOperationErrors.Report(context, ImportOperationErrors.ChartNotFound, "/chart", names.Length == 0 ? "The sheet has no charts." : null, names, operation.Chart.ToString());
                }
                else
                {
                    Try(context, "/chart", workbook, () => new ChartImport(workbook, sheet, chart, OptionsOf(operation, null)).Use(static _ => 0));
                }

                return 0;
            });
        }
    }

    public static void Apply(ImportWorkbookChartOperation operation, ApplyContext context)
    {
        using Workbook workbook = Open(context.Presentation, ImportSourceResolver.Take(operation.Source), context.Scope);
        ShapeCollection shapes = AddShapeOperations.ParentOf(context.ResolveReference<Slide>(operation.Slide))!;
        _ = TrySelect(operation, out WorkbookChartSelector selector);
        WorkbookChartImportResult result = WorkbookImporter.ImportChart(shapes, workbook, selector, OptionsOf(operation, BoundsOf(context, operation.Bounds)));
        context.ReportCreated(ElementRef.Of(result.Chart));
        context.ReportData(JsonElement.Parse(result.Report.ToJson()));
    }

    private static WorkbookTableImportOptions OptionsOf(ImportWorkbookTableOperation operation, Rect2D? bounds)
    {
        return new WorkbookTableImportOptions
        {
            Bounds = bounds,
            ApplyCellStyles = operation.ApplyCellStyles ?? true,
            FirstRowIsHeader = operation.FirstRowIsHeader,
            IncludeHidden = operation.IncludeHidden,
            MaxCells = MaxCells,
            RecordProvenance = operation.RecordProvenance ?? true,
        };
    }

    private static WorkbookChartImportOptions OptionsOf(ImportWorkbookChartOperation operation, Rect2D? bounds)
    {
        return new WorkbookChartImportOptions
        {
            Bounds = bounds,
            EmbedWorkbook = operation.EmbedWorkbook,
            ThemeColors = operation.ThemeColors,
            RefreshCaches = operation.RefreshCaches ?? true,
            RecordProvenance = operation.RecordProvenance ?? true,
        };
    }

    private static bool TrySelect(ImportWorkbookChartOperation operation, out WorkbookChartSelector selector)
    {
        selector = new WorkbookChartSelector(operation.Sheet);
        switch (operation.Chart.ValueKind)
        {
            case JsonValueKind.String:
                selector = new WorkbookChartSelector(operation.Sheet, operation.Chart.GetString());
                return true;
            case JsonValueKind.Number when operation.Chart.TryGetInt32(out int index) && index >= 0:
                selector = new WorkbookChartSelector(operation.Sheet, Index: index);
                return true;
            default:
                return false;
        }
    }

    private static void CheckPlace(ValidationContext context, string slide, BoundsJson? bounds)
    {
        _ = context.TryResolveTarget(slide, "/slide", out Slide? _);
        _ = bounds?.TryResolve(context, "/bounds", context.Presentation.SlideSize, out _);
    }

    private static Rect2D? BoundsOf(ApplyContext context, BoundsJson? bounds)
    {
        SlideSize slide = context.Presentation.SlideSize;
        return bounds is null
            ? null
            : new Rect2D(new Point2D(bounds.X.Resolve(slide.Width), bounds.Y.Resolve(slide.Height)), new Size2D(bounds.Width.Resolve(slide.Width), bounds.Height.Resolve(slide.Height)));
    }

    private static string[] SheetNames(Workbook workbook)
    {
        return [.. workbook.Worksheets.Take(MaxListed).Select(static sheet => MessageText.Sanitize(sheet.Name))];
    }

    private static string Sentence(string reason)
    {
        return string.Concat(char.ToUpperInvariant(reason[0]).ToString(), reason.AsSpan(1), ".");
    }

    // Plans the import without the deck, so that what cannot be imported is an error of the operation and not of the engine.
    internal static void Try(ValidationContext context, string pointer, Workbook workbook, Action import)
    {
        try
        {
            _ = workbook.Read(() =>
            {
                import();
                return 0;
            });
        }
        catch (FeatureNotSupportedException exception)
        {
            ImportOperationErrors.Report(context, ImportOperationErrors.SourceInvalid, pointer, exception.Message);
        }
        catch (ResourceLimitExceededException exception)
        {
            ImportOperationErrors.Report(context, pointer == "/chart" ? ImportOperationErrors.InputTooLarge : ImportOperationErrors.RangeTooLarge, pointer, exception.Message);
        }
    }

    internal static bool TryOpen(ValidationContext context, ImportSourceJson source, [NotNullWhen(true)] out Workbook? workbook)
    {
        workbook = null;
        if (!ImportSourceResolver.TryResolve(context, source, "/source", ResourceKind.Workbook, out ResolvedImportSource? resolved))
        {
            return false;
        }

        (string Code, string Detail) error;
        try
        {
            workbook = Open(context.Presentation, resolved, context.Scope);
            return true;
        }
        catch (EncryptedDocumentException)
        {
            error = (ImportOperationErrors.SourceEncrypted, "The workbook needs a password.");
        }
        catch (ResourceLimitExceededException exception)
        {
            error = (ImportOperationErrors.InputTooLarge, exception.Message);
        }
        catch (Exception exception) when (exception is PowerSharpException or InvalidDataException)
        {
            error = (ImportOperationErrors.SourceInvalid, "The source is not a workbook that can be read.");
        }

        ImportOperationErrors.Report(context, error.Code, "/source", error.Detail);
        return false;
    }

    // Text with separators has no signature, so its type or its name tells.
    internal static Workbook Open(Presentation presentation, ResolvedImportSource source, PowerSharp.Primitives.Operations.OperationScope scope)
    {
        return Open(presentation.Blobs, source, scope.Cancellation);
    }

    /// <summary>Opens a workbook or a text with separators.</summary>
    internal static Workbook Open(PowerSharp.Primitives.Blobs.BlobStore blobs, ResolvedImportSource source, System.Threading.CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using Stream content = blobs.Get(source.Blob).OpenRead();
        string? type = source.ContentType?.Split(';')[0].Trim();
        string? extension = Path.GetExtension(source.Name)?.ToUpperInvariant();
        bool isTabbed = type == "text/tab-separated-values" || extension == ".TSV";
        return isTabbed || type == "text/csv" || extension == ".CSV"
            ? Workbook.FromCsv(content, new CsvOptions { Delimiter = isTabbed ? '\t' : null }, cancellationToken)
            : Workbook.Open(content, null, cancellationToken);
    }
}

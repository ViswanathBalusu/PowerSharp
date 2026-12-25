// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet;
using PowerSharp.Tables;
using static PowerSharp.AgentInterface.Operations.Charts.ChartOperationChecks;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>One series of a new chart.</summary>
public sealed record AddChartSeriesJson : ChartSeriesDataJson
{
    /// <summary>Gets the sizes of a treemap or sunburst.</summary>
    public IReadOnlyList<double?>? Sizes { get; init; }
}

/// <summary>The categories and the series of a new chart.</summary>
public sealed record AddChartDataJson
{
    /// <summary>Gets the categories: texts or numbers, or one list per level from the axis outwards.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement Categories { get; init; }

    /// <summary>Gets the series.</summary>
    public required IReadOnlyList<AddChartSeriesJson> Series { get; init; }
}

/// <summary>The data labels of a new chart.</summary>
public sealed record AddChartLabelsJson
{
    /// <summary>Gets what the labels show.</summary>
    public ChartLabelShowJson? Show { get; init; }

    /// <summary>Gets where the labels are.</summary>
    [JsonConverter(typeof(ChartDataLabelPositionConverter))]
    public DataLabelPosition? Position { get; init; }

    /// <summary>Gets the number format.</summary>
    public ChartNumberFormatJson? NumberFormat { get; init; }
}

/// <summary>Creates a chart from data (spec 16 section 12.3, FR-CHM-428). Give one of <see cref="Data"/>, <see cref="Csv"/>, <see cref="Json"/> and <see cref="TableRef"/>.</summary>
public sealed record AddChartOperation() : DeckOperation("addChart")
{
    /// <summary>Gets the ref of the slide or group that receives the chart.</summary>
    public required string Slide { get; init; }

    /// <summary>Gets the frame.</summary>
    public required BoundsJson Bounds { get; init; }

    /// <summary>Gets the chart type, such as <c>clusteredColumn</c>, or <c>auto</c> for the first recommendation that fits the data.</summary>
    public required string Type { get; init; }

    /// <summary>Gets the data.</summary>
    public AddChartDataJson? Data { get; init; }

    /// <summary>Gets CSV text (RFC 4180) with a header row, the categories in the first column and one series per further column.</summary>
    public string? Csv { get; init; }

    /// <summary>Gets JSON data.</summary>
    public ChartJsonSourceJson? Json { get; init; }

    /// <summary>Gets the ref of a table whose first row names the series and whose first column holds the categories.</summary>
    public string? TableRef { get; init; }

    /// <summary>Gets the title: a text, <c>null</c> for none or <c>auto</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement Title { get; init; }

    /// <summary>Gets the legend: <c>right</c>, <c>left</c>, <c>top</c>, <c>bottom</c>, <c>topRight</c> or <c>none</c>.</summary>
    public string? Legend { get; init; }

    /// <summary>Gets the number of the chart style, 1 to 48.</summary>
    public int? Style { get; init; }

    /// <summary>Gets the name of a color palette.</summary>
    public string? Palette { get; init; }

    /// <summary>Gets the data labels of all series.</summary>
    public AddChartLabelsJson? DataLabels { get; init; }

    /// <summary>Gets the number format of the values.</summary>
    public string? NumberFormat { get; init; }

    /// <summary>Gets the alternative text, or <c>summary</c> for the one of the summary of the chart.</summary>
    public string? AltText { get; init; }
}

internal static class AddChartOperations
{
    private const string AutomaticType = "auto";

    public static void Validate(AddChartOperation operation, ValidationContext context)
    {
        _ = AddShapeOperations.CheckParent(operation.Slide, "/slide", context);
        AddShapeOperations.CheckNames(context, null, operation.AltText, null);
        SlideSize slide = context.Presentation.SlideSize;
        _ = operation.Bounds.TryResolve(context, "/bounds", slide, out _);
        int sources = new object?[] { operation.Data, operation.Csv, operation.Json, operation.TableRef }.Count(static source => source is not null);
        if (sources != 1)
        {
            Report(context, ChartErrorCodes.DataShapeInvalid, "", "Give one of data, csv, json and tableRef.", operation.Slide, Say($"{sources}"), "one source");
            return;
        }

        Table? table = null;
        if (operation.TableRef is { } tableRef)
        {
            if (!context.TryResolveTarget(tableRef, "/tableRef", out _, out object? node))
            {
                return;
            }

            table = node as Table;
            if (table is null)
            {
                Report(context, ChartErrorCodes.TableNotUsable, "/tableRef", "The ref does not name a table.", operation.Slide, node.GetType().Name, "a table");
                return;
            }
        }

        // The chart is made off the slide, so that all that the typed API refuses is an error of the validation.
        _ = Build(operation, table, (code, pointer, detail, expected, found, hint) =>
            context.Report(code, pointer, PsaCodes.Format(code, detail), operation.Slide, expected is null ? null : [expected], found, hint ?? Remedy(code)));
    }

    public static void Apply(AddChartOperation operation, ApplyContext context)
    {
        ShapeCollection parent = AddShapeOperations.ParentOf(context.ResolveReference<object>(operation.Slide))!;
        Table? table = operation.TableRef is { } tableRef ? context.ResolveTarget<Table>(tableRef) : null;
        ChartFrame? frame = Build(operation, table, static (code, _, detail, _, _, _) => throw new InvalidOperationException(code + ": " + detail));
        SlideSize slide = context.Presentation.SlideSize;
        BoundsJson box = operation.Bounds;
        frame = parent.AddChartFrame(frame!, new Rect2D(box.X.Resolve(slide.Width), box.Y.Resolve(slide.Height), box.Width.Resolve(slide.Width), box.Height.Resolve(slide.Height)));
        ShapeCollection.DescribeAgain(frame, operation.AltText);
        context.ReportCreated(ElementRef.Of(frame));
        context.ReportCreated(ElementRef.Of(frame.Chart));
        foreach (ChartSeries series in frame.Chart.Series)
        {
            context.ReportCreated(ElementRef.Of(series));
        }
    }

    // The chart of the operation, off any slide; null after a fault.
    private static ChartFrame? Build(AddChartOperation operation, Table? table, ChartFault fault)
    {
        try
        {
            if (!CheckOptions(operation, fault) || ReadData(operation, table, fault) is not { } data)
            {
                return null;
            }

            ChartSpec spec = Spec(operation, data);
            ChartFrame frame;
            if (string.Equals(operation.Type, AutomaticType, StringComparison.OrdinalIgnoreCase))
            {
                if (Recommend(spec) is not { } made)
                {
                    fault(ChartErrorCodes.DataShapeInvalid, "/type", "No chart type is recommended for this data.", "data that a chart type fits");
                    return null;
                }

                frame = made;
            }
            else
            {
                if (!SetChartDataOperations.TryType(operation.Type, "/type", fault, out ChartType? type))
                {
                    return null;
                }

                frame = ChartSpecFactory.Create(spec with { Type = type!.Value });
            }

            return CheckPositions(operation, frame.Chart, fault) ? frame : null;
        }
        catch (ChartCombinationException exception)
        {
            fault(ChartErrorCodes.CombinationNotAllowed, "/data/series", exception.Message);
        }
        catch (ResourceLimitExceededException exception)
        {
            fault(ChartErrorCodes.LimitExceeded, "/data", exception.Message);
        }
        catch (FeatureNotSupportedException exception)
        {
            fault(ChartErrorCodes.NotSupportedByKind, "", exception.Message);
        }
        catch (ArgumentException exception)
        {
            fault(ChartErrorCodes.DataShapeInvalid, operation.Data is null ? "" : "/data", exception.Message);
        }

        return null;
    }

    private static ChartFrame? Recommend(ChartSpec spec)
    {
        foreach (ChartRecommendation recommendation in ChartRecommender.Recommend(ChartDataShape.FromSpec(spec.Data!)))
        {
            try
            {
                return ChartSpecFactory.Create(spec with { Type = recommendation.Type });
            }
            catch (Exception exception) when (exception is ArgumentException or ChartCombinationException)
            {
                // The next one may fit.
            }
        }

        return null;
    }

    private static bool CheckOptions(AddChartOperation operation, ChartFault fault)
    {
        if (operation.Style is < 1 or > 48)
        {
            fault(ChartErrorCodes.UnknownStyleOrPalette, "/style", "There is no chart style of that number.", "1 to 48", Say($"{operation.Style}"));
            return false;
        }

        if (operation.Palette is { } palette && !ChartPalettes.Names.Contains(palette, StringComparer.OrdinalIgnoreCase))
        {
            string names = string.Join(", ", ChartPalettes.Names);
            fault(ChartErrorCodes.UnknownStyleOrPalette, "/palette", "There is no palette of that name.", names, palette, "The palettes are " + names + ".");
            return false;
        }

        if (operation.Legend is { } legend && ParseLegend(legend) is null)
        {
            fault(ChartErrorCodes.DataShapeInvalid, "/legend", "There is no legend position of that name.", "right, left, top, bottom, topRight or none", legend);
            return false;
        }

        if (operation.Title.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null or JsonValueKind.String))
        {
            fault(ChartErrorCodes.DataShapeInvalid, "/title", "The title is a text or null.", "a string or null", operation.Title.ValueKind.ToString());
            return false;
        }

        if (operation.NumberFormat is { } format && NumberFormatCode.Parse(format).Errors.Count > 0)
        {
            fault(ChartErrorCodes.InvalidNumberFormat, "/numberFormat", "The number format code is not valid.", "a number format code", format);
            return false;
        }

        return operation.DataLabels?.NumberFormat is not { } labels || SetAxisOperations.Format(labels, "/dataLabels/numberFormat", fault) is not null;
    }

    private static bool CheckPositions(AddChartOperation operation, Chart chart, ChartFault fault)
    {
        if (operation.DataLabels?.Position is not { } position)
        {
            return true;
        }

        foreach (ChartGroup group in chart.PlotArea.Groups)
        {
            IReadOnlyList<DataLabelPosition> allowed = ChartKindCapabilities.GetLabelPositions(group.Kind, ChartKindCapabilities.IsStacked(group));
            if (!allowed.Contains(position))
            {
                string names = string.Join(", ", allowed);
                fault(ChartErrorCodes.LabelPositionNotAllowed, "/dataLabels/position", "The position is not allowed for this chart kind.", names, position.ToString(), "Allowed: " + names + ".");
                return false;
            }
        }

        return true;
    }

    private static ChartSpecData? ReadData(AddChartOperation operation, Table? table, ChartFault fault)
    {
        if (operation.Data is null)
        {
            return ChartOperationSources.Read(operation.Csv, operation.Json, table, fault) is { } source ? FromSource(source) : null;
        }

        IReadOnlyList<AddChartSeriesJson> wanted = operation.Data.Series;
        if (wanted.Count is 0 or > SetChartDataOperations.MaxSeries)
        {
            fault(wanted.Count == 0 ? ChartErrorCodes.DataShapeInvalid : ChartErrorCodes.LimitExceeded, "/data/series", "A chart has 1 to 255 series.", "1 to 255", Say($"{wanted.Count}"));
            return null;
        }

        var series = new List<ChartSpecSeries>(wanted.Count);
        for (int i = 0; i < wanted.Count; i++)
        {
            AddChartSeriesJson item = wanted[i];
            string pointer = Say($"/data/series/{i}");
            if (item.Values is null && item.Sizes is null)
            {
                fault(ChartErrorCodes.DataShapeInvalid, pointer + "/values", "Every series needs values or sizes.", "values");
                return null;
            }

            if (!SetChartDataOperations.TryType(item.Type, pointer + "/type", fault, out ChartType? type))
            {
                return null;
            }

            series.Add(new ChartSpecSeries { Name = item.Name, Values = item.Values, Sizes = item.Sizes, XValues = item.XValues, BubbleSizes = item.BubbleSizes, Type = type, AxisGroup = item.AxisGroup });
        }

        var data = new ChartSpecData { Series = series };
        return operation.Data.Categories.ValueKind == JsonValueKind.Undefined ? data : WithCategories(data, operation.Data.Categories, fault);
    }

    private static ChartSpecData? WithCategories(ChartSpecData data, JsonElement categories, ChartFault fault)
    {
        if (categories.ValueKind == JsonValueKind.Array && categories.GetArrayLength() > 0)
        {
            if (categories[0].ValueKind == JsonValueKind.Array)
            {
                List<IReadOnlyList<string?>> levels = [];
                foreach (JsonElement level in categories.EnumerateArray())
                {
                    if (level.ValueKind == JsonValueKind.Array && Texts(level) is { } texts && (levels.Count == 0 || texts.Count == levels[0].Count))
                    {
                        levels.Add(texts);
                    }
                }

                if (levels.Count == categories.GetArrayLength())
                {
                    return data with { Levels = levels };
                }
            }
            else if (categories.EnumerateArray().All(static item => item.ValueKind == JsonValueKind.Number))
            {
                return data with { Categories = [.. categories.EnumerateArray().Select(static item => item.GetDouble().ToString("R", CultureInfo.InvariantCulture))], CategoryNumberFormat = "General" };
            }
            else if (Texts(categories) is { } labels)
            {
                return data with { Categories = labels };
            }
        }

        fault(ChartErrorCodes.DataShapeInvalid, "/data/categories", "Categories are a list of texts or numbers, or one list per level, all of the same length.", "a list");
        return null;
    }

    private static List<string?>? Texts(JsonElement list)
    {
        List<string?> texts = [];
        foreach (JsonElement item in list.EnumerateArray())
        {
            if (item.ValueKind is not (JsonValueKind.String or JsonValueKind.Number or JsonValueKind.Null))
            {
                return null;
            }

            texts.Add(item.ValueKind == JsonValueKind.Null ? null : item.ToString());
        }

        return texts;
    }

    private static ChartSpecData FromSource(ChartSourceData source)
    {
        var data = new ChartSpecData { Series = [.. source.Series.Select(static series => new ChartSpecSeries { Name = series.Name, Values = series.Values })] };
        if (source.CategoryNumbers is { } numbers)
        {
            return data with { Categories = [.. numbers.Select(static number => number.ToString("R", CultureInfo.InvariantCulture))], CategoryNumberFormat = "General" };
        }

        if (source.CategoryDates is { } dates)
        {
            return data with
            {
                Categories = [.. dates.Select(static date => date.ToDateTime(default).ToOADate().ToString("R", CultureInfo.InvariantCulture))],
                CategoryNumberFormat = "m/d/yyyy",
            };
        }

        return data with { Categories = source.Categories };
    }

    private static ChartSpec Spec(AddChartOperation operation, ChartSpecData data)
    {
        ChartLabelShowJson? show = operation.DataLabels?.Show;
        return new ChartSpec
        {
            Data = data,
            Title = operation.Title.ValueKind switch { JsonValueKind.Null => string.Empty, JsonValueKind.String => operation.Title.GetString(), _ => null },
            Legend = operation.Legend is { } legend ? ParseLegend(legend) : null,
            Style = operation.Style,
            Palette = operation.Palette,
            DataLabels = operation.DataLabels is { } labels
                ? new ChartSpecDataLabels
                {
                    Value = show?.Value,
                    CategoryName = show?.CategoryName,
                    SeriesName = show?.SeriesName,
                    Percentage = show?.Percentage,
                    BubbleSize = show?.BubbleSize,
                    LegendKey = show?.LegendKey,
                    Position = labels.Position,
                    NumberFormat = labels.NumberFormat?.Code,
                }
                : null,
            NumberFormat = operation.NumberFormat,
            AltText = operation.AltText,
        };
    }

    private static ChartSpecLegend? ParseLegend(string legend)
    {
        return legend switch
        {
            "none" => ChartSpecLegend.None,
            "right" => ChartSpecLegend.Right,
            "left" => ChartSpecLegend.Left,
            "top" => ChartSpecLegend.Top,
            "bottom" => ChartSpecLegend.Bottom,
            "topRight" => ChartSpecLegend.TopRight,
            _ => null,
        };
    }

    private static void Report(ValidationContext context, string code, string pointer, string detail, string target, string? found = null, string? expected = null)
    {
        context.Report(code, pointer, PsaCodes.Format(code, detail), target, expected is null ? null : [expected], found, Remedy(code));
    }
}

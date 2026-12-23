// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Charts;
using static PowerSharp.AgentInterface.Operations.Charts.ChartOperationChecks;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>The settings of a trendline.</summary>
[ModelHierarchy]
public abstract record ChartTrendlineOperation : DeckOperation
{
    /// <summary>Initializes the operation.</summary>
    /// <param name="op">The name of the operation.</param>
    private protected ChartTrendlineOperation(string op)
        : base(op)
    {
    }

    /// <summary>Gets the ref of the series, or of the trendline.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the order of a polynomial, from 2 to 6.</summary>
    public int? Order { get; init; }

    /// <summary>Gets the period of a moving average, from 2 to 255.</summary>
    public int? Period { get; init; }

    /// <summary>Gets how far the line goes beyond the last point.</summary>
    public double? Forward { get; init; }

    /// <summary>Gets how far the line goes before the first point.</summary>
    public double? Backward { get; init; }

    /// <summary>Gets the value at which the line crosses the value axis.</summary>
    public double? Intercept { get; init; }

    /// <summary>Gets a value indicating whether the equation shows.</summary>
    public bool? DisplayEquation { get; init; }

    /// <summary>Gets a value indicating whether R squared shows.</summary>
    public bool? DisplayRSquared { get; init; }

    /// <summary>Gets the name in the legend.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the line.</summary>
    public LineSpecJson? Line { get; init; }
}

/// <summary>Adds a trendline to a series (spec 16 section 12.3).</summary>
public sealed record AddTrendlineOperation : ChartTrendlineOperation
{
    /// <summary>Initializes the operation.</summary>
    public AddTrendlineOperation()
        : base("addTrendline")
    {
    }

    /// <summary>Gets the type.</summary>
    [JsonConverter(typeof(ChartTrendlineTypeConverter))]
    public required TrendlineType Type { get; init; }
}

/// <summary>Changes a trendline (spec 16 section 12.3).</summary>
public sealed record SetTrendlineOperation : ChartTrendlineOperation
{
    /// <summary>Initializes the operation.</summary>
    public SetTrendlineOperation()
        : base("setTrendline")
    {
    }

    /// <summary>Gets the type.</summary>
    [JsonConverter(typeof(ChartTrendlineTypeConverter))]
    public TrendlineType? Type { get; init; }
}

/// <summary>Removes a trendline (spec 16 section 12.3).</summary>
public sealed record RemoveTrendlineOperation() : DeckOperation("removeTrendline")
{
    /// <summary>Gets the ref of the trendline.</summary>
    public required string Target { get; init; }
}

/// <summary>Sets or removes the error bars of a series (spec 16 section 12.3).</summary>
public sealed record SetErrorBarsOperation() : DeckOperation("setErrorBars")
{
    /// <summary>Gets the ref of the series.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the direction; y when left out.</summary>
    [JsonConverter(typeof(ChartErrorBarDirectionConverter))]
    public ErrorBarDirection? Direction { get; init; }

    /// <summary>Gets which sides show.</summary>
    [JsonConverter(typeof(ChartErrorBarTypeConverter))]
    public ErrorBarType? Type { get; init; }

    /// <summary>Gets how the length is found.</summary>
    [JsonConverter(typeof(ChartErrorBarValueTypeConverter))]
    public ErrorBarValueType? ValueType { get; init; }

    /// <summary>Gets the value, 0 or more.</summary>
    public double? Value { get; init; }

    /// <summary>Gets the lengths above, for the value type custom.</summary>
    public IReadOnlyList<double?>? Plus { get; init; }

    /// <summary>Gets the lengths below, for the value type custom.</summary>
    public IReadOnlyList<double?>? Minus { get; init; }

    /// <summary>Gets a value indicating whether the bars end without a cap.</summary>
    public bool? NoEndCap { get; init; }

    /// <summary>Gets the line.</summary>
    public LineSpecJson? Line { get; init; }

    /// <summary>Gets a value indicating whether the bars of the direction are removed.</summary>
    public bool Remove { get; init; }
}

internal static class TrendlineOperations
{
    private static readonly ConditionalWeakTable<DeckOperation, LineRequest> s_lines = [];

    public static void Validate(AddTrendlineOperation operation, ValidationContext context)
    {
        if (ReadLine(operation, operation.Line, context) && TryPath(context, operation.Target) is { } path && Is<ChartSeries>(context, path, operation.Target, "a series"))
        {
            _ = Trial(context, path, operation.Target, (chart, at, fault) => Add(operation, chart, at, fault));
        }
    }

    public static void Apply(AddTrendlineOperation operation, ApplyContext context)
    {
        Trendline? added = null;
        _ = Run(context, operation.Target, (chart, at, fault) => added = Add(operation, chart, at, fault));
        context.ReportCreated(added!.Ref);
    }

    public static void Validate(SetTrendlineOperation operation, ValidationContext context)
    {
        if (ReadLine(operation, operation.Line, context) && TryPath(context, operation.Target) is { } path && Is<Trendline>(context, path, operation.Target, "a trendline"))
        {
            _ = Trial(context, path, operation.Target, (chart, at, fault) => Change(operation, chart, at, fault));
        }
    }

    public static void Apply(SetTrendlineOperation operation, ApplyContext context)
    {
        _ = Run(context, operation.Target, (chart, at, fault) => Change(operation, chart, at, fault));
    }

    public static void Validate(RemoveTrendlineOperation operation, ValidationContext context)
    {
        if (TryPath(context, operation.Target) is { } path && Is<Trendline>(context, path, operation.Target, "a trendline"))
        {
            _ = Trial(context, path, operation.Target, static (chart, at, _) => Remove(chart, at));
        }
    }

    public static void Apply(RemoveTrendlineOperation operation, ApplyContext context)
    {
        var reference = ElementRef.Of(context.ResolveTarget<Trendline>(operation.Target));
        _ = Run(context, operation.Target, static (chart, at, _) => Remove(chart, at));
        context.ReportDeleted(reference);
    }

    public static void Validate(SetErrorBarsOperation operation, ValidationContext context)
    {
        if (ReadLine(operation, operation.Line, context) && TryPath(context, operation.Target) is { } path && Is<ChartSeries>(context, path, operation.Target, "a series"))
        {
            _ = Trial(context, path, operation.Target, (chart, at, fault) => Bars(operation, chart, at, fault));
        }
    }

    public static void Apply(SetErrorBarsOperation operation, ApplyContext context)
    {
        _ = Run(context, operation.Target, (chart, at, fault) => Bars(operation, chart, at, fault));
    }

    private static bool ReadLine(DeckOperation operation, LineSpecJson? line, ValidationContext context)
    {
        if (line is null)
        {
            return true;
        }

        int errors = context.Errors.Count;
        if (LineRequest.Parse(new SpecReader(context), line.Value, "/line") is { } request && context.Errors.Count == errors)
        {
            s_lines.AddOrUpdate(operation, request);
            return true;
        }

        return false;
    }

    private static void Line(DeckOperation operation, ChartElementFormat format)
    {
        if (s_lines.TryGetValue(operation, out LineRequest? request))
        {
            format.Line = request.Change(format.Line);
        }
    }

    private static void Remove(Chart chart, ChartPath path)
    {
        ChartSeries series = SeriesOf(chart, path);
        series.RemoveTrendline(series.Trendlines[path.Index]);
    }

    private static Trendline? Add(AddTrendlineOperation operation, Chart chart, ChartPath path, ChartFault fault)
    {
        Trendline trendline = SeriesOf(chart, path).AddTrendline(operation.Type);
        return Set(operation, trendline, fault) ? trendline : null;
    }

    private static void Change(SetTrendlineOperation operation, Chart chart, ChartPath path, ChartFault fault)
    {
        Trendline trendline = SeriesOf(chart, path).Trendlines[path.Index];
        trendline.Type = operation.Type ?? trendline.Type;
        _ = Set(operation, trendline, fault);
    }

    private static bool Set(ChartTrendlineOperation operation, Trendline trendline, ChartFault fault)
    {
        if (operation.Order is { } order)
        {
            if (order is < 2 or > 6 || trendline.Type != TrendlineType.Polynomial)
            {
                fault(ChartErrorCodes.OutOfRange, "/order", "The order, from 2 to 6, is of a polynomial trendline.", "2 to 6 on a polynomial", Say($"{order}"));
                return false;
            }

            trendline.Order = order;
        }

        if (operation.Period is { } period)
        {
            if (period is < 2 or > 255 || trendline.Type != TrendlineType.MovingAverage)
            {
                fault(ChartErrorCodes.OutOfRange, "/period", "The period, from 2 to 255, is of a moving average.", "2 to 255 on a moving average", Say($"{period}"));
                return false;
            }

            trendline.Period = period;
        }

        if (operation.Forward < 0 || operation.Backward < 0)
        {
            fault(ChartErrorCodes.OutOfRange, operation.Forward < 0 ? "/forward" : "/backward", "The forecast is 0 or more.", "0 or more");
            return false;
        }

        trendline.Forward = operation.Forward ?? trendline.Forward;
        trendline.Backward = operation.Backward ?? trendline.Backward;
        trendline.Intercept = operation.Intercept ?? trendline.Intercept;
        trendline.DisplayEquation = operation.DisplayEquation ?? trendline.DisplayEquation;
        trendline.DisplayRSquared = operation.DisplayRSquared ?? trendline.DisplayRSquared;
        trendline.Name = operation.Name ?? trendline.Name;
        Line(operation, trendline.Format);
        return true;
    }

    private static void Bars(SetErrorBarsOperation operation, Chart chart, ChartPath path, ChartFault fault)
    {
        ChartSeries series = SeriesOf(chart, path);
        ErrorBarDirection direction = operation.Direction ?? ErrorBarDirection.Y;
        if (operation.Remove)
        {
            series.RemoveErrorBars(direction);
            return;
        }

        if (operation.Value < 0)
        {
            fault(ChartErrorCodes.OutOfRange, "/value", "The value of error bars is 0 or more.", "0 or more", Say($"{operation.Value}"));
            return;
        }

        ErrorBars? present = series.ErrorBars.FirstOrDefault(bars => bars.Direction == direction);
        ErrorBarValueType valueType = operation.ValueType ?? (operation.Plus is not null || operation.Minus is not null ? ErrorBarValueType.Custom : present?.ValueType ?? ErrorBarValueType.Fixed);
        ErrorBars bars = present is null || present.ValueType != valueType || operation.Value is not null
            ? series.SetErrorBars(direction, valueType, operation.Value ?? present?.Value ?? 1)
            : present;
        bars.Type = operation.Type ?? bars.Type;
        bars.NoEndCap = operation.NoEndCap ?? bars.NoEndCap;
        if (operation.Plus is not null || operation.Minus is not null)
        {
            if (valueType != ErrorBarValueType.Custom)
            {
                fault(ChartErrorCodes.DataShapeInvalid, "/valueType", "plus and minus belong to the value type custom.", "custom");
                return;
            }

            bars.SetCustomValues(operation.Plus, operation.Minus);
        }

        Line(operation, bars.Format);
    }
}

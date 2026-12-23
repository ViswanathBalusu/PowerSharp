// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Charts;
using static PowerSharp.AgentInterface.Operations.Charts.ChartOperationChecks;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>The marker of a series or of a point.</summary>
public sealed record ChartMarkerJson
{
    /// <summary>Gets the symbol, such as <c>circle</c> or <c>none</c>.</summary>
    [JsonConverter(typeof(ChartMarkerSymbolConverter))]
    public MarkerSymbol? Symbol { get; init; }

    /// <summary>Gets the size in points from 2 to 72.</summary>
    public int? Size { get; init; }

    /// <summary>Gets the fill.</summary>
    public FillSpecJson? Fill { get; init; }

    /// <summary>Gets the outline.</summary>
    public LineSpecJson? Line { get; init; }
}

/// <summary>Formats a series (spec 16 section 12.3).</summary>
public sealed record SetSeriesFormatOperation() : DeckOperation("setSeriesFormat")
{
    /// <summary>Gets the ref of the series.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the fill.</summary>
    public FillSpecJson? Fill { get; init; }

    /// <summary>Gets the line.</summary>
    public LineSpecJson? Line { get; init; }

    /// <summary>Gets the marker.</summary>
    public ChartMarkerJson? Marker { get; init; }

    /// <summary>Gets a value indicating whether the line is smooth.</summary>
    public bool? Smooth { get; init; }

    /// <summary>Gets a value indicating whether negative values show the inverted fill.</summary>
    public bool? InvertIfNegative { get; init; }

    /// <summary>Gets the color of negative values.</summary>
    public ColorValueJson? InvertedFill { get; init; }

    /// <summary>Gets how far slices are pulled out, from 0 to 400 percent.</summary>
    public int? Explosion { get; init; }

    /// <summary>Gets the shape of 3-D bars.</summary>
    [JsonConverter(typeof(ChartBarShapeConverter))]
    public BarShape? Shape { get; init; }
}

/// <summary>Formats one point (spec 16 section 12.3).</summary>
public sealed record SetPointFormatOperation() : DeckOperation("setPointFormat")
{
    /// <summary>Gets the ref of the point.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the fill.</summary>
    public FillSpecJson? Fill { get; init; }

    /// <summary>Gets the line.</summary>
    public LineSpecJson? Line { get; init; }

    /// <summary>Gets the marker.</summary>
    public ChartMarkerJson? Marker { get; init; }

    /// <summary>Gets a value indicating whether a negative value shows the inverted fill.</summary>
    public bool? InvertIfNegative { get; init; }

    /// <summary>Gets how far the slice is pulled out, from 0 to 400 percent.</summary>
    public int? Explosion { get; init; }

    /// <summary>Gets a value indicating whether the format of the point is removed first.</summary>
    public bool Clear { get; init; }

    /// <summary>Gets the value that the point is expected to hold (FR-CHM-430).</summary>
    public GuardValue? ExpectValue { get; init; }
}

internal sealed record ChartFormatRequest(FillRequest? Fill, LineRequest? Line, FillRequest? MarkerFill, LineRequest? MarkerLine)
{
    /// <summary>Reads the fills and lines of an operation; errors are reported.</summary>
    public static ChartFormatRequest? Parse(ValidationContext context, FillSpecJson? fill, LineSpecJson? line, ChartMarkerJson? marker)
    {
        int errors = context.Errors.Count;
        var reader = new SpecReader(context);
        var request = new ChartFormatRequest(
            Read(reader, fill, "/fill"),
            line is null ? null : LineRequest.Parse(reader, line.Value, "/line"),
            Read(reader, marker?.Fill, "/marker/fill"),
            marker?.Line is { } outline ? LineRequest.Parse(reader, outline.Value, "/marker/line") : null);
        return context.Errors.Count == errors ? request : null;
    }

    private static FillRequest? Read(SpecReader reader, FillSpecJson? fill, string pointer)
    {
        return fill is null ? null : FillRequest.Parse(reader, fill.Value, pointer, FillUse.Line);
    }

    public void ApplyTo(ChartElementFormat format)
    {
        if (Fill is not null)
        {
            format.Fill = Fill.Fill;
        }

        if (Line is not null)
        {
            format.Line = Line.Change(format.Line);
        }
    }

    public bool Marker(Marker marker, ChartMarkerJson given, ChartFault fault)
    {
        if (given.Size is { } size && size is < 2 or > 72)
        {
            fault(ChartErrorCodes.OutOfRange, "/marker/size", "The size of a marker is from 2 to 72 points.", "2 to 72", Say($"{size}"));
            return false;
        }

        marker.Symbol = given.Symbol ?? marker.Symbol;
        marker.Size = given.Size ?? marker.Size;
        if (MarkerFill is not null)
        {
            marker.Format.Fill = MarkerFill.Fill;
        }

        if (MarkerLine is not null)
        {
            marker.Format.Line = MarkerLine.Change(marker.Format.Line);
        }

        return true;
    }
}

internal static class FormatOperations
{
    private static readonly ConditionalWeakTable<DeckOperation, ChartFormatRequest> s_parsed = [];

    public static void Validate(SetSeriesFormatOperation operation, ValidationContext context)
    {
        if (ChartFormatRequest.Parse(context, operation.Fill, operation.Line, operation.Marker) is not { } request)
        {
            return;
        }

        s_parsed.AddOrUpdate(operation, request);
        if (TryPath(context, operation.Target) is { } path && Is<ChartSeries>(context, path, operation.Target, "a series"))
        {
            _ = Trial(context, path, operation.Target, (chart, at, fault) => Edit(operation, request, chart, at, fault));
        }
    }

    public static void Apply(SetSeriesFormatOperation operation, ApplyContext context)
    {
        ChartFormatRequest request = Parsed(operation);
        _ = Run(context, operation.Target, (chart, at, fault) => Edit(operation, request, chart, at, fault));
    }

    public static void Validate(SetPointFormatOperation operation, ValidationContext context)
    {
        if (ChartFormatRequest.Parse(context, operation.Fill, operation.Line, operation.Marker) is not { } request)
        {
            return;
        }

        s_parsed.AddOrUpdate(operation, request);
        if (TryPath(context, operation.Target) is not { } path || !Is<ChartDataPoint>(context, path, operation.Target, "a point"))
        {
            return;
        }

        ChartValue current = SeriesOf(path.Chart, path).Values[path.Point];
        if (context.CheckExpectValue(
            operation.ExpectValue,
            current.Kind == ChartValueKind.Number ? GuardValue.FromNumber(current.Number) : current.Kind == ChartValueKind.Blank ? GuardValue.Null : GuardValue.FromText(current.Text),
            "/expectValue",
            operation.Target))
        {
            _ = Trial(context, path, operation.Target, (chart, at, fault) => Edit(operation, request, chart, at, fault));
        }
    }

    public static void Apply(SetPointFormatOperation operation, ApplyContext context)
    {
        ChartFormatRequest request = Parsed(operation);
        _ = Run(context, operation.Target, (chart, at, fault) => Edit(operation, request, chart, at, fault));
    }

    private static ChartFormatRequest Parsed(DeckOperation operation)
    {
        return s_parsed.TryGetValue(operation, out ChartFormatRequest? request) ? request : throw new System.InvalidOperationException("The format was not parsed.");
    }

    private static bool Explosion(int? percent, ChartSeries series, ChartFault fault)
    {
        if (percent is null)
        {
            return true;
        }

        if (percent is < 0 or > 400)
        {
            fault(ChartErrorCodes.OutOfRange, "/explosion", "The explosion is from 0 to 400 percent.", "0 to 400", Say($"{percent}"));
            return false;
        }

        if (series.Group.Kind is not (ChartGroupKind.Pie or ChartGroupKind.Doughnut or ChartGroupKind.OfPie))
        {
            fault(ChartErrorCodes.NotSupportedByKind, "/explosion", "Only pie and doughnut slices are pulled out.", "a pie or doughnut series");
            return false;
        }

        return true;
    }

    private static bool Markers(ChartSeries series, ChartMarkerJson? marker, ChartFault fault)
    {
        if (marker is null || series.Group.Kind is ChartGroupKind.Line or ChartGroupKind.Scatter or ChartGroupKind.Radar or ChartGroupKind.Stock)
        {
            return true;
        }

        fault(ChartErrorCodes.NotSupportedByKind, "/marker", "Only line, scatter, radar and stock series have markers.", "a series with markers");
        return false;
    }

    private static void Edit(SetSeriesFormatOperation operation, ChartFormatRequest request, Chart chart, ChartPath path, ChartFault fault)
    {
        ChartSeries series = SeriesOf(chart, path);
        if (!Explosion(operation.Explosion, series, fault) || !Markers(series, operation.Marker, fault))
        {
            return;
        }

        if (operation.Shape is not null && series.Group is not BarChartGroup { Is3D: true })
        {
            fault(ChartErrorCodes.NotSupportedByKind, "/shape", "Only 3-D bars have a shape.", "a 3-D bar series");
            return;
        }

        if (operation.Smooth is not null && series.Group.Kind is not (ChartGroupKind.Line or ChartGroupKind.Scatter))
        {
            fault(ChartErrorCodes.NotSupportedByKind, "/smooth", "Only line and scatter series can be smooth.", "a line or scatter series");
            return;
        }

        request.ApplyTo(series.Format);
        if (operation.Marker is { } marker && !request.Marker(series.GetOrCreateMarker(), marker, fault))
        {
            return;
        }

        if (operation.Smooth is { } smoothGiven)
        {
            series.Smooth = smoothGiven;
        }

        if (operation.InvertIfNegative is { } invertIfNegativeGiven)
        {
            series.InvertIfNegative = invertIfNegativeGiven;
        }

        if (operation.InvertedFill?.Color is { } inverted)
        {
            series.InvertedFillColor = inverted;
        }

        if (operation.Explosion is { } explosionGiven)
        {
            series.Explosion = explosionGiven;
        }

        if (operation.Shape is { } shapeGiven)
        {
            series.Shape = shapeGiven;
        }
    }

    private static void Edit(SetPointFormatOperation operation, ChartFormatRequest request, Chart chart, ChartPath path, ChartFault fault)
    {
        ChartSeries series = SeriesOf(chart, path);
        if (!Explosion(operation.Explosion, series, fault) || !Markers(series, operation.Marker, fault))
        {
            return;
        }

        if (operation.Clear)
        {
            series.ClearPointFormat(path.Point);
        }

        if (operation is { Fill: null, Line: null, Marker: null, InvertIfNegative: null, Explosion: null })
        {
            return;
        }

        DataPointFormat point = series.GetOrCreatePointFormat(path.Point);
        request.ApplyTo(point.Format);
        if (operation.Marker is { } marker && !request.Marker(point.GetOrCreateMarker(), marker, fault))
        {
            return;
        }

        if (operation.InvertIfNegative is { } invertIfNegativeGiven)
        {
            point.InvertIfNegative = invertIfNegativeGiven;
        }

        if (operation.Explosion is { } explosionGiven)
        {
            point.Explosion = explosionGiven;
        }
    }
}

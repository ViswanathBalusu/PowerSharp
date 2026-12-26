// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Threading;

namespace PowerSharp.AgentInterface.Operations.Charts;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AddChartOperation))]
[JsonSerializable(typeof(ApplyChartSummaryOperation))]
[JsonSerializable(typeof(SetChartDataOperation))]
[JsonSerializable(typeof(SetPointValueOperation))]
[JsonSerializable(typeof(AddSeriesOperation))]
[JsonSerializable(typeof(DeleteSeriesOperation))]
[JsonSerializable(typeof(MoveSeriesOperation))]
[JsonSerializable(typeof(SetChartTypeOperation))]
[JsonSerializable(typeof(SetSeriesTypeOperation))]
[JsonSerializable(typeof(SetChartTitleOperation))]
[JsonSerializable(typeof(SetLegendOperation))]
[JsonSerializable(typeof(SetAxisOperation))]
[JsonSerializable(typeof(SetDataLabelsOperation))]
[JsonSerializable(typeof(SetWorkbookCellsOperation))]
[JsonSerializable(typeof(SwitchRowColumnOperation))]
[JsonSerializable(typeof(LinkExternalWorkbookOperation))]
[JsonSerializable(typeof(EmbedWorkbookOperation))]
[JsonSerializable(typeof(SetChartStyleOperation))]
[JsonSerializable(typeof(SetChartExOptionsOperation))]
[JsonSerializable(typeof(RefreshChartDataOperation))]
[JsonSerializable(typeof(SetSeriesFormatOperation))]
[JsonSerializable(typeof(SetPointFormatOperation))]
[JsonSerializable(typeof(AddTrendlineOperation))]
[JsonSerializable(typeof(SetTrendlineOperation))]
[JsonSerializable(typeof(RemoveTrendlineOperation))]
[JsonSerializable(typeof(SetErrorBarsOperation))]
[JsonSerializable(typeof(SetChartLinesOperation))]
[JsonSerializable(typeof(SetDataTableOperation))]
[JsonSerializable(typeof(SetView3DOperation))]
[JsonSerializable(typeof(SetChartLayoutOperation))]
[JsonSerializable(typeof(SetChartTextOperation))]
[JsonSerializable(typeof(SetChartOptionsOperation))]
[JsonSerializable(typeof(AddChartShapeOperation))]
internal sealed partial class ChartOperationJsonContext : JsonSerializerContext;

/// <summary>Registers the chart operations (spec 16 section 12.3).</summary>
internal sealed class ChartOperationModule : IOperationModule
{
    private ChartOperationModule()
    {
    }

    public static ChartOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new ChartOperationModule());

    public string Name => "PowerSharp.Charts";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        Describe<AddChartOperation>("addChart", OperationFlags.None, ChartOperationJsonContext.Default.AddChartOperation, AddChartOperations.Validate, AddChartOperations.Apply),
        Describe<ApplyChartSummaryOperation>("applyChartSummary", OperationFlags.None, ChartOperationJsonContext.Default.ApplyChartSummaryOperation, ApplyChartSummaryOperations.Validate, ApplyChartSummaryOperations.Apply),
        Describe<SetChartDataOperation>("setChartData", OperationFlags.None, ChartOperationJsonContext.Default.SetChartDataOperation, SetChartDataOperations.Validate, SetChartDataOperations.Apply),
        Describe<SetPointValueOperation>("setPointValue", OperationFlags.None, ChartOperationJsonContext.Default.SetPointValueOperation, SetPointValueOperations.Validate, SetPointValueOperations.Apply),
        Describe<AddSeriesOperation>("addSeries", OperationFlags.None, ChartOperationJsonContext.Default.AddSeriesOperation, SeriesOperations.Validate, SeriesOperations.Apply),
        Describe<DeleteSeriesOperation>("deleteSeries", OperationFlags.Destructive, ChartOperationJsonContext.Default.DeleteSeriesOperation, SeriesOperations.Validate, SeriesOperations.Apply),
        Describe<MoveSeriesOperation>("moveSeries", OperationFlags.None, ChartOperationJsonContext.Default.MoveSeriesOperation, SeriesOperations.Validate, SeriesOperations.Apply),
        Describe<SetChartTypeOperation>("setChartType", OperationFlags.None, ChartOperationJsonContext.Default.SetChartTypeOperation, SetChartTypeOperations.Validate, SetChartTypeOperations.Apply),
        Describe<SetSeriesTypeOperation>("setSeriesType", OperationFlags.None, ChartOperationJsonContext.Default.SetSeriesTypeOperation, SetSeriesTypeOperations.Validate, SetSeriesTypeOperations.Apply),
        Describe<SetChartTitleOperation>("setChartTitle", OperationFlags.None, ChartOperationJsonContext.Default.SetChartTitleOperation, SetChartTitleOperations.Validate, SetChartTitleOperations.Apply),
        Describe<SetLegendOperation>("setLegend", OperationFlags.None, ChartOperationJsonContext.Default.SetLegendOperation, SetLegendOperations.Validate, SetLegendOperations.Apply),
        Describe<SetAxisOperation>("setAxis", OperationFlags.None, ChartOperationJsonContext.Default.SetAxisOperation, SetAxisOperations.Validate, SetAxisOperations.Apply),
        Describe<SetDataLabelsOperation>("setDataLabels", OperationFlags.None, ChartOperationJsonContext.Default.SetDataLabelsOperation, SetDataLabelsOperations.Validate, SetDataLabelsOperations.Apply),
        Describe<SetWorkbookCellsOperation>("setWorkbookCells", OperationFlags.None, ChartOperationJsonContext.Default.SetWorkbookCellsOperation, WorkbookOperations.Validate, WorkbookOperations.Apply),
        Describe<SwitchRowColumnOperation>("switchRowColumn", OperationFlags.None, ChartOperationJsonContext.Default.SwitchRowColumnOperation, WorkbookOperations.Validate, WorkbookOperations.Apply),
        Describe<LinkExternalWorkbookOperation>("linkExternalWorkbook", OperationFlags.None, ChartOperationJsonContext.Default.LinkExternalWorkbookOperation, WorkbookLinkOperations.Validate, WorkbookLinkOperations.Apply),
        Describe<EmbedWorkbookOperation>("embedWorkbook", OperationFlags.None, ChartOperationJsonContext.Default.EmbedWorkbookOperation, WorkbookLinkOperations.Validate, WorkbookLinkOperations.Apply),
        Describe<RefreshChartDataOperation>("refreshChartData", OperationFlags.None, ChartOperationJsonContext.Default.RefreshChartDataOperation, WorkbookLinkOperations.Validate, WorkbookLinkOperations.Apply),
        Describe<SetChartStyleOperation>("setChartStyle", OperationFlags.None, ChartOperationJsonContext.Default.SetChartStyleOperation, StyleOperations.Validate, StyleOperations.Apply),
        Describe<SetChartExOptionsOperation>("setChartExOptions", OperationFlags.None, ChartOperationJsonContext.Default.SetChartExOptionsOperation, ExtendedOptionOperations.Validate, ExtendedOptionOperations.Apply),
        Describe<SetSeriesFormatOperation>("setSeriesFormat", OperationFlags.None, ChartOperationJsonContext.Default.SetSeriesFormatOperation, FormatOperations.Validate, FormatOperations.Apply),
        Describe<SetPointFormatOperation>("setPointFormat", OperationFlags.None, ChartOperationJsonContext.Default.SetPointFormatOperation, FormatOperations.Validate, FormatOperations.Apply),
        Describe<AddTrendlineOperation>("addTrendline", OperationFlags.None, ChartOperationJsonContext.Default.AddTrendlineOperation, TrendlineOperations.Validate, TrendlineOperations.Apply),
        Describe<SetTrendlineOperation>("setTrendline", OperationFlags.None, ChartOperationJsonContext.Default.SetTrendlineOperation, TrendlineOperations.Validate, TrendlineOperations.Apply),
        Describe<RemoveTrendlineOperation>("removeTrendline", OperationFlags.Destructive, ChartOperationJsonContext.Default.RemoveTrendlineOperation, TrendlineOperations.Validate, TrendlineOperations.Apply),
        Describe<SetErrorBarsOperation>("setErrorBars", OperationFlags.None, ChartOperationJsonContext.Default.SetErrorBarsOperation, TrendlineOperations.Validate, TrendlineOperations.Apply),
        Describe<SetChartLinesOperation>("setChartLines", OperationFlags.None, ChartOperationJsonContext.Default.SetChartLinesOperation, DecorationOperations.Validate, DecorationOperations.Apply),
        Describe<SetDataTableOperation>("setDataTable", OperationFlags.None, ChartOperationJsonContext.Default.SetDataTableOperation, DecorationOperations.Validate, DecorationOperations.Apply),
        Describe<SetView3DOperation>("setView3D", OperationFlags.None, ChartOperationJsonContext.Default.SetView3DOperation, DecorationOperations.Validate, DecorationOperations.Apply),
        Describe<SetChartLayoutOperation>("setChartLayout", OperationFlags.None, ChartOperationJsonContext.Default.SetChartLayoutOperation, LayoutOptionOperations.Validate, LayoutOptionOperations.Apply),
        Describe<SetChartTextOperation>("setChartText", OperationFlags.None, ChartOperationJsonContext.Default.SetChartTextOperation, LayoutOptionOperations.Validate, LayoutOptionOperations.Apply),
        Describe<SetChartOptionsOperation>("setChartOptions", OperationFlags.None, ChartOperationJsonContext.Default.SetChartOptionsOperation, LayoutOptionOperations.Validate, LayoutOptionOperations.Apply),
        Describe<AddChartShapeOperation>("addChartShape", OperationFlags.None, ChartOperationJsonContext.Default.AddChartShapeOperation, AddChartShapeOperations.Validate, AddChartShapeOperations.Apply),
    ];

    private static OperationDescriptor<T> Describe<T>(string name, OperationFlags flags, JsonTypeInfo<T> type, OperationValidator<T> validate, OperationApplier<T> apply)
        where T : DeckOperation
    {
        return new OperationDescriptor<T>(name, "Charts", flags, type, () => Schema(name), validate, apply);
    }

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? schema)
            ? JsonElement.Parse(schema)
            : throw new InvalidOperationException("The schema of the operation " + name + " is not embedded.");
    }
}

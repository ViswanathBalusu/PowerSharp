// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Charts;

namespace PowerSharp.AgentInterface.Operations.Charts;

internal sealed class ChartAxisGroupConverter() : JsonStringEnumConverter<AxisGroup>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartLegendPositionConverter() : JsonStringEnumConverter<LegendPosition>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartDataLabelPositionConverter() : JsonStringEnumConverter<DataLabelPosition>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartTickLabelPositionConverter() : JsonStringEnumConverter<TickLabelPosition>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartTickMarkConverter() : JsonStringEnumConverter<TickMark>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartTimeUnitConverter() : JsonStringEnumConverter<TimeUnit>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartAxisPositionConverter() : JsonStringEnumConverter<AxisPosition>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartMarkerSymbolConverter() : JsonStringEnumConverter<MarkerSymbol>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartBarShapeConverter() : JsonStringEnumConverter<BarShape>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartTrendlineTypeConverter() : JsonStringEnumConverter<TrendlineType>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartErrorBarDirectionConverter() : JsonStringEnumConverter<ErrorBarDirection>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartErrorBarTypeConverter() : JsonStringEnumConverter<ErrorBarType>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartErrorBarValueTypeConverter() : JsonStringEnumConverter<ErrorBarValueType>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartBlanksDisplayConverter() : JsonStringEnumConverter<BlanksDisplay>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartBubbleSizeConverter() : JsonStringEnumConverter<BubbleSizeRepresents>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartRadarStyleConverter() : JsonStringEnumConverter<RadarStyle>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartScatterStyleConverter() : JsonStringEnumConverter<ScatterStyle>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartOfPieTypeConverter() : JsonStringEnumConverter<OfPieType>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartOfPieSplitConverter() : JsonStringEnumConverter<OfPieSplitType>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartSeriesMatchConverter() : JsonStringEnumConverter<ChartSeriesMatch>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartBinModeConverter() : JsonStringEnumConverter<HistogramBinMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartBinClosureConverter() : JsonStringEnumConverter<BinIntervalClosure>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartQuartileConverter() : JsonStringEnumConverter<QuartileMethod>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartParentLabelConverter() : JsonStringEnumConverter<ParentLabelLayout>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartRegionLabelConverter() : JsonStringEnumConverter<RegionLabelLayout>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartProjectionConverter() : JsonStringEnumConverter<RegionMapProjection>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ChartMapAreaConverter() : JsonStringEnumConverter<RegionMapArea>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

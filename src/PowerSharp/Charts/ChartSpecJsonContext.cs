// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace PowerSharp.Charts;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, UseStringEnumConverter = true)]
[JsonSerializable(typeof(ChartSpec))]
[JsonSerializable(typeof(ChartSummary))]
[JsonSerializable(typeof(ChartRecommendation))]
[JsonSerializable(typeof(ChartDataShape))]
[JsonSerializable(typeof(ChartBindingResult))]
internal sealed partial class ChartSpecJsonContext : JsonSerializerContext;

/// <summary>The source generated JSON contracts of the chart records (IR-CHM-007).</summary>
public static class ChartSerialization
{
    /// <summary>Gets the contract of <see cref="ChartSpec"/>.</summary>
    public static JsonTypeInfo<ChartSpec> Spec => ChartSpecJsonContext.Default.ChartSpec;

    /// <summary>Gets the contract of <see cref="ChartSummary"/>.</summary>
    public static JsonTypeInfo<ChartSummary> Summary => ChartSpecJsonContext.Default.ChartSummary;

    /// <summary>Gets the contract of <see cref="ChartRecommendation"/>.</summary>
    public static JsonTypeInfo<ChartRecommendation> Recommendation => ChartSpecJsonContext.Default.ChartRecommendation;

    /// <summary>Gets the contract of <see cref="ChartDataShape"/>.</summary>
    public static JsonTypeInfo<ChartDataShape> DataShape => ChartSpecJsonContext.Default.ChartDataShape;

    /// <summary>Gets the contract of <see cref="ChartBindingResult"/>.</summary>
    public static JsonTypeInfo<ChartBindingResult> BindingResult => ChartSpecJsonContext.Default.ChartBindingResult;
}

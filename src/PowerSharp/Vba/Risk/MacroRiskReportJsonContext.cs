// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.Vba.Risk;

/// <summary>
/// The source-generated JSON contract of the macro risk report (spec 33 FR-VBA-168): it writes <see cref="MacroRiskReport"/> with its
/// summary and findings without reflection, so it is safe for NativeAOT and trimming.
/// </summary>
/// <remarks>
/// Property names are camelCase and appear in the declaration order of the members; a property that is <see langword="null"/> is written
/// as JSON <c>null</c>, so every object has all its keys; <see cref="MacroCategory"/> and <see cref="MacroSeverity"/> are their
/// camelCase names. The output has no insignificant white space and the same report always gives the same text. The context is internal,
/// like the other contracts of the library; <see cref="MacroRiskReport.ToJson"/> is its public door, and its type information
/// (<c>MacroRiskReportJsonContext.Default.MacroRiskReport</c>) goes to a schema generator or to the SARIF writer of chapter 40
/// unchanged.
/// </remarks>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectNullableAnnotations = true,
    Converters = [typeof(MacroRiskReportJsonContext.CategoryConverter), typeof(MacroRiskReportJsonContext.SeverityConverter)])]
[JsonSerializable(typeof(MacroRiskReport))]
internal sealed partial class MacroRiskReportJsonContext : JsonSerializerContext
{
    /// <summary>Writes a <see cref="MacroCategory"/> as its camelCase name.</summary>
    internal sealed class CategoryConverter : JsonStringEnumConverter<MacroCategory>
    {
        public CategoryConverter()
            : base(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
        {
        }
    }

    /// <summary>Writes a <see cref="MacroSeverity"/> as its camelCase name.</summary>
    internal sealed class SeverityConverter : JsonStringEnumConverter<MacroSeverity>
    {
        public SeverityConverter()
            : base(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
        {
        }
    }
}

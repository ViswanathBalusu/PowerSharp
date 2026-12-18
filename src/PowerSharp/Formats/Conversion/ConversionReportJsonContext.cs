// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.Formats.Conversion;

/// <summary>
/// The source-generated JSON contract of the conversion report (spec 22 IR-PPT-002, FR-PPT-505): it reads and writes
/// <see cref="ConversionReport"/> and <see cref="ConversionLoss"/> without reflection, so it is safe for NativeAOT and trimming.
/// </summary>
/// <remarks>
/// <para>
/// Property names are camelCase and appear in the declaration order of the members; a property that is <see langword="null"/> is written as JSON
/// <c>null</c>, so every object has all its keys. <see cref="ConversionLossKind"/> and <see cref="LossSeverity"/> are their camelCase tokens,
/// <see cref="DocumentFormat"/> is its camelCase name (<c>ppt</c>, <c>pptx</c>, <c>odp</c>), and an element ref is its canonical string. The
/// output has no insignificant white space, and the same report always gives the same text. A missing property is an error when a report is read.
/// </para>
/// <para>
/// The context is internal, like the other contracts of the library; <see cref="ConversionReport.ToJson"/> and
/// <see cref="ConversionReport.FromJson(string)"/> are its public door. Its type information
/// (<c>ConversionReportJsonContext.Default.ConversionReport</c>) goes to the schema generator of the agent interface unchanged, which publishes
/// the <c>conversion-report</c> schema (FR-PPT-505).
/// </para>
/// </remarks>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    Converters = [typeof(ConversionReportJsonContext.FormatConverter)])]
[JsonSerializable(typeof(ConversionReport))]
[JsonSerializable(typeof(ConversionLoss))]
internal sealed partial class ConversionReportJsonContext : JsonSerializerContext
{
    /// <summary>Writes a <see cref="DocumentFormat"/> as its camelCase name.</summary>
    internal sealed class FormatConverter : JsonStringEnumConverter<DocumentFormat>
    {
        public FormatConverter()
            : base(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
        {
        }
    }
}

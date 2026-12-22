// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using PowerSharp.Primitives.Progress;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// The source-generated JSON contracts of diagnostics, progress and resource requests (SR-DIA-008), for the CLI, the MCP server and
/// agent tools, which serialize them without reflection. Members are camelCase, enumerations are their camelCase names, a
/// <see cref="DiagnosticCode"/> is its text and a member without a value is left out.
/// </summary>
public static class DiagnosticsJson
{
    /// <summary>Gets the contract of <see cref="Diagnostics.Diagnostic"/>.</summary>
    public static JsonTypeInfo<Diagnostic> Diagnostic => DiagnosticsJsonContext.Default.Diagnostic;

    /// <summary>Gets the contract of <see cref="Diagnostics.DiagnosticSummary"/>.</summary>
    public static JsonTypeInfo<DiagnosticSummary> DiagnosticSummary => DiagnosticsJsonContext.Default.DiagnosticSummary;

    /// <summary>Gets the contract of <see cref="Progress.ProgressInfo"/>.</summary>
    public static JsonTypeInfo<ProgressInfo> ProgressInfo => DiagnosticsJsonContext.Default.ProgressInfo;

    /// <summary>Gets the contract of <see cref="Resources.ResourceRequest"/>.</summary>
    public static JsonTypeInfo<ResourceRequest> ResourceRequest => DiagnosticsJsonContext.Default.ResourceRequest;
}

/// <summary>The generated context behind <see cref="DiagnosticsJson"/>.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    RespectNullableAnnotations = true,
    Converters =
    [
        typeof(DiagnosticCodeJsonConverter),
        typeof(CamelCaseEnumConverter<DiagnosticSeverity>),
        typeof(CamelCaseEnumConverter<DiagnosticCategory>),
        typeof(CamelCaseEnumConverter<ProgressPhase>),
        typeof(CamelCaseEnumConverter<ProgressUnit>),
        typeof(CamelCaseEnumConverter<ResourceKind>),
        typeof(CamelCaseEnumConverter<ResourcePurpose>),
    ])]
[JsonSerializable(typeof(Diagnostic))]
[JsonSerializable(typeof(DiagnosticSummary))]
[JsonSerializable(typeof(ProgressInfo))]
[JsonSerializable(typeof(ResourceRequest))]
internal sealed partial class DiagnosticsJsonContext : JsonSerializerContext;

/// <summary>Writes an enumeration as the camelCase name of its value and reads only names.</summary>
internal sealed class CamelCaseEnumConverter<TEnum> : JsonStringEnumConverter<TEnum>
    where TEnum : struct, Enum
{
    public CamelCaseEnumConverter()
        : base(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
    {
    }
}

/// <summary>Writes a diagnostic code as its text, for example <c>PS0401</c>.</summary>
internal sealed class DiagnosticCodeJsonConverter : JsonConverter<DiagnosticCode>
{
    public override DiagnosticCode Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.TokenType == JsonTokenType.String && DiagnosticCode.TryParse(reader.GetString(), null, out DiagnosticCode code)
            ? code
            : throw new JsonException("A diagnostic code is PS and four digits, PSA and four digits or PSL and four digits.");
    }

    public override void Write(Utf8JsonWriter writer, DiagnosticCode value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.Value);
    }
}

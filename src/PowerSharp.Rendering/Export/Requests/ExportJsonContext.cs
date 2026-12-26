// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Export.Requests;

/// <summary>The source-generated metadata of <see cref="ExportRequest"/>.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    GenerationMode = JsonSourceGenerationMode.Metadata,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    Converters =
    [
        typeof(ExportRequestJson.Names<ExportLayoutKind>), typeof(ExportRequestJson.Names<ExportHandoutOrder>),
        typeof(ExportRequestJson.Names<ExportNotesPosition>), typeof(ExportRequestJson.Names<ExportCommentsPosition>),
        typeof(ExportRequestJson.Names<HiddenDataTableMode>),
    ])]
[JsonSerializable(typeof(ExportRequest))]
internal sealed partial class ExportJsonContext : JsonSerializerContext;

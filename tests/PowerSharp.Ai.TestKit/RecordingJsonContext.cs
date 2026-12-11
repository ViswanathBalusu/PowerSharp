// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Serialization;

namespace PowerSharp.Ai.TestKit;

/// <summary>The source-generated System.Text.Json metadata of the recording format (no reflection, so it also works in trimmed test hosts).</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    NumberHandling = JsonNumberHandling.Strict)]
[JsonSerializable(typeof(RecordingDocument))]
internal sealed partial class RecordingJsonContext : JsonSerializerContext
{
}

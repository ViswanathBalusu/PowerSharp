// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Serialization;
using PowerSharp.Rendering.Vision;
using PowerSharp.Shapes;

namespace PowerSharp.Agents;

/// <summary>The JSON contract of <see cref="HitMap"/>: camelCase, with the kinds in the words of the views of agents, and without any text of the deck.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    GenerationMode = JsonSourceGenerationMode.Metadata,
    Converters = [typeof(StateNameConverter<MarkScope>), typeof(StateNameConverter<ShapeKind>)])]
[JsonSerializable(typeof(HitMap))]
internal sealed partial class HitMapJsonContext : JsonSerializerContext;

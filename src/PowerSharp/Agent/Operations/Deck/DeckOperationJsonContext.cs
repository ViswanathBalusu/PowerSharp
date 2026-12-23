// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Serialization;

namespace PowerSharp.AgentInterface.Operations.Deck;

/// <summary>The serialization metadata of the deck operations.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SetPropertiesOperation))]
[JsonSerializable(typeof(SetSlideSizeOperation))]
[JsonSerializable(typeof(ResizeSlidesOperation))]
[JsonSerializable(typeof(SetFirstSlideNumberOperation))]
[JsonSerializable(typeof(SetPresentationSettingsOperation))]
[JsonSerializable(typeof(CustomPropertyType))]
internal sealed partial class DeckOperationJsonContext : JsonSerializerContext;

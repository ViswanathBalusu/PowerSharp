// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Deck;

namespace PowerSharp.AgentInterface.Contracts;

/// <summary>The JSON that the tool <c>previewReflow</c> of <c>PowerSharp.Rendering</c> answers beside its pictures (spec 40 FR-ENH-122). Its schema is published as <c>reflow-preview</c>.</summary>
internal sealed class ReflowPreviewContract
{
    /// <summary>The name of the schema document.</summary>
    internal const string SchemaName = "reflow-preview";

    public required long WidthEmu { get; init; }

    public required long HeightEmu { get; init; }

    [JsonConverter(typeof(SlideResizeModeConverter))]
    public required SlideResizeMode Mode { get; init; }

    public required IReadOnlyList<ReflowPreviewSlideContract> Slides { get; init; }

    public required IReadOnlyList<ReflowPreviewWarningContract> Warnings { get; init; }

    /// <summary>Writes a report as compact JSON.</summary>
    internal static string ToJson(ReflowPreviewContract report)
    {
        return JsonSerializer.Serialize(report, ReflowPreviewJsonContext.Default.ReflowPreviewContract);
    }

    /// <summary>Adds the descriptions of the schema.</summary>
    internal static SchemaConstraints AddTo(SchemaConstraints constraints)
    {
        return constraints.Combine(SchemaConstraints.Create(
            null,
            [
                Describe<ReflowPreviewContract>("widthEmu", "The width of the slides after the change."),
                Describe<ReflowPreviewContract>("heightEmu", "The height of the slides after the change."),
                Describe<ReflowPreviewContract>("slides", "The slides that were asked for, in the order of the pictures."),
                Describe<ReflowPreviewContract>("warnings", "What resizeSlides would report, such as PSA4007 for a shape that lies outside the slide or over a placeholder. They are about all slides."),
                Describe<ReflowPreviewSlideContract>("ref", "The slide."),
                Describe<ReflowPreviewSlideContract>("number", "The place of the slide in the deck, from 1."),
                Describe<ReflowPreviewSlideContract>("image", "The index of its picture, from 0."),
                Describe<ReflowPreviewSlideContract>("moved", "The shapes that get another place or size. The marks of the picture are on them."),
                Describe<ReflowPreviewWarningContract>("ref", "The shape that the warning is about."),
            ]));
    }

    private static SchemaConstraint Describe<T>(string property, string description)
    {
        return new SchemaConstraint(typeof(T), property, "{ \"description\": \"" + description + "\" }");
    }
}

/// <summary>A slide of the preview.</summary>
internal sealed class ReflowPreviewSlideContract
{
    public required string Ref { get; init; }

    public required int Number { get; init; }

    public required int Image { get; init; }

    public required IReadOnlyList<string> Moved { get; init; }
}

/// <summary>A warning of the operation.</summary>
internal sealed class ReflowPreviewWarningContract
{
    public required string Code { get; init; }

    public string? Ref { get; init; }

    public required string Message { get; init; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ReflowPreviewContract))]
internal sealed partial class ReflowPreviewJsonContext : JsonSerializerContext;

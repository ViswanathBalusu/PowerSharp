// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.AgentInterface.Builder;

/// <summary>What <see cref="DeckBuilder"/> made: the deck, or the reasons why there is none.</summary>
public sealed class DeckBuildResult
{
    internal DeckBuildResult(Presentation? presentation, BuildReport report)
    {
        Presentation = presentation;
        Report = report;
    }

    /// <summary>Gets the deck, which the caller disposes, or <see langword="null"/> when the build failed.</summary>
    public Presentation? Presentation { get; }

    /// <summary>Gets the report.</summary>
    public BuildReport Report { get; }
}

/// <summary>What the builder did with each slide of an outline (spec 38 section 9). Outline items are named by their JSON Pointer.</summary>
public sealed record BuildReport
{
    /// <summary>Gets the slides of the outline, in order; empty when the build failed.</summary>
    public IReadOnlyList<SlideBuildReport> Slides { get => field ?? []; init; }

    /// <summary>Gets why the build failed. <see cref="OpError.JsonPointer"/> points into the outline.</summary>
    public IReadOnlyList<OpError> Errors { get => field ?? []; init; }

    /// <summary>Gets what the deck shows in another way than the outline asks.</summary>
    public IReadOnlyList<OpError> Warnings { get => field ?? []; init; }

    /// <summary>Gets the lint findings of the deck, or <see langword="null"/> when the build failed.</summary>
    public LintReport? Lint { get; init; }

    /// <summary>Returns the report as compact JSON; the same report gives the same text.</summary>
    /// <returns>The JSON text.</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(BuildReportContract.From(this), BuildReportJsonContext.Default.BuildReportContract);
    }
}

/// <summary>One slide of the outline and the slides that it became.</summary>
public sealed record SlideBuildReport
{
    /// <summary>Gets the JSON Pointer of the slide in the outline.</summary>
    public required string Item { get; init; }

    /// <summary>Gets the kind, as given or judged from the content.</summary>
    public required SlideKind Kind { get; init; }

    /// <summary>Gets the slides: one, and its continuations.</summary>
    public IReadOnlyList<BuiltSlide> Slides { get => field ?? []; init; }
}

/// <summary>A slide that the builder made.</summary>
public sealed record BuiltSlide
{
    /// <summary>Gets the slide.</summary>
    public required ElementRef Ref { get; init; }

    /// <summary>Gets the layouts, best first; the slide uses the first one.</summary>
    public IReadOnlyList<LayoutScore> Layouts { get => field ?? []; init; }

    /// <summary>Gets the elements and the outline items they hold.</summary>
    public IReadOnlyList<BuiltElement> Elements { get => field ?? []; init; }

    /// <summary>Gets what was done with content that did not fit.</summary>
    public IReadOnlyList<OverflowAction> Overflow { get => field ?? []; init; }
}

/// <summary>An element that holds an item of the outline.</summary>
/// <param name="Item">The JSON Pointer of the item in the outline.</param>
/// <param name="Ref">The element.</param>
public sealed record BuiltElement(string Item, ElementRef Ref);

/// <summary>How well a layout suits a slide. A layout with a place for all content goes first and one with vertical text last; then the members decide in their order, then the order of the layouts.</summary>
public sealed record LayoutScore
{
    /// <summary>Gets the layout.</summary>
    public required ElementRef Layout { get; init; }

    /// <summary>Gets its name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets a value indicating whether the usage hint of the layout matches the kind of the slide.</summary>
    public required bool HintMatch { get; init; }

    /// <summary>Gets how many of the content pieces and placeholders found each other, from 0 to 1.</summary>
    public required double Coverage { get; init; }

    /// <summary>Gets how much of the longest text fits, from 0 to 1.</summary>
    public required double CapacityFit { get; init; }
}

/// <summary>What was done with content that did not fit.</summary>
public sealed record OverflowAction
{
    /// <summary>Gets the step that helped, or <see langword="null"/> when none did and the content still overflows.</summary>
    public OverflowStep? Step { get; init; }

    /// <summary>Gets the JSON Pointer of the content in the outline.</summary>
    public required string Item { get; init; }

    /// <summary>Gets the element.</summary>
    public required ElementRef Ref { get; init; }

    /// <summary>Gets the smallest font size that the element now shows, in points.</summary>
    public double? FontSizePoints { get; init; }
}

/// <summary>The JSON of a <see cref="BuildReport"/>.</summary>
internal sealed class BuildReportContract
{
    public required IReadOnlyList<SlideBuildReport> Slides { get; init; }

    public required IReadOnlyList<BuildProblemContract> Errors { get; init; }

    public required IReadOnlyList<BuildProblemContract> Warnings { get; init; }

    public JsonElement? Lint { get; init; }

    internal static BuildReportContract From(BuildReport report)
    {
        return new BuildReportContract
        {
            Slides = report.Slides,
            Errors = Problems(report.Errors),
            Warnings = Problems(report.Warnings),
            Lint = report.Lint is { } lint ? JsonElement.Parse(lint.ToJson(OperationRegistry.Core)) : null,
        };
    }

    private static BuildProblemContract[] Problems(IReadOnlyList<OpError> errors)
    {
        var problems = new BuildProblemContract[errors.Count];
        for (int i = 0; i < problems.Length; i++)
        {
            OpError error = errors[i];
            problems[i] = new BuildProblemContract { Code = error.Code, Item = error.JsonPointer, Message = error.Message, Hint = error.Hint };
        }

        return problems;
    }
}

/// <summary>An error or warning of a build.</summary>
internal sealed class BuildProblemContract
{
    public required string Code { get; init; }

    public required string Item { get; init; }

    public required string Message { get; init; }

    public string? Hint { get; init; }
}

internal sealed class OverflowStepConverter() : JsonStringEnumConverter<OverflowStep>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    Converters = [typeof(OverflowStepConverter)])]
[JsonSerializable(typeof(BuildReportContract))]
internal sealed partial class BuildReportJsonContext : JsonSerializerContext;

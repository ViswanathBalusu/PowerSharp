// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Slides;

namespace PowerSharp.AgentInterface.Operations.Sections;

/// <summary>
/// Adds a section (<c>addSection</c>, FR-DOM-402): with a first slide it takes that slide and those after it in the same section, as <see cref="SectionCollection.Add"/>; with an index, or with neither,
/// it is empty, as <see cref="SectionCollection.AddEmpty"/>.
/// </summary>
public sealed record AddSectionOperation() : DeckOperation("addSection")
{
    /// <summary>Gets the name of the section.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the ref of the slide that the section starts with.</summary>
    public string? FirstSlide { get; init; }

    /// <summary>Gets the position among the sections from 0; the end by default.</summary>
    public int? Index { get; init; }
}

/// <summary>Renames a section (<c>renameSection</c>, FR-DOM-402).</summary>
public sealed record RenameSectionOperation() : DeckOperation("renameSection")
{
    /// <summary>Gets the ref of the section.</summary>
    public required string Section { get; init; }

    /// <summary>Gets the new name.</summary>
    public required string Name { get; init; }
}

/// <summary>Removes a section (<c>deleteSection</c>, FR-DOM-402); the same as <see cref="SectionCollection.Remove(PowerSharp.Section, SectionRemoval)"/>. Its slides join the section before it unless they are deleted too.</summary>
public sealed record DeleteSectionOperation() : DeckOperation("deleteSection")
{
    /// <summary>Gets the ref of the section.</summary>
    public required string Section { get; init; }

    /// <summary>Gets a value indicating whether the slides of the section are deleted too; <see langword="false"/> by default.</summary>
    public bool? DeleteSlides { get; init; }
}

/// <summary>Moves a section with its slides (<c>moveSection</c>, FR-DOM-402); the same as <see cref="SectionCollection.Move"/>.</summary>
public sealed record MoveSectionOperation() : DeckOperation("moveSection")
{
    /// <summary>Gets the ref of the section.</summary>
    public required string Section { get; init; }

    /// <summary>Gets the position among the sections after the move, from 0.</summary>
    public required int Position { get; init; }
}

/// <summary>Moves slides into a section (<c>moveSlidesToSection</c>, FR-DOM-402); the same as <see cref="SectionCollection.MoveSlides"/>.</summary>
public sealed record MoveSlidesToSectionOperation() : DeckOperation("moveSlidesToSection")
{
    /// <summary>Gets the refs of the slides; they keep the order they have in the presentation.</summary>
    public required IReadOnlyList<string> Slides { get; init; }

    /// <summary>Gets the ref of the section.</summary>
    public required string Section { get; init; }

    /// <summary>Gets the place in the section; the end by default.</summary>
    public SectionPlaceJson? Position { get; init; }
}

/// <summary>A place in a section: its start, its end, or a position among the slides that it keeps.</summary>
[JsonConverter(typeof(SectionPlaceJsonConverter))]
public sealed record SectionPlaceJson
{
    private SectionPlaceJson(int? index)
    {
        Index = index;
    }

    /// <summary>Gets the place before the first slide.</summary>
    public static SectionPlaceJson Start { get; } = new(0);

    /// <summary>Gets the place after the last slide.</summary>
    public static SectionPlaceJson End { get; } = new(index: null);

    /// <summary>Gets the position from 0, or <see langword="null"/> for the end.</summary>
    public int? Index { get; }

    /// <summary>Gives a place by its position.</summary>
    /// <param name="index">The position among the slides of the section that are not moved, from 0.</param>
    /// <returns>The place.</returns>
    public static SectionPlaceJson At(int index)
    {
        return new SectionPlaceJson(index);
    }
}

/// <summary>Reads and writes <see cref="SectionPlaceJson"/>.</summary>
internal sealed class SectionPlaceJsonConverter : JsonConverter<SectionPlaceJson>
{
    /// <inheritdoc/>
    public override SectionPlaceJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out int index))
        {
            return SectionPlaceJson.At(index);
        }

        return (reader.TokenType == JsonTokenType.String ? reader.GetString() : null) switch
        {
            "start" => SectionPlaceJson.Start,
            "end" => SectionPlaceJson.End,
            _ => throw new JsonException("position is start, end or a position from 0."),
        };
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, SectionPlaceJson value, JsonSerializerOptions options)
    {
        if (value.Index is { } index)
        {
            writer.WriteNumberValue(index);
        }
        else
        {
            writer.WriteStringValue("end"u8);
        }
    }
}

/// <summary>Validates and applies the operations on sections.</summary>
internal static class SectionOperations
{
    /// <summary>Checks <c>addSection</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ValidateAdd(AddSectionOperation operation, ValidationContext context)
    {
        _ = SlideTargets.CheckName(context, operation.Name, "/name");
        if (operation.FirstSlide is not null && operation.Index is not null)
        {
            context.Report(SlideErrors.PositionAmbiguous, "/index", PsaCodes.Format(SlideErrors.PositionAmbiguous, null), null, ["firstSlide", "index"], "both", "Give firstSlide to split at a slide, or index to add an empty section.");
            return;
        }

        if (operation.FirstSlide is { } first)
        {
            _ = context.TryResolveTarget(first, "/firstSlide", out Slide? _);
        }

        if (operation.Index is { } index)
        {
            Presentation presentation = context.Presentation;
            int count = presentation.SectionsOrNull?.Count ?? 0;
            _ = context.CheckIndex(index, count == 0 && presentation.Slides.Count > 0 ? 1 : count, allowEnd: true, "/index");
        }
    }

    /// <summary>Applies <c>addSection</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ApplyAdd(AddSectionOperation operation, ApplyContext context)
    {
        SectionCollection sections = context.Presentation.Sections;
        Section[] before = [.. sections];
        var snapshot = SectionSnapshot.Take(context);
        Section added = operation.FirstSlide is { } first ? sections.Add(operation.Name, context.ResolveReference<Slide>(first))
            : operation.Index is { } index ? sections.AddEmpty(operation.Name, index)
            : sections.Append(operation.Name);
        context.ReportCreated(SlideTargets.RefOf(added));

        // The first section of a presentation comes with one that holds the slides before it.
        foreach (Section other in sections.Except(before).Where(section => !ReferenceEquals(section, added)))
        {
            context.ReportCreated(SlideTargets.RefOf(other));
        }

        snapshot.Report(context, warn: false);
    }

    /// <summary>Checks <c>renameSection</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ValidateRename(RenameSectionOperation operation, ValidationContext context)
    {
        _ = SlideTargets.CheckSection(context, operation.Section);
        _ = SlideTargets.CheckName(context, operation.Name, "/name");
    }

    /// <summary>Applies <c>renameSection</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ApplyRename(RenameSectionOperation operation, ApplyContext context)
    {
        Section section = context.ResolveTarget<Section>(operation.Section);
        section.Name = operation.Name;
        context.ReportChanged(SlideTargets.RefOf(section));
    }

    /// <summary>Checks <c>deleteSection</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ValidateDelete(DeleteSectionOperation operation, ValidationContext context)
    {
        _ = SlideTargets.CheckSection(context, operation.Section);
    }

    /// <summary>Applies <c>deleteSection</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ApplyDelete(DeleteSectionOperation operation, ApplyContext context)
    {
        Section section = context.ResolveTarget<Section>(operation.Section);
        var snapshot = SectionSnapshot.Take(context);
        bool withSlides = operation.DeleteSlides ?? false;
        ElementRef[] doomed = withSlides ? [.. section.Slides.Select(ElementRef.Of)] : [];
        Array.ForEach(doomed, context.ReportChanging);
        context.ReportDeleted(SlideTargets.RefOf(section));
        context.Presentation.Sections.Remove(section, withSlides ? SectionRemoval.DeleteSlides : SectionRemoval.KeepSlides);
        Array.ForEach(doomed, context.ReportDeleted);
        snapshot.Report(context);
    }

    /// <summary>Checks <c>moveSection</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ValidateMove(MoveSectionOperation operation, ValidationContext context)
    {
        if (SlideTargets.CheckSection(context, operation.Section))
        {
            _ = context.CheckIndex(operation.Position, context.Presentation.Sections.Count, allowEnd: false, "/position");
        }
    }

    /// <summary>Applies <c>moveSection</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ApplyMove(MoveSectionOperation operation, ApplyContext context)
    {
        Section section = context.ResolveTarget<Section>(operation.Section);
        context.Presentation.Sections.Move(section, operation.Position);
        context.ReportChanged(SlideTargets.RefOf(section));
    }

    /// <summary>Checks <c>moveSlidesToSection</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ValidateMoveSlides(MoveSlidesToSectionOperation operation, ValidationContext context)
    {
        bool good = SlideTargets.TryResolve(context, operation.Slides, out List<Slide> slides);
        if (context.TryResolveTarget(operation.Section, "/section", out Section? section) && good && operation.Position?.Index is { } index)
        {
            _ = context.CheckIndex(index, section.Slides.Except(slides).Count(), allowEnd: true, "/position");
        }
    }

    /// <summary>Applies <c>moveSlidesToSection</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ApplyMoveSlides(MoveSlidesToSectionOperation operation, ApplyContext context)
    {
        Section section = context.ResolveTarget<Section>(operation.Section);
        var snapshot = SectionSnapshot.Take(context);
        List<Slide> slides = SlideTargets.Changing(context, operation.Slides);
        context.Presentation.Sections.MoveSlides(slides, section, operation.Position?.Index);
        slides.ForEach(slide => context.ReportChanged(ElementRef.Of(slide)));
        snapshot.Report(context, warn: false);
    }
}

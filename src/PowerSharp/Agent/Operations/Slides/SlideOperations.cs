// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace PowerSharp.AgentInterface.Operations.Slides;

/// <summary>Copies a slide one or more times (<c>duplicateSlide</c>, FR-DOM-402); the same as <see cref="SlideCollection.InsertClone"/>.</summary>
public sealed record DuplicateSlideOperation() : DeckOperation("duplicateSlide")
{
    /// <summary>Gets the ref of the slide.</summary>
    public required string Slide { get; init; }

    /// <summary>Gets the position of the first copy from 0; directly after the slide by default.</summary>
    public int? Position { get; init; }

    /// <summary>Gets the number of copies, 1 to 100; 1 by default.</summary>
    public int? Count { get; init; }

    /// <summary>Gets a value indicating whether the notes are copied; <see langword="true"/> by default.</summary>
    public bool? IncludeNotes { get; init; }

    /// <summary>Gets a value indicating whether the comments are copied; <see langword="false"/> by default.</summary>
    public bool? IncludeComments { get; init; }
}

/// <summary>Deletes slides (<c>deleteSlide</c>, FR-DOM-402, FR-DOM-407); the same as <see cref="SlideCollection.Remove"/>. Links to them lose their action, which a warning reports.</summary>
public sealed record DeleteSlideOperation() : DeckOperation("deleteSlide")
{
    /// <summary>Gets the refs of the slides.</summary>
    public required IReadOnlyList<string> Slides { get; init; }
}

/// <summary>Moves slides so that they follow each other from a position on (<c>moveSlide</c>, FR-DOM-402); the same as <see cref="SlideCollection.Move(IReadOnlyList{Slide}, int)"/>.</summary>
public sealed record MoveSlideOperation() : DeckOperation("moveSlide")
{
    /// <summary>Gets the refs of the slides; they keep the order they have in the presentation.</summary>
    public required IReadOnlyList<string> Slides { get; init; }

    /// <summary>Gets the position of the first of them after the move, counted from 0 among all slides.</summary>
    public required int Position { get; init; }
}

/// <summary>Hides slides in the slide show or shows them again (<c>setSlideHidden</c>, FR-DOM-402).</summary>
public sealed record SetSlideHiddenOperation() : DeckOperation("setSlideHidden")
{
    /// <summary>Gets the refs of the slides.</summary>
    public required IReadOnlyList<string> Slides { get; init; }

    /// <summary>Gets a value indicating whether the slides are hidden.</summary>
    public required bool Hidden { get; init; }
}

/// <summary>Gives the placeholders of slides the position, size and formatting of the layout again (<c>resetSlide</c>, FR-DOM-402); the same as <see cref="Slide.Reset"/>.</summary>
public sealed record ResetSlideOperation() : DeckOperation("resetSlide")
{
    /// <summary>Gets the refs of the slides.</summary>
    public required IReadOnlyList<string> Slides { get; init; }
}

/// <summary>Sets the name of slides (<c>setSlideName</c>, FR-DOM-402). The name is not shown on the slide; names need not be unique.</summary>
public sealed record SetSlideNameOperation() : DeckOperation("setSlideName")
{
    /// <summary>Gets the refs of the slides.</summary>
    public required IReadOnlyList<string> Slides { get; init; }

    /// <summary>Gets the name; without it the name is removed.</summary>
    public string? Name { get; init; }
}

/// <summary>Validates and applies the operations on whole slides.</summary>
internal static class SlideOperations
{
    /// <summary>The largest number of copies of one <c>duplicateSlide</c>.</summary>
    public const int MaxCopies = 100;

    /// <summary>Checks <c>duplicateSlide</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ValidateDuplicate(DuplicateSlideOperation operation, ValidationContext context)
    {
        _ = context.TryResolveTarget(operation.Slide, "/slide", out Slide? _);
        _ = context.CheckIndex(operation.Position ?? 0, context.Presentation.Slides.Count, allowEnd: true, "/position");
        _ = context.CheckRange<int>(operation.Count ?? 1, 1, MaxCopies, "/count");
    }

    /// <summary>Applies <c>duplicateSlide</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ApplyDuplicate(DuplicateSlideOperation operation, ApplyContext context)
    {
        SlideCollection slides = context.Presentation.Slides;
        Slide source = context.ResolveReference<Slide>(operation.Slide);
        int index = operation.Position ?? (source.Index + 1);
        var options = new CloneOptions { IncludeNotes = operation.IncludeNotes ?? true, IncludeComments = operation.IncludeComments ?? false };
        for (int i = 0; i < (operation.Count ?? 1); i++)
        {
            context.ReportCreated(ElementRef.Of(slides.InsertClone(index + i, source, options)));
        }
    }

    /// <summary>Checks the slides of <c>deleteSlide</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ValidateDelete(DeleteSlideOperation operation, ValidationContext context)
    {
        _ = SlideTargets.TryResolve(context, operation.Slides, out _);
    }

    /// <summary>Applies <c>deleteSlide</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ApplyDelete(DeleteSlideOperation operation, ApplyContext context)
    {
        var sections = SectionSnapshot.Take(context);
        foreach (Slide slide in SlideTargets.Changing(context, operation.Slides))
        {
            context.ReportDeleted(ElementRef.Of(slide));
            context.Presentation.Slides.Remove(slide);
        }

        sections.Report(context);
    }

    /// <summary>Checks <c>moveSlide</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ValidateMove(MoveSlideOperation operation, ValidationContext context)
    {
        if (SlideTargets.TryResolve(context, operation.Slides, out List<Slide> slides))
        {
            _ = context.CheckRange<int>(operation.Position, 0, context.Presentation.Slides.Count - slides.Count, "/position");
        }
    }

    /// <summary>Applies <c>moveSlide</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ApplyMove(MoveSlideOperation operation, ApplyContext context)
    {
        var sections = SectionSnapshot.Take(context);
        List<Slide> slides = SlideTargets.Changing(context, operation.Slides);
        context.Presentation.Slides.Move(slides, operation.Position);
        Changed(context, slides);
        sections.Report(context);
    }

    /// <summary>Checks the slides of <c>setSlideHidden</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ValidateHidden(SetSlideHiddenOperation operation, ValidationContext context)
    {
        _ = SlideTargets.TryResolve(context, operation.Slides, out _);
    }

    /// <summary>Applies <c>setSlideHidden</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ApplyHidden(SetSlideHiddenOperation operation, ApplyContext context)
    {
        List<Slide> slides = SlideTargets.Changing(context, operation.Slides);
        slides.ForEach(slide => slide.Hidden = operation.Hidden);
        Changed(context, slides);
    }

    /// <summary>Checks the slides of <c>resetSlide</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ValidateReset(ResetSlideOperation operation, ValidationContext context)
    {
        _ = SlideTargets.TryResolve(context, operation.Slides, out _);
    }

    /// <summary>Applies <c>resetSlide</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ApplyReset(ResetSlideOperation operation, ApplyContext context)
    {
        List<Slide> slides = SlideTargets.Changing(context, operation.Slides);
        slides.ForEach(static slide => slide.Reset());
        Changed(context, slides);
    }

    /// <summary>Checks <c>setSlideName</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ValidateName(SetSlideNameOperation operation, ValidationContext context)
    {
        _ = SlideTargets.TryResolve(context, operation.Slides, out _);
        _ = SlideTargets.CheckName(context, operation.Name ?? string.Empty, "/name");
    }

    /// <summary>Applies <c>setSlideName</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ApplyName(SetSlideNameOperation operation, ApplyContext context)
    {
        List<Slide> slides = SlideTargets.Changing(context, operation.Slides);
        slides.ForEach(slide => slide.Name = operation.Name);
        Changed(context, slides);
    }

    private static void Changed(ApplyContext context, List<Slide> slides)
    {
        slides.ForEach(slide => context.ReportChanged(ElementRef.Of(slide)));
    }
}

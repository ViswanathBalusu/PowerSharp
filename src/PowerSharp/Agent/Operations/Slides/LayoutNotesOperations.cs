// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Slides;

/// <summary>Gives slides another layout (<c>applyLayout</c>, FR-DOM-402); the same as <see cref="Slide.ApplyLayout"/>.</summary>
public sealed record ApplyLayoutOperation() : DeckOperation("applyLayout")
{
    /// <summary>Gets the refs of the slides.</summary>
    public required IReadOnlyList<string> Slides { get; init; }

    /// <summary>Gets the layout: a ref, or an object with name, type or hint. The master of each slide is looked at first.</summary>
    public required LayoutSelectorJson Layout { get; init; }

    /// <summary>Gets a value indicating whether placeholders take the position and size of the new layout; <see langword="true"/> by default.</summary>
    public bool? ResetPositions { get; init; }

    /// <summary>Gets a value indicating whether empty placeholders that the new layout does not have are removed; <see langword="true"/> by default.</summary>
    public bool? RemoveEmptyUnmatched { get; init; }
}

/// <summary>What <c>setNotes</c> does with the notes that are there.</summary>
[JsonConverter(typeof(NotesModeConverter))]
public enum NotesMode
{
    /// <summary>The new text replaces them.</summary>
    Replace,

    /// <summary>The new text follows them as further paragraphs.</summary>
    Append,
}

/// <summary>Writes <see cref="NotesMode"/> as its camel-case name.</summary>
internal sealed class NotesModeConverter() : JsonStringEnumConverter<NotesMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Writes the speaker notes of a slide (<c>setNotes</c>, FR-DOM-402); the same as <see cref="NotesSlide.Text"/> of <see cref="Slide.EnsureNotes"/>. Exactly one of text and paragraphs is given.</summary>
public sealed record SetNotesOperation() : DeckOperation("setNotes")
{
    /// <summary>Gets the ref of the slide.</summary>
    public required string Slide { get; init; }

    /// <summary>Gets the plain text of the notes.</summary>
    public string? Text { get; init; }

    /// <summary>Gets the paragraphs of the notes.</summary>
    public IReadOnlyList<TextParagraphJson>? Paragraphs { get; init; }

    /// <summary>Gets whether the text replaces the notes, the default, or is appended.</summary>
    public NotesMode? Mode { get; init; }
}

/// <summary>Removes the speaker notes of a slide with their page (<c>deleteNotes</c>, FR-DOM-402); the same as <see cref="Slide.RemoveNotes"/>. A slide without notes stays as it is.</summary>
public sealed record DeleteNotesOperation() : DeckOperation("deleteNotes")
{
    /// <summary>Gets the ref of the slide.</summary>
    public required string Slide { get; init; }
}

/// <summary>Validates and applies <see cref="ApplyLayoutOperation"/>.</summary>
internal static class ApplyLayoutOperations
{
    /// <summary>Checks the operation.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void Validate(ApplyLayoutOperation operation, ValidationContext context)
    {
        if (SlideTargets.TryResolve(context, operation.Slides, out List<Slide> slides))
        {
            _ = LayoutSelection.TryResolve(operation.Layout, context, "/layout", null, slides[0].Layout?.Master, [], out _);
        }
    }

    /// <summary>Applies the operation.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void Apply(ApplyLayoutOperation operation, ApplyContext context)
    {
        var options = new ApplyLayoutOptions { ResetPositions = operation.ResetPositions ?? true, RemoveEmptyUnmatched = operation.RemoveEmptyUnmatched ?? true };
        foreach (Slide slide in SlideTargets.Changing(context, operation.Slides))
        {
            slide.ApplyLayout(LayoutSelection.Resolve(operation.Layout, context, null, slide.Layout?.Master, []), options);
            context.ReportChanged(ElementRef.Of(slide));
        }
    }
}

/// <summary>Validates and applies the operations on speaker notes.</summary>
internal static class NotesOperations
{
    /// <summary>Checks <c>setNotes</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ValidateSet(SetNotesOperation operation, ValidationContext context)
    {
        _ = context.TryResolveTarget(operation.Slide, "/slide", out Slide? _);
        if (operation.Text is null == operation.Paragraphs is null)
        {
            context.Report(
                PsaCodes.SchemaViolation, "/text", "setNotes needs exactly one of text and paragraphs.", null, ["text", "paragraphs"], operation.Text is null ? "none" : "both",
                "Give text for plain text, or paragraphs for levels, bullets and runs. Use deleteNotes to remove the notes.");
            return;
        }

        TextContent.Validate(ContentOf(operation), context, operation.Text is null ? "/paragraphs" : "/text");
    }

    /// <summary>Applies <c>setNotes</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ApplySet(SetNotesOperation operation, ApplyContext context)
    {
        Slide slide = SlideTargets.Changing(context, operation.Slide);
        bool had = slide.Notes is not null;
        if (slide.Notes is { } old)
        {
            context.ReportChanging(ElementRef.Of(old));
        }

        NotesSlide notes = Write(slide, ContentOf(operation), operation.Mode == NotesMode.Append, context);
        if (had)
        {
            context.ReportChanged(ElementRef.Of(notes));
        }
        else
        {
            context.ReportCreated(ElementRef.Of(notes));
        }

        context.ReportChanged(ElementRef.Of(slide));
    }

    /// <summary>Checks <c>deleteNotes</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ValidateDelete(DeleteNotesOperation operation, ValidationContext context)
    {
        _ = context.TryResolveTarget(operation.Slide, "/slide", out Slide? _);
    }

    /// <summary>Applies <c>deleteNotes</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ApplyDelete(DeleteNotesOperation operation, ApplyContext context)
    {
        Slide slide = SlideTargets.Changing(context, operation.Slide);
        if (slide.Notes is not { } notes)
        {
            return;
        }

        var reference = ElementRef.Of(notes);
        context.ReportChanging(reference);
        slide.RemoveNotes();
        context.ReportDeleted(reference);
        context.ReportChanged(ElementRef.Of(slide));
    }

    /// <summary>Writes notes, and makes the notes page when the slide has none.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="content">The checked content.</param>
    /// <param name="append">Whether the notes that are there stay.</param>
    /// <param name="context">The context.</param>
    /// <returns>The notes page.</returns>
    public static NotesSlide Write(Slide slide, TextContentJson content, bool append, ApplyContext context)
    {
        NotesSlide notes = slide.EnsureNotes();
        if (append && notes.Text.Length > 0)
        {
            TextBody body = notes.NotesText!;
            IReadOnlyList<TextParagraphJson> paragraphs = content.Paragraphs ?? [.. TextEditing.SplitParagraphs(content.Text!, "text").Select(static line => new TextParagraphJson { Text = line })];
            Paragraph last = body.Paragraphs[^1];
            body.AttachRange(body.Paragraphs.Count, [.. paragraphs.Select(paragraph => TextContent.CreateLikeEnd(last, paragraph, context))]);
        }
        else if (content.Paragraphs is not null)
        {
            TextContent.Apply(content, notes.EnsureBody(), context);
        }
        else
        {
            notes.Text = content.Text ?? string.Empty;
        }

        return notes;
    }

    private static TextContentJson ContentOf(SetNotesOperation operation)
    {
        return new TextContentJson { Text = operation.Text, Paragraphs = operation.Paragraphs };
    }
}

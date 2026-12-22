// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.RichText;
using PowerSharp.RichText.Markdown;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>Which paragraph a new paragraph takes its formatting from: a neighbour, none, or the paragraph with an index.</summary>
[JsonConverter(typeof(ParagraphSourceJsonConverter))]
public sealed record ParagraphSourceJson
{
    private ParagraphSourceJson(string? name, int index)
    {
        Name = name;
        Index = index;
    }

    /// <summary>Gets the paragraph before the new one; at the start of the text the first paragraph.</summary>
    public static ParagraphSourceJson Previous { get; } = new("previous", 0);

    /// <summary>Gets the paragraph after the new one; at the end of the text the last paragraph.</summary>
    public static ParagraphSourceJson Next { get; } = new("next", 0);

    /// <summary>Gets no paragraph: the new one declares no formatting.</summary>
    public static ParagraphSourceJson None { get; } = new("none", 0);

    internal string? Name { get; }

    internal int Index { get; }

    /// <summary>Names a paragraph by its index before the insertion.</summary>
    /// <param name="index">The index from 0.</param>
    /// <returns>The source.</returns>
    public static ParagraphSourceJson At(int index)
    {
        return new ParagraphSourceJson(null, index);
    }
}

internal sealed class ParagraphSourceJsonConverter : JsonConverter<ParagraphSourceJson>
{
    public override ParagraphSourceJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out int index))
        {
            return ParagraphSourceJson.At(index);
        }

        return (reader.TokenType == JsonTokenType.String ? reader.GetString() : null) switch
        {
            "previous" => ParagraphSourceJson.Previous,
            "next" => ParagraphSourceJson.Next,
            "none" => ParagraphSourceJson.None,
            _ => throw new JsonException("copyFormatFrom is previous, next, none or the index of a paragraph."),
        };
    }

    public override void Write(Utf8JsonWriter writer, ParagraphSourceJson value, JsonSerializerOptions options)
    {
        if (value.Name is { } name)
        {
            writer.WriteStringValue(name);
        }
        else
        {
            writer.WriteNumberValue(value.Index);
        }
    }
}

/// <summary>Inserts a paragraph (spec 11 section 12.3, FR-TXT-240, FR-TXT-425): exactly one of <see cref="Text"/>, <see cref="Runs"/> and <see cref="Markdown"/>.</summary>
public sealed record InsertParagraphOperation() : DeckOperation("insertParagraph")
{
    /// <summary>Gets the ref of the text, such as <c>slide:257/shape:4/text</c>.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the index of the new paragraph, 0 to the number of paragraphs; the end when left out.</summary>
    public int? Index { get; init; }

    /// <summary>Gets the text; <c>\v</c> breaks a line and an empty text makes an empty paragraph.</summary>
    public string? Text { get; init; }

    /// <summary>Gets the runs.</summary>
    public IReadOnlyList<TextRunJson>? Runs { get; init; }

    /// <summary>Gets the text as Markdown, which can give several paragraphs.</summary>
    public string? Markdown { get; init; }

    /// <summary>Gets the level, 0 to 8.</summary>
    public int? Level { get; init; }

    /// <summary>Gets the bullet.</summary>
    public BulletJson? Bullet { get; init; }

    /// <summary>Gets the paragraph whose formatting is copied; <c>previous</c> when left out.</summary>
    public ParagraphSourceJson? CopyFormatFrom { get; init; }

    /// <summary>Gets whether a shape whose text is locked is changed.</summary>
    public bool OverrideLocks { get; init; }
}

/// <summary>Deletes paragraphs (spec 11 section 12.3, FR-TXT-001, FR-TXT-425). A text keeps at least one paragraph, so deleting all leaves an empty one.</summary>
public sealed record DeleteParagraphOperation() : DeckOperation("deleteParagraph")
{
    /// <summary>Gets the ref of the paragraph to delete.</summary>
    public string? Target { get; init; }

    /// <summary>Gets the refs of several paragraphs to delete, with their indexes before the operation.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>Gets the text that the paragraph in <see cref="Target"/> is expected to hold, or its beginning.</summary>
    public string? ExpectText { get; init; }

    /// <summary>Gets whether a shape whose text is locked is changed.</summary>
    public bool OverrideLocks { get; init; }
}

/// <summary>Moves a paragraph inside its text (spec 11 section 12.3, FR-TXT-425).</summary>
public sealed record MoveParagraphOperation() : DeckOperation("moveParagraph")
{
    /// <summary>Gets the ref of the paragraph.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the index of the paragraph after the move.</summary>
    public required int ToIndex { get; init; }

    /// <summary>Gets the text that the paragraph is expected to hold, or its beginning.</summary>
    public string? ExpectText { get; init; }

    /// <summary>Gets whether a shape whose text is locked is changed.</summary>
    public bool OverrideLocks { get; init; }
}

/// <summary>Splits a paragraph in two at an offset (spec 11 section 12.3, FR-TXT-238, FR-TXT-425).</summary>
public sealed record SplitParagraphOperation() : DeckOperation("splitParagraph")
{
    /// <summary>Gets the ref of the paragraph with an empty range, such as <c>slide:257/shape:4/text/para:0@5..5</c>.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the text that the whole paragraph is expected to hold, or its beginning.</summary>
    public string? ExpectText { get; init; }

    /// <summary>Gets whether a shape whose text is locked is changed.</summary>
    public bool OverrideLocks { get; init; }
}

/// <summary>Joins a paragraph with the next one (spec 11 section 12.3, FR-TXT-239, FR-TXT-425).</summary>
public sealed record MergeParagraphsOperation() : DeckOperation("mergeParagraphs")
{
    /// <summary>Gets the ref of the first of the two paragraphs.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the text that the first paragraph is expected to hold, or its beginning.</summary>
    public string? ExpectText { get; init; }

    /// <summary>Gets whether a shape whose text is locked is changed.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class ParagraphOperations
{
    public static void ValidateInsert(InsertParagraphOperation operation, ValidationContext context)
    {
        int given = (operation.Text is null ? 0 : 1) + (operation.Runs is null ? 0 : 1) + (operation.Markdown is null ? 0 : 1);
        if (given != 1)
        {
            context.Report(
                PsaCodes.SchemaViolation, "/text", "insertParagraph needs exactly one of text, runs and markdown.", null, ["text", "runs", "markdown"],
                TextOperationErrors.Say($"{given} members"), "Give text for plain text, runs for formatted parts, or markdown. Use text \"\" for an empty paragraph.");
        }

        TextContent.ValidateParagraphParts(new TextParagraphJson { Text = operation.Text, Runs = operation.Runs, Level = operation.Level, Bullet = operation.Bullet }, context, string.Empty);
        if (operation.Markdown is { } markdown)
        {
            _ = TextOperationErrors.CheckCharacters(context, markdown, "/markdown", oneParagraph: false);
            if (operation.Level is not null || operation.Bullet is not null)
            {
                context.Report(
                    PsaCodes.SchemaViolation, operation.Level is null ? "/bullet" : "/level", "Markdown decides the level and the bullet of its paragraphs.", null, ["markdown alone"], "markdown with level or bullet",
                    "Write the list marker and its indentation in the Markdown, or use text with level and bullet.");
            }
        }

        if (!context.TryResolveTarget(operation.Target, "/target", out TextBody? body, "Give the ref of the text of a shape or cell, as in slide:257/shape:4/text; use setText for a shape without text.")
            || !TextTargets.RefuseRange(context, operation.Target, "/target"))
        {
            return;
        }

        _ = TextTargets.CheckLock(context, body, operation.OverrideLocks, "/target");
        _ = context.CheckIndex(operation.Index ?? 0, body.Paragraphs.Count, allowEnd: true, "/index");
        if (operation.CopyFormatFrom is { Name: null } source)
        {
            _ = context.CheckIndex(source.Index, body.Paragraphs.Count, allowEnd: false, "/copyFormatFrom");
        }
    }

    public static void ApplyInsert(InsertParagraphOperation operation, ApplyContext context)
    {
        TextBody body = context.ResolveTarget<TextBody>(operation.Target);
        IReadOnlyList<Paragraph> paragraphs = body.Paragraphs;
        int before = paragraphs.Count;
        int index = operation.Index ?? before;
        ParagraphSourceJson source = operation.CopyFormatFrom ?? ParagraphSourceJson.Previous;
        Paragraph template = source.Name switch
        {
            null => paragraphs[source.Index],
            "previous" => paragraphs[Math.Max(index - 1, 0)],
            "next" => paragraphs[Math.Min(index, before - 1)],
            _ => new Paragraph(),
        };
        if (operation.Markdown is { } markdown)
        {
            MarkdownTextMapper.Apply(body, index, 0, template, markdown);
        }
        else
        {
            var content = new TextParagraphJson { Text = operation.Text, Runs = operation.Runs, Level = operation.Level, Bullet = operation.Bullet };
            _ = body.InsertParagraph(index, TextContent.CreateLikeEnd(template, content, context));
        }

        for (int i = 0; i < paragraphs.Count - before; i++)
        {
            context.ReportCreated(TextTargets.RefOf(paragraphs[index + i]));
        }

        context.ReportChanged(TextTargets.RefOf(body));
    }

    public static void ValidateDelete(DeleteParagraphOperation operation, ValidationContext context)
    {
        if (TextTargets.List(context, operation.Target, operation.Targets, operation.ExpectText) is not { } targets)
        {
            return;
        }

        var seen = new HashSet<Paragraph>(ReferenceEqualityComparer.Instance);
        foreach ((string target, string pointer) in targets)
        {
            if (!TextTargets.TryParagraph(context, target, pointer, out Paragraph? paragraph))
            {
                continue;
            }

            if (!seen.Add(paragraph))
            {
                context.Report(PsaCodes.ValueOutOfRange, pointer, "The paragraph is listed twice in targets.", target, ["distinct paragraphs"], null, "List each paragraph once.");
                continue;
            }

            _ = TextTargets.CheckLock(context, paragraph, operation.OverrideLocks, pointer);
            _ = context.CheckExpectText(operation.ExpectText, AgentText.GetText(paragraph), "/expectText", target);
        }
    }

    public static void ApplyDelete(DeleteParagraphOperation operation, ApplyContext context)
    {
        // All refs are resolved before the first paragraph goes: the indexes are those before the operation.
        var paragraphs = new List<(TextBody Body, Paragraph Paragraph, ElementRef Ref)>();
        foreach (string target in TextTargets.List(operation.Target, operation.Targets))
        {
            Paragraph paragraph = context.ResolveTarget<Paragraph>(target);
            TextTargets.Changing(context, paragraph.Body!);
            paragraphs.Add((paragraph.Body!, paragraph, TextTargets.RefOf(paragraph)));
        }

        foreach ((TextBody body, Paragraph paragraph, ElementRef reference) in paragraphs)
        {
            bool last = body.Paragraphs.Count == 1;
            body.RemoveParagraphAt(body.IndexOf(paragraph));
            if (last)
            {
                TextOperationErrors.LastParagraph(context, TextTargets.RefOf(body));
            }

            context.ReportDeleted(reference);
            context.ReportChanged(TextTargets.RefOf(body));
        }
    }

    public static void ValidateMove(MoveParagraphOperation operation, ValidationContext context)
    {
        if (Check(context, operation.Target, operation.ExpectText, operation.OverrideLocks) is { } paragraph)
        {
            _ = context.CheckIndex(operation.ToIndex, paragraph.Body!.Paragraphs.Count, allowEnd: false, "/toIndex");
        }
    }

    public static void ApplyMove(MoveParagraphOperation operation, ApplyContext context)
    {
        Paragraph paragraph = context.ResolveTarget<Paragraph>(operation.Target);
        TextBody body = paragraph.Body!;
        TextTargets.Changing(context, body);
        body.MoveParagraph(body.IndexOf(paragraph), operation.ToIndex);
        context.ReportChanged(TextTargets.RefOf(body));
    }

    public static void ValidateSplit(SplitParagraphOperation operation, ValidationContext context)
    {
        if (TextTargets.TryOffset(context, operation.Target, paragraphOnly: true, out TextRefTarget? text))
        {
            _ = TextTargets.CheckLock(context, text.Body, operation.OverrideLocks, "/target");
            _ = TextTargets.CheckExpectText(context, operation.ExpectText, text, operation.Target);
        }
    }

    public static void ApplySplit(SplitParagraphOperation operation, ApplyContext context)
    {
        TextRefTarget text = TextTargets.Text(context, operation.Target);
        Paragraph second = text.Paragraph!.SplitAt(text.Range.Start);
        context.ReportChanged(TextTargets.RefOf(text.Paragraph));
        context.ReportCreated(TextTargets.RefOf(second));
        context.ReportChanged(TextTargets.RefOf(text.Body!));
    }

    public static void ValidateMerge(MergeParagraphsOperation operation, ValidationContext context)
    {
        if (Check(context, operation.Target, operation.ExpectText, operation.OverrideLocks) is not { } paragraph)
        {
            return;
        }

        int count = paragraph.Body!.Paragraphs.Count;
        int index = paragraph.Body.IndexOf(paragraph);
        if (index == count - 1)
        {
            context.Report(
                PsaCodes.ValueOutOfRange, "/target", "The paragraph is the last one of its text, so there is none to join it with.", operation.Target,
                [count > 1 ? TextOperationErrors.Say($"para:0..para:{count - 2}") : "a text with two paragraphs"], TextOperationErrors.Say($"para:{index}"),
                count > 1 ? TextOperationErrors.Say($"Address the first of the two paragraphs: para:{index - 1} joins this one to the one before it.") : "The text has one paragraph; there is nothing to join.");
        }
    }

    public static void ApplyMerge(MergeParagraphsOperation operation, ApplyContext context)
    {
        Paragraph paragraph = context.ResolveTarget<Paragraph>(operation.Target);
        TextBody body = paragraph.Body!;
        TextTargets.Changing(context, body);
        ElementRef next = TextTargets.RefOf(body.Paragraphs[body.IndexOf(paragraph) + 1]);
        context.ReportChanging(next);
        paragraph.MergeWithNext();
        context.ReportChanged(TextTargets.RefOf(paragraph));
        context.ReportDeleted(next);
        context.ReportChanged(TextTargets.RefOf(body));
    }

    private static Paragraph? Check(ValidationContext context, string target, string? expectText, bool overrideLocks)
    {
        if (!TextTargets.TryParagraph(context, target, "/target", out Paragraph? paragraph))
        {
            return null;
        }

        _ = TextTargets.CheckLock(context, paragraph, overrideLocks, "/target");
        _ = context.CheckExpectText(expectText, AgentText.GetText(paragraph), "/expectText", target);
        return paragraph;
    }
}

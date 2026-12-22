// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.RichText;
using PowerSharp.RichText.Markdown;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>Replaces the text of a shape, a text, a table cell or one paragraph (spec 11 section 12.3, FR-TXT-420): exactly one of <see cref="Text"/>, <see cref="Paragraphs"/> and <see cref="Markdown"/>.</summary>
public sealed record SetTextOperation() : DeckOperation("setText")
{
    /// <summary>Gets the ref of a shape, a text, a table cell or a paragraph. A shape without text gets one.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the new text: <c>\n</c> starts a paragraph and <c>\v</c> breaks a line.</summary>
    public string? Text { get; init; }

    /// <summary>Gets the new paragraphs, 1 to 10,000.</summary>
    public IReadOnlyList<TextParagraphJson>? Paragraphs { get; init; }

    /// <summary>Gets the new text as Markdown: paragraphs, bold, italic, strikethrough, code, links and nested lists.</summary>
    public string? Markdown { get; init; }

    /// <summary>Gets whether the new text takes the formatting of the paragraphs and first runs it replaces; <see langword="true"/> when left out.</summary>
    public bool? KeepFormatting { get; init; }

    /// <summary>Gets the text that the target is expected to hold, or its beginning; another text rejects the operation.</summary>
    public string? ExpectText { get; init; }

    /// <summary>Gets whether a shape whose text is locked is changed.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class SetTextOperations
{
    private const string Expected = "a shape, text, cell or paragraph";

    public static void Validate(SetTextOperation operation, ValidationContext context)
    {
        int given = (operation.Text is null ? 0 : 1) + (operation.Paragraphs is null ? 0 : 1) + (operation.Markdown is null ? 0 : 1);
        if (given != 1)
        {
            context.Report(
                PsaCodes.SchemaViolation, "/text", "setText needs exactly one of text, paragraphs and markdown.", null, ["text", "paragraphs", "markdown"],
                TextOperationErrors.Say($"{given} members"), "Give text for plain text, markdown for simple formatting and lists, or paragraphs for levels, bullets and runs. Use text \"\" to clear the text.");
        }

        if (operation.Text is { } text)
        {
            _ = TextOperationErrors.CheckCharacters(context, text, "/text", oneParagraph: false);
        }

        if (operation.Markdown is { } markdown)
        {
            _ = TextOperationErrors.CheckCharacters(context, markdown, "/markdown", oneParagraph: false);
        }

        if (operation.Paragraphs is { } paragraphs)
        {
            TextContent.Validate(new TextContentJson { Paragraphs = paragraphs }, context, "/paragraphs");
        }

        if (!context.TryResolveTarget(operation.Target, "/target", out object? node) || !TextTargets.RefuseRange(context, operation.Target, "/target"))
        {
            return;
        }

        if (node is Paragraph paragraph)
        {
            _ = TextTargets.CheckLock(context, paragraph, operation.OverrideLocks, "/target");
            _ = context.CheckExpectText(operation.ExpectText, AgentText.GetText(paragraph), "/expectText", operation.Target);
            return;
        }

        if (!TextTargets.TryOwner(node, out TextBody? body, out ModelNode? owner))
        {
            TextTargets.ReportNoText(context, node, "/target", Expected);
            return;
        }

        _ = TextTargets.CheckLock(context, owner, operation.OverrideLocks, "/target");
        _ = context.CheckExpectText(operation.ExpectText, body is null ? string.Empty : AgentText.GetText(body), "/expectText", operation.Target);
    }

    public static void Apply(SetTextOperation operation, ApplyContext context)
    {
        bool keep = operation.KeepFormatting ?? true;
        ModelNode node = context.ResolveTarget<ModelNode>(operation.Target);
        if (node is Paragraph paragraph)
        {
            TextBody parent = paragraph.Body!;
            TextTargets.Changing(context, parent);
            int before = parent.Paragraphs.Count;
            int index = parent.IndexOf(paragraph);
            SetParagraph(operation, parent, paragraph, index, keep, context);
            int added = parent.Paragraphs.Count - before;
            context.ReportChanged(TextTargets.RefOf(parent.Paragraphs[index]));
            for (int i = 1; i <= added; i++)
            {
                context.ReportCreated(TextTargets.RefOf(parent.Paragraphs[index + i]));
            }

            if (added > 0)
            {
                context.ReportChanged(TextTargets.RefOf(parent));
            }

            return;
        }

        _ = TextTargets.TryOwner(node, out TextBody? body, out _);
        body ??= TextBodyOwner.Ensure((ITextBodyOwner)node);
        if (operation.Text is { } text)
        {
            body.SetText(text, keep ? TextSetMode.KeepFormatting : TextSetMode.ClearFormatting);
        }
        else if (operation.Markdown is { } markdown)
        {
            if (!keep)
            {
                body.SetText(string.Empty, TextSetMode.ClearFormatting);
            }

            body.SetMarkdown(markdown);
        }
        else
        {
            TextContent.Replace(body, 0, body.Paragraphs.Count, operation.Paragraphs!, keep, context);
        }

        context.ReportChanged(TextTargets.RefOf(node));
    }

    private static void SetParagraph(SetTextOperation operation, TextBody body, Paragraph paragraph, int index, bool keep, ApplyContext context)
    {
        if (operation.Text is { } text && keep)
        {
            string[] parts = TextEditing.SplitParagraphs(text, nameof(text));
            if (parts.Length == 1)
            {
                paragraph.Text = parts[0];
            }
            else
            {
                paragraph.GetRange(0, AgentText.GetLength(paragraph)).SetText(text);
            }
        }
        else if (operation.Text is { } plain)
        {
            string[] parts = TextEditing.SplitParagraphs(plain, nameof(plain));
            TextContent.Replace(body, index, 1, Array.ConvertAll(parts, static part => new TextParagraphJson { Text = part }), keep: false, context);
        }
        else if (operation.Markdown is { } markdown)
        {
            MarkdownTextMapper.Apply(body, index, 1, keep ? paragraph : new Paragraph(), markdown);
        }
        else
        {
            TextContent.Replace(body, index, 1, operation.Paragraphs!, keep, context);
        }
    }
}

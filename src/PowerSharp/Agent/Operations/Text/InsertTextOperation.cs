// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>Inserts text at an offset with the formatting of the text around it (spec 11 section 12.3, FR-TXT-233, FR-TXT-421).</summary>
public sealed record InsertTextOperation() : DeckOperation("insertText")
{
    /// <summary>Gets the ref of a paragraph or a text with an empty range, such as <c>slide:257/shape:4/text/para:0@5..5</c>.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the text to insert: <c>\n</c> starts a paragraph and <c>\v</c> breaks a line.</summary>
    public required string Text { get; init; }

    /// <summary>Gets formatting for the inserted text that differs from the text around it.</summary>
    public RunFormatJson? Format { get; init; }

    /// <summary>Gets the text that the paragraph, or the whole text for a text ref, is expected to hold, or its beginning.</summary>
    public string? ExpectText { get; init; }

    /// <summary>Gets whether a shape whose text is locked is changed.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class InsertTextOperations
{
    public static void Validate(InsertTextOperation operation, ValidationContext context)
    {
        if (operation.Text.Length == 0)
        {
            context.Report(PsaCodes.ValueOutOfRange, "/text", "There is no text to insert.", null, ["at least 1 character"], "0 characters", "Give the text to insert, or leave the operation out.");
        }

        _ = TextOperationErrors.CheckCharacters(context, operation.Text, "/text", oneParagraph: false);
        operation.Format?.Validate(context, "/format");
        if (TextTargets.TryOffset(context, operation.Target, paragraphOnly: false, out TextRefTarget? text))
        {
            _ = TextTargets.CheckLock(context, text.Body, operation.OverrideLocks, "/target");
            _ = TextTargets.CheckExpectText(context, operation.ExpectText, text, operation.Target);
        }
    }

    public static void Apply(InsertTextOperation operation, ApplyContext context)
    {
        TextRefTarget text = TextTargets.Text(context, operation.Target);
        TextBody body = text.Body!;
        RichText.TextRange place = TextTargets.RangeOf(text);
        int start = place.Start;
        int before = AgentText.GetLength(body);
        place.SetText(operation.Text);
        int end = start + AgentText.GetLength(body) - before;
        operation.Format?.ApplyTo(body.GetRange(start, end - start));
        context.ReportChanged(TextRange.Create(body, new RefRange(start, end)).ToRef());
    }
}

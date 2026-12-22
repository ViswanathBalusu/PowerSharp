// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>Deletes a range of text; a range over paragraph ends joins the paragraphs (spec 11 section 12.3, FR-TXT-234, FR-TXT-421).</summary>
public sealed record DeleteTextOperation() : DeckOperation("deleteText")
{
    /// <summary>Gets the ref of a range, such as <c>slide:257/shape:4/text/para:0@0..5</c>, or of a run.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the text that the range is expected to hold, or its beginning; another text rejects the operation.</summary>
    public string? ExpectText { get; init; }

    /// <summary>Gets whether a shape whose text is locked is changed.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class DeleteTextOperations
{
    public static void Validate(DeleteTextOperation operation, ValidationContext context)
    {
        if (!TextTargets.TryText(context, operation.Target, "/target", out TextRefTarget? text))
        {
            return;
        }

        ElementRef reference = TextTargets.Parse(context.Presentation, context.Aliases, context.OperationIndex, operation.Target)!;
        string whole = reference.WithRange(null).ToString();
        if (text.Kind != TextRefKind.Item && reference.Range is not { Length: > 0 })
        {
            string current = TextTargets.WholeText(text);
            TextOperationErrors.OutsideText(
                context, "/target", whole, reference.Range is null ? "The target has no range." : "The range is empty, so there is nothing to delete.", current,
                TextOperationErrors.Say($"Give the range to delete, as in {whole}@0..{current.Length} for all of the text. Use deleteParagraph to remove whole paragraphs."));
            return;
        }

        _ = TextTargets.CheckLock(context, text.Body, operation.OverrideLocks, "/target");
        _ = context.CheckExpectText(operation.ExpectText, text, "/expectText", operation.Target);
    }

    public static void Apply(DeleteTextOperation operation, ApplyContext context)
    {
        TextRefTarget text = TextTargets.Text(context, operation.Target);
        RichText.TextRange range = TextTargets.RangeOf(text);
        TextBody body = text.Body!;
        int start = range.Start;
        int paragraphs = body.Paragraphs.Count;
        range.Delete();
        context.ReportChanged(
            body.Paragraphs.Count == paragraphs ? TextRange.Create(body, new RefRange(start, start)).ToRef() : TextTargets.RefOf(body));
    }
}

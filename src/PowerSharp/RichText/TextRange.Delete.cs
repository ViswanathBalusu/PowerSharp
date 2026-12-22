// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.RichText;

/// <content>Deleting the text of a range (spec 11 section 6.6.3, FR-TXT-234).</content>
public readonly partial struct TextRange
{
    /// <summary>
    /// Deletes the text of the range. Items it covers go, runs at its ends lose the part it covers, and a run left without text goes. When it
    /// covers the end of a paragraph, the first and the last affected paragraph become one, with the paragraph properties of the first and the
    /// end-of-paragraph run properties of the last; paragraphs between them go. The body always keeps one paragraph. An empty range deletes nothing.
    /// </summary>
    /// <exception cref="InvalidOperationException">The body changed after the range was made, or the range is the default value.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">
    /// The merged paragraph would have more than <c>Text.MaxItemsPerParagraph</c> items; PS1111 is reported and nothing changes.
    /// </exception>
    public void Delete()
    {
        TextBody body = Current();
        if (Length == 0)
        {
            return;
        }

        RequireItemRoom(body, 0);
        using var batch = ChangeBatch.Begin(body);
        Remove(body, null);
    }

    // Checks that the paragraph that is left of the first and the last one has room for more items.
    private void RequireItemRoom(TextBody body, int adding)
    {
        (int first, int from) = Locate(body, Start);
        (int last, int to) = Locate(body, End);
        Paragraph paragraph = body.Paragraphs[first];
        int kept;
        if (first == last)
        {
            (int before, int after) = TextEditing.CountKept(paragraph, from, to);
            kept = before + after;
        }
        else
        {
            kept = TextEditing.CountKept(paragraph, from, AgentText.GetLength(paragraph)).Before + TextEditing.CountKept(body.Paragraphs[last], 0, to).After;
        }

        TextLimits.RequireItemRoom(paragraph, kept + adding - paragraph.Items.Count);
    }

    private void Remove(TextBody body, Run? host)
    {
        (int first, int from) = Locate(body, Start);
        (int last, int to) = Locate(body, End);
        Paragraph paragraph = body.Paragraphs[first];
        if (first == last)
        {
            TextEditing.RemoveSpan(paragraph, from, to, host: host);
            return;
        }

        TextEditing.RemoveSpan(paragraph, from, AgentText.GetLength(paragraph), toEnd: true, host);
        TextEditing.RemoveSpan(body.Paragraphs[last], 0, to);
        body.DetachRange(first + 1, last - first - 1);
        paragraph.TakeNext(body, first);
    }
}

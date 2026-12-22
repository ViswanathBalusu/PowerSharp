// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Pptx.Text;

namespace PowerSharp.RichText;

/// <content>Replacing the text of a range and inserting text (spec 11 section 6.6.2, FR-TXT-232 and FR-TXT-233).</content>
public readonly partial struct TextRange
{
    /// <summary>Replaces the text of the range, or inserts text at an empty range.</summary>
    /// <param name="text">
    /// The text. <c>\r\n</c>, <c>\n</c>, <c>\r</c> and U+2029 start a new paragraph with the formatting of the one they split; U+000B and U+2028
    /// become line breaks. An empty text deletes the range.
    /// </param>
    /// <remarks>
    /// <para>
    /// Text that replaces a range is formatted like the run at its start, its hyperlink included. Inserted text is formatted like the character in
    /// front of it, at the start of a paragraph like the first one, and in an empty paragraph like its end-of-paragraph run properties. It carries
    /// a hyperlink only between two items that both carry that link, so text inserted behind a link does not extend it.
    /// </para>
    /// <para>The text joins a run beside it that has equal properties, and is a new run otherwise. The range is stale afterwards.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="text"/> holds a character that XML 1.0 does not allow or an unpaired surrogate; the message names the code point and its index, and nothing changes.
    /// </exception>
    /// <exception cref="InvalidOperationException">The body changed after the range was made, or the range is the default value.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The result would exceed a limit of spec 11 section 8.2; PS1111 is reported and nothing changes.</exception>
    public void SetText(string text)
    {
        string[] parts = TextEditing.SplitParagraphs(text, nameof(text));
        TextBody body = Current();
        if (text.Length == 0)
        {
            Delete();
            return;
        }

        (int index, int offset) = Locate(body, Start);
        TextEditing.RequireRoom(body, parts, Locate(body, End).Index - index + 1, Length);
        RequireItemRoom(body, MostItems(parts));
        Paragraph paragraph = body.Paragraphs[index];
        var state = TextEditReadState.Of(body);
        using var batch = ChangeBatch.Begin(body);
        ItemPlace place = RunSplitter.FindStart(paragraph, offset);
        InlineItem? first = Length > 0 && place.Index < paragraph.Items.Count ? paragraph.Items[place.Index] : null;
        if (Length > 0)
        {
            Remove(body, first as Run);
        }

        if (first is Run run)
        {
            TextEditing.InsertIntoRun(body, paragraph, run, place.Inside, parts, state);
        }
        else if (RunSplitter.PropertiesOf(first) is { } source)
        {
            TextEditing.InsertAt(body, paragraph, place.Index, parts, TextEditing.FormatOf(source), source, state);
        }
        else
        {
            TextEditing.InsertLikeNeighbor(body, paragraph, offset, parts, state);
        }
    }

    // The most items that one paragraph of the text adds: a run for every line, the breaks between them, and the second half of a split run.
    private static int MostItems(string[] parts)
    {
        int most = 0;
        foreach (string part in parts)
        {
            string[] lines = TextEditing.SplitLines(part);
            int items = lines.Length - 1;
            foreach (string line in lines)
            {
                items += line.Length > 0 ? 1 : 0;
            }

            most = Math.Max(most, items);
        }

        return parts.Length == 1 && most == 1 ? 1 : most + 1;
    }
}

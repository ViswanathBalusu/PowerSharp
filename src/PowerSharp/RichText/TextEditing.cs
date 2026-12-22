// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx.Text;

namespace PowerSharp.RichText;

/// <summary>The steps that the editing APIs of text share: cutting input into paragraphs and lines, removing a span and putting text at a place (spec 11 section 6.6).</summary>
internal static class TextEditing
{
    /// <summary>Cuts text into the texts of paragraphs at <c>\r\n</c>, <c>\n</c>, <c>\r</c> and U+2029 (FR-TXT-230) and checks its characters.</summary>
    /// <param name="text">The text.</param>
    /// <param name="parameterName">The parameter that exceptions name.</param>
    /// <returns>At least one text; U+000B and U+2028 are still in them.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The text holds a character that XML 1.0 does not allow or an unpaired surrogate; the message gives its index.</exception>
    internal static string[] SplitParagraphs(string text, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(text, parameterName);
        if (text.AsSpan().IndexOfAny("\n\r\u000B\u2028\u2029") < 0)
        {
            TextValidation.ThrowIfInvalidRunText(text, parameterName);
            return [text];
        }

        // The separators are blanked in place for the check, so that the index in its message is the index in the input.
        TextValidation.ThrowIfInvalidRunText(
            string.Create(text.Length, text, static (span, source) =>
            {
                source.CopyTo(span);
                foreach (char separator in "\n\r\u000B\u2028\u2029")
                {
                    span.Replace(separator, ' ');
                }
            }),
            parameterName);
        var parts = new List<string>();
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] is not ('\n' or '\r' or TextValidation.ParagraphSeparator))
            {
                continue;
            }

            parts.Add(text[start..i]);
            if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
            {
                i++;
            }

            start = i + 1;
        }

        parts.Add(text[start..]);
        return [.. parts];
    }

    /// <summary>Checks the limits of the texts of paragraphs before anything changes (FR-TXT-340).</summary>
    /// <param name="body">The body, which reports.</param>
    /// <param name="parts">The texts.</param>
    /// <param name="removedParagraphs">The number of paragraphs that go.</param>
    /// <param name="removedLength">The length of the agent text that goes.</param>
    internal static void RequireRoom(TextBody body, string[] parts, int removedParagraphs, int removedLength)
    {
        TextLimits.RequireParagraphRoom(body, parts.Length - removedParagraphs);
        long added = parts.Length - 1;
        foreach (string part in parts)
        {
            TextLimits.RequireParagraphText(body, part);
            added += part.Length;
        }

        TextLimits.RequireTotalLength(TextLimits.ReporterOf(body), AgentText.GetLength(body), added - removedLength);
    }

    /// <summary>Makes the run properties of new text from those it is formatted like: without the marks that belong to the old text (FR-TXT-212, FR-TXT-214).</summary>
    /// <param name="source">The properties.</param>
    /// <returns>A detached copy.</returns>
    internal static RunProperties FormatOf(RunProperties source)
    {
        RunProperties format = source.Clone();
        format.Dirty = null;
        format.SpellingError = null;
        format.Bookmark = null;
        return format;
    }

    /// <summary>Makes the runs and line breaks of the text of one paragraph.</summary>
    /// <param name="lines">The text between the line breaks; an empty line gives no run.</param>
    /// <param name="format">The run properties each item copies.</param>
    /// <param name="source">The properties that <paramref name="format"/> was made from.</param>
    /// <param name="state">What the reader kept for the body.</param>
    /// <returns>Detached items.</returns>
    internal static List<InlineItem> CreateItems(ReadOnlySpan<string> lines, RunProperties format, RunProperties source, TextEditReadState state)
    {
        var items = new List<InlineItem>();
        for (int i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                var lineBreak = new LineBreak(format);
                state.Copy(source, lineBreak.Properties);
                items.Add(lineBreak);
            }

            if (lines[i].Length > 0)
            {
                var run = new Run(lines[i], format);
                state.Copy(source, run.Properties);
                items.Add(run);
            }
        }

        return items;
    }

    /// <summary>Cuts the text of a paragraph at U+000B and U+2028.</summary>
    /// <param name="text">The text.</param>
    /// <returns>At least one line.</returns>
    internal static string[] SplitLines(string text)
    {
        return text.Split([TextValidation.LineTabulation, TextValidation.LineSeparator]);
    }

    /// <summary>Makes a paragraph with the formatting of another one and the given text.</summary>
    /// <param name="template">The paragraph whose paragraph properties and end-of-paragraph run properties are copied.</param>
    /// <param name="text">The text.</param>
    /// <param name="format">The run properties each item copies.</param>
    /// <param name="source">The properties that <paramref name="format"/> was made from.</param>
    /// <param name="state">What the reader kept for the body.</param>
    /// <returns>A detached paragraph.</returns>
    internal static Paragraph CreateParagraph(Paragraph template, string text, RunProperties format, RunProperties source, TextEditReadState state)
    {
        Paragraph paragraph = template.CreateEmptyWithSameFormatting();
        state.CopyFormatting(template, paragraph);
        paragraph.AttachRange(0, CreateItems(SplitLines(text), format, source, state));
        return paragraph;
    }

    /// <summary>Counts the items that <see cref="RemoveSpan"/> leaves of a paragraph.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="from">The start of the span.</param>
    /// <param name="to">Its end.</param>
    /// <returns>The number of items in front of the span and behind it.</returns>
    internal static (int Before, int After) CountKept(Paragraph paragraph, int from, int to)
    {
        ItemPlace start = RunSplitter.FindStart(paragraph, from);
        ItemPlace end = to == AgentText.GetLength(paragraph) ? new ItemPlace(paragraph.Items.Count, 0) : RunSplitter.FindEnd(paragraph, to);
        int before = start.Index + (start.Inside > 0 ? 1 : 0);
        return (before, paragraph.Items.Count - Math.Max(end.Index, start.Inside > 0 && end.Index == start.Index ? before : 0));
    }

    /// <summary>
    /// Removes a span of one paragraph (spec 11 section 6.6.3): the items it covers go, and the runs at its ends lose the part it covers. The caller
    /// holds a change batch.
    /// </summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="from">The start of the span in the agent text of the paragraph.</param>
    /// <param name="to">Its end.</param>
    /// <param name="toEnd"><see langword="true"/> when the paragraph mark goes too, so that items without text at the end of the paragraph are covered.</param>
    /// <param name="host">A run that stays even when all of its text goes, or <see langword="null"/>.</param>
    internal static void RemoveSpan(Paragraph paragraph, int from, int to, bool toEnd = false, Run? host = null)
    {
        ItemPlace start = RunSplitter.FindStart(paragraph, from);
        ItemPlace end = toEnd ? new ItemPlace(paragraph.Items.Count, 0) : RunSplitter.FindEnd(paragraph, to);
        if (start.Index == end.Index)
        {
            if (end.Inside > start.Inside)
            {
                var run = (Run)paragraph.Items[start.Index];
                RunSplitter.SetText(run, run.Text.Remove(start.Inside, end.Inside - start.Inside));
            }

            return;
        }

        if (end.Inside > 0)
        {
            var run = (Run)paragraph.Items[end.Index];
            RunSplitter.SetText(run, run.Text[end.Inside..]);
        }

        int first = start.Index;
        if (start.Inside > 0)
        {
            var run = (Run)paragraph.Items[first];
            RunSplitter.SetText(run, run.Text[..start.Inside]);
            first++;
        }
        else if (host is not null && first < end.Index && ReferenceEquals(paragraph.Items[first], host))
        {
            RunSplitter.SetText(host, string.Empty);
            first++;
        }

        paragraph.DetachRange(first, end.Index - first);
    }

    /// <summary>
    /// Puts text at a place where nothing says how it looks (spec 11 section 6.6.2): it takes the formatting of the item in front of the
    /// place, of the first item at the start of a paragraph, or of the end of an empty paragraph. The caller holds a change batch and has
    /// checked the limits.
    /// </summary>
    /// <param name="body">The body.</param>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="offset">The offset in its agent text.</param>
    /// <param name="parts">The texts of paragraphs.</param>
    /// <param name="state">What the reader kept for the body.</param>
    internal static void InsertLikeNeighbor(TextBody body, Paragraph paragraph, int offset, string[] parts, TextEditReadState state)
    {
        ItemPlace place = RunSplitter.FindStart(paragraph, offset);
        IReadOnlyList<InlineItem> items = paragraph.Items;
        if (place.Inside > 0)
        {
            InsertIntoRun(body, paragraph, (Run)items[place.Index], place.Inside, parts, state);
            return;
        }

        (RunProperties format, RunProperties source) = FormatAt(paragraph, place.Index);
        InsertAt(body, paragraph, place.Index, parts, format, source, state);
    }

    /// <summary>
    /// Makes the run properties of something new in front of the item at <paramref name="index"/> (spec 11 section 6.6.2): those of the item
    /// in front, of the first item at the start of a paragraph, or of the end of an empty paragraph, with a link only between two items that carry it.
    /// </summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="index">The index of the item, or the number of items.</param>
    /// <returns>A detached set and the properties it was made from.</returns>
    internal static (RunProperties Format, RunProperties Source) FormatAt(Paragraph paragraph, int index)
    {
        IReadOnlyList<InlineItem> items = paragraph.Items;
        InlineItem? right = index < items.Count ? items[index] : null;
        InlineItem? left = null;
        RunProperties? source = null;
        for (int i = index - 1; i >= 0 && (left is null || source is null); i--)
        {
            if (items[i].AgentLength > 0)
            {
                left ??= items[i];
                source ??= RunSplitter.PropertiesOf(items[i]);
            }
        }

        for (int i = left is null && right is null ? 0 : index; i < items.Count && source is null; i++)
        {
            source = RunSplitter.PropertiesOf(items[i]);
        }

        source ??= paragraph.EndProperties;

        // A link goes on only between two items that both carry it, so that typing after a link does not extend it.
        RunProperties format = FormatOf(source);
        RunProperties? before = RunSplitter.PropertiesOf(left);
        RunProperties? after = RunSplitter.PropertiesOf(right);
        if (format.ClickHyperlink is { } click && !(click.Equals(before?.ClickHyperlink) && click.Equals(after?.ClickHyperlink)))
        {
            format.ClickHyperlink = null;
        }

        if (format.HoverHyperlink is { } hover && !(hover.Equals(before?.HoverHyperlink) && hover.Equals(after?.HoverHyperlink)))
        {
            format.HoverHyperlink = null;
        }

        return (format, source);
    }

    /// <summary>
    /// Puts text into a run, which keeps its formatting, link and preserved content. The caller holds a change batch and has checked the limits.
    /// </summary>
    /// <param name="body">The body.</param>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="run">A run of the paragraph; it may be empty.</param>
    /// <param name="cut">The offset in its text.</param>
    /// <param name="parts">The texts of paragraphs.</param>
    /// <param name="state">What the reader kept for the body.</param>
    internal static void InsertIntoRun(TextBody body, Paragraph paragraph, Run run, int cut, string[] parts, TextEditReadState state)
    {
        if (parts.Length == 1 && SplitLines(parts[0]).Length == 1 && run.Text.Length + parts[0].Length <= TextLimits.MaxRunLength)
        {
            RunSplitter.SetText(run, run.Text.Insert(cut, parts[0]));
            return;
        }

        int index = paragraph.IndexOf(run);
        if (cut > 0 && cut < run.Text.Length)
        {
            _ = paragraph.SplitRun(index, cut, state);
        }

        if (cut > 0 || run.Text.Length == 0)
        {
            index++;
        }

        InsertAt(body, paragraph, index, parts, FormatOf(run.Properties), run.Properties, state);
        if (run.Text.Length == 0)
        {
            paragraph.DetachRange(paragraph.IndexOf(run), 1);
        }
    }

    /// <summary>
    /// Puts text in front of the item at <paramref name="index"/>. The first and the last line join the run beside them when it has equal properties;
    /// a text of several paragraphs splits the paragraph there. The caller holds a change batch and has checked the limits.
    /// </summary>
    /// <param name="body">The body.</param>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="index">The index of the item, or the number of items.</param>
    /// <param name="parts">The texts of paragraphs.</param>
    /// <param name="format">The run properties of the text.</param>
    /// <param name="source">The properties that <paramref name="format"/> was made from.</param>
    /// <param name="state">What the reader kept for the body.</param>
    internal static void InsertAt(TextBody body, Paragraph paragraph, int index, string[] parts, RunProperties format, RunProperties source, TextEditReadState state)
    {
        if (parts.Length == 1)
        {
            InsertLines(paragraph, index, parts[0], format, source, state);
            return;
        }

        Paragraph tail = paragraph.SplitBefore(body, index, state);
        InsertLines(tail, 0, parts[^1], format, source, state);
        InsertLines(paragraph, index, parts[0], format, source, state);
        var between = new Paragraph[parts.Length - 2];
        for (int i = 0; i < between.Length; i++)
        {
            between[i] = CreateParagraph(paragraph, parts[i + 1], format, source, state);
        }

        body.AttachRange(body.IndexOf(tail), between);
    }

    private static void InsertLines(Paragraph paragraph, int index, string text, RunProperties format, RunProperties source, TextEditReadState state)
    {
        string[] lines = SplitLines(text);
        IReadOnlyList<InlineItem> items = paragraph.Items;
        Run? left = index > 0 ? items[index - 1] as Run : null;
        Run? right = index < items.Count ? items[index] as Run : null;

        // The run in front keeps its bookmark, which then covers the text typed behind it.
        if (left is not null && Joins(left, lines[0], format, ReferenceEquals(left.Properties, source)))
        {
            RunSplitter.SetText(left, left.Text + lines[0]);
            lines[0] = string.Empty;
        }

        if (right is not null && Joins(right, lines[^1], format, false))
        {
            RunSplitter.SetText(right, lines[^1] + right.Text);
            lines[^1] = string.Empty;
        }

        paragraph.AttachRange(index, CreateItems(lines, format, source, state));
    }

    private static bool Joins(Run run, string text, RunProperties format, bool ignoreBookmark)
    {
        return text.Length > 0
            && run.Text.Length + text.Length <= TextLimits.MaxRunLength
            && run.Properties.DeclaresSameAs(format, ignoreBookmark);
    }
}

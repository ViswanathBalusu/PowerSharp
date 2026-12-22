// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx.Text;

namespace PowerSharp.RichText;

/// <summary>The text of a paragraph as a string (spec 11 FR-TXT-231).</summary>
public sealed partial class Paragraph
{
    /// <summary>
    /// Gets the agent text of the paragraph (spec 11 section 6.5), or replaces its items by runs and line breaks (U+000B and U+2028) that are
    /// formatted like its first run, or like its end-of-paragraph run properties when it has no run. Setting it records one change. A run
    /// without text counts as the first run only when no run has text.
    /// </summary>
    /// <remarks>
    /// A line break reads as <c>\n</c>, which separates paragraphs when it is written, so the text of a paragraph with line breaks cannot be set
    /// again as it was read: use <c>\v</c> for the breaks.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The value holds U+000A, U+000D or U+2029, a character that XML 1.0 does not allow or an unpaired surrogate; the message names the code point
    /// and its index, and nothing changes.
    /// </exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The value exceeds a limit of spec 11 section 8.2; PS1111 is reported and nothing changes.</exception>
    public string Text
    {
        get => AgentText.GetText(this);
        set
        {
            TextValidation.ThrowIfInvalidParagraphText(value, nameof(value));
            TextLimits.RequireParagraphText(this, value);
            using var batch = ChangeBatch.Begin(this);
            ReplaceText(value, FindRun(withText: true) ?? FindRun(withText: false), TextEditReadState.Of(Body));
        }
    }

    /// <summary>Finds the first run.</summary>
    /// <param name="withText"><see langword="true"/> to skip runs without text.</param>
    /// <returns>The run, or <see langword="null"/>.</returns>
    internal Run? FindRun(bool withText)
    {
        foreach (InlineItem item in _items)
        {
            if (item is Run run && (!withText || run.Text.Length > 0))
            {
                return run;
            }
        }

        return null;
    }

    /// <summary>Replaces the items by the text of one paragraph. The caller holds a change batch and has checked the text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="host">The run whose formatting the text takes; it stays and holds the first line with text. <see langword="null"/> for the end-of-paragraph run properties.</param>
    /// <param name="state">What the reader kept for the body.</param>
    internal void ReplaceText(string text, Run? host, TextEditReadState state)
    {
        string[] lines = TextEditing.SplitLines(text);
        RunProperties source = host?.Properties ?? EndProperties;
        RunProperties format = TextEditing.FormatOf(source);
        int first = Array.FindIndex(lines, static line => line.Length > 0);
        if (host is null || first < 0)
        {
            List<InlineItem> items = TextEditing.CreateItems(lines, format, source, state);
            DetachRange(0, _items.Count);
            AttachRange(0, items);
            return;
        }

        int index = IndexOf(host);
        DetachRange(index + 1, _items.Count - index - 1);
        DetachRange(0, index);
        RunSplitter.SetText(host, lines[first]);
        lines[first] = string.Empty;
        AttachRange(1, TextEditing.CreateItems(lines.AsSpan(first), format, source, state));
        AttachRange(0, TextEditing.CreateItems(lines.AsSpan(0, first + 1), format, source, state));
    }
}

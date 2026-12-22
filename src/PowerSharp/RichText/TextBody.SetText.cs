// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx.Text;

namespace PowerSharp.RichText;

/// <summary>Replacing the whole text of a body (spec 11 section 6.6.1, FR-TXT-230).</summary>
public sealed partial class TextBody
{
    /// <summary>
    /// Replaces the text of the body. <c>\r\n</c>, <c>\n</c>, <c>\r</c> and U+2029 separate paragraphs; U+000B and U+2028 become line
    /// breaks. An empty text leaves one empty paragraph. The call records one change.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="mode">
    /// <see cref="TextSetMode.KeepFormatting"/> to format each paragraph like the one at its place, or like the last one when there is none: its
    /// paragraph properties, its end-of-paragraph run properties and the properties of its first run with text (of the end of the paragraph when it has none);
    /// <see cref="TextSetMode.ClearFormatting"/> to declare nothing. Fields, math and preserved inline items of the old text go in both modes.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="text"/> holds a character that XML 1.0 does not allow or an unpaired surrogate; the message names the code point and its index, and nothing changes.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a member of <see cref="TextSetMode"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">
    /// <paramref name="text"/> exceeds a limit of spec 11 section 8.2; PS1111 is reported and nothing changes.
    /// </exception>
    public void SetText(string text, TextSetMode mode = TextSetMode.KeepFormatting)
    {
        string[] parts = TextEditing.SplitParagraphs(text, nameof(text));
        ModelProperty.ThrowIfUndefined(mode, nameof(mode));
        TextEditing.RequireRoom(this, parts, _paragraphs.Count, AgentText.GetLength(this));
        using var batch = ChangeBatch.Begin(this);
        if (mode == TextSetMode.ClearFormatting)
        {
            var plain = new RunProperties();
            var paragraphs = new Paragraph[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                paragraphs[i] = TextEditing.CreateParagraph(new Paragraph(), parts[i], plain, plain, default);
            }

            DetachRange(0, _paragraphs.Count);
            AttachRange(0, paragraphs);
            return;
        }

        var state = TextEditReadState.Of(this);
        int count = _paragraphs.Count;
        Paragraph last = _paragraphs[count - 1];
        RunProperties lastSource = last.FindRun(withText: true)?.Properties ?? last.EndProperties;
        for (int i = 0; i < count && i < parts.Length; i++)
        {
            _paragraphs[i].ReplaceText(parts[i], _paragraphs[i].FindRun(withText: true), state);
        }

        if (parts.Length > count)
        {
            RunProperties format = TextEditing.FormatOf(lastSource);
            var added = new List<Paragraph>(parts.Length - count);
            for (int i = count; i < parts.Length; i++)
            {
                added.Add(TextEditing.CreateParagraph(last, parts[i], format, lastSource, state));
            }

            AttachRange(count, added);
        }
        else
        {
            DetachRange(parts.Length, count - parts.Length);
        }
    }
}

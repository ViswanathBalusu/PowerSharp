// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.AgentInterface.Views;
using PowerSharp.RichText;

namespace PowerSharp.Ai.Translation;

/// <summary>What a mark in the markup of a segment stands for.</summary>
internal enum SegmentMarkKind
{
    /// <summary>Text with one formatting and one hyperlink: <c>&lt;r id="1"&gt;…&lt;/r&gt;</c>. The only kind whose text is translated.</summary>
    Run,

    /// <summary>A field, such as a slide number: <c>&lt;f id="2"&gt;…&lt;/f&gt;</c>. Its text helps to understand the sentence and is computed, so it does not come back.</summary>
    Field,

    /// <summary>A line break: <c>&lt;br id="3"/&gt;</c>.</summary>
    Break,

    /// <summary>An equation or content that the model does not know: <c>&lt;x id="4"/&gt;</c>.</summary>
    Object,
}

/// <summary>A mark of a segment.</summary>
/// <param name="Id">The number, which no other mark of the segmenter has.</param>
/// <param name="Kind">What it stands for.</param>
/// <param name="Items">The items of the paragraph behind it: one, or several runs side by side that differ in nothing that shows.</param>
/// <param name="Text">The text; empty for a break and an object.</param>
internal sealed record SegmentMark(int Id, SegmentMarkKind Kind, IReadOnlyList<InlineItem> Items, string Text);

/// <summary>A paragraph as the model gets it, so that a sentence is whole and the formatting is found again (FR-AIS-180).</summary>
/// <param name="Id">The number of the segment.</param>
/// <param name="Paragraph">The paragraph.</param>
/// <param name="Marks">The marks, in the order of the paragraph. Together they are all of its items.</param>
internal sealed record TranslationSegment(int Id, Paragraph Paragraph, IReadOnlyList<SegmentMark> Marks)
{
    /// <summary>Gets the text with the marks. In the text itself <c>&amp;</c>, <c>&lt;</c> and <c>&gt;</c> are escaped, so that a deck cannot bring marks of its own.</summary>
    internal string Markup
    {
        get
        {
            var text = new StringBuilder();
            foreach (SegmentMark mark in Marks)
            {
                string name = NameOf(mark.Kind);
                _ = text.Append(CultureInfo.InvariantCulture, $"<{name} id=\"{mark.Id}\"");
                _ = mark.Kind is SegmentMarkKind.Break or SegmentMarkKind.Object
                    ? text.Append("/>")
                    : text.Append('>').Append(Escape(mark.Text)).Append("</").Append(name).Append('>');
            }

            return text.ToString();
        }
    }

    /// <summary>Gives the name of the element of a kind.</summary>
    internal static string NameOf(SegmentMarkKind kind)
    {
        return kind switch { SegmentMarkKind.Run => "r", SegmentMarkKind.Field => "f", SegmentMarkKind.Break => "br", _ => "x" };
    }

    // Characters that nobody sees are written as references, so that they stay what they are and cannot turn the text around that follows (TR-AIS-007).
    private static string Escape(string text)
    {
        var escaped = new StringBuilder(text.Length);
        foreach (Rune rune in text.EnumerateRunes())
        {
            _ = rune.Value switch
            {
                '&' => escaped.Append("&amp;"),
                '<' => escaped.Append("&lt;"),
                '>' => escaped.Append("&gt;"),
                < ' ' and not '\t' or (>= 0x7F and < 0xA0) or 0x2028 or 0x2029 => escaped.Append(CultureInfo.InvariantCulture, $"&#x{rune.Value:X};"),
                < 0x10000 when DeckViewValue.IsBidiFormat((char)rune.Value) => escaped.Append(CultureInfo.InvariantCulture, $"&#x{rune.Value:X};"),
                _ => escaped.Append(rune.ToString()),
            };
        }

        return escaped.ToString();
    }
}

/// <summary>Cuts paragraphs into segments with numbered marks (FR-AIS-040, T39.11.01). It changes nothing.</summary>
internal sealed class RunSegmenter
{
    // A file is often cut into runs by the proofing tools, in the middle of words. The language does not count, because the translation sets it.
    private static readonly RunPropertiesComparer s_sameLook = RunPropertiesComparer.Ignoring(
    [
        .. RunPropertiesComparer.Default.Ignored,
        nameof(RunProperties.Language),
        nameof(RunProperties.AlternateLanguage),
        nameof(RunProperties.NoProof),
    ]);

    private readonly List<TranslationSegment> _segments = [];
    private int _marks;

    /// <summary>Gets the segments so far.</summary>
    internal IReadOnlyList<TranslationSegment> Segments => _segments;

    /// <summary>Adds a paragraph.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <returns>The segment, or <see langword="null"/> when the runs of the paragraph have no letter, so that there is nothing to translate.</returns>
    internal TranslationSegment? Add(Paragraph paragraph)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        if (!paragraph.Runs.Any(static run => HasLetter(run.Text)))
        {
            return null;
        }

        var marks = new List<SegmentMark>();
        for (int i = 0; i < paragraph.Items.Count; i++)
        {
            InlineItem item = paragraph.Items[i];
            switch (item)
            {
                case Run first:
                    var runs = new List<InlineItem> { first };
                    var text = new StringBuilder(first.Text);
                    while (i + 1 < paragraph.Items.Count && paragraph.Items[i + 1] is Run next && s_sameLook.Equals(first.Properties, next.Properties))
                    {
                        runs.Add(next);
                        _ = text.Append(next.Text);
                        i++;
                    }

                    marks.Add(new SegmentMark(++_marks, SegmentMarkKind.Run, runs, text.ToString()));
                    break;
                case TextField field:
                    marks.Add(new SegmentMark(++_marks, SegmentMarkKind.Field, [field], field.CachedText));
                    break;
                case LineBreak:
                    marks.Add(new SegmentMark(++_marks, SegmentMarkKind.Break, [item], string.Empty));
                    break;
                default:
                    marks.Add(new SegmentMark(++_marks, SegmentMarkKind.Object, [item], string.Empty));
                    break;
            }
        }

        var segment = new TranslationSegment(_segments.Count + 1, paragraph, marks);
        _segments.Add(segment);
        return segment;
    }

    private static bool HasLetter(string text)
    {
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (Rune.IsLetter(rune))
            {
                return true;
            }
        }

        return false;
    }
}

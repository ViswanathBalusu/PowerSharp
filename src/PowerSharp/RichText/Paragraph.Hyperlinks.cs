// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.RichText;

/// <summary>One link of a paragraph: the adjacent runs and fields that hold equal hyperlinks (spec 11 FR-TXT-192).</summary>
public sealed class HyperlinkRange
{
    internal HyperlinkRange(TextRange range, Hyperlink? click, Hyperlink? hover, string text)
    {
        Range = range;
        Click = click;
        Hover = hover;
        Text = text;
    }

    /// <summary>Gets the range of the link, in offsets of the body.</summary>
    public TextRange Range { get; }

    /// <summary>Gets the link that a click follows, with its target, or <see langword="null"/>.</summary>
    public Hyperlink? Click { get; }

    /// <summary>Gets the link that pointing at the text follows, or <see langword="null"/>.</summary>
    public Hyperlink? Hover { get; }

    /// <summary>Gets the displayed text.</summary>
    public string Text { get; }
}

/// <content>The links of a paragraph.</content>
public sealed partial class Paragraph
{
    /// <summary>
    /// Gets the links of the paragraph in text order. Adjacent items with equal click and hover links are one link, however the file
    /// relates them (FR-TXT-193).
    /// </summary>
    /// <returns>The links; the ranges are stale after the next change of the body.</returns>
    /// <exception cref="InvalidOperationException">The paragraph is not in a text body.</exception>
    public IReadOnlyList<HyperlinkRange> GetHyperlinkRanges()
    {
        _ = RequireBody("get the links of");
        var result = new List<HyperlinkRange>();
        string text = Text;
        HyperlinkComparer comparer = HyperlinkComparer.Instance;
        Hyperlink? click = null;
        Hyperlink? hover = null;
        int start = 0;
        int offset = 0;
        foreach (InlineItem item in _items)
        {
            // An item without text neither shows a link nor ends one.
            if (item.AgentLength == 0)
            {
                continue;
            }

            RunProperties? properties = RunSplitter.PropertiesOf(item);
            if (!comparer.Equals(click, properties?.ClickHyperlink) || !comparer.Equals(hover, properties?.HoverHyperlink))
            {
                Add();
                (click, hover, start) = (properties?.ClickHyperlink, properties?.HoverHyperlink, offset);
            }

            offset += item.AgentLength;
        }

        Add();
        return result;

        void Add()
        {
            if (click is not null || hover is not null)
            {
                result.Add(new HyperlinkRange(GetRange(start, offset - start), click, hover, text[start..offset]));
            }
        }
    }
}

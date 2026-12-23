// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Actions;

namespace PowerSharp.Formats.Ppt.Text;

/// <summary>A link of a range of the text; the ranges of one list do not overlap and are in order.</summary>
/// <param name="Begin">The first character.</param>
/// <param name="End">The position behind the last character.</param>
/// <param name="Link">The link.</param>
internal readonly record struct TextLink(int Begin, int End, Hyperlink Link);

/// <summary>Maps the interactive ranges of a text to run hyperlinks (T22.06.06, FR-PPT-107).</summary>
/// <param name="actions">Maps the action of a range.</param>
internal sealed class TextInteractiveMapper(InteractiveInfoMapper actions)
{
    /// <summary>Reads the links of a text.</summary>
    /// <param name="source">The text.</param>
    /// <param name="textLength">The number of characters.</param>
    /// <param name="mouseOver">Whether the links of the pointer are read rather than those of a click.</param>
    /// <returns>The links in order; where two ranges overlap, the one that begins first keeps its characters.</returns>
    internal List<TextLink> Read(TextSource source, int textLength, bool mouseOver)
    {
        var links = new List<TextLink>();
        foreach (InteractiveRange range in source.Links)
        {
            if (range.IsMouseOver == mouseOver && range.Begin < textLength && actions.Map(source.Reader, range.Info) is { } link)
            {
                links.Add(new TextLink(range.Begin, Math.Min(range.End, textLength), link));
            }
        }

        links.Sort(static (a, b) => a.Begin.CompareTo(b.Begin));
        var result = new List<TextLink>(links.Count);
        int end = 0;
        foreach (TextLink link in links)
        {
            int begin = Math.Max(link.Begin, end);
            if (link.End > begin)
            {
                result.Add(link with { Begin = begin });
                end = link.End;
            }
        }

        return result;
    }
}

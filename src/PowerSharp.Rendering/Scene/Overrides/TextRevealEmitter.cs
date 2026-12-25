// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Animation;
using PowerSharp.RichText;

namespace PowerSharp.Rendering.Scene;

/// <summary>Makes the ranges of a text that a reveal leaves out (FR-SCN-430). They are drawn as the ranges that animations hide, with the layout of the whole text.</summary>
internal static class TextRevealEmitter
{
    /// <summary>Gets the ranges that look otherwise than the text does: the part in progress, and what comes after it.</summary>
    internal static IReadOnlyList<TextRangeState> GetRanges(TextBody body, TextReveal reveal)
    {
        List<(int Start, int Length)> units = GetUnits(body, reveal.Unit);
        if (reveal.VisibleCount >= units.Count)
        {
            return [];
        }

        var ranges = new List<TextRangeState>(2);
        (int start, int length) = units[reveal.VisibleCount];
        if (reveal.InProgressOpacity is { } opacity)
        {
            ranges.Add(new TextRangeState(start, length) { Opacity = opacity });
            start = reveal.VisibleCount + 1 < units.Count ? units[reveal.VisibleCount + 1].Start : int.MaxValue;
        }

        if (start < int.MaxValue)
        {
            ranges.Add(new TextRangeState(start, int.MaxValue - start) { IsVisible = false });
        }

        return ranges;
    }

    // One character stands between two paragraphs, as in all ranges of a body.
    private static List<(int Start, int Length)> GetUnits(TextBody body, TextRevealUnit unit)
    {
        var units = new List<(int Start, int Length)>();
        int start = 0;
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            int length = paragraph.Items.Sum(static item => item.AgentLength);
            if (unit == TextRevealUnit.Paragraph)
            {
                units.Add((start, length));
            }
            else
            {
                PowerSharp.Animation.TextUnits.AddTo(units, AgentText.GetText(paragraph), start, unit == TextRevealUnit.Word ? IterationUnit.Word : IterationUnit.Letter);
            }

            start += length + 1;
        }

        return units;
    }
}

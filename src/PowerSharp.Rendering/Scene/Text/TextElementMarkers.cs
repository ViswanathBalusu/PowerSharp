// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>Marks the paragraphs, runs and equations of a text body with their refs (FR-SCN-501).</summary>
internal sealed class TextElementMarkers
{
    private readonly TextBody _body;
    private readonly string _ref;
    private readonly Dictionary<int, int[]> _starts = [];

    private TextElementMarkers(TextBody body, string reference, bool marksRuns)
    {
        _body = body;
        _ref = reference;
        MarksRuns = marksRuns;
    }

    /// <summary>Gets a value indicating whether runs are marked and not only paragraphs.</summary>
    internal bool MarksRuns { get; }

    /// <summary>Gets the markers of a body, or <see langword="null"/> when the options ask for none or the body has no ref.</summary>
    internal static TextElementMarkers? Of(TextBody body, RenderOptions options)
    {
        return options.ElementMarkers >= ElementMarkerLevel.Paragraph && ElementRef.TryOf(body, out ElementRef? reference)
            ? new TextElementMarkers(body, reference.ToString(), options.ElementMarkers >= ElementMarkerLevel.Run)
            : null;
    }

    /// <summary>Gets the ref of a paragraph.</summary>
    internal string GetParagraph(int paragraph)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{_ref}/para:{paragraph}");
    }

    /// <summary>Gets the ref of a run of a paragraph.</summary>
    internal string GetRun(int paragraph, int run)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{_ref}/para:{paragraph}/run:{run}");
    }

    /// <summary>Gets the ref of an equation, or <see langword="null"/> for other inline objects.</summary>
    internal static string? GetEquation(InlineItem item)
    {
        return item is MathItem && ElementRef.TryOf(item, out ElementRef? reference) ? reference.ToString() : null;
    }

    /// <summary>Cuts a glyph run at the ends of the runs of the presentation.</summary>
    internal IEnumerable<(PositionedGlyphRun Piece, int Unit)> Split(PositionedGlyphRun run)
    {
        int[] starts = GetStarts(run.ParagraphIndex);
        return GlyphRunSplitter.Split(run, offset => FindRun(starts, offset));
    }

    private int[] GetStarts(int paragraph)
    {
        if (!_starts.TryGetValue(paragraph, out int[]? starts))
        {
            IReadOnlyList<InlineItem> items = _body.Paragraphs[paragraph].Items;
            starts = new int[items.Count];
            for (int i = 1; i < starts.Length; i++)
            {
                starts[i] = starts[i - 1] + items[i - 1].AgentLength;
            }

            _starts.Add(paragraph, starts);
        }

        return starts;
    }

    // An empty run starts where the next one does; the characters belong to the last item that starts there.
    private static int FindRun(int[] starts, int offset)
    {
        int index = Array.BinarySearch(starts, offset);
        if (index < 0)
        {
            return Math.Max(~index - 1, 0);
        }

        while (index + 1 < starts.Length && starts[index + 1] == offset)
        {
            index++;
        }

        return index;
    }
}

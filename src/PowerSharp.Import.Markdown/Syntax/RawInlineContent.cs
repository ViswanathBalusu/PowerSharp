// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Import.Markdown.Syntax;

/// <summary>
/// A run of <see cref="RawInlineContent.Text"/> that was copied from one place of the source: the characters
/// <c>[TextOffset, TextOffset + Length)</c> of the text are the source characters that start at
/// <see cref="Line"/> and <see cref="Column"/> and continue on that line.
/// </summary>
/// <param name="TextOffset">The offset of the run in the text.</param>
/// <param name="Length">The number of UTF-16 code units in the run, at least 1.</param>
/// <param name="Line">The 1-based source line of the first character.</param>
/// <param name="Column">The 1-based source column of the first character, in UTF-16 code units; a tab is one column.</param>
internal readonly record struct RawSegment(int TextOffset, int Length, int Line, int Column);

/// <summary>
/// The inline source text of a paragraph, heading or table cell, as the block phase leaves it for the inline phase.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Text"/> is what the inline parser reads: the lines of the block joined with <c>\n</c>, the indentation
/// of each line and the container prefixes (<c>&gt;</c>, list indentation) removed, trailing spaces and tabs of the
/// last line removed (those of the other lines are kept, because two of them make a hard break). Escapes and
/// character references are not resolved. In a table cell the escaped pipes <c>\|</c> are already <c>|</c>.
/// </para>
/// <para>
/// <see cref="Segments"/> map offsets of the text back to the source so the inline phase can give its nodes a
/// <see cref="SourceSpan"/>. Offsets between two segments (the line breaks) map to the position just after the
/// previous segment.
/// </para>
/// </remarks>
internal sealed class RawInlineContent
{
    private readonly RawSegment[] _segments;

    /// <summary>Creates raw content.</summary>
    /// <param name="text">The text.</param>
    /// <param name="segments">The runs of the text, in order of <see cref="RawSegment.TextOffset"/> without overlap.</param>
    public RawInlineContent(string text, IEnumerable<RawSegment> segments)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(segments);
        Text = text;
        _segments = [.. segments];
    }

    /// <summary>Gets content without text.</summary>
    public static RawInlineContent Empty { get; } = new(string.Empty, []);

    /// <summary>Gets the text.</summary>
    public string Text { get; }

    /// <summary>Gets the runs that map the text to the source.</summary>
    public IReadOnlyList<RawSegment> Segments => _segments;

    /// <summary>Gets a value that tells whether the text is empty.</summary>
    public bool IsEmpty => Text.Length == 0;

    /// <summary>Finds the source position of a character of the text.</summary>
    /// <param name="textOffset">The offset in <see cref="Text"/>; <c>Text.Length</c> gives the position after the last character.</param>
    /// <param name="line">The 1-based source line.</param>
    /// <param name="column">The 1-based source column.</param>
    /// <returns><see langword="false"/> when the offset is outside the text or the content has no source position.</returns>
    public bool TryGetPosition(int textOffset, out int line, out int column)
    {
        line = 0;
        column = 0;
        if (textOffset < 0 || textOffset > Text.Length || _segments.Length == 0)
        {
            return false;
        }

        int low = 0;
        int high = _segments.Length - 1;
        int found = -1;
        while (low <= high)
        {
            int middle = low + ((high - low) / 2);
            if (_segments[middle].TextOffset <= textOffset)
            {
                found = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        if (found < 0)
        {
            return false;
        }

        RawSegment segment = _segments[found];
        line = segment.Line;
        column = segment.Column + (textOffset - segment.TextOffset);
        return true;
    }

    /// <summary>Returns the part of the content that starts at an offset.</summary>
    /// <param name="start">The first offset to keep.</param>
    /// <param name="length">The number of characters to keep.</param>
    /// <returns>New content whose text is a substring and whose segments are clipped and moved accordingly.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range lies outside the text.</exception>
    public RawInlineContent Slice(int start, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(start + length, Text.Length);
        if (length == 0)
        {
            return Empty;
        }

        int end = start + length;
        List<RawSegment> clipped = [];
        foreach (RawSegment segment in _segments)
        {
            int segmentEnd = segment.TextOffset + segment.Length;
            if (segmentEnd <= start || segment.TextOffset >= end)
            {
                continue;
            }

            int from = Math.Max(segment.TextOffset, start);
            int to = Math.Min(segmentEnd, end);
            clipped.Add(new RawSegment(from - start, to - from, segment.Line, segment.Column + (from - segment.TextOffset)));
        }

        return new RawInlineContent(Text.Substring(start, length), clipped);
    }
}

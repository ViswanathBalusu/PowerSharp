// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.SmartArt;

/// <content>Outline text (spec 18 section 6.14).</content>
public sealed partial record SmartArtNodeSpec
{
    /// <summary>
    /// Builds a node tree from nested list text (FR-SMA-265): one node for each line that is not blank. The first indented line fixes the indentation unit, a
    /// number of spaces or one tab; a leading marker (<c>-</c>, <c>*</c>, <c>•</c>, digits or a letter followed by <c>.</c> or <c>)</c>) and the space after it
    /// are removed.
    /// </summary>
    /// <param name="text">The outline.</param>
    /// <returns>The nodes of the top level; empty for a blank text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// A line is indented by no whole number of units, by more than one unit deeper than the line before it, or mixes tabs and spaces where the unit is one of
    /// them only; the message names the line. Also when there are more lines than a diagram may have nodes.
    /// </exception>
    public static IReadOnlyList<SmartArtNodeSpec> ParseOutline(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (TryReadOutline(text, out IReadOnlyList<SmartArtNodeSpec>? nodes, out int line))
        {
            return nodes;
        }

        throw new ArgumentException(
            line == 0
                ? FormattableString.Invariant($"A diagram can have at most {ResourceLimits.Server.MaxSmartArtNodes} nodes.")
                : FormattableString.Invariant($"The indentation of line {line} is inconsistent."),
            nameof(text));
    }

    /// <summary>Reads an outline.</summary>
    /// <param name="text">The outline.</param>
    /// <param name="nodes">The nodes.</param>
    /// <param name="badLine">The number of the line with the inconsistent indentation, from 1; 0 when there are too many nodes.</param>
    internal static bool TryReadOutline(string text, [NotNullWhen(true)] out IReadOnlyList<SmartArtNodeSpec>? nodes, out int badLine)
    {
        nodes = null;
        var lines = new List<(int Level, string Text)>();
        int spaces = 0;
        bool hasUnit = false;
        int number = 0;
        ReadOnlySpan<char> rest = text;
        while (!rest.IsEmpty)
        {
            number++;
            badLine = number;
            int end = rest.IndexOfAny('\r', '\n');
            ReadOnlySpan<char> line = end < 0 ? rest : rest[..end];
            rest = end < 0 ? [] : rest[(end + (rest[end] == '\r' && end + 1 < rest.Length && rest[end + 1] == '\n' ? 2 : 1))..];
            if (line.Trim().IsEmpty)
            {
                continue;
            }

            int indent = line.Length - line.TrimStart(" \t").Length;
            int tabs = line[..indent].Count('\t');
            int blanks = indent - tabs;
            if (indent > 0 && !hasUnit)
            {
                if (tabs > 0 && blanks > 0)
                {
                    return false;
                }

                hasUnit = true;
                spaces = blanks;
            }

            // A tab is a unit; spaces count only when the first indented line fixed their number.
            if (blanks > 0 && (spaces == 0 || blanks % spaces != 0))
            {
                return false;
            }

            int level = tabs + (blanks == 0 ? 0 : blanks / spaces);
            if (level > (lines.Count == 0 ? 0 : lines[^1].Level + 1))
            {
                return false;
            }

            if (lines.Count == ResourceLimits.Server.MaxSmartArtNodes)
            {
                badLine = 0;
                return false;
            }

            lines.Add((level, WithoutMarker(line[indent..].TrimEnd()).ToString()));
        }

        // From the last line back, so that the children of a line are there when it is made.
        var below = new List<List<SmartArtNodeSpec>>();
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            (int level, string content) = lines[i];
            while (below.Count <= level + 1)
            {
                below.Add([]);
            }

            List<SmartArtNodeSpec> children = below[level + 1];
            below[level].Add(new SmartArtNodeSpec(content, children.Count == 0 ? null : [.. Enumerable.Reverse(children)]));
            below[level + 1] = [];
        }

        badLine = 0;
        nodes = below.Count == 0 ? [] : [.. Enumerable.Reverse(below[0])];
        return true;
    }

    private static ReadOnlySpan<char> WithoutMarker(ReadOnlySpan<char> line)
    {
        int length = 0;
        if (line[0] is '-' or '*' or '\u2022')
        {
            length = 1;
        }
        else
        {
            int digits = 0;
            while (digits < line.Length && char.IsAsciiDigit(line[digits]))
            {
                digits++;
            }

            int label = digits > 0 ? digits : char.IsLetter(line[0]) ? 1 : 0;
            if (label > 0 && label < line.Length && line[label] is '.' or ')')
            {
                length = label + 1;
            }
        }

        // Without a space after it the sign is part of the text, as in "-5 degrees".
        return length == 0 || (length < line.Length && line[length] is not (' ' or '\t')) ? line : line[length..].TrimStart();
    }
}

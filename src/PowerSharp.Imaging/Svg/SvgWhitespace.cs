// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp.Imaging.Svg;

/// <summary>
/// The white space rules of SVG text (spec 14 section 6.9.9, FR-IMG-516; SVG 1.1 section 10.15): <c>xml:space="default"</c> removes the
/// newlines, turns tabs into spaces, drops the spaces at the start and at the end of the text of the <c>text</c> element and collapses
/// every run of spaces, also across the <c>tspan</c> elements, to one; <c>xml:space="preserve"</c> turns newlines and tabs into spaces and
/// keeps every space.
/// </summary>
/// <remarks>
/// <para>
/// <b>Where the mode comes from.</b> Each piece of character data has the <c>xml:space</c> of the nearest ancestor-or-self element that
/// has the attribute (the attribute is inherited), <c>default</c> when there is none; a value other than <c>preserve</c> and
/// <c>default</c> is ignored, and the search goes on to the parent.
/// </para>
/// <para>
/// <b>Mixed modes.</b> Spaces of a piece in <c>default</c> mode are collapsed against the character before them whatever the mode of the
/// piece it belongs to: a space that follows a space is dropped. The start of the text counts as a space, so a leading space of default
/// text goes away, and the trailing spaces of the last pieces are dropped as long as those pieces are in default mode; a preserved piece
/// is never trimmed. The characters of one text element that decide the layout are the Unicode scalar values of the result.
/// </para>
/// </remarks>
internal static class SvgWhitespace
{
    /// <summary>Gets whether the <c>xml:space</c> of an element, with the inheritance, is <c>preserve</c>.</summary>
    /// <param name="element">The element that contains the character data.</param>
    /// <returns><see langword="true"/> for <c>preserve</c>, <see langword="false"/> for <c>default</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
    internal static bool IsPreserve(SvgElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        for (SvgElement? current = element; current is not null; current = current.Parent)
        {
            if (current.TryGetAttribute(SvgNames.XmlSpace, out string? value))
            {
                string trimmed = value.Trim();
                if (string.Equals(trimmed, "preserve", StringComparison.Ordinal))
                {
                    return true;
                }

                if (string.Equals(trimmed, "default", StringComparison.Ordinal))
                {
                    return false;
                }
            }
        }

        return false;
    }

    /// <summary>Applies the rules to the pieces of character data of a <c>text</c> element, in document order.</summary>
    /// <param name="pieces">The character data of each piece, as it is in the document.</param>
    /// <param name="preserve">For each piece whether its mode is <c>preserve</c>.</param>
    /// <returns>The pieces after the rules; a piece may become empty.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The lists have different lengths.</exception>
    internal static string[] Process(IReadOnlyList<string> pieces, IReadOnlyList<bool> preserve)
    {
        ArgumentNullException.ThrowIfNull(pieces);
        ArgumentNullException.ThrowIfNull(preserve);
        if (pieces.Count != preserve.Count)
        {
            throw new ArgumentException("There must be one mode for each piece.", nameof(preserve));
        }

        string[] result = new string[pieces.Count];
        bool previousIsSpace = true;
        var builder = new StringBuilder();
        for (int i = 0; i < pieces.Count; i++)
        {
            string piece = pieces[i];
            builder.Clear();
            if (preserve[i])
            {
                foreach (char c in piece)
                {
                    builder.Append(c is '\n' or '\r' or '\t' ? ' ' : c);
                }

                result[i] = builder.ToString();
                previousIsSpace = builder.Length > 0 && builder[^1] == ' ';
                continue;
            }

            foreach (char c in piece)
            {
                if (c is '\n' or '\r')
                {
                    continue;
                }

                char current = c == '\t' ? ' ' : c;
                if (current == ' ' && previousIsSpace)
                {
                    continue;
                }

                builder.Append(current);
                previousIsSpace = current == ' ';
            }

            result[i] = builder.ToString();
        }

        // The trailing spaces: the last pieces that are in default mode lose their final space.
        for (int i = result.Length - 1; i >= 0; i--)
        {
            if (preserve[i])
            {
                if (result[i].Length > 0)
                {
                    break;
                }

                continue;
            }

            if (result[i].Length > 0)
            {
                if (result[i][^1] == ' ')
                {
                    result[i] = result[i][..^1];
                }

                if (result[i].Length > 0)
                {
                    break;
                }
            }
        }

        return result;
    }
}

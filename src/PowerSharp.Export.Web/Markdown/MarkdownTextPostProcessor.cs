// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp.Export.Web;

/// <summary>Repeated spaces, empty lines and line endings (FR-WEB-246 to FR-WEB-248).</summary>
/// <remarks>
/// The spaces are changed in the text of the deck before it becomes Markdown, because in the document an indentation, a hard break and a table have spaces of their own.
/// Empty lines and line endings are changed in the finished document, so also in code blocks and tables.
/// </remarks>
internal static class MarkdownTextPostProcessor
{
    private const char NoBreakSpace = '\u00A0';

    // The number of spaces before the text goes in and the number at its end comes out, so a run can go on through several stretches of one line.
    public static string HandleSpaces(string text, RepeatedSpaceHandling handling, ref int spaces)
    {
        if (handling == RepeatedSpaceHandling.None)
        {
            return text;
        }

        StringBuilder? changed = null;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] != ' ')
            {
                spaces = 0;
                continue;
            }

            if (spaces > 0 && (handling == RepeatedSpaceHandling.AllButFirstToNbsp || spaces % 2 == 1))
            {
                changed ??= new StringBuilder(text);
                changed[i] = NoBreakSpace;
            }

            spaces++;
        }

        return changed?.ToString() ?? text;
    }

    public static string HandleSpaces(string text, RepeatedSpaceHandling handling)
    {
        int spaces = 0;
        return HandleSpaces(text, handling, ref spaces);
    }

    // The blocks of a document with one blank line between them and one line ending after the last. An empty block is an empty paragraph.
    public static string Finish(IReadOnlyList<string> blocks, bool removeEmptyLines, MarkdownNewLine newLine)
    {
        int last = blocks.Count - 1;
        while (last >= 0 && blocks[last].Length == 0)
        {
            last--;
        }

        var text = new StringBuilder();
        for (int i = 0; i <= last; i++)
        {
            if (removeEmptyLines && blocks[i].Length == 0)
            {
                continue;
            }

            _ = text.Append(text.Length == 0 ? string.Empty : "\n\n").Append(removeEmptyLines ? CollapseEmptyLines(blocks[i]) : blocks[i]);
        }

        if (text.Length == 0)
        {
            return string.Empty;
        }

        string document = text.Append('\n').ToString();
        return newLine switch
        {
            MarkdownNewLine.CrLf => document.Replace("\n", "\r\n", StringComparison.Ordinal),
            MarkdownNewLine.Cr => document.Replace('\n', '\r'),
            _ => document,
        };
    }

    private static string CollapseEmptyLines(string block)
    {
        if (!block.Contains("\n\n\n", StringComparison.Ordinal))
        {
            return block;
        }

        var text = new StringBuilder(block.Length);
        int breaks = 0;
        foreach (char c in block)
        {
            breaks = c == '\n' ? breaks + 1 : 0;
            _ = breaks > 2 ? text : text.Append(c);
        }

        return text.ToString();
    }
}

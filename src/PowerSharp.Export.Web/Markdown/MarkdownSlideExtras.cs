// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PowerSharp.Export.Web;

/// <summary>Writes what follows the heading and the content of a slide: the line with its number, its notes and its comments (FR-WEB-242, FR-WEB-243, FR-WEB-245).</summary>
internal static class MarkdownSlideExtras
{
    /// <summary>The deepest quote; the replies below it stay at this level.</summary>
    public const int MaxQuoteLevel = 32;

    // The format has been checked: {0} is the number, {1} the count, and a doubled brace stands for itself.
    public static string? NumberLine(string format, int number, int count, MarkdownEscaper escaper)
    {
        var line = new StringBuilder(format.Length + 8);
        for (int i = 0; i < format.Length; i++)
        {
            char c = format[i];
            if (c == '{' && format[i + 1] != '{')
            {
                _ = line.Append(CultureInfo.InvariantCulture, $"{(format[i + 1] == '0' ? number : count)}");
                i += 2;
            }
            else
            {
                _ = line.Append(c);
                i += c is '{' or '}' ? 1 : 0;
            }
        }

        string text = MarkdownWriter.FoldToLine(line.ToString()).Trim();
        return text.Length == 0 ? null : "*" + escaper.Escape(MarkdownTextPostProcessor.HandleSpaces(text, escaper.Spaces)) + "*";
    }

    // The paragraphs are written as in a document of their own, every line of which is then quoted.
    public static string Notes(IReadOnlyList<MarkdownParagraph> notes, MarkdownFeatureSet features, MarkdownEscaper escaper, bool removesEmptyLines)
    {
        var writer = new MarkdownWriter(features, escaper, removesEmptyLines);
        writer.WriteBlock("**Notes**");
        new MarkdownBlockWriter(writer, features).WriteShape(new MarkdownTextShape(notes));
        return string.Join('\n', writer.ToText().TrimEnd('\n').Split('\n').Select(static line => line.Length == 0 ? ">" : "> " + line));
    }

    // A comment and its replies, each a level deeper than what it answers.
    public static string Comments(IReadOnlyList<MarkdownComment> thread, MarkdownEscaper escaper)
    {
        var text = new StringBuilder();
        int previous = 0;
        foreach (MarkdownComment comment in thread)
        {
            int level = Math.Clamp(comment.Level, 0, MaxQuoteLevel - 1);
            if (text.Length != 0)
            {
                // The empty line is of the outer quote, or the comment would go on in the deeper one before it.
                _ = text.Append('\n').Append(Quote(Math.Min(level, previous))).Append('\n');
            }

            string head = (comment.Author.Length == 0 ? string.Empty : "**" + comment.Author + "** ") + (comment.Date is null ? string.Empty : "(" + comment.Date + ")");
            string line = head.Length == 0 ? escaper.EscapeLineStart(comment.Text) : head.TrimEnd() + ": " + comment.Text;
            _ = text.Append(Quote(level)).Append(' ').Append(line.TrimEnd(' '));
            previous = level;
        }

        return text.ToString();
    }

    private static string Quote(int level)
    {
        return string.Create((level * 2) + 1, 0, static (span, _) =>
        {
            for (int i = 0; i < span.Length; i++)
            {
                span[i] = i % 2 == 0 ? '>' : ' ';
            }
        });
    }
}

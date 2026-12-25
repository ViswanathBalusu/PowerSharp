// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Formatting;
using PowerSharp.Import.Markdown.Mapping;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Import.Markdown.Highlighting;

/// <summary>Colors the fenced code of a built deck with accent colors of its theme (spec 40 FR-ENH-063, T40.11.07).</summary>
/// <remarks>
/// The outline has no colors, so this runs after the builder: it finds the paragraphs that hold the lines of a code block, in the shapes that the report names for the text of the
/// slide, and cuts their runs at the tokens. A line that the builder divided, and code in a language that is not known, stays plain.
/// </remarks>
internal static class CodeColorizer
{
    // How many lines are looked at for a paragraph; a line is skipped only when the builder divided it.
    private const int MaxLookAhead = 64;

    /// <summary>Returns the theme color of a kind of token.</summary>
    /// <param name="kind">The kind.</param>
    public static SchemeColor ColorOf(TokenClass kind)
    {
        return kind switch
        {
            TokenClass.Keyword => SchemeColor.Accent1,
            TokenClass.String => SchemeColor.Accent2,
            TokenClass.Comment => SchemeColor.Accent3,
            _ => SchemeColor.Accent4,
        };
    }

    /// <summary>Colors the code of a deck.</summary>
    /// <param name="presentation">The deck.</param>
    /// <param name="report">What the builder made.</param>
    /// <param name="blocks">The code blocks of the outline, in order.</param>
    /// <returns><see langword="true"/> when something was colored.</returns>
    public static bool Apply(Presentation presentation, BuildReport report, IReadOnlyList<OutlineCode> blocks)
    {
        bool changed = false;
        foreach ((Paragraph paragraph, Run run, Line line) in Match(presentation, report, blocks).SelectMany(static shape => shape.Lines))
        {
            changed |= Color(paragraph, run, line);
        }

        return changed;
    }

    /// <summary>Finds the paragraphs that hold the lines of the code blocks, shape by shape. It is evaluated at once, so that the caller can change them.</summary>
    /// <param name="presentation">The deck.</param>
    /// <param name="report">What the builder made.</param>
    /// <param name="blocks">The code blocks of the outline, in order.</param>
    /// <returns>The shapes with code, and in each the paragraphs with their run and line.</returns>
    internal static IReadOnlyList<(AutoShape Shape, IReadOnlyList<(Paragraph Paragraph, Run Run, Line Line)> Lines)> Match(Presentation presentation, BuildReport report, IReadOnlyList<OutlineCode> blocks)
    {
        var result = new List<(AutoShape, IReadOnlyList<(Paragraph, Run, Line)>)>();
        foreach (IGrouping<string, OutlineCode> slide in blocks.GroupBy(static block => block.Item, StringComparer.Ordinal))
        {
            List<Line> lines = [.. slide.SelectMany(LinesOf)];
            if (report.Slides.FirstOrDefault(item => item.Item == slide.Key) is not { } built)
            {
                continue;
            }

            int next = 0;
            foreach (BuiltElement element in built.Slides.SelectMany(static page => page.Elements))
            {
                if (element.Item != slide.Key + "/body" && element.Item != slide.Key + "/bullets")
                {
                    continue;
                }

                if (element.Ref.Resolve(presentation).Node is not AutoShape { TextBody: { } text } shape)
                {
                    continue;
                }

                var matched = new List<(Paragraph, Run, Line)>();
                foreach (Paragraph paragraph in text.Paragraphs)
                {
                    if (paragraph.Items.Count != 1 || paragraph.Items[0] is not Run { Properties.Latin: not null } run)
                    {
                        continue;
                    }

                    string shown = run.Text.Trim();
                    int found = lines.FindIndex(next, Math.Min(MaxLookAhead, lines.Count - next), line => line.Text == shown);
                    if (found >= 0)
                    {
                        matched.Add((paragraph, run, lines[found]));
                        next = found + 1;
                    }
                }

                if (matched.Count > 0)
                {
                    result.Add((shape, matched));
                }
            }
        }

        return result;
    }

    // The lines with text, without the white space around it, and their tokens. A token can go over several lines.
    private static IEnumerable<Line> LinesOf(OutlineCode block)
    {
        IReadOnlyList<CodeToken> tokens = CodeLanguages.Find(block.Language)?.Read(block.Code) ?? [];
        int start = 0;
        int first = 0;
        foreach (string whole in block.Code.Split('\n'))
        {
            string text = whole.Trim();
            if (text.Length > 0)
            {
                int from = start + whole.Length - whole.TrimStart().Length;
                int to = from + text.Length;
                var inside = new List<CodeToken>();
                for (int i = first; i < tokens.Count && tokens[i].Start < to; i++)
                {
                    CodeToken token = tokens[i];
                    int left = Math.Max(token.Start, from);
                    int right = Math.Min(token.Start + token.Length, to);
                    if (right > left)
                    {
                        inside.Add(new CodeToken(token.Class, left - from, right - left));
                    }
                }

                yield return new Line(text, inside, block);
            }

            start += whole.Length + 1;
            while (first < tokens.Count && tokens[first].Start + tokens[first].Length <= start)
            {
                first++;
            }
        }
    }

    private static bool Color(Paragraph paragraph, Run run, Line line)
    {
        if (line.Tokens.Count == 0)
        {
            return false;
        }

        // White space that the builder kept in front of the code.
        string text = run.Text;
        int offset = text.Length - text.TrimStart().Length;
        int index = 0;
        int position = 0;
        paragraph.RemoveItemAt(0);
        foreach (CodeToken token in line.Tokens)
        {
            Add(token.Start + offset, null);
            Add(token.Start + token.Length + offset, token.Class);
        }

        Add(text.Length, null);
        return true;

        void Add(int end, TokenClass? kind)
        {
            if (end <= position)
            {
                return;
            }

            var piece = new Run(text[position..end], run.Properties);
            if (kind is { } known)
            {
                piece.Properties.Fill = new SolidFill(ColorSpec.FromScheme(ColorOf(known)));
            }

            paragraph.InsertItem(index++, piece);
            position = end;
        }
    }

    /// <summary>A line of code with its tokens.</summary>
    internal sealed record Line(string Text, IReadOnlyList<CodeToken> Tokens, OutlineCode Block);
}

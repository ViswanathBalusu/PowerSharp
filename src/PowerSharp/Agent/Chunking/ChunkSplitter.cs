// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.Views;

namespace PowerSharp.AgentInterface.Chunking;

/// <summary>A line of the text of a chunk: a paragraph, a row of a table, a series of a chart, or an empty line between slides.</summary>
/// <param name="Text">The text, without a line feed.</param>
/// <param name="Ref">The ref of the element that it is from, or <see langword="null"/>.</param>
/// <param name="Slide">The slide that it is from, or <see langword="null"/>.</param>
/// <param name="Title">The title of that slide when it stands in the text and not in the heading, or <see langword="null"/>.</param>
/// <param name="IsTitle">Whether the line is that title.</param>
internal readonly record struct ChunkLine(string Text, ElementRef? Ref, Slide? Slide, string? Title, bool IsTitle);

/// <summary>A part of a chunk.</summary>
/// <param name="Text">The heading and the lines.</param>
/// <param name="Content">What the ID is made of: the text without the title of the deck and the name of the section.</param>
/// <param name="Lines">The lines, with those that repeat the part before.</param>
internal sealed record ChunkPart(string Text, string Content, IReadOnlyList<ChunkLine> Lines);

/// <summary>Splits chunks that are longer than a number of tokens (FR-AIX-191).</summary>
/// <remarks>
/// <list type="bullet">
/// <item><b>Where:</b> between lines, so that paragraphs stay whole. Only a paragraph that is too long alone is cut, between words, and a word that is too long
/// between characters.</item>
/// <item><b>Heading:</b> every part repeats it. A part of a section that starts within a slide has the title of that slide in it too. A heading that takes more than
/// half of the tokens loses the title of the deck, then the name of the section, and then the end of the title of the slide, which stays whole in the text.</item>
/// <item><b>Overlap:</b> the last lines of a part, as many as fit into the tokens of the overlap, are the first of the next one; when not even one fits, its last
/// words. The overlap gives way when the next paragraph needs the room.</item>
/// </list>
/// </remarks>
internal sealed class ChunkSplitter(int maxTokens, int overlapTokens, ITokenEstimator tokens, CancellationToken cancellationToken)
{
    /// <summary>Joins the levels of a heading and the content.</summary>
    internal static string Compose(string heading, string body)
    {
        return heading.Length == 0 ? body : body.Length == 0 ? heading : heading + "\n\n" + body;
    }

    /// <summary>Joins the levels of a heading. The title slide of a deck often repeats the title of the deck, and a section slide the name of its section.</summary>
    internal static string Heading(params IEnumerable<string?> levels)
    {
        return string.Join(" > ", levels.OfType<string>().Distinct(StringComparer.Ordinal));
    }

    /// <summary>Joins lines, without empty ones at the end.</summary>
    internal static string Join(IEnumerable<ChunkLine> lines)
    {
        return string.Join('\n', lines.Select(static line => line.Text)).TrimEnd();
    }

    /// <summary>Returns the parts of a chunk: one when it is short enough.</summary>
    /// <param name="context">The title of the deck and the name of the section, where they are known.</param>
    /// <param name="title">The title of the slide, for a chunk of one slide.</param>
    /// <param name="lines">The content.</param>
    internal List<ChunkPart> Split(IReadOnlyList<string?> context, string? title, IReadOnlyList<ChunkLine> lines)
    {
        string whole = Join(lines);
        string text = Compose(Heading([.. context, title]), whole);
        if (tokens.Count(text) <= maxTokens)
        {
            return [new ChunkPart(text, title + "\n\n" + whole, lines)];
        }

        if (title is not null && ShortHeading(context, title).IsCut)
        {
            lines = [new ChunkLine(title, null, lines.Count > 0 ? lines[0].Slide : null, null, IsTitle: true), .. lines];
        }

        var parts = new List<ChunkPart>();
        var pending = new List<ChunkLine>();
        int next = 0;
        List<ChunkLine> pieces = Pieces(context, title, lines);
        while (true)
        {
            // Empty lines are only between slides, so a part needs the next line that has text.
            int wanted = pieces.FindIndex(next, static line => !IsEmpty(line)) - next + 1;
            if (wanted <= 0)
            {
                return parts;
            }

            cancellationToken.ThrowIfCancellationRequested();
            while (pending.Count > 0 && (IsEmpty(pending[0]) || !Fits(pending, next, wanted)))
            {
                pending.RemoveAt(0);
            }

            next += pending.Count == 0 ? wanted - 1 : 0;
            int count = Longest(pieces.Count - next, lineCount => Fits(pending, next, lineCount));
            pending.AddRange(pieces.Skip(next).Take(count));
            next += count;
            while (IsEmpty(pending[^1]))
            {
                pending.RemoveAt(pending.Count - 1);
            }

            (string heading, string? shown) = HeadingOf(context, title, pending[0]);
            string body = Join(pending);
            parts.Add(new ChunkPart(Compose(heading, body), shown + "\n\n" + body, [.. pending]));
            pending = Overlap(pending);
        }

        bool Fits(List<ChunkLine> kept, int from, int count)
        {
            ChunkLine first = kept.Count > 0 ? kept[0] : pieces[from];
            return tokens.Count(Compose(HeadingOf(context, title, first).Text, Join([.. kept, .. pieces.Skip(from).Take(count)]))) <= maxTokens;
        }
    }

    private static bool IsEmpty(ChunkLine line)
    {
        return string.IsNullOrWhiteSpace(line.Text);
    }

    // The largest number from 1 to a limit that holds, when all smaller ones hold too; 1 when none does, so that there is always progress.
    private static int Longest(int limit, Func<int, bool> holds)
    {
        int good = 1;
        int bad = limit + 1;
        for (int step = 1; good + step < bad; step *= 2)
        {
            if (!holds(good + step))
            {
                bad = good + step;
                break;
            }

            good += step;
        }

        while (good + 1 < bad)
        {
            int middle = good + ((bad - good) / 2);
            if (holds(middle))
            {
                good = middle;
            }
            else
            {
                bad = middle;
            }
        }

        return good;
    }

    private (string Text, string? Title) HeadingOf(IReadOnlyList<string?> context, string? title, ChunkLine first)
    {
        // The title of the slide is there already when the part starts with it.
        string? shown = title ?? (first.IsTitle ? null : first.Title);
        return (ShortHeading(context, shown).Text, shown);
    }

    private (string Text, bool IsCut) ShortHeading(IReadOnlyList<string?> context, string? title)
    {
        int room = maxTokens / 2;
        for (int skipped = 0; skipped <= context.Count; skipped++)
        {
            string text = Heading([.. context.Skip(skipped), title]);
            if (tokens.Count(text) <= room)
            {
                return (text, false);
            }
        }

        // The title alone is too long.
        string start = title!;
        start = start[..Prefix(start, room)].TrimEnd();
        return (tokens.Count(start) <= room ? start : string.Empty, true);
    }

    // Cuts the paragraphs that do not fit into a part of their own, so that a repeated end of the part before has room beside each piece.
    private List<ChunkLine> Pieces(IReadOnlyList<string?> context, string? title, IReadOnlyList<ChunkLine> lines)
    {
        var pieces = new List<ChunkLine>(lines.Count);
        foreach (ChunkLine line in lines)
        {
            // Every piece but the first starts without the title before it.
            string heading = HeadingOf(context, title, line with { IsTitle = false }).Text;
            if (tokens.Count(Compose(heading, line.Text)) <= maxTokens)
            {
                pieces.Add(line);
                continue;
            }

            // One token for the joint.
            int room = maxTokens - tokens.Count(Compose(heading, "x")) - 1;
            room = Math.Max(1, Math.Max(room / 2, room - overlapTokens));
            string rest = line.Text;
            bool isFirst = true;
            while (rest.Length > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int length = Prefix(rest, room);
                pieces.Add(line with { Text = rest[..length].TrimEnd(), IsTitle = line.IsTitle && isFirst });
                rest = rest[length..].TrimStart();
                isFirst = false;
            }
        }

        return pieces;
    }

    // How many characters of a text fit, up to the end of a word, or to the end of a character when the first word is too long; at least one character.
    private int Prefix(string text, int room)
    {
        int length = Longest(text.Length, wanted => tokens.Count(text.AsSpan(0, wanted)) <= room);
        if (length == text.Length || char.IsWhiteSpace(text[length]))
        {
            return length;
        }

        for (int i = length; i > 0; i--)
        {
            // Spaces at the start are the level of the paragraph.
            if (char.IsWhiteSpace(text[i - 1]) && !string.IsNullOrWhiteSpace(text[..i]))
            {
                return i;
            }
        }

        int end = StringInfo.GetNextTextElementLength(text);
        while (end < length)
        {
            int following = StringInfo.GetNextTextElementLength(text.AsSpan(end));
            if (end + following > length)
            {
                break;
            }

            end += following;
        }

        return end;
    }

    // The end of a part that the next one repeats.
    private List<ChunkLine> Overlap(List<ChunkLine> part)
    {
        if (overlapTokens == 0)
        {
            return [];
        }

        // Never the whole part: the next one would hold all of it again.
        int count = 0;
        while (count + 1 < part.Count && tokens.Count(Join(part.TakeLast(count + 1))) <= overlapTokens)
        {
            count++;
        }

        var repeated = part.TakeLast(count).SkipWhile(IsEmpty).ToList();
        if (repeated.Count > 0)
        {
            return repeated;
        }

        ChunkLine last = part[^1];
        string words = LastWords(last.Text);
        return words.Length == 0 ? [] : [last with { Text = words, IsTitle = false }];
    }

    private string LastWords(string text)
    {
        int start = text.Length;
        for (int i = text.Length - 1; i > 0; i--)
        {
            if (!char.IsWhiteSpace(text[i - 1]) || char.IsWhiteSpace(text[i]))
            {
                continue;
            }

            if (tokens.Count(text.AsSpan(i)) > overlapTokens)
            {
                break;
            }

            start = i;
        }

        return text[start..];
    }
}

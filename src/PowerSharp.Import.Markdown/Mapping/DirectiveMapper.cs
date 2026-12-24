// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Markdown.Syntax;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Import.Markdown.Mapping;

/// <summary>What the comments of one slide say: its speaker notes and the name of its layout, and the comments that say nothing usable.</summary>
internal sealed record SlideDirectives(string? Notes, string? Layout, IReadOnlyList<(MarkdownNode Node, string Message)> Problems);

/// <summary>
/// Reads the directives in HTML comments (spec 40 FR-ENH-064): <c>&lt;!-- notes: … --&gt;</c>, also over several lines, and <c>&lt;!-- layout: name --&gt;</c>. The name of
/// a directive is read without regard to case. Every other comment is ignored.
/// </summary>
internal static class DirectiveMapper
{
    private const string Start = "<!--";
    private const string End = "-->";

    private enum DirectiveKind
    {
        None,
        Notes,
        Layout,
    }

    /// <summary>Reads the directives of a slide, also those inside its paragraphs, lists and quotes. The notes of several comments are joined line by line; the first layout counts.</summary>
    /// <param name="blocks">The blocks of the slide.</param>
    /// <returns>The directives.</returns>
    public static SlideDirectives Read(IEnumerable<BlockNode> blocks)
    {
        var notes = new List<string>();
        string? layout = null;
        var problems = new List<(MarkdownNode, string)>();
        foreach (MarkdownNode node in blocks.SelectMany(static block => block.Descendants().Prepend(block)))
        {
            if (LiteralOf(node) is not { } literal)
            {
                continue;
            }

            foreach ((DirectiveKind kind, string value) in Comments(literal, out _))
            {
                if (kind == DirectiveKind.Notes && value.Length > 0)
                {
                    notes.Add(value);
                }
                else if (kind == DirectiveKind.Layout && value.Length == 0)
                {
                    problems.Add((node, "The layout comment has no name and is left out."));
                }
                else if (kind == DirectiveKind.Layout && layout is null)
                {
                    layout = value;
                }
                else if (kind == DirectiveKind.Layout)
                {
                    problems.Add((node, "A slide takes one layout; '" + MessageText.Sanitize(value) + "' is left out."));
                }
            }
        }

        return new SlideDirectives(notes.Count == 0 ? null : string.Join('\n', notes), layout, problems);
    }

    /// <summary>Tells whether a block holds speaker notes, also inside its paragraphs, lists and quotes.</summary>
    /// <param name="block">The block.</param>
    /// <returns><see langword="true"/> when one of its comments is a <c>notes</c> directive with a text.</returns>
    public static bool HoldsNotes(BlockNode block)
    {
        return block.Descendants().Prepend(block).Any(static node => LiteralOf(node) is { } literal && Comments(literal, out _).Any(static comment => comment.Kind == DirectiveKind.Notes && comment.Value.Length > 0));
    }

    /// <summary>Tells whether a block holds comments only, with at least one directive: it says something about its slide and is no content of it.</summary>
    /// <param name="block">The block.</param>
    /// <returns><see langword="true"/> for a block of directives.</returns>
    public static bool IsDirective(BlockNode block)
    {
        return block is HtmlBlockNode html && Comments(html.Literal, out bool hasOther).Any(static comment => comment.Kind != DirectiveKind.None) && !hasOther;
    }

    /// <summary>Tells whether a block holds nothing but comments that are no directives.</summary>
    /// <param name="block">The block.</param>
    /// <returns><see langword="true"/> for a block that is ignored.</returns>
    public static bool IsIgnored(BlockNode block)
    {
        return block is HtmlBlockNode html && Comments(html.Literal, out bool hasOther).All(static comment => comment.Kind == DirectiveKind.None) && !hasOther;
    }

    /// <summary>Tells whether HTML holds more than comments.</summary>
    /// <param name="literal">The HTML as written.</param>
    /// <returns><see langword="true"/> when something is left beside the comments.</returns>
    public static bool HasOtherHtml(string literal)
    {
        _ = Comments(literal, out bool hasOther);
        return hasOther;
    }

    private static string? LiteralOf(MarkdownNode node)
    {
        return node switch
        {
            HtmlBlockNode block => block.Literal,
            RawHtmlNode inline => inline.Literal,
            _ => null,
        };
    }

    // The comments of a piece of HTML. A comment without an end is no comment.
    private static List<(DirectiveKind Kind, string Value)> Comments(string literal, out bool hasOther)
    {
        var comments = new List<(DirectiveKind, string)>();
        ReadOnlySpan<char> rest = literal;
        hasOther = false;
        while (true)
        {
            int start = rest.IndexOf(Start, StringComparison.Ordinal);
            int length = start < 0 ? -1 : rest[(start + Start.Length)..].IndexOf(End, StringComparison.Ordinal);
            if (length < 0)
            {
                hasOther |= !rest.IsWhiteSpace();
                return comments;
            }

            hasOther |= !rest[..start].IsWhiteSpace();
            comments.Add(Parse(rest.Slice(start + Start.Length, length)));
            rest = rest[(start + Start.Length + length + End.Length)..];
        }
    }

    private static (DirectiveKind Kind, string Value) Parse(ReadOnlySpan<char> comment)
    {
        int colon = comment.IndexOf(':');
        if (colon < 0)
        {
            return (DirectiveKind.None, string.Empty);
        }

        ReadOnlySpan<char> name = comment[..colon].Trim();
        ReadOnlySpan<char> value = comment[(colon + 1)..];
        return name.Equals("notes", StringComparison.OrdinalIgnoreCase) ? (DirectiveKind.Notes, Lines(value))
            : name.Equals("layout", StringComparison.OrdinalIgnoreCase) ? (DirectiveKind.Layout, value.Trim().ToString())
            : (DirectiveKind.None, string.Empty);
    }

    // The lines without the white space around them, and without the blank lines before the first and after the last one.
    private static string Lines(ReadOnlySpan<char> text)
    {
        return string.Join('\n', text.Trim().ToString().Split('\n').Select(static line => line.Trim()));
    }
}

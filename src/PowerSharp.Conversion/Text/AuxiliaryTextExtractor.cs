// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Text;
using PowerSharp.Shapes;

namespace PowerSharp.Conversion;

/// <summary>The four auxiliary texts of one slide (spec 34 section 4.7, FR-LOW-121). A part that is not extracted is the empty string.</summary>
/// <param name="MasterText">The text of the master's drawn non-placeholder shapes.</param>
/// <param name="LayoutText">The text of the layout's drawn non-placeholder shapes.</param>
/// <param name="NotesText">The body text of the notes slide.</param>
/// <param name="CommentsText">The comments, one line per comment.</param>
internal readonly record struct AuxiliaryText(string MasterText, string LayoutText, string NotesText, string CommentsText);

/// <summary>
/// Extracts the master, layout, notes and comment text of a slide (spec 34 section 4.7, FR-LOW-124 and FR-LOW-125).
/// </summary>
/// <remarks>
/// <para>
/// <b>Master and layout text (FR-LOW-124).</b> A slide is composed of the master's non-placeholder shapes, the layout's
/// non-placeholder shapes and its own shapes (chapter 07 RR-DOM-001), and these two texts are those of the shapes that composition
/// draws. The layout's shapes are drawn when <see cref="Slide.ShowMasterShapes"/> is on. The master's shapes are drawn when both
/// <see cref="Slide.ShowMasterShapes"/> and <see cref="SlideLayout.ShowMasterShapes"/> are on, and are reached through the layout of
/// the slide: a slide that is not bound to a layout has neither text. Placeholders are never drawn from a layout or a master
/// (RR-DOM-003), so their prompt text never appears. A shape that is hidden (<see cref="Shape.IsHidden"/>) is not drawn, and
/// neither are the children of a hidden group. The text of the shapes follows the rules of the slide text
/// (<see cref="DocumentOrderExtractor.ExtractShapeText"/>): z-order, groups depth first, paragraphs joined by LF, shapes joined by LF,
/// no trailing LF.
/// </para>
/// <para>
/// <b>Notes text (FR-LOW-125).</b> The text of the body placeholders (<see cref="PlaceholderType.Body"/>) of the notes slide, by the
/// same rules; the slide image, header, footer, date and slide number placeholders and any other shape of the notes page are not
/// part of it.
/// </para>
/// <para>
/// <b>Comments text (FR-LOW-125).</b> One line per comment, <c>Author: text</c>, in the order of <see cref="Slide.Comments"/>, each
/// comment followed by its replies, which are indented by two spaces (and by two more for each further level, which the model does
/// not have today). A comment is one line even when its text has several: every line break inside the author name or the text
/// (CR, LF, CR LF, VT, FF, NEL, U+2028, U+2029) becomes one space. A comment without text is the line <c>Author:</c>. The lines are
/// joined by LF, without a trailing LF.
/// </para>
/// </remarks>
internal static class AuxiliaryTextExtractor
{
    private const int ReplyIndent = 2;

    private static readonly SearchValues<char> s_lineBreakCharacters = SearchValues.Create(['\r', '\n', '\u000B', '\u000C', '\u0085', '\u2028', '\u2029']);

    /// <summary>Extracts the auxiliary texts of a slide, leaving out those the options switch off.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="options">The options (<see cref="TextExtractionOptions.IncludeMasterText"/>, <see cref="TextExtractionOptions.IncludeLayoutText"/>,
    /// <see cref="TextExtractionOptions.IncludeNotes"/> and <see cref="TextExtractionOptions.IncludeComments"/>).</param>
    /// <param name="sources">Where the text bodies, the notes slide and the layout of the slide are read.</param>
    /// <returns>The four texts.</returns>
    internal static AuxiliaryText Extract(Slide slide, TextExtractionOptions options, TraversalSources sources)
    {
        string masterText = string.Empty;
        string layoutText = string.Empty;
        if ((options.IncludeMasterText || options.IncludeLayoutText)
            && slide.ShowMasterShapes
            && sources.LayoutOf(slide) is { } layout)
        {
            if (options.IncludeLayoutText)
            {
                layoutText = DocumentOrderExtractor.ExtractShapeText(layout, options, sources, IsDrawnNonPlaceholder);
            }

            if (options.IncludeMasterText && layout.ShowMasterShapes && layout.Master is { } master)
            {
                masterText = DocumentOrderExtractor.ExtractShapeText(master, options, sources, IsDrawnNonPlaceholder);
            }
        }

        string notesText = string.Empty;
        if (options.IncludeNotes && sources.NotesOf(slide) is { } notes)
        {
            notesText = DocumentOrderExtractor.ExtractShapeText(notes, options, sources, IsNotesBody);
        }

        string commentsText = options.IncludeComments ? ExtractComments(slide) : string.Empty;
        return new AuxiliaryText(masterText, layoutText, notesText, commentsText);
    }

    /// <summary>Formats the comments of a slide, one line per comment, replies indented.</summary>
    /// <param name="slide">The slide.</param>
    /// <returns>The lines joined by LF; empty when the slide has no comments.</returns>
    internal static string ExtractComments(Slide slide)
    {
        SlideCommentCollection comments = slide.Comments;
        if (comments.Count == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        foreach (Comment comment in comments)
        {
            AppendComment(builder, comment, 0);
        }

        return builder.ToString();
    }

    private static void AppendComment(StringBuilder builder, Comment comment, int depth)
    {
        if (builder.Length > 0)
        {
            _ = builder.Append('\n');
        }

        _ = builder.Append(' ', depth * ReplyIndent);
        AppendSingleLine(builder, comment.Author.Name);
        _ = builder.Append(':');
        if (comment.Text.Length > 0)
        {
            _ = builder.Append(' ');
            AppendSingleLine(builder, comment.Text);
        }

        foreach (Comment reply in comment.Replies)
        {
            AppendComment(builder, reply, depth + 1);
        }
    }

    // Appends the text with each line break (a CR LF pair counts once) replaced by one space.
    private static void AppendSingleLine(StringBuilder builder, string text)
    {
        int start = 0;
        while (true)
        {
            int found = text.AsSpan(start).IndexOfAny(s_lineBreakCharacters);
            if (found < 0)
            {
                _ = builder.Append(text, start, text.Length - start);
                return;
            }

            int at = start + found;
            _ = builder.Append(text, start, found).Append(' ');
            start = at + 1;
            if (text[at] == '\r' && start < text.Length && text[start] == '\n')
            {
                start++;
            }
        }
    }

    private static bool IsNotesBody(Shape shape)
    {
        return shape.Placeholder is { Type: PlaceholderType.Body };
    }

    // A shape of a layout or master that a slide shows: not a placeholder, not hidden, and not inside a hidden group.
    private static bool IsDrawnNonPlaceholder(Shape shape)
    {
        if (shape.Placeholder is not null)
        {
            return false;
        }

        ModelNode? node = shape;
        while (node is Shape current)
        {
            if (current.IsHidden)
            {
                return false;
            }

            node = current.Parent;
        }

        return true;
    }
}

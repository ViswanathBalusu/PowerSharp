// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Export.Web;

/// <summary>The kinds of content that a slide shape can give to a Markdown document; the export type decides which kinds are kept.</summary>
internal enum MarkdownContentKind
{
    /// <summary>Text: paragraphs, lists and subtitles. Every export type keeps it.</summary>
    Text = 0,

    /// <summary>A picture shape. Only <see cref="MarkdownExportType.Sequential"/> keeps it.</summary>
    Picture,
}

/// <summary>A table, or the data of a chart: every export type keeps it.</summary>
/// <param name="Rows">The cells of each row as inline Markdown, or as HTML where the table is written as HTML (<see cref="MarkdownTableWriter.HasHtmlCells"/>); the first row is the header.</param>
/// <param name="Alignments">The alignment of each column: <c>left</c>, <c>center</c> or <c>right</c>.</param>
internal sealed record MarkdownTableShape(IReadOnlyList<IReadOnlyList<string>> Rows, IReadOnlyList<string> Alignments) : MarkdownShape
{
    /// <inheritdoc />
    internal override MarkdownContentKind Kind => MarkdownContentKind.Text;
}

/// <summary>A comment of a thread, which is the comment and its replies in the order in which they are written; the texts are inline Markdown.</summary>
/// <param name="Level">0 for the comment, 1 for a reply to it, and one more for each reply to a reply.</param>
/// <param name="Author">The name of the author, or the empty string.</param>
/// <param name="Date">The date as <c>YYYY-MM-DD</c>, or <see langword="null"/>.</param>
/// <param name="Text">The text.</param>
internal sealed record MarkdownComment(int Level, string Author, string? Date, string Text);

/// <summary>A shape of a slide as the Markdown writer sees it, in reading order.</summary>
internal abstract record MarkdownShape
{
    /// <summary>Gets the comment with the ref of the shape, which is written before its content, or <see langword="null"/> for none.</summary>
    public string? Ref { get; init; }

    /// <summary>Gets the kind of content the shape gives.</summary>
    internal abstract MarkdownContentKind Kind { get; }
}

/// <summary>A picture whose link has been decided: the link of a picture shape, or of the image of a whole slide.</summary>
/// <param name="AltText">The alternate text: for a picture shape its alternate text, else its name (FR-WEB-250); for a slide image the title of the slide, else <c>Slide &lt;n&gt;</c>.</param>
/// <param name="Link">The link of the image, or <see langword="null"/> when the image is not saved or linked: only the alternate text is written (FR-WEB-230).</param>
internal sealed record MarkdownPicture(string AltText, string? Link)
{
    /// <summary>Gets the title of the alternate text, or <see langword="null"/> or the empty string for none.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the width in CSS pixels, or <see langword="null"/> when the flavor is not asked to set one.</summary>
    public int? Width { get; init; }

    /// <summary>Gets the height in CSS pixels.</summary>
    public int? Height { get; init; }
}

/// <summary>A picture shape of a slide.</summary>
/// <param name="Picture">The picture.</param>
internal sealed record MarkdownPictureShape(MarkdownPicture Picture) : MarkdownShape
{
    /// <inheritdoc />
    internal override MarkdownContentKind Kind => MarkdownContentKind.Picture;
}

/// <summary>
/// What each Markdown export type keeps of a slide (spec 30 FR-WEB-233 to FR-WEB-235).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><see cref="MarkdownExportType.TextOnly"/>: titles, body text, tables, notes and comments, charts as data tables and SmartArt as
/// nested lists, and no pictures.</item>
/// <item><see cref="MarkdownExportType.Sequential"/>: everything of <c>TextOnly</c> plus the pictures, all in reading order.</item>
/// <item><see cref="MarkdownExportType.Visual"/>: the picture of the whole slide after the heading, then the text content of
/// <c>TextOnly</c>; the picture shapes are not written again, because the slide picture already shows them.</item>
/// </list>
/// The text kinds of every type are the same, so the types differ in two things only: whether picture shapes are kept and whether the
/// slide picture is written. A new content kind (tables, charts, SmartArt) is added to <see cref="MarkdownContentKind"/> and to
/// <see cref="Includes"/>.
/// </remarks>
internal static class MarkdownExportTypes
{
    /// <summary>Tells whether an export type keeps content of a kind.</summary>
    /// <param name="type">The export type.</param>
    /// <param name="kind">The kind of content.</param>
    /// <returns><see langword="true"/> when the content is written.</returns>
    internal static bool Includes(MarkdownExportType type, MarkdownContentKind kind)
    {
        return kind != MarkdownContentKind.Picture || type == MarkdownExportType.Sequential;
    }

    /// <summary>Tells whether an export type writes the picture of the whole slide after the slide heading.</summary>
    /// <param name="type">The export type.</param>
    /// <returns><see langword="true"/> for <see cref="MarkdownExportType.Visual"/>.</returns>
    internal static bool HasSlideImage(MarkdownExportType type)
    {
        return type == MarkdownExportType.Visual;
    }

    /// <summary>Keeps the shapes that an export type writes, in their order.</summary>
    /// <param name="type">The export type.</param>
    /// <param name="shapes">The shapes of a slide in reading order, or <see langword="null"/> when it has none.</param>
    /// <returns>The shapes to write, or <see langword="null"/> when <paramref name="shapes"/> is <see langword="null"/>; the same list when nothing is dropped.</returns>
    internal static IReadOnlyList<MarkdownShape>? Select(MarkdownExportType type, IReadOnlyList<MarkdownShape>? shapes)
    {
        if (shapes is null)
        {
            return null;
        }

        List<MarkdownShape>? kept = null;
        for (int i = 0; i < shapes.Count; i++)
        {
            MarkdownShape shape = shapes[i];
            if (Includes(type, shape.Kind))
            {
                kept?.Add(shape);
                continue;
            }

            if (kept is null)
            {
                kept = new List<MarkdownShape>(shapes.Count);
                for (int j = 0; j < i; j++)
                {
                    kept.Add(shapes[j]);
                }
            }
        }

        return kept ?? shapes;
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PowerSharp.Export.Web;

/// <summary>The kind of list a paragraph belongs to.</summary>
internal enum MarkdownListKind
{
    /// <summary>The paragraph is not a list item.</summary>
    None = 0,

    /// <summary>A bulleted item, written <c>- </c>.</summary>
    Bulleted,

    /// <summary>A numbered item, written <c>N. </c>.</summary>
    Numbered,
}

/// <summary>What the Markdown writer needs to know about one paragraph of a text shape.</summary>
/// <param name="Lines">
/// The text of the paragraph, one entry for each stretch between two line breaks (<c>a:br</c>); a paragraph without a line break has one
/// entry. Entries without text are dropped, so the line breaks between them become one.
/// </param>
/// <param name="List">The kind of list the paragraph is an item of, or <see cref="MarkdownListKind.None"/> for a paragraph.</param>
/// <param name="Level">The outline level of the paragraph, 0 to 8; a value outside the range is moved into it.</param>
/// <param name="StartNumber">The start number of a numbered paragraph (the <c>startAt</c> of its numbering); it takes effect for the first item of a list.</param>
/// <param name="NumberingScheme">
/// The numbering scheme of a numbered paragraph, for example <c>arabicPeriod</c>; two numbered paragraphs of one level belong to one list
/// only when their schemes are equal (spec 30 section 6.3). It is ignored for a bulleted paragraph, whose bullet character does not change the list.
/// </param>
internal sealed record MarkdownParagraph(
    IReadOnlyList<string> Lines,
    MarkdownListKind List = MarkdownListKind.None,
    int Level = 0,
    int StartNumber = 1,
    string NumberingScheme = "")
{
    /// <summary>Gets a value indicating whether <see cref="Lines"/> are inline Markdown already and are not escaped again.</summary>
    public bool IsMarkdown { get; init; }
}

/// <summary>What the Markdown writer needs to know about one text shape of a slide, other than the title.</summary>
/// <param name="Paragraphs">The paragraphs of the shape, in order.</param>
/// <param name="IsSubtitle">Whether the shape is the subtitle placeholder of the slide, which becomes a heading.</param>
internal sealed record MarkdownTextShape(IReadOnlyList<MarkdownParagraph> Paragraphs, bool IsSubtitle = false) : MarkdownShape
{
    /// <inheritdoc />
    internal override MarkdownContentKind Kind => MarkdownContentKind.Text;
}

/// <summary>
/// Writes the text shapes of a slide as Markdown blocks: paragraphs, hard breaks, subtitles and nested lists in reading order (spec 30
/// FR-WEB-236, FR-WEB-252, SR-WEB-020, SR-WEB-021, section 6.3).
/// </summary>
/// <remarks>
/// <para>
/// <b>Paragraphs</b> are blocks of their own, so they are separated by one blank line. A line break inside a paragraph is written in the
/// hard-break style of the flavor (<see cref="MarkdownFeatureSet.HardBreaks"/>): two spaces, a backslash or <c>&lt;br&gt;</c> at the end of
/// the line, followed by the next line. A paragraph without text is not written, and it neither closes nor opens a list.
/// </para>
/// <para>
/// <b>Subtitles.</b> A subtitle shape becomes one <c>###</c> heading: its paragraphs and their line breaks are joined with single spaces.
/// </para>
/// <para>
/// <b>Lists</b> keep a stack of the open lists, each with a level, a kind and a numbering scheme. A paragraph that is not a list item
/// closes every list; an item at a deeper level opens a list inside the last item; an item at a shallower level closes the lists down to
/// its level; a change of kind, or of numbering scheme between numbered items, at the same level closes the list and opens a new one. A
/// list is nested by its place in the stack, 4 spaces for each list that is open around it, not by the number of levels that the file
/// skips. Items are <c>- </c> and <c>N. </c>; the first number of a list is the start number of its first paragraph and the following
/// items count up from it. A list is a block, so a blank line always stands before it, which every flavor accepts. The lines that a hard break
/// adds to an item are indented 4 spaces deeper than the item.
/// </para>
/// <para>
/// The text is escaped by <see cref="MarkdownWriter.FormatText"/>; the complete escaper arrives with T30.19.03. The writer is for one
/// document and is not thread-safe.
/// </para>
/// </remarks>
internal sealed class MarkdownBlockWriter
{
    private const int MaxLevel = 8;
    private const int MaxStartNumber = 999_999_999;
    private const int IndentSize = 4;

    private readonly MarkdownWriter _writer;
    private readonly MarkdownFeatureSet _features;
    private readonly List<OpenList> _open = [];
    private readonly List<string> _listLines = [];

    /// <summary>Initializes a block writer that adds its blocks to a document writer.</summary>
    /// <param name="writer">The document writer that takes the blocks.</param>
    /// <param name="features">The feature set of the flavor.</param>
    internal MarkdownBlockWriter(MarkdownWriter writer, MarkdownFeatureSet features)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(features);
        _writer = writer;
        _features = features;
    }

    /// <summary>Writes the shapes of a slide, in the order given (the reading order).</summary>
    /// <param name="shapes">The shapes.</param>
    internal void WriteShapes(IReadOnlyList<MarkdownShape> shapes)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        foreach (MarkdownShape shape in shapes)
        {
            WriteShape(shape);
        }
    }

    /// <summary>Writes one shape: a picture as an image block, a subtitle as a heading, any other text shape as paragraphs and lists. A list never goes on into the next shape.</summary>
    /// <param name="shape">The shape.</param>
    internal void WriteShape(MarkdownShape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        switch (shape)
        {
            case MarkdownTextShape text:
                WriteTextShape(text);
                break;
            case MarkdownPictureShape picture:
                WritePicture(picture.Picture);
                break;
            case MarkdownTableShape table:
                WriteTable(table);
                break;
            default:
                throw new ArgumentException("The shape kind has no writer.", nameof(shape));
        }
    }

    /// <summary>
    /// Writes a picture as a block of its own: <c>![alt](link)</c>, or, when it has no link, its alternate text as a paragraph (FR-WEB-230,
    /// FR-WEB-250). The alternate text has its brackets escaped and its line breaks folded to spaces; the characters of the link that
    /// would end the destination (white space, parentheses, angle brackets, backslash and control characters) are written as <c>%XX</c>.
    /// A picture with neither a link nor alternate text is not written.
    /// </summary>
    /// <param name="picture">The picture.</param>
    internal void WritePicture(MarkdownPicture picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        FlushList();
        string alt = _writer.FormatText(picture.AltText ?? string.Empty);
        if (string.IsNullOrEmpty(picture.Link))
        {
            _writer.WriteBlock(alt);
            return;
        }

        string link = MarkdownInlineWriter.EncodeDestination(picture.Link);
        if (picture.Width is not { } width || picture.Height is not { } height)
        {
            _writer.WriteBlock("![" + alt + "](" + link + ")");
            return;
        }

        string image = "![" + alt + "](" + link + ")";
        _writer.WriteBlock(_features.ImageSize switch
        {
            ImageSizeSyntax.Html when _features.InlineHtml => string.Create(CultureInfo.InvariantCulture, $"<img src=\"{Attribute(link)}\" alt=\"{Attribute(picture.AltText ?? string.Empty)}\" width=\"{width}\" height=\"{height}\">"),
            ImageSizeSyntax.Pandoc => string.Create(CultureInfo.InvariantCulture, $"{image}{{width={width}px height={height}px}}"),
            ImageSizeSyntax.Kramdown => string.Create(CultureInfo.InvariantCulture, $"{image}{{: width=\"{width}\" height=\"{height}\"}}"),
            _ => image,
        });
    }

    private static string Attribute(string value)
    {
        return System.Net.WebUtility.HtmlEncode(value.ReplaceLineEndings(" "));
    }

    // FR-WEB-239: a pipe table, else an HTML table, else a line for each row.
    private void WriteTable(MarkdownTableShape table)
    {
        FlushList();
        int columns = table.Rows.Max(static row => row.Count);
        var lines = new List<string>(table.Rows.Count + 2);
        if (_features.Tables)
        {
            lines.Add(Row(table.Rows[0], columns));
            lines.Add("|" + string.Concat(Enumerable.Range(0, columns).Select(column => (column < table.Alignments.Count ? table.Alignments[column] : "left") switch
            {
                "center" => " :---: |",
                "right" => " ---: |",
                _ => " :--- |",
            })));
            lines.AddRange(table.Rows.Skip(1).Select(row => Row(row, columns)));
        }
        else if (_features.InlineHtml)
        {
            // The cells are Markdown, which an HTML block does not read; blank lines around each make most readers do so.
            lines.Add("<table>");
            for (int i = 0; i < table.Rows.Count; i++)
            {
                string tag = i == 0 ? "th" : "td";
                lines.Add("<tr>" + string.Concat(table.Rows[i].Select(cell => "<" + tag + ">" + cell + "</" + tag + ">")) + "</tr>");
            }

            lines.Add("</table>");
        }
        else
        {
            foreach (IReadOnlyList<string> row in table.Rows)
            {
                _writer.WriteBlock(MarkdownEscaper.EscapeLineStart(string.Join(" | ", row), isGruber: false));
            }

            return;
        }

        _writer.WriteBlock(string.Join('\n', lines));
    }

    private static string Row(IReadOnlyList<string> cells, int columns)
    {
        return "|" + string.Concat(Enumerable.Range(0, columns).Select(column => " " + (column < cells.Count ? cells[column] : string.Empty) + " |"));
    }

    private void WriteTextShape(MarkdownTextShape shape)
    {
        if (shape.IsSubtitle)
        {
            WriteSubtitle(shape);
            return;
        }

        foreach (MarkdownParagraph paragraph in shape.Paragraphs)
        {
            WriteParagraph(paragraph);
        }

        FlushList();
    }

    private void WriteSubtitle(MarkdownTextShape shape)
    {
        var builder = new StringBuilder();
        foreach (MarkdownParagraph paragraph in shape.Paragraphs)
        {
            foreach (string line in paragraph.Lines)
            {
                if (!MarkdownWriter.HasText(line))
                {
                    continue;
                }

                if (builder.Length > 0)
                {
                    _ = builder.Append(' ');
                }

                _ = builder.Append(line);
            }
        }

        if (shape.Paragraphs.Count > 0 && shape.Paragraphs[0].IsMarkdown)
        {
            _writer.WriteMarkdownSubtitle(builder.ToString());
            return;
        }

        _writer.WriteSubtitleHeading(builder.ToString());
    }

    private void WriteParagraph(MarkdownParagraph paragraph)
    {
        List<string> segments = paragraph.IsMarkdown ? [.. paragraph.Lines.Where(static line => line.Length != 0)] : FormatSegments(paragraph.Lines);
        if (segments.Count == 0)
        {
            return;
        }

        if (paragraph.List == MarkdownListKind.None)
        {
            FlushList();
            _writer.WriteBlock(string.Join('\n', Join(segments, string.Empty, string.Empty)));
            return;
        }

        AddItem(paragraph, segments);
    }

    private void AddItem(MarkdownParagraph paragraph, List<string> segments)
    {
        int level = Math.Clamp(paragraph.Level, 0, MaxLevel);
        MarkdownListKind kind = paragraph.List;
        string scheme = kind == MarkdownListKind.Numbered ? paragraph.NumberingScheme ?? string.Empty : string.Empty;

        while (_open.Count > 0 && _open[^1].Level > level)
        {
            _open.RemoveAt(_open.Count - 1);
        }

        if (_open.Count > 0 && _open[^1].Level == level && !_open[^1].Matches(kind, scheme))
        {
            _open.RemoveAt(_open.Count - 1);
        }

        if (_open.Count == 0)
        {
            // The list that was open is complete: the new one is a block of its own.
            FlushList();
        }

        if (_open.Count == 0 || _open[^1].Level < level)
        {
            _open.Add(new OpenList(level, kind, scheme, Math.Clamp(paragraph.StartNumber, 0, MaxStartNumber)));
        }

        OpenList list = _open[^1];
        int depth = _open.Count - 1;
        string marker = "- ";
        if (kind == MarkdownListKind.Numbered)
        {
            marker = list.Next.ToString(CultureInfo.InvariantCulture) + ". ";
            list.Next++;
        }

        string firstIndent = Repeat(depth);
        _listLines.AddRange(Join(segments, firstIndent + marker, Repeat(depth + 1)));
    }

    /// <summary>Writes the list that is being built as one block.</summary>
    private void FlushList()
    {
        _open.Clear();
        if (_listLines.Count == 0)
        {
            return;
        }

        _writer.WriteBlock(string.Join('\n', _listLines));
        _listLines.Clear();
    }

    /// <summary>
    /// Escapes the lines of a paragraph and leaves out those without text; a paragraph that had only breaks and blanks has no segments.
    /// </summary>
    private List<string> FormatSegments(IReadOnlyList<string> lines)
    {
        var segments = new List<string>(lines.Count);
        foreach (string line in lines)
        {
            if (MarkdownWriter.HasText(line))
            {
                segments.Add(_writer.FormatText(line));
            }
        }

        return segments;
    }

    /// <summary>
    /// Joins the segments of a paragraph into lines: the first starts with <paramref name="firstPrefix"/>, the others with
    /// <paramref name="otherPrefix"/>, and every line but the last ends in the hard break of the flavor.
    /// </summary>
    private List<string> Join(List<string> segments, string firstPrefix, string otherPrefix)
    {
        string breakText = _features.HardBreaks switch
        {
            HardBreakStyle.Backslash => "\\",
            HardBreakStyle.HtmlBreak => "<br>",
            _ => "  ",
        };

        var lines = new List<string>(segments.Count);
        for (int i = 0; i < segments.Count; i++)
        {
            string line = (i == 0 ? firstPrefix : otherPrefix) + MarkdownEscaper.EscapeLineStart(segments[i], _writer.IsGruber);
            lines.Add(i < segments.Count - 1 ? line + breakText : line);
        }

        return lines;
    }

    private static string Repeat(int depth)
    {
        return new string(' ', depth * IndentSize);
    }

    private sealed class OpenList
    {
        internal OpenList(int level, MarkdownListKind kind, string scheme, int start)
        {
            Level = level;
            Kind = kind;
            Scheme = scheme;
            Next = start;
        }

        internal int Level { get; }

        internal MarkdownListKind Kind { get; }

        internal string Scheme { get; }

        internal int Next { get; set; }

        internal bool Matches(MarkdownListKind kind, string scheme)
        {
            return Kind == kind && string.Equals(Scheme, scheme, StringComparison.Ordinal);
        }
    }
}

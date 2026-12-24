// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web;

/// <summary>
/// Writes the structure of a Markdown document: the deck title, the slide headings and the blocks between them (spec 30 section 4.13,
/// FR-WEB-232, FR-WEB-236, FR-WEB-253, SR-WEB-020).
/// </summary>
/// <remarks>
/// <para>
/// <b>Blocks.</b> The document is a list of blocks, each separated from the next by exactly one blank line and the document ends with
/// one line ending. An empty paragraph is an empty block, unless the empty lines are removed (FR-WEB-247). A block is whole lines: leading and trailing blank lines of a block are dropped (indentation of the first line is kept, so an
/// indented code block stays one), a block that holds nothing is not written, and every line ending is LF until the finished
/// document gets the line ending of the options (FR-WEB-248). The writers of paragraphs, lists, tables, code and quotes hand their text to <see cref="WriteBlock"/> or <see cref="WriteLiteralBlock"/>.
/// </para>
/// <para>
/// <b>Trailing whitespace</b> (FR-WEB-253). Spaces and tabs at the end of a line are removed, except the two spaces of an intentional
/// hard break: a line of a <see cref="WriteBlock"/> block that ends in two or more spaces, has text before them and is followed by
/// another line with text keeps exactly two. <see cref="WriteLiteralBlock"/> (code) keeps none. Other white space, such as U+00A0, is
/// content and is kept.
/// </para>
/// <para>
/// <b>Headings</b> are ATX headings only (FR-WEB-232). The text of a heading is one line: line breaks and other control characters
/// become one space, the ends are trimmed, and the characters that would start inline syntax are escaped (<see cref="MarkdownEscaper"/>).
/// </para>
/// <para>
/// The writer is culture-invariant and has no state outside its blocks. It is for one document and is not thread-safe.
/// </para>
/// </remarks>
internal sealed class MarkdownWriter
{
    private const char ReplacementCharacter = '\uFFFD';

    private readonly List<string> _blocks = [];
    private readonly MarkdownFeatureSet _features;
    private readonly bool _removesEmptyLines;
    private readonly MarkdownNewLine _newLine;

    /// <summary>Initializes a writer for a flavor.</summary>
    /// <param name="features">The feature set of the flavor.</param>
    /// <param name="escaper">What escapes the text, or <see langword="null"/> for the escapes of the default flavor with this feature set.</param>
    /// <param name="removesEmptyLines">Whether empty paragraphs are dropped and blank lines are collapsed (FR-WEB-247).</param>
    /// <param name="newLine">The line ending of the document (FR-WEB-248).</param>
    internal MarkdownWriter(MarkdownFeatureSet features, MarkdownEscaper? escaper = null, bool removesEmptyLines = true, MarkdownNewLine newLine = MarkdownNewLine.Lf)
    {
        ArgumentNullException.ThrowIfNull(features);
        _features = features;
        Escaper = escaper ?? new MarkdownEscaper(features);
        _removesEmptyLines = removesEmptyLines;
        _newLine = newLine;
    }

    /// <summary>Gets what escapes the text of the document.</summary>
    internal MarkdownEscaper Escaper { get; }

    /// <summary>Writes a subtitle that is inline Markdown already.</summary>
    internal void WriteMarkdownSubtitle(string markdown)
    {
        if (markdown.Length != 0)
        {
            _blocks.Add("### " + markdown);
        }
    }

    /// <summary>Writes an empty paragraph, unless the empty lines are removed (FR-WEB-247).</summary>
    internal void WriteEmptyParagraph()
    {
        if (!_removesEmptyLines)
        {
            _blocks.Add(string.Empty);
        }
    }

    /// <summary>Gets the number of blocks written so far.</summary>
    internal int BlockCount => _blocks.Count;

    /// <summary>Puts a block of one line, which is Markdown already, before another block.</summary>
    internal void InsertBlock(int index, string line)
    {
        _blocks.Insert(index, line);
    }

    /// <summary>Tells whether a text has a character that shows in a heading: one that is not a space, a control character or a line separator.</summary>
    /// <param name="text">The text, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the text is not <see langword="null"/> and has such a character.</returns>
    internal static bool HasText(string? text)
    {
        if (text is null)
        {
            return false;
        }

        foreach (char c in text)
        {
            if (!IsHeadingBreak(c) && c != ' ')
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Writes the heading of the document: <c># &lt;title&gt;</c> (FR-WEB-232, SR-WEB-020).</summary>
    /// <param name="title">The deck title; when it has no text the heading is <c>Presentation</c>.</param>
    internal void WriteDeckTitle(string title)
    {
        string text = HasText(title) ? FormatHeadingText(title) : MarkdownDeckReader.FallbackDeckTitle;
        _blocks.Add("# " + text);
    }

    /// <summary>
    /// Writes the heading of a slide: <c>## &lt;title&gt;</c>, or <c>## Slide &lt;n&gt;</c> when the slide has no title, with
    /// <c> (hidden)</c> appended for a hidden slide (FR-WEB-232, FR-WEB-244, SR-WEB-020).
    /// </summary>
    /// <param name="number">The number of the slide.</param>
    /// <param name="title">The text of the title, or <see langword="null"/> or without text for the fallback.</param>
    /// <param name="hidden">Whether the slide is hidden.</param>
    internal void WriteSlideHeading(int number, string? title, bool hidden)
    {
        string text = HasText(title)
            ? FormatHeadingText(title!)
            : "Slide " + number.ToString(CultureInfo.InvariantCulture);
        _blocks.Add(hidden ? "## " + text + " (hidden)" : "## " + text);
    }

    /// <summary>Writes the subtitle of a slide: <c>### &lt;text&gt;</c>; a text without a character that shows is not written (FR-WEB-252, SR-WEB-020).</summary>
    /// <param name="text">The text of the subtitle; line breaks in it become spaces.</param>
    internal void WriteSubtitleHeading(string text)
    {
        if (HasText(text))
        {
            _blocks.Add("### " + FormatHeadingText(text));
        }
    }

    /// <summary>Gets a text as one line of escaped inline text, as it is written inside a paragraph or a list item (FR-WEB-236).</summary>
    /// <param name="text">The text; line breaks and other control characters in it become spaces and the ends are trimmed.</param>
    /// <returns>The text; empty when it has no character that shows.</returns>
    internal string FormatText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Escape(text, heading: false);
    }

    /// <summary>
    /// Writes a block of Markdown, such as a paragraph or a list, in which a line that ends in two or more spaces and is followed by a
    /// line with text is a hard break and keeps two spaces.
    /// </summary>
    /// <param name="block">The lines of the block, separated by LF, CR LF or CR; a block without text is not written.</param>
    internal void WriteBlock(string block)
    {
        Add(block, keepHardBreaks: true);
    }

    /// <summary>Writes a block whose lines are literal, such as a fenced code block: every trailing space and tab is removed.</summary>
    /// <param name="block">The lines of the block, separated by LF, CR LF or CR; a block without text is not written.</param>
    internal void WriteLiteralBlock(string block)
    {
        Add(block, keepHardBreaks: false);
    }

    /// <summary>Writes the whole deck: the title, then every slide heading, reporting each slide to the progress receiver.</summary>
    /// <param name="deck">The deck.</param>
    /// <param name="progress">The receiver of the progress reports, or <see langword="null"/>.</param>
    /// <param name="ct">The token that cancels the write.</param>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal void WriteDeck(MarkdownDeck deck, IProgress<ExportProgress>? progress, CancellationToken ct)
    {
        WriteDeckTitle(deck.Title);
        WriteBlock(deck.Header);
        var blocks = new MarkdownBlockWriter(this, _features);
        int count = deck.Slides.Count;
        for (int i = 0; i < count; i++)
        {
            ct.ThrowIfCancellationRequested();
            MarkdownSlide slide = deck.Slides[i];
            WriteSlideHeading(slide.Number, slide.Heading ?? slide.Title, slide.Hidden);
            if (slide.Ref is { } reference)
            {
                WriteBlock(reference);
            }

            if (slide.NumberLine is { } numberLine)
            {
                WriteBlock(numberLine);
            }

            if (slide.Image is not null)
            {
                blocks.WritePicture(slide.Image);
            }

            if (slide.Body is { Count: > 0 } body)
            {
                blocks.WriteShapes(body);
            }

            if (slide.Notes is { Count: > 0 } notes)
            {
                WriteBlock(MarkdownSlideExtras.Notes(notes, _features, Escaper, _removesEmptyLines));
            }

            foreach (IReadOnlyList<MarkdownComment> thread in slide.Comments ?? [])
            {
                WriteBlock(MarkdownSlideExtras.Comments(thread, Escaper));
            }

            progress?.Report(new ExportProgress(i + 1, count, ExportProgress.WritePhase));
        }
    }

    /// <summary>Returns the document: the blocks separated by one blank line and ended by one line ending; empty when nothing was written.</summary>
    /// <returns>The text.</returns>
    internal string ToText()
    {
        return MarkdownTextPostProcessor.Finish(_blocks, _removesEmptyLines, _newLine);
    }

    /// <summary>Gets the text of a heading as one escaped line.</summary>
    private string FormatHeadingText(string title)
    {
        return Escape(title, heading: true);
    }

    /// <summary>Escapes a text as one line; a heading also escapes a trailing <c>#</c>.</summary>
    private string Escape(string text, bool heading)
    {
        return Escaper.Escape(MarkdownTextPostProcessor.HandleSpaces(FoldToLine(text), Escaper.Spaces), isHeading: heading);
    }

    /// <summary>
    /// Turns a text into one line: each run of control characters and line separators, with the spaces around it, becomes one space, a
    /// lone surrogate becomes U+FFFD, and the spaces at both ends are removed.
    /// </summary>
    internal static string FoldToLine(string text)
    {
        var builder = new StringBuilder(text.Length);
        bool inBreak = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (IsHeadingBreak(c))
            {
                if (!inBreak)
                {
                    // The spaces on both sides of a line break belong to the break: "a \n b" is "a b".
                    while (builder.Length > 0 && builder[^1] == ' ')
                    {
                        builder.Length--;
                    }

                    _ = builder.Append(' ');
                    inBreak = true;
                }

                continue;
            }

            if (inBreak && c == ' ')
            {
                continue;
            }

            inBreak = false;
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                _ = builder.Append(c).Append(text[i + 1]);
                i++;
            }
            else
            {
                _ = builder.Append(char.IsSurrogate(c) ? ReplacementCharacter : c);
            }
        }

        return builder.ToString().Trim(' ');
    }

    private static bool IsHeadingBreak(char c)
    {
        return char.IsControl(c) || c is '\u2028' or '\u2029';
    }

    private void Add(string block, bool keepHardBreaks)
    {
        ArgumentNullException.ThrowIfNull(block);
        List<string> lines = SplitLines(block);

        int first = 0;
        while (first < lines.Count && IsBlank(lines[first]))
        {
            first++;
        }

        int last = lines.Count - 1;
        while (last >= first && IsBlank(lines[last]))
        {
            last--;
        }

        if (first > last)
        {
            return;
        }

        var builder = new StringBuilder(block.Length);
        for (int i = first; i <= last; i++)
        {
            string line = lines[i];
            string trimmed = line.TrimEnd(' ', '\t');
            bool hardBreak = keepHardBreaks
                && i < last
                && trimmed.Length > 0
                && line.EndsWith("  ", StringComparison.Ordinal)
                && HasTextAfter(lines, i + 1, last);

            if (i > first)
            {
                _ = builder.Append('\n');
            }

            _ = builder.Append(Sanitize(trimmed));
            if (hardBreak)
            {
                _ = builder.Append("  ");
            }
        }

        _blocks.Add(builder.ToString());
    }

    /// <summary>Splits a text at LF, CR LF and CR.</summary>
    private static List<string> SplitLines(string text)
    {
        var lines = new List<string>();
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c != '\n' && c != '\r')
            {
                continue;
            }

            lines.Add(text.Substring(start, i - start));
            if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
            {
                i++;
            }

            start = i + 1;
        }

        lines.Add(text.Substring(start));
        return lines;
    }

    private static bool IsBlank(string line)
    {
        return line.AsSpan().Trim(" \t").IsEmpty;
    }

    private static bool HasTextAfter(List<string> lines, int from, int last)
    {
        // A hard break is followed by a line of the same paragraph: the next line must have text.
        return from <= last && !IsBlank(lines[from]);
    }

    /// <summary>Replaces U+0000 and lone surrogates with U+FFFD so that the document is always valid UTF-8 text.</summary>
    private static string Sanitize(string line)
    {
        int bad = -1;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '\0')
            {
                bad = i;
                break;
            }

            if (char.IsHighSurrogate(c) && i + 1 < line.Length && char.IsLowSurrogate(line[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(c))
            {
                bad = i;
                break;
            }
        }

        if (bad < 0)
        {
            return line;
        }

        var builder = new StringBuilder(line.Length);
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (char.IsHighSurrogate(c) && i + 1 < line.Length && char.IsLowSurrogate(line[i + 1]))
            {
                _ = builder.Append(c).Append(line[i + 1]);
                i++;
            }
            else
            {
                _ = builder.Append(c == '\0' || char.IsSurrogate(c) ? ReplacementCharacter : c);
            }
        }

        return builder.ToString();
    }
}

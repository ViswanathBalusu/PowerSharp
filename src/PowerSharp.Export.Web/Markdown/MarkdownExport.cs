// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web;

/// <summary>
/// The Markdown export of a presentation (spec 30 section 3.7, FR-WEB-230, FR-WEB-232, FR-WEB-253).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="SaveAsMarkdown"/> writes one UTF-8 file without a byte order mark, named <see cref="MarkdownExportOptions.FileName"/>,
/// through the export output; <see cref="ToMarkdown"/> returns the same text. Both read the presentation without changing it and write
/// the same text for the same presentation and options: LF line endings, no trailing white space except the two spaces of a hard
/// break, one blank line between blocks and one LF at the end.
/// </para>
/// <para>
/// <b>What the document holds today.</b> The title of the deck and a heading for each slide (see <see cref="MarkdownExportOptions"/> for
/// the rules and the hidden-slide option), then the paragraphs, hard breaks, subtitles and nested lists of the text shapes (T30.18.02),
/// kept as the <see cref="MarkdownExportOptions.ExportType"/> says (T30.18.03, see <see cref="MarkdownExportTypes"/>): <c>TextOnly</c>
/// drops picture shapes, <c>Sequential</c> keeps them in reading order and <c>Visual</c> writes the picture of the whole slide after the
/// heading. Slide titles, shapes and slide pictures are read as soon as the model exposes the text of shapes and the slide renderer is
/// available: until then every slide has the fallback heading <c>## Slide &lt;n&gt;</c> and no content. The notes, comments, tables and
/// the saving of pictures follow with T30.20.
/// </para>
/// </remarks>
public static class MarkdownExport
{
    /// <summary>The media type of the Markdown file.</summary>
    private const string MediaType = "text/markdown";

    // UTF-8 without a byte order mark; the text has no lone surrogates, so no replacement ever happens.
    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);

    /// <summary>Writes the presentation as Markdown to the file <see cref="MarkdownExportOptions.FileName"/> of an export output (FR-WEB-230).</summary>
    /// <param name="presentation">The presentation. It is not changed.</param>
    /// <param name="output">The output that takes the files.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults of <see cref="MarkdownExportOptions"/>.</param>
    /// <param name="ct">The token that cancels the export.</param>
    /// <returns>The summary, the files written and the feature set of the flavor.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option cannot work (<see cref="MarkdownExportOptions.Validate"/>).</exception>
    /// <exception cref="IOException">The output already holds a file with that name, or cannot write it.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled; no file has been created.</exception>
    public static MarkdownExportResult SaveAsMarkdown(this Presentation presentation, IExportOutput output, MarkdownExportOptions? options = null, CancellationToken ct = default)
    {
        return Save(presentation, output, options, titleOf: null, ct);
    }

    /// <summary>Returns the presentation as Markdown text (FR-WEB-230). Pictures are not saved: they are written as alternate text only, unless <see cref="MarkdownExportOptions.ImageSaving"/> gives a link.</summary>
    /// <param name="presentation">The presentation. It is not changed.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults of <see cref="MarkdownExportOptions"/>.</param>
    /// <returns>The text of the Markdown file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option cannot work (<see cref="MarkdownExportOptions.Validate"/>).</exception>
    public static string ToMarkdown(this Presentation presentation, MarkdownExportOptions? options = null)
    {
        return Render(presentation, options, titleOf: null, CancellationToken.None, out MarkdownDeck _);
    }

    /// <summary>The save with a source of slide titles; the seam of the tests and of the later tasks.</summary>
    internal static MarkdownExportResult Save(Presentation presentation, IExportOutput output, MarkdownExportOptions? options, Func<Slide, string?>? titleOf, CancellationToken ct, Func<Slide, IReadOnlyList<MarkdownShape>?>? bodyOf = null, Func<Slide, MarkdownPicture?>? imageOf = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(output);
        ct.ThrowIfCancellationRequested();

        string text = Render(presentation, options, titleOf, ct, out MarkdownDeck deck, bodyOf, imageOf);
        MarkdownExportOptions effective = options ?? new MarkdownExportOptions();

        // The text is complete before the file is created, so a cancelled or failed export leaves no half file.
        ct.ThrowIfCancellationRequested();
        byte[] bytes = s_utf8.GetBytes(text);
        using (Stream stream = output.CreateFile(effective.FileName, MediaType))
        {
            stream.Write(bytes);
        }

        var summary = new ExportSummary("markdown", deck.Slides.Count, bytes.LongLength, Array.Empty<Diagnostic>());
        return new MarkdownExportResult(summary, [effective.FileName], FeaturesFor(effective.Flavor));
    }

    /// <summary>The text of the document.</summary>
    internal static string Render(Presentation presentation, MarkdownExportOptions? options, Func<Slide, string?>? titleOf, CancellationToken ct, out MarkdownDeck deck, Func<Slide, IReadOnlyList<MarkdownShape>?>? bodyOf = null, Func<Slide, MarkdownPicture?>? imageOf = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        MarkdownExportOptions effective = options ?? new MarkdownExportOptions();
        effective.Validate();

        deck = MarkdownDeckReader.Read(presentation, effective, titleOf, ct, bodyOf, imageOf);
        var writer = new MarkdownWriter(FeaturesFor(effective.Flavor));
        writer.WriteDeck(deck, effective.Runtime.Progress, ct);
        return writer.ToText();
    }

    /// <summary>Gets the feature set of a flavor. Until the table of spec 30 section 6.11 is implemented (T30.19.01) every flavor has the feature set of <see cref="MarkdownFlavor.Default"/>.</summary>
    private static MarkdownFeatureSet FeaturesFor(MarkdownFlavor flavor)
    {
        _ = flavor;
        return MarkdownFeatureSet.DefaultSet;
    }
}

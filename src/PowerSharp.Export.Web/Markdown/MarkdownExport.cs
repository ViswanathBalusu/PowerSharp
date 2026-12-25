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
/// the same text for the same presentation and options: one kind of line ending, no trailing white space except the two spaces of a hard
/// break, one blank line between blocks and one line ending at the end.
/// </para>
/// <para>
/// <b>What the document holds.</b> The title of the deck and a heading for each slide, then what the shapes of the slide say in the order of
/// the shape tree: text with its inline formatting, lists, subtitles, tables, SmartArt as nested lists, the data of charts and, as the
/// <see cref="MarkdownExportOptions.ExportType"/> says, pictures or the picture of the whole slide; then notes and comments.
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
        return Render(presentation, options, titleOf: null, CancellationToken.None, out _);
    }

    /// <summary>The save with a source of slide titles; the seam of the tests.</summary>
    internal static MarkdownExportResult Save(Presentation presentation, IExportOutput output, MarkdownExportOptions? options, Func<Slide, string?>? titleOf, CancellationToken ct, Func<Slide, IReadOnlyList<MarkdownShape>?>? bodyOf = null, Func<Slide, MarkdownPicture?>? imageOf = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(output);
        ct.ThrowIfCancellationRequested();

        Document document = RenderDocument(presentation, options, titleOf, ct, out _, bodyOf, imageOf, savesFiles: true);
        MarkdownExportOptions effective = LlmMarkdownProfile.Apply(options ?? new MarkdownExportOptions());

        // Everything is complete before the first file is created, so a cancelled or failed export leaves no half document.
        ct.ThrowIfCancellationRequested();
        byte[] bytes = s_utf8.GetBytes(document.Text);
        long total = bytes.LongLength;
        var files = new List<string> { effective.FileName };
        using (Stream stream = output.CreateFile(effective.FileName, MediaType))
        {
            stream.Write(bytes);
        }

        foreach ((string path, ReadOnlyMemory<byte> data) in document.Files)
        {
            ct.ThrowIfCancellationRequested();
            using Stream stream = output.CreateFile(path, GetMediaType(path));
            stream.Write(data.Span);
            total += data.Length;
            files.Add(path);
        }

        var summary = new ExportSummary("markdown", document.SlideCount, total, document.Diagnostics);
        return new MarkdownExportResult(summary, files, effective.Profile == MarkdownProfile.PowerSharpRoundTrip ? MarkdownRoundTripWriter.Features : MarkdownFlavors.Get(effective.Flavor));
    }

    private static string GetMediaType(string path)
    {
        return Path.GetExtension(path) switch
        {
            ".png" => "image/png",
            ".jpg" => "image/jpeg",
            ".gif" => "image/gif",
            ".svg" => "image/svg+xml",
            ".bmp" => "image/bmp",
            ".tiff" => "image/tiff",
            ".webp" => "image/webp",
            ".emf" => "image/emf",
            ".wmf" => "image/wmf",
            _ => "application/octet-stream",
        };
    }

    /// <summary>The text of the document.</summary>
    internal static string Render(Presentation presentation, MarkdownExportOptions? options, Func<Slide, string?>? titleOf, CancellationToken ct, out MarkdownDeck deck, Func<Slide, IReadOnlyList<MarkdownShape>?>? bodyOf = null, Func<Slide, MarkdownPicture?>? imageOf = null)
    {
        return RenderDocument(presentation, options, titleOf, ct, out deck, bodyOf, imageOf).Text;
    }

    private static Document RenderDocument(Presentation presentation, MarkdownExportOptions? options, Func<Slide, string?>? titleOf, CancellationToken ct, out MarkdownDeck deck, Func<Slide, IReadOnlyList<MarkdownShape>?>? bodyOf = null, Func<Slide, MarkdownPicture?>? imageOf = null, bool savesFiles = false)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        MarkdownExportOptions effective = options ?? new MarkdownExportOptions();
        effective.Validate();
        effective = LlmMarkdownProfile.Apply(effective);

        var collected = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(effective.Runtime.Diagnostics is { } sink ? DiagnosticsSinks.Composite(collected, sink) : collected);
        if (effective.Profile == MarkdownProfile.PowerSharpRoundTrip)
        {
            var roundTrip = new MarkdownRoundTripWriter(presentation, effective, reporter, savesFiles, ct);
            (string text, int count) = roundTrip.Write();
            deck = new MarkdownDeck(presentation.Properties.Core.Title ?? string.Empty, []);
            return new Document(text, [.. roundTrip.Files], [.. collected.Diagnostics], count);
        }

        MarkdownFeatureSet features = MarkdownFlavors.Get(effective.Flavor);
        var escaper = new MarkdownEscaper(features, effective.Flavor, effective.RepeatedSpaces);
        var content = new MarkdownDeckContent(presentation, effective, escaper, reporter, savesFiles, ct);

        // The tests give their own shapes and pictures; then nothing of the slides is read here.
        bool isSeam = bodyOf is not null || imageOf is not null;
        deck = MarkdownDeckReader.Read(presentation, effective, titleOf ?? MarkdownDeckContent.TitleOf, ct, isSeam ? bodyOf : content.BodyOf, isSeam ? imageOf : content.ImageOf, content);
        var writer = new MarkdownWriter(features, escaper, effective.RemoveEmptyLines, effective.NewLine);
        if (effective.Profile == MarkdownProfile.LlmFriendly)
        {
            deck = deck with { Header = LlmMarkdownProfile.HeaderOf(presentation, writer) };
        }

        writer.WriteDeck(deck, effective.Runtime.Progress, ct);
        return new Document(writer.ToText(), [.. content.Files], [.. collected.Diagnostics], deck.Slides.Count);
    }

    private sealed record Document(string Text, IReadOnlyList<(string Path, ReadOnlyMemory<byte> Data)> Files, IReadOnlyList<Diagnostic> Diagnostics, int SlideCount);
}

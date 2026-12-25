// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Import.Markdown.FrontMatter;
using PowerSharp.Import.Markdown.Highlighting;
using PowerSharp.Import.Markdown.Mapping;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.Import.Markdown;

/// <summary>Makes a deck from Markdown (spec 40, EN-04): CommonMark with the tables, strikethrough, task lists and autolinks of GFM, and a front matter.</summary>
/// <remarks>
/// The document is untrusted. Its size, nesting and slides are limited, no path or address in it is opened, and images come only from <c>data:</c> URIs and from
/// <see cref="MarkdownImportOptions.ResourceResolver"/>. The same document, template and options give the same deck.
/// </remarks>
public static class MarkdownImporter
{
    private const string ParseFailure = "PSA4004";
    private const int MaxImageBytes = 32 * 1024 * 1024;
    private const long MaxTotalImageBytes = 256L * 1024 * 1024;

    // The import lints once at its end, when the footer, the formulas and the colors of the code are in the deck too, so the builder has nothing to check.
    private static readonly DeckLinter s_noRules = new(new LintRuleRegistryBuilder().Build());

    /// <summary>Makes a deck from Markdown.</summary>
    /// <param name="markdown">The document.</param>
    /// <param name="template">The deck whose masters and layouts the new deck uses, or <see langword="null"/> for the built-in one. It is not changed, and wins over the front matter.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The deck and the report. A document that cannot be read gives no deck and errors with <c>PSA4004</c>, the line and the column.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="markdown"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <remarks>It waits for the resolver of the options, if there is one. <see cref="ImportAsync"/> does not block.</remarks>
    public static MarkdownImportResult Import(string markdown, Presentation? template = null, MarkdownImportOptions? options = null, CancellationToken cancellationToken = default)
    {
        return ImportAsync(markdown, template, options, cancellationToken).GetAwaiter().GetResult();
    }

    /// <summary>Makes a deck from Markdown without blocking on the resolver of the options.</summary>
    /// <param name="markdown">The document.</param>
    /// <param name="template">The deck whose masters and layouts the new deck uses, or <see langword="null"/> for the built-in one. It is not changed, and wins over the front matter.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The deck and the report, as for <see cref="Import"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="markdown"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static Task<MarkdownImportResult> ImportAsync(
        string markdown,
        Presentation? template = null,
        MarkdownImportOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        return RunAsync(markdown, template, options ?? new MarkdownImportOptions(), cancellationToken);
    }

    private static async Task<MarkdownImportResult> RunAsync(string markdown, Presentation? template, MarkdownImportOptions options, CancellationToken cancellationToken)
    {
        FrontMatterResult front = FrontMatterReader.Read(markdown);
        MarkdownParseError[] errors = [.. front.Problems.Where(static problem => problem.IsError).Select(static problem => new MarkdownParseError(ParseFailure, problem.Line, 1, problem.Message))];
        if (errors.Length > 0)
        {
            return Failed(errors);
        }

        OutlineResult mapped;
        try
        {
            mapped = await OutlineMapper.MapAsync(front, options, cancellationToken).ConfigureAwait(false);
        }
        catch (ResourceLimitExceededException exception)
        {
            int line = exception.Location?.Line is { } inBody ? inBody + front.BodyStartLine - 1 : 1;
            return Failed(new MarkdownParseError(ParseFailure, line, exception.Location?.Column ?? 1, exception.Message));
        }

        var notes = new List<MarkdownNote>(mapped.Notes.Select(static note => new MarkdownNote(note.Line, note.Message)));
        var lines = mapped.Sources.ToDictionary(static source => source.Item, static source => source.StartLine, StringComparer.Ordinal);
        (DeckOutline outline, Dictionary<string, ReadOnlyMemory<byte>> images) = await ReadImagesAsync(mapped, lines, notes, cancellationToken).ConfigureAwait(false);

        (SlideSize Size, bool IsKnown) size = ReadSize(front, notes);
        Presentation? sized = null;
        try
        {
            Presentation? start = template;
            if (start is null && outline.Template is null && size.IsKnown)
            {
                sized = Presentation.Create();
                sized.ResizeSlides(size.Size, SlideResizeMode.Fit);
                start = sized;
            }

            DeckBuildResult built = DeckBuilder.Build(
                outline,
                new BuildOptions
                {
                    Template = start,
                    ResolveTemplate = options.ResolveTemplate,
                    ResolveImage = source => images.TryGetValue(source, out ReadOnlyMemory<byte> bytes) ? bytes : null,
                    Layout = options.Layout,
                    Overflow = options.Overflow,
                    Linter = s_noRules,
                },
                cancellationToken);
            var report = new MarkdownBuildReport
            {
                Build = built.Report,
                Sources = [.. mapped.Sources.Select(static source => new MarkdownSourceRange(source.Item, source.StartLine, source.EndLine))],
                Notes = notes,
            };
            return built.Presentation is { } presentation ? Finish(presentation, mapped, front, size, options, notes, report, cancellationToken) : new MarkdownImportResult(null, report);
        }
        finally
        {
            sized?.Dispose();
        }
    }

    // What the outline cannot say: the size of a template, the footer, the slide numbers and the colors of code.
    private static MarkdownImportResult Finish(
        Presentation presentation,
        OutlineResult mapped,
        FrontMatterResult front,
        (SlideSize Size, bool IsKnown) size,
        MarkdownImportOptions options,
        List<MarkdownNote> notes,
        MarkdownBuildReport report,
        CancellationToken cancellationToken)
    {
        bool finished = false;
        try
        {
            if (size.IsKnown && (presentation.SlideSize.Width != size.Size.Width || presentation.SlideSize.Height != size.Size.Height))
            {
                presentation.ResizeSlides(size.Size, SlideResizeMode.Fit);
            }

            ApplyFooter(presentation, front, notes);
            _ = MathMapper.Apply(presentation, report.Build, mapped.Formulas, notes);
            _ = CodeLanguageTags.Apply(presentation, report.Build, mapped.Code);
            if (options.HighlightCode)
            {
                _ = CodeColorizer.Apply(presentation, report.Build, mapped.Code);
            }

            report = report with { Build = report.Build with { Lint = new DeckLinter().Lint(presentation, null, cancellationToken) } };

            // The time of the import is no property of the document.
            presentation.Properties.Core.Created = null;
            presentation.Properties.Core.Modified = null;
            finished = true;
            return new MarkdownImportResult(presentation, report);
        }
        finally
        {
            if (!finished)
            {
                presentation.Dispose();
            }
        }
    }

    private static void ApplyFooter(Presentation presentation, FrontMatterResult front, List<MarkdownNote> notes)
    {
        string? footer = OutlineMapper.TextOf(front, "footer");
        bool? numbers = null;
        if (front.Values.TryGetValue("paginate", out object? paginate))
        {
            if (paginate is bool flag)
            {
                numbers = flag;
            }
            else
            {
                notes.Add(new MarkdownNote(1, "The value of paginate is not true or false and is ignored."));
            }
        }

        if (footer is null && numbers is null)
        {
            return;
        }

        try
        {
            presentation.HeaderFooter.Apply(new HeaderFooterSettings(FooterText: footer, SlideNumberVisible: numbers));
        }
        catch (InvalidOperationException exception)
        {
            notes.Add(new MarkdownNote(1, "The footer and the slide numbers are left out. " + exception.Message));
        }
        catch (ArgumentException)
        {
            notes.Add(new MarkdownNote(1, "The footer has a character that a presentation cannot hold and is left out."));
        }
    }

    private static (SlideSize Size, bool IsKnown) ReadSize(FrontMatterResult front, List<MarkdownNote> notes)
    {
        if (OutlineMapper.TextOf(front, "size") is not { } text)
        {
            return default;
        }

        SlideSizePreset? preset = text.ToUpperInvariant() switch
        {
            "16:9" or "WIDESCREEN" => SlideSizePreset.Widescreen,
            "16:10" => SlideSizePreset.Screen16x10,
            "4:3" => SlideSizePreset.Screen4x3,
            "A4" => SlideSizePreset.A4,
            "A3" => SlideSizePreset.A3,
            "LETTER" => SlideSizePreset.Letter,
            _ => null,
        };
        if (preset is { } known)
        {
            return (SlideSize.FromPreset(known), true);
        }

        notes.Add(new MarkdownNote(1, "The size '" + MessageText.Sanitize(text) + "' is not one of 16:9, 16:10, 4:3, A4, A3, letter and is ignored."));
        return default;
    }

    // Reads the images of the outline once and checks that they are images, so that a bad one costs its place and not the deck.
    private static async Task<(DeckOutline Outline, Dictionary<string, ReadOnlyMemory<byte>> Images)> ReadImagesAsync(
        OutlineResult mapped,
        Dictionary<string, int> lines,
        List<MarkdownNote> notes,
        CancellationToken cancellationToken)
    {
        var images = new Dictionary<string, ReadOnlyMemory<byte>>(StringComparer.Ordinal);
        var refused = new Dictionary<string, string>(StringComparer.Ordinal);
        var slides = new List<OutlineSlide>(mapped.Outline.Slides);
        long total = 0;
        Presentation? checker = null;
        try
        {
            for (int i = 0; i < slides.Count; i++)
            {
                if (slides[i].Image is not { } image)
                {
                    continue;
                }

                string source = image.Source;
                if (!images.ContainsKey(source) && !refused.ContainsKey(source))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    ReadOnlyMemory<byte>? bytes = await ReadAsync(source, mapped.Images, cancellationToken).ConfigureAwait(false);
                    if (bytes is not { } data)
                    {
                        refused.Add(source, "cannot be read or is too large");
                    }
                    else if (total + data.Length > MaxTotalImageBytes)
                    {
                        refused.Add(source, "goes over the limit for all images");
                    }
                    else if (!IsImage(checker ??= Presentation.Create(), data))
                    {
                        refused.Add(source, "is not an image that can be read");
                    }
                    else
                    {
                        total += data.Length;
                        images.Add(source, data);
                    }
                }

                if (refused.TryGetValue(source, out string? reason))
                {
                    int line = lines.GetValueOrDefault("/slides/" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/image", 1);
                    notes.Add(new MarkdownNote(line, "The image '" + MessageText.Sanitize(source) + "' " + reason + " and is left out."));
                    slides[i] = slides[i] with { Image = null };
                }
            }
        }
        finally
        {
            checker?.Dispose();
        }

        return (mapped.Outline with { Slides = slides }, images);
    }

    private static bool IsImage(Presentation checker, ReadOnlyMemory<byte> data)
    {
        try
        {
            _ = checker.Images.Add(data);
            return true;
        }
        catch (PowerSharpException)
        {
            return false;
        }
    }

    private static async Task<ReadOnlyMemory<byte>?> ReadAsync(string source, IReadOnlyDictionary<string, ResourceContent> resolved, CancellationToken cancellationToken)
    {
        if (!resolved.TryGetValue(source, out ResourceContent? content))
        {
            return DataUri.TryDecode(source, MaxImageBytes, out DataUriContent? data) == DataUriStatus.Decoded ? data!.Bytes : null;
        }

        if (content.Length > MaxImageBytes)
        {
            return null;
        }

        try
        {
            Stream stream = await content.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                // The declared length is only a hint, so the limit counts what arrives.
                using var copy = new MemoryStream();
                byte[] buffer = new byte[81_920];
                int count;
                while ((count = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    if (copy.Length + count > MaxImageBytes)
                    {
                        return null;
                    }

                    copy.Write(buffer, 0, count);
                }

                return copy.ToArray();
            }
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static MarkdownImportResult Failed(params MarkdownParseError[] errors)
    {
        return new MarkdownImportResult(null, new MarkdownBuildReport { Build = new BuildReport(), Errors = errors });
    }
}

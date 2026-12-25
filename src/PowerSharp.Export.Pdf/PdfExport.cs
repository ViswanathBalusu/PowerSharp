// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Export.Pdf.Profiles;
using PowerSharp.Primitives.IO;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Pdf;

/// <summary>Exports presentations and slides to PDF (spec 27 section 3.4).</summary>
/// <example>
/// <code>
/// using Presentation deck = Presentation.Load("deck.pptx");
/// PdfExportResult result = deck.SaveAsPdf("deck.pdf");
/// </code>
/// </example>
[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = "Spec 27 section 3.4 (IR-PDF-001): every overload takes optional options and a token.")]
public static class PdfExport
{
    /// <summary>Writes a presentation as a PDF file to a stream.</summary>
    /// <remarks>
    /// The stream need not be seekable. It is written from its current position and stays open. When the export fails after it started to
    /// write, the stream holds the beginning of a file; the overload with a path never leaves such a file.
    /// </remarks>
    /// <param name="presentation">The presentation. It is not changed, and must not be changed during the export.</param>
    /// <param name="output">The stream.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="ct">A token that cancels the export.</param>
    /// <returns>What was written.</returns>
    /// <exception cref="ArgumentException">The stream is not writable, an option is out of range, or the selection names a slide that does not exist.</exception>
    /// <exception cref="PdfExportException">The options contradict each other (<c>PS2701</c>), a page is too large or too small for the version (<c>PS2703</c>), or there is no page (<c>PS2704</c>).</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static PdfExportResult SaveAsPdf(this Presentation presentation, Stream output, PdfExportOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        CheckOutput(output);
        return Export(presentation, output, options ?? new PdfExportOptions(), ct);
    }

    /// <summary>Writes a presentation as a PDF file.</summary>
    /// <remarks>
    /// The file is written under a temporary name in the same directory and gets its name when it is complete, so that a failed or cancelled
    /// export leaves neither a partial file nor a changed one (FR-PDF-002). An existing file is replaced.
    /// </remarks>
    /// <param name="presentation">The presentation. It is not changed, and must not be changed during the export.</param>
    /// <param name="path">The path of the file.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="ct">A token that cancels the export.</param>
    /// <returns>What was written.</returns>
    /// <exception cref="ArgumentException">The path names no file, an option is out of range, or the selection names a slide that does not exist.</exception>
    /// <exception cref="PdfExportException">See the overload for streams.</exception>
    /// <exception cref="IOException">The file cannot be written.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static PdfExportResult SaveAsPdf(this Presentation presentation, string path, PdfExportOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        PdfExportOptions resolved = options ?? new PdfExportOptions();
        resolved.Validate();
        PdfExportResult? result = null;
        AtomicFileWriter.Write(path, stream => result = Export(presentation, stream, resolved, ct), ct);
        return result!;
    }

    /// <summary>Writes a presentation as a PDF file to a stream with asynchronous writes.</summary>
    /// <remarks>
    /// The pages are built and encoded on the thread pool and are written one by one, so that at most one page and 1 MiB of output
    /// are held in memory. The stream stays open.
    /// </remarks>
    /// <param name="presentation">The presentation. It is not changed, and must not be changed during the export.</param>
    /// <param name="output">The stream.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="ct">A token that cancels the export.</param>
    /// <returns>What was written.</returns>
    /// <exception cref="ArgumentException">See the synchronous overload.</exception>
    /// <exception cref="PdfExportException">See the synchronous overload.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static ValueTask<PdfExportResult> SaveAsPdfAsync(this Presentation presentation, Stream output, PdfExportOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        CheckOutput(output);
        PdfExportOptions resolved = options ?? new PdfExportOptions();
        resolved.Validate();
        return ExportAsync(presentation, output, resolved, ct);
    }

    /// <summary>Writes one slide as a PDF file with one page, also when the slide is hidden.</summary>
    /// <remarks>Links to other slides are dropped and reported as <c>PS2721</c> (FR-PDF-004). <see cref="PdfExportOptions.Pages"/> is not used.</remarks>
    /// <param name="slide">The slide. It is not changed, and must not be changed during the export.</param>
    /// <param name="output">The stream. It stays open.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="ct">A token that cancels the export.</param>
    /// <returns>What was written.</returns>
    /// <exception cref="ArgumentException">The slide is not part of a presentation, the stream is not writable or an option is out of range.</exception>
    /// <exception cref="PdfExportException">See the overload for presentations.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static PdfExportResult SaveAsPdf(this Slide slide, Stream output, PdfExportOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(slide);
        CheckOutput(output);
        Presentation presentation = slide.Presentation ?? throw new ArgumentException("The slide is not part of a presentation.", nameof(slide));
        ExportPageSelection pages = ExportPageSelection.FromPositions(presentation.Slides.IndexOf(slide) + 1) with { IncludeHidden = true };
        return Export(presentation, output, (options ?? new PdfExportOptions()) with { Pages = pages }, ct);
    }

    /// <summary>Finds what an export with these options would write, without writing anything: the version, the standards, and the settings that they decide.</summary>
    /// <param name="options">The options.</param>
    /// <returns>The profile.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option is out of range.</exception>
    /// <exception cref="PdfExportException">Two settings contradict each other (<c>PS2701</c>).</exception>
    public static PdfProfile ResolveProfile(PdfExportOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        return PdfProfileResolver.Resolve(options);
    }

    private static void CheckOutput(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream is not writable.", nameof(output));
        }
    }

    private static PdfExportResult Export(Presentation presentation, Stream output, PdfExportOptions options, CancellationToken ct)
    {
        using var job = new PdfExportJob(presentation, output, options, ct);
        job.Begin();
        while (job.WriteNextPage())
        {
        }

        job.Finish();
        if (job.NeedsSignature)
        {
            // The callbacks run on a pool thread, so that one that returns to a captured context cannot deadlock the save.
            Task.Run(job.SignAsync, ct).GetAwaiter().GetResult();
            job.WriteSigned();
        }

        return job.Complete();
    }

    private static async ValueTask<PdfExportResult> ExportAsync(Presentation presentation, Stream output, PdfExportOptions options, CancellationToken ct)
    {
        // The writer writes synchronously into a bridge, so that the stream of the caller sees only asynchronous calls.
        using var bridge = new PdfAsyncBridgeStream(output, ct);
        using var job = new PdfExportJob(presentation, bridge, options, ct);
        await Task.Run(job.Begin, ct).ConfigureAwait(false);
        await bridge.DrainAsync().ConfigureAwait(false);
        bool more = true;
        while (more)
        {
            more = await Task.Run(job.WriteNextPage, ct).ConfigureAwait(false);
            await bridge.DrainAsync().ConfigureAwait(false);
        }

        await Task.Run(job.Finish, ct).ConfigureAwait(false);
        await bridge.DrainAsync().ConfigureAwait(false);
        if (job.NeedsSignature)
        {
            await job.SignAsync().ConfigureAwait(false);
            await job.WriteSignedAsync(output).ConfigureAwait(false);
        }

        await output.FlushAsync(ct).ConfigureAwait(false);
        return job.Complete();
    }
}

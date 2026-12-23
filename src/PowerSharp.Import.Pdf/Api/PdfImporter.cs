// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Conversion;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Import.Pdf;

/// <summary>Reads PDF files (spec 31 section 3.4).</summary>
public static class PdfImporter
{
    // The overloads with optional options are those of spec 31 section 3.4. Their second parameters differ in type, so no call is ambiguous.
#pragma warning disable RS0026

    /// <summary>Imports pages of a PDF file as slides, by default as shapes, text and pictures that can be edited.</summary>
    /// <param name="target">The presentation that gets the slides. It does not change when the import fails or is cancelled.</param>
    /// <param name="pdf">The file, from the current position of the stream to its end. The stream is not closed.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="ct">A token that cancels the import.</param>
    /// <returns>The new slides and the report.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> or <paramref name="pdf"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="pdf"/> cannot be read, or an option does not fit: also a page that the file does not have.</exception>
    /// <exception cref="UnsupportedFormatException">The data is not a PDF file.</exception>
    /// <exception cref="CorruptDocumentException">The file has no usable catalog, also after a repair.</exception>
    /// <exception cref="EncryptedDocumentException">The file needs a password and none was given.</exception>
    /// <exception cref="InvalidPasswordException">The password is wrong.</exception>
    /// <exception cref="FeatureNotSupportedException">The encryption is not supported (PS3117), or the mode needs a rasterizer and there is none.</exception>
    /// <exception cref="ResourceLimitExceededException">The file exceeds a limit that throws.</exception>
    /// <exception cref="PowerSharpException">The permissions of the file deny the import (PS3118).</exception>
    /// <exception cref="OperationCanceledException">The import was cancelled.</exception>
    public static PdfImportResult ImportPages(Presentation target, Stream pdf, PdfImportOptions? options = null, CancellationToken ct = default)
    {
        RequireReadable(pdf);
        return Import(target, options, run => PdfFileSource.Read(pdf, run.Guard, run.Limits), ct);
    }

    /// <summary>Imports pages of the PDF file at a path; see <see cref="ImportPages(Presentation, Stream, PdfImportOptions?, CancellationToken)"/>.</summary>
    /// <param name="target">The presentation that gets the slides. It does not change when the import fails or is cancelled.</param>
    /// <param name="path">The path of the file.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="ct">A token that cancels the import.</param>
    /// <returns>The new slides and the report.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty, or an option does not fit.</exception>
    /// <exception cref="IOException">The file cannot be opened or read.</exception>
    /// <exception cref="PowerSharpException">The file cannot be imported.</exception>
    /// <exception cref="OperationCanceledException">The import was cancelled.</exception>
    public static PdfImportResult ImportPages(Presentation target, string path, PdfImportOptions? options = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return Import(target, options, run =>
        {
            using FileStream file = File.OpenRead(path);
            return PdfFileSource.Read(file, run.Guard, run.Limits);
        }, ct);
    }

    /// <summary>Imports pages of a PDF file in memory; see <see cref="ImportPages(Presentation, Stream, PdfImportOptions?, CancellationToken)"/>.</summary>
    /// <param name="target">The presentation that gets the slides. It does not change when the import fails or is cancelled.</param>
    /// <param name="pdf">The file. It is not copied and must not change during the import.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="ct">A token that cancels the import.</param>
    /// <returns>The new slides and the report.</returns>
    /// <exception cref="ArgumentException">An option does not fit.</exception>
    /// <exception cref="PowerSharpException">The file cannot be imported.</exception>
    /// <exception cref="OperationCanceledException">The import was cancelled.</exception>
    public static PdfImportResult ImportPages(Presentation target, ReadOnlyMemory<byte> pdf, PdfImportOptions? options = null, CancellationToken ct = default)
    {
        return Import(target, options, _ => pdf, ct);
    }

#pragma warning restore RS0026

    /// <summary>
    /// Imports pages of a PDF file that is read without blocking; see <see cref="ImportPages(Presentation, Stream, PdfImportOptions?, CancellationToken)"/>. The pages are
    /// converted on the thread that finishes reading.
    /// </summary>
    /// <param name="target">The presentation that gets the slides. Nothing else may use it until the import has ended.</param>
    /// <param name="pdf">The file, from the current position of the stream to its end. The stream is not closed.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="ct">A token that cancels the import.</param>
    /// <returns>The new slides and the report.</returns>
    /// <exception cref="ArgumentException"><paramref name="pdf"/> cannot be read, or an option does not fit.</exception>
    /// <exception cref="PowerSharpException">The file cannot be imported.</exception>
    /// <exception cref="OperationCanceledException">The import was cancelled.</exception>
    public static async ValueTask<PdfImportResult> ImportPagesAsync(Presentation target, Stream pdf, PdfImportOptions? options = null, CancellationToken ct = default)
    {
        RequireReadable(pdf);
        PdfImportOptions effective = Check(target, options);
        using OperationScope scope = CreateScope(effective, ct);
        var run = new PdfImportRun(target, effective, scope);
        RasterApproximation.Require(effective.Rasterizer is not null, effective.Mode, scope.Diagnostics);
        ReadOnlyMemory<byte> file = await PdfFileSource.ReadAsync(pdf, run.Guard, effective.Limits, ct).ConfigureAwait(false);
        return scope.Run(_ => run.Import(file));
    }

    /// <summary>
    /// Makes a presentation of a PDF file: a slide for each selected page, slides of the size of the first one, and the title, author, subject, keywords and dates of the file.
    /// </summary>
    /// <param name="pdf">The file, from the current position of the stream to its end. The stream is not closed.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults. <see cref="PdfImportOptions.ResizeSlides"/> has no effect.</param>
    /// <param name="ct">A token that cancels the import.</param>
    /// <returns>The presentation. The same file and options make the same presentation.</returns>
    /// <exception cref="ArgumentException"><paramref name="pdf"/> cannot be read, or an option does not fit.</exception>
    /// <exception cref="PowerSharpException">The file cannot be imported.</exception>
    /// <exception cref="OperationCanceledException">The import was cancelled.</exception>
    public static Presentation CreatePresentation(Stream pdf, PdfImportOptions? options = null, CancellationToken ct = default)
    {
        RequireReadable(pdf);
        PdfImportOptions effective = (options ?? PdfImportOptions.Default) with { ResizeSlides = true };
        effective.Validate();
        using OperationScope scope = CreateScope(effective, ct);
        return scope.Run(operation =>
        {
            RasterApproximation.Require(effective.Rasterizer is not null, effective.Mode, operation.Diagnostics);
            ReadOnlyMemory<byte> file = PdfFileSource.Read(pdf, new LimitGuard(operation), effective.Limits);

            // The identifiers come from the file and not from the clock, and so do the dates.
            var seed = new Guid(SHA256.HashData(file.Span).AsSpan(0, 16));
            var created = Presentation.Create(new CreateOptions { IdSeed = seed });
            try
            {
                created.Properties.Core.Created = null;
                PageSlideFactory.Check(created, effective);
                _ = new PdfImportRun(created, effective, operation).Import(file);
                return created;
            }
            catch
            {
                created.Dispose();
                throw;
            }
        });
    }

    /// <summary>
    /// Finds out about a PDF file without importing it: its version, encryption, pages, fonts and information. Content is only scanned for operators; no image
    /// is decoded.
    /// </summary>
    /// <param name="pdf">The file, from the current position of the stream to its end. The stream is not closed.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="ct">A token that cancels the inspection.</param>
    /// <returns>What was found out.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pdf"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="pdf"/> cannot be read.</exception>
    /// <exception cref="UnsupportedFormatException">The data is not a PDF file.</exception>
    /// <exception cref="CorruptDocumentException">The file has no usable catalog, also after a repair.</exception>
    /// <exception cref="EncryptedDocumentException">The file needs a password and none was given.</exception>
    /// <exception cref="InvalidPasswordException">The password is wrong.</exception>
    /// <exception cref="FeatureNotSupportedException">The encryption is not supported (PS3117).</exception>
    /// <exception cref="ResourceLimitExceededException">The file exceeds a limit that throws.</exception>
    /// <exception cref="OperationCanceledException">The inspection was cancelled.</exception>
    public static PdfSourceInfo Inspect(Stream pdf, PdfInspectOptions? options = null, CancellationToken ct = default)
    {
        RequireReadable(pdf);
        PdfInspectOptions effective = options ?? PdfInspectOptions.Default;
        using var scope = new OperationScope(ResourceLimits.Server, effective.Diagnostics.CreateReporter(), cancellation: ct);
        return scope.Run(operation => InspectWithin(pdf, effective, operation));
    }

    /// <summary>Inspects a file inside an operation that the caller has.</summary>
    /// <param name="pdf">The file.</param>
    /// <param name="options">The options; their diagnostics settings are not used.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>What was found out.</returns>
    internal static PdfSourceInfo InspectWithin(Stream pdf, PdfInspectOptions options, OperationScope scope)
    {
        return PdfInspector.Inspect(pdf, options, scope);
    }

    private static PdfImportResult Import(Presentation target, PdfImportOptions? options, Func<PdfImportRun, ReadOnlyMemory<byte>> read, CancellationToken ct)
    {
        PdfImportOptions effective = Check(target, options);
        using OperationScope scope = CreateScope(effective, ct);
        return scope.Run(operation =>
        {
            RasterApproximation.Require(effective.Rasterizer is not null, effective.Mode, operation.Diagnostics);
            var run = new PdfImportRun(target, effective, operation);
            return run.Import(read(run));
        });
    }

    private static PdfImportOptions Check(Presentation target, PdfImportOptions? options)
    {
        ArgumentNullException.ThrowIfNull(target);
        PdfImportOptions effective = options ?? PdfImportOptions.Default;
        effective.Validate();
        PageSlideFactory.Check(target, effective);
        return effective;
    }

    private static OperationScope CreateScope(PdfImportOptions options, CancellationToken ct)
    {
        return new OperationScope(ResourceLimits.Server, options.Diagnostics.CreateReporter(), options.Progress, cancellation: ct);
    }

    private static void RequireReadable(Stream pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        if (!pdf.CanRead)
        {
            throw new ArgumentException("The stream cannot be read.", nameof(pdf));
        }
    }
}

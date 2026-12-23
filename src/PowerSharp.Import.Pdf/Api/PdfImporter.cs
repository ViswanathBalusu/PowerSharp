// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Import.Pdf;

/// <summary>Reads PDF files (spec 31 section 3.4).</summary>
public static class PdfImporter
{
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
        ArgumentNullException.ThrowIfNull(pdf);
        if (!pdf.CanRead)
        {
            throw new ArgumentException("The stream cannot be read.", nameof(pdf));
        }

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
}

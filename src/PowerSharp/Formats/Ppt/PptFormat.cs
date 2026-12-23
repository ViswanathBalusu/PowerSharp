// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt;

/// <summary>
/// The reader and writer of the PowerPoint 97-2003 binary formats, <see cref="DocumentFormat.Ppt"/>, <see cref="DocumentFormat.Pps"/> and
/// <see cref="DocumentFormat.Pot"/>, as the built-in format table lists them (spec 22 IR-PPT-005).
/// </summary>
/// <remarks>
/// <para>
/// The three formats share one reader and one writer; only the extension tells them apart (FR-PPT-001, FR-PPT-338). The table names this
/// class directly, so nothing is found by reflection and the registration is trim and NativeAOT safe.
/// </para>
/// <para>
/// The class owns the entry points of the binary formats and routes them to the stages of chapter 22. A stage that has not landed yet
/// makes the entry point throw <see cref="FeatureNotSupportedException"/> naming the format, as the stub of the table did before; the load
/// pipeline (S22.02 onward) and the save pipeline (S22.19 onward) replace those throws one by one without touching the table.
/// </para>
/// </remarks>
internal sealed class PptFormat : IPresentationReader, IPresentationWriter
{
    private static readonly DocumentFormat[] s_formats = [DocumentFormat.Ppt, DocumentFormat.Pps, DocumentFormat.Pot];

    /// <summary>Gets the one instance; the class holds no state.</summary>
    internal static PptFormat Instance { get; } = new();

    private PptFormat()
    {
    }

    /// <inheritdoc/>
    public IReadOnlyList<DocumentFormat> Formats => s_formats;

    /// <inheritdoc/>
    public Presentation Read(Stream stream, DocumentFormat format, LoadOptions options)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        RequireMember(format);
        return PptPresentationLoader.Load(stream, format, options);
    }

    /// <inheritdoc/>
    public ValueTask<Presentation> ReadAsync(Stream stream, DocumentFormat format, LoadOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        RequireMember(format);
        cancellationToken.ThrowIfCancellationRequested();
        return new ValueTask<Presentation>(Task.Run(() => PptPresentationLoader.Load(stream, format, options, cancellationToken: cancellationToken), cancellationToken));
    }

    /// <inheritdoc/>
    public void Write(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        RequireMember(format);
        throw NotYet("Writing", format, FormatErrorCodes.Write);
    }

    /// <inheritdoc/>
    public ValueTask WriteAsync(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        RequireMember(format);
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromException(NotYet("Writing", format, FormatErrorCodes.Write));
    }

    private static void RequireMember(DocumentFormat format)
    {
        if (!PptFormatDetection.IsPptFamily(format))
        {
            throw new ArgumentException(
                FormattableString.Invariant($"The format {format} is not a PowerPoint 97-2003 binary format; the formats are Ppt, Pps and Pot."),
                nameof(format));
        }
    }

    private static FeatureNotSupportedException NotYet(string operation, DocumentFormat format, DiagnosticCode code)
    {
        return new FeatureNotSupportedException(
            code,
            FormattableString.Invariant($"{operation} the format {format} is not implemented yet; the stages of E22 (spec 22) that bring it have not landed."));
    }
}

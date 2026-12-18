// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The reader and writer of the PPTX family, the six variants <see cref="DocumentFormat.Pptx"/>, <see cref="DocumentFormat.Pptm"/>,
/// <see cref="DocumentFormat.Ppsx"/>, <see cref="DocumentFormat.Ppsm"/>, <see cref="DocumentFormat.Potx"/> and <see cref="DocumentFormat.Potm"/>,
/// and flat OPC XML (<see cref="DocumentFormat.PptxFlatXml"/>), as the built-in format table lists them (spec 21 IR-PPTX-002).
/// </summary>
/// <remarks>
/// <para>
/// The seven formats share one reader and one writer; the variant is told by the format that the caller resolved (FR-PPTX-001, FR-PPTX-003). The
/// table names this class directly, so nothing is found by reflection and the registration is trim and NativeAOT safe.
/// </para>
/// <para>
/// The class owns the entry points of the family and routes them to the stages of chapter 21. The package-level stages exist and are tested on their
/// own: <see cref="PptxReader"/> opens the package and finds the main part, and <see cref="PptxWriter"/> writes the archive of a <see cref="PartPlan"/>.
/// What has not landed is the presentation-level mapping between the parts and the model (S21.04, the presentation, slide, master, layout and notes
/// parts, and the area epics behind them): until it does, an entry point throws <see cref="FeatureNotSupportedException"/> naming the format, as the
/// stub of the table did before. The mapping replaces those throws without touching the table.
/// </para>
/// </remarks>
internal sealed class PptxFormat : IPresentationReader, IPresentationWriter
{
    private static readonly DocumentFormat[] s_formats =
    [
        DocumentFormat.Pptx, DocumentFormat.Pptm, DocumentFormat.Ppsx, DocumentFormat.Ppsm,
        DocumentFormat.Potx, DocumentFormat.Potm, DocumentFormat.PptxFlatXml,
    ];

    private PptxFormat()
    {
    }

    /// <summary>Gets the one instance; the class holds no state.</summary>
    internal static PptxFormat Instance { get; } = new();

    /// <inheritdoc/>
    public IReadOnlyList<DocumentFormat> Formats => s_formats;

    /// <inheritdoc/>
    public Presentation Read(Stream stream, DocumentFormat format, LoadOptions options)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        RequireMember(format);
        throw NotYet("Reading", format, FormatErrorCodes.Read);
    }

    /// <inheritdoc/>
    public ValueTask<Presentation> ReadAsync(Stream stream, DocumentFormat format, LoadOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        RequireMember(format);
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromException<Presentation>(NotYet("Reading", format, FormatErrorCodes.Read));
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
        if (!PptxVariants.IsPptxFamily(format))
        {
            throw new ArgumentException(
                FormattableString.Invariant($"The format {format} is not a PPTX-family format; the formats are Pptx, Pptm, Ppsx, Ppsm, Potx, Potm and PptxFlatXml."),
                nameof(format));
        }
    }

    private static FeatureNotSupportedException NotYet(string operation, DocumentFormat format, DiagnosticCode code)
    {
        return new FeatureNotSupportedException(
            code,
            FormattableString.Invariant($"{operation} the format {format} is not implemented yet; the presentation-level mapping of E21 (spec 21, S21.04 onward) has not landed."));
    }
}

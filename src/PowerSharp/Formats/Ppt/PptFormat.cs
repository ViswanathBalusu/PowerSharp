// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Formats.Ppt.Writer;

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
/// The class owns the entry points of the binary formats and routes them to <see cref="PptPresentationLoader"/> and <see cref="PptPresentationSaver"/>. A presentation
/// with a password is written encrypted, and one with queued signatures signed.
/// </para>
/// </remarks>
internal sealed class PptFormat : IPresentationReader, ISigningPresentationWriter, IEncryptingPresentationWriter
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
        PptPresentationSaver.Save(presentation, stream, format, options);
    }

    /// <inheritdoc/>
    public ValueTask WriteAsync(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        RequireMember(format);
        cancellationToken.ThrowIfCancellationRequested();
        return new ValueTask(Task.Run(() => PptPresentationSaver.Save(presentation, stream, format, options, cancellationToken), cancellationToken));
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
}

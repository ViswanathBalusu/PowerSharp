// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Formats.Odf;

/// <summary>The OpenDocument presentation formats in the format table: <c>.odp</c>, <c>.otp</c> and <c>.fodp</c> (spec 23 IR-ODP-002).</summary>
internal sealed class OdfFormat : IPresentationReader, ISigningPresentationWriter, IEncryptingPresentationWriter
{
    private static readonly DocumentFormat[] s_formats = [DocumentFormat.Odp, DocumentFormat.Otp, DocumentFormat.Fodp];

    private OdfFormat()
    {
    }

    /// <summary>Gets the instance. It has no state.</summary>
    internal static OdfFormat Instance { get; } = new();

    /// <inheritdoc cref="IPresentationReader.Formats"/>
    public IReadOnlyList<DocumentFormat> Formats => s_formats;

    /// <inheritdoc/>
    public Presentation Read(Stream stream, DocumentFormat format, LoadOptions options)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        RequireMember(format);
        return OdpPresentationLoader.Load(stream, format, options);
    }

    /// <inheritdoc/>
    public ValueTask<Presentation> ReadAsync(Stream stream, DocumentFormat format, LoadOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        RequireMember(format);
        cancellationToken.ThrowIfCancellationRequested();
        return new ValueTask<Presentation>(Task.Run(() => OdpPresentationLoader.Load(stream, format, options, cancellationToken: cancellationToken), cancellationToken));
    }

    /// <inheritdoc/>
    public void Write(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        RequireMember(format);
        OdpPresentationSaver.Save(presentation, stream, format, options);
    }

    /// <inheritdoc/>
    public ValueTask WriteAsync(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        RequireMember(format);
        cancellationToken.ThrowIfCancellationRequested();
        return new ValueTask(Task.Run(() => OdpPresentationSaver.Save(presentation, stream, format, options, cancellationToken), cancellationToken));
    }

    private static void RequireMember(DocumentFormat format)
    {
        if (format is not (DocumentFormat.Odp or DocumentFormat.Otp or DocumentFormat.Fodp))
        {
            throw new ArgumentException(FormattableString.Invariant($"The format {format} is not an OpenDocument presentation format; the formats are Odp, Otp and Fodp."), nameof(format));
        }
    }
}

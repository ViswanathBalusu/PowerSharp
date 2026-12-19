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
/// <b>Reading.</b> <see cref="PptxPresentationLoader"/> builds the presentation and leaves the package open in it (D-155). <c>ReadAsync</c> runs the same load on the thread
/// pool, so it does not hold the thread of the caller: parsing is work of the processor, and the model is built by one thread. A stream that cannot seek, such as the body of
/// a web request, is read with its asynchronous reads, because some of them refuse the others; it is copied before it is parsed (PS0551).
/// </para>
/// <para>
/// <b>Writing.</b> The package-level stage exists and is tested on its own: <see cref="PptxWriter"/> writes the archive of a <see cref="PartPlan"/>. The presentation-level
/// writer is T21.22.02; until it lands, the entry points throw <see cref="FeatureNotSupportedException"/> naming the format.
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
        return PptxPresentationLoader.Load(stream, format, options);
    }

    /// <inheritdoc/>
    public ValueTask<Presentation> ReadAsync(Stream stream, DocumentFormat format, LoadOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        RequireMember(format);
        cancellationToken.ThrowIfCancellationRequested();
        Stream source = stream.CanSeek ? stream : new AsyncReadStream(stream, cancellationToken);
        return new ValueTask<Presentation>(Task.Run(() => PptxPresentationLoader.Load(source, format, options, cancellationToken: cancellationToken), cancellationToken));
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
            FormattableString.Invariant($"{operation} the format {format} is not implemented yet; the presentation-level writer of E21 (spec 21, T21.22.02) has not landed."));
    }

    // A forward-only stream whose reads are the asynchronous reads of another stream, waited for. It is used on a thread of the pool only, where waiting cannot block the
    // continuation that it waits for.
    private sealed class AsyncReadStream : Stream
    {
        private readonly Stream _inner;
        private readonly CancellationToken _cancellation;

        public AsyncReadStream(Stream inner, CancellationToken cancellation)
        {
            _inner = inner;
            _cancellation = cancellation;
        }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return _inner.ReadAsync(buffer.AsMemory(offset, count), _cancellation).AsTask().GetAwaiter().GetResult();
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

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
/// <b>Writing.</b> <see cref="PptxPresentationSaver"/> plans the parts and writes them. <c>WriteAsync</c> runs the same save on the thread pool; a stream that cannot seek, such as the
/// body of a web response, gets asynchronous writes only. What a failed or cancelled save wrote to a stream is incomplete; a save to a path replaces the target only when it succeeds.
/// A presentation with a password is written as an encrypted package (FR-PPTX-008); the flat form has no encrypted form and is refused.
/// </para>
/// </remarks>
internal sealed class PptxFormat : IPresentationReader, ISigningPresentationWriter, IEncryptingPresentationWriter
{
    private const int WriteBufferSize = 81920;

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
        Stream source = stream.CanSeek ? stream : new AsyncStream(stream, cancellationToken);
        return new ValueTask<Presentation>(Task.Run(() => PptxPresentationLoader.Load(source, format, options, cancellationToken: cancellationToken), cancellationToken));
    }

    /// <inheritdoc/>
    public void Write(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        RequireMember(format);
        PptxPresentationSaver.Save(presentation, stream, format, options);
    }

    /// <inheritdoc/>
    public ValueTask WriteAsync(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        RequireMember(format);
        cancellationToken.ThrowIfCancellationRequested();
        return new ValueTask(Task.Run(() => Write(presentation, stream, format, options, cancellationToken), cancellationToken));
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

    private static void Write(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options, CancellationToken cancellationToken)
    {
        if (stream.CanSeek)
        {
            PptxPresentationSaver.Save(presentation, stream, format, options, cancellationToken);
            return;
        }

        // The writer makes many small writes; the target gets them in larger pieces. Nothing is disposed, because that would flush a failed save and hide its exception.
        var output = new BufferedStream(new AsyncStream(stream, cancellationToken), WriteBufferSize);
        PptxPresentationSaver.Save(presentation, output, format, options, cancellationToken);
        output.Flush();
    }

    // A forward-only stream whose reads and writes are the asynchronous ones of another stream, waited for. It is used on a thread of the pool only, where waiting cannot block the
    // continuation that it waits for. Disposing it leaves the other stream open.
    private sealed class AsyncStream : Stream
    {
        private readonly Stream _inner;
        private readonly CancellationToken _cancellation;

        public AsyncStream(Stream inner, CancellationToken cancellation)
        {
            _inner = inner;
            _cancellation = cancellation;
        }

        public override bool CanRead => _inner.CanRead;

        public override bool CanSeek => false;

        public override bool CanWrite => _inner.CanWrite;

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
            _inner.FlushAsync(_cancellation).GetAwaiter().GetResult();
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
            _inner.WriteAsync(buffer.AsMemory(offset, count), _cancellation).AsTask().GetAwaiter().GetResult();
        }
    }
}

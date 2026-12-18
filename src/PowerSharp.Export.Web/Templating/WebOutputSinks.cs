// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web.Templating;

/// <summary>
/// The sinks of the library (spec 30 section 3.6, FR-WEB-210). A sink that writes to an <see cref="IExportOutput"/> covers the three destinations of the
/// library: a <see cref="DirectoryExportOutput"/> writes files below a folder, a <see cref="ZipExportOutput"/> writes one ZIP archive, and a
/// <see cref="MemoryExportOutput"/> keeps the files in memory. A caller with another destination implements <see cref="IWebOutputSink"/>.
/// </summary>
public static class WebOutputSinks
{
    /// <summary>
    /// Makes a sink that writes each file through an export output: the sink creates the file at <see cref="WebOutputFile.Path"/> with the media type of
    /// the file as its content type, takes the bytes from <see cref="WebOutputFile.WriteAsync"/> and ends the file. The output creates the file only when
    /// the first bytes arrive, so a template that fails to render leaves no file behind; a file without content is created empty.
    /// </summary>
    /// <param name="output">The export output. It is not disposed, and it is used for one export at a time.</param>
    /// <returns>The sink, which can be used for any number of saves as long as the output accepts the paths.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// The sink adds no checks of its own to those of the output: a path that the output already holds fails with <see cref="IOException"/>
    /// (<see cref="IExportOutput.CreateFile"/>), as it does for every exporter.
    /// </remarks>
    public static IWebOutputSink To(IExportOutput output)
    {
        ArgumentNullException.ThrowIfNull(output);
        return new ExportOutputSink(output);
    }
}

/// <summary>The sink of <see cref="WebOutputSinks.To"/>.</summary>
internal sealed class ExportOutputSink : IWebOutputSink
{
    private readonly IExportOutput _output;

    public ExportOutputSink(IExportOutput output)
    {
        _output = output;
    }

    public async ValueTask SaveAsync(WebOutputFile file, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(file);
        ct.ThrowIfCancellationRequested();
        var destination = new DeferredFileStream(_output, file.Path, file.MediaType);
        await using (destination.ConfigureAwait(false))
        {
            await file.WriteAsync(destination, ct).ConfigureAwait(false);
            destination.EnsureCreated();
        }
    }
}

/// <summary>
/// A write-only stream that asks the export output for its file when the first byte is written, so that a producer that fails before it writes
/// anything leaves nothing in the output.
/// </summary>
internal sealed class DeferredFileStream : Stream
{
    private readonly IExportOutput _output;

    private readonly string _path;

    private readonly string _mediaType;

    private Stream? _inner;

    public DeferredFileStream(IExportOutput output, string path, string mediaType)
    {
        _output = output;
        _path = path;
        _mediaType = mediaType;
    }

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <summary>Creates the file if no byte has created it yet, so that a file without content exists.</summary>
    public void EnsureCreated()
    {
        _ = Inner();
    }

    public override void Flush()
    {
        _inner?.Flush();
    }

    public override Task FlushAsync(CancellationToken cancellationToken)
    {
        return _inner is null ? Task.CompletedTask : _inner.FlushAsync(cancellationToken);
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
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
        ValidateBufferArguments(buffer, offset, count);
        Write(new ReadOnlySpan<byte>(buffer, offset, count));
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (!buffer.IsEmpty)
        {
            Inner().Write(buffer);
        }
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        return buffer.IsEmpty ? ValueTask.CompletedTask : Inner().WriteAsync(buffer, cancellationToken);
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        ValidateBufferArguments(buffer, offset, count);
        return WriteAsync(new ReadOnlyMemory<byte>(buffer, offset, count), cancellationToken).AsTask();
    }

    public override async ValueTask DisposeAsync()
    {
        Stream? inner = _inner;
        _inner = null;
        if (inner is not null)
        {
            await inner.DisposeAsync().ConfigureAwait(false);
        }

        await base.DisposeAsync().ConfigureAwait(false);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner?.Dispose();
            _inner = null;
        }

        base.Dispose(disposing);
    }

    private Stream Inner()
    {
        return _inner ??= _output.CreateFile(_path, _mediaType);
    }
}

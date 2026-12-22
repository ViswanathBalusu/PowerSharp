// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Imaging.Codecs.Tiff;

namespace PowerSharp.Imaging;

/// <summary>What a page of a <see cref="TiffWriter"/> says about itself besides its pixels.</summary>
/// <param name="PageName">The name of the page (tag PageName), or <see langword="null"/>.</param>
public sealed record TiffPageInfo(string? PageName = null);

/// <summary>
/// Writes a multi-page TIFF file page by page (spec 14 section 3.5, FR-IMG-196, FR-IMG-342): one IFD per page with NewSubfileType
/// (2 in a file of several pages, 0 in a file of one), PageNumber and its own resolution.
/// </summary>
/// <remarks>
/// Each page is written when it is added and <see cref="Complete"/> writes the page totals. For a stream that cannot seek, the file is
/// built in memory and written by <see cref="Complete"/>. The stream is not closed.
/// </remarks>
public sealed class TiffWriter : IDisposable
{
    private readonly Stream _output;
    private readonly Stream _file;
    private readonly bool _bigEndian;
    private readonly long _start;
    private readonly List<(long PageNumber, long Next)> _fields = [];
    private long _length;
    private long _firstSubfileType;
    private bool _completed;
    private bool _disposed;

    /// <summary>Initializes a writer.</summary>
    /// <param name="output">The stream; the file starts at its position.</param>
    /// <param name="bigEndian">Whether the file is written in big-endian byte order.</param>
    /// <exception cref="ArgumentNullException">The stream is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The stream cannot be written.</exception>
    public TiffWriter(Stream output, bool bigEndian = false)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream cannot be written.", nameof(output));
        }

        _output = output;
        _file = output.CanSeek ? output : new MemoryStream();
        _start = output.CanSeek ? output.Position : 0;
        _bigEndian = bigEndian;
    }

    /// <summary>Adds a page.</summary>
    /// <param name="page">The pixels of the page.</param>
    /// <param name="options">How the page is compressed.</param>
    /// <param name="info">What else the page says, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The token; a cancellation during compression writes nothing of the page.</param>
    /// <exception cref="ArgumentException">A CCITT compression is asked for an image that is not 1-bit.</exception>
    /// <exception cref="InvalidOperationException">The writer was completed, has 65,535 pages, or the file would exceed 4 GiB.</exception>
    public void AddPage(RasterImage page, TiffEncoderOptions options, TiffPageInfo? info = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(options);
        RequireOpen();
        ObjectDisposedException.ThrowIf(page.IsDisposed, page);
        if (_fields.Count >= ushort.MaxValue)
        {
            throw new InvalidOperationException("A TIFF writer takes at most 65,535 pages.");
        }

        var built = TiffPage.Create(page, options, info?.PageName, _fields.Count, _bigEndian, cancellationToken);
        long position = _fields.Count == 0 ? 8 : _length;
        if (position + built.Length() > uint.MaxValue)
        {
            throw new InvalidOperationException("A classic TIFF file cannot be larger than 4 GiB.");
        }

        if (_fields.Count == 0)
        {
            TiffEncoder.WriteHeader(_file, _bigEndian);
        }
        else
        {
            Patch32(_fields[^1].Next, (uint)position);
        }

        built.Write(_file, position, 0);
        if (_fields.Count == 0)
        {
            _firstSubfileType = position + built.SubfileTypeOffset;
        }

        _fields.Add((position + built.PageNumberOffset, position + built.NextFieldOffset));
        _length = position + built.Length();
    }

    /// <summary>Writes the page totals and finishes the file. No page can be added afterwards.</summary>
    /// <exception cref="InvalidOperationException">The writer was completed, or no page was added.</exception>
    public void Complete()
    {
        RequireOpen();
        if (_fields.Count == 0)
        {
            throw new InvalidOperationException("A TIFF file needs at least one page.");
        }

        Span<byte> total = stackalloc byte[2];
        if (_bigEndian)
        {
            BinaryPrimitives.WriteUInt16BigEndian(total, (ushort)_fields.Count);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(total, (ushort)_fields.Count);
        }

        foreach ((long pageNumber, _) in _fields)
        {
            _file.Position = _start + pageNumber + 2;
            _file.Write(total);
        }

        if (_fields.Count == 1)
        {
            Patch32(_firstSubfileType, 0);
        }

        if (!ReferenceEquals(_file, _output))
        {
            _file.Position = 0;
            _file.CopyTo(_output);
        }

        _output.Flush();
        _completed = true;
    }

    /// <summary>Ends the use of the writer. It writes nothing.</summary>
    public void Dispose()
    {
        if (!ReferenceEquals(_file, _output))
        {
            _file.Dispose();
        }

        _disposed = true;
    }

    private void Patch32(long offset, uint value)
    {
        Span<byte> bytes = stackalloc byte[4];
        if (_bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        }

        _file.Position = _start + offset;
        _file.Write(bytes);
        _file.Position = _start + _length;
    }

    private void RequireOpen()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_completed)
        {
            throw new InvalidOperationException("The writer was completed.");
        }
    }
}

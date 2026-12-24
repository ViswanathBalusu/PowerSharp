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
/// built in memory and written by <see cref="Complete"/>. The stream is not closed. A file that would grow past 4 GiB becomes a BigTIFF
/// file: the header and the directories are written again, and the pixels stay where they are (FR-IMG-343).
/// </remarks>
public sealed class TiffWriter : IDisposable
{
    private readonly Stream _output;
    private readonly Stream _file;
    private readonly bool _bigEndian;
    private readonly long _start;
    private readonly long _classicLimit;
    private readonly List<(long PageNumber, long Next)> _fields = [];

    // The directories that the pages get if the file has to become a BigTIFF file.
    private readonly List<BigTiffDirectory> _directories = [];
    private bool _big;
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
        : this(output, bigEndian, uint.MaxValue)
    {
    }

    /// <summary>Initializes a writer that changes to BigTIFF when a classic file would be larger than a limit.</summary>
    internal TiffWriter(Stream output, bool bigEndian, long classicLimit)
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
        _classicLimit = classicLimit;
    }

    /// <summary>Adds a page.</summary>
    /// <param name="page">The pixels of the page.</param>
    /// <param name="options">How the page is compressed.</param>
    /// <param name="info">What else the page says, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The token; a cancellation during compression writes nothing of the page.</param>
    /// <exception cref="ArgumentException">A CCITT compression is asked for an image that is not 1-bit.</exception>
    /// <exception cref="InvalidOperationException">The writer was completed or has 65,535 pages.</exception>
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
        if (!_big && position + built.Length() > _classicLimit)
        {
            ChangeToBig();
        }

        if (_big)
        {
            AddBigPage(built);
            return;
        }

        if (_fields.Count == 0)
        {
            TiffEncoder.WriteHeader(_file, _bigEndian);
        }
        else
        {
            Patch(_fields[^1].Next, position, 4);
        }

        built.Write(_file, position, 0);
        if (_fields.Count == 0)
        {
            _firstSubfileType = position + built.SubfileTypeOffset;
        }

        _directories.Add(built.CreateDirectory(position));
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
            Patch(_firstSubfileType, 0, 4);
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

    // Writes the header over the start of the file, where the first directory of the classic file was, and the directories of the pages so
    // far after the end.
    private void ChangeToBig()
    {
        _big = true;
        int pages = _directories.Count;
        long at = pages == 0 ? BigTiffDirectory.HeaderBytes : Align();
        _file.Position = _start;
        BigTiffDirectory.WriteHeader(_file, _bigEndian, pages == 0 ? 0 : at);
        _length = pages == 0 ? at : _length;
        for (int i = 0; i < pages; i++)
        {
            AddDirectory(i, _directories[i], at, i == pages - 1 ? 0 : at + _directories[i].Length);
            at = _length;
        }

        _directories.Clear();
    }

    private void AddBigPage(TiffPage page)
    {
        long position = Align();
        _file.Position = _start + position;
        BigTiffDirectory directory = page.WriteBig(_file, position, out _length);
        position = Align();
        Patch(_fields.Count == 0 ? BigTiffDirectory.HeaderBytes - 8 : _fields[^1].Next, position, 8);
        AddDirectory(_fields.Count, directory, position, 0);
    }

    private void AddDirectory(int page, BigTiffDirectory directory, long position, long next)
    {
        _file.Position = _start + position;
        directory.Write(_file, next);
        _length = position + directory.Length;
        (long PageNumber, long Next) fields = (position + directory.ValueOffset(TiffTags.PageNumber), position + directory.NextFieldOffset);
        if (page < _fields.Count)
        {
            _fields[page] = fields;
        }
        else
        {
            _fields.Add(fields);
        }

        if (page == 0)
        {
            _firstSubfileType = position + directory.ValueOffset(TiffTags.NewSubfileType);
        }
    }

    // Fills the file with zeros up to a multiple of eight bytes and gives its length.
    private long Align()
    {
        int missing = (int)(-_length & 7);
        _file.Position = _start + _length;
        ReadOnlySpan<byte> zeros = [0, 0, 0, 0, 0, 0, 0, 0];
        _file.Write(zeros[..missing]);
        _length += missing;
        return _length;
    }

    private void Patch(long offset, long value, int bytes)
    {
        Span<byte> field = stackalloc byte[bytes];
        BigTiffDirectory.Put(field, value, bytes, _bigEndian);
        _file.Position = _start + offset;
        _file.Write(field);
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

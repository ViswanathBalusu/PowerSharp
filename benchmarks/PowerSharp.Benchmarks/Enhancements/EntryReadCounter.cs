// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;

namespace PowerSharp.Benchmarks.Enhancements;

/// <summary>
/// A package in memory that counts what is read of the data of some of its entries, as they are in the file: with compression, for a compressed entry. NFR-ENH-003 allows no byte
/// of a media file and NFR-ENH-008 no more than 64 KiB of each embedded object.
/// </summary>
internal sealed class EntryReadCounter : Stream
{
    private const uint LocalHeader = 0x04034B50;
    private const uint CentralHeader = 0x02014B50;

    private readonly byte[] _package;
    private readonly (long Start, long End)[] _entries;
    private readonly long[] _read;
    private int _position;

    /// <summary>Initializes the counter.</summary>
    /// <param name="package">The ZIP file.</param>
    /// <param name="isCounted">Selects the entries by their names.</param>
    public EntryReadCounter(byte[] package, Predicate<string> isCounted)
    {
        _package = package;
        _entries = [.. FindEntries(package, isCounted)];
        _read = new long[_entries.Length];
    }

    /// <summary>Gets the number of counted entries.</summary>
    public int Entries => _entries.Length;

    /// <summary>Gets the bytes that were read of the counted entries since the last <see cref="Restart"/>. A byte that is read twice counts twice.</summary>
    public long Total => _read.Sum();

    /// <summary>Gets the most bytes that were read of one entry.</summary>
    public long Largest => _read.Length == 0 ? 0 : _read.Max();

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => _package.Length;

    public override long Position
    {
        get => _position;
        set => _position = checked((int)value);
    }

    /// <summary>Forgets what was read, for example by loading the file.</summary>
    public void Restart()
    {
        Array.Clear(_read);
    }

    public override int Read(Span<byte> buffer)
    {
        int count = Math.Min(buffer.Length, Math.Max(0, _package.Length - _position));
        _package.AsSpan(_position, count).CopyTo(buffer);
        for (int i = 0; i < _entries.Length; i++)
        {
            long overlap = Math.Min(_entries[i].End, _position + count) - Math.Max(_entries[i].Start, _position);
            if (overlap > 0)
            {
                _ = Interlocked.Add(ref _read[i], overlap);
            }
        }

        _position += count;
        return count;
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        return Read(buffer.AsSpan(offset, count));
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        return Position = offset + (origin switch { SeekOrigin.Begin => 0, SeekOrigin.Current => _position, _ => _package.Length });
    }

    public override void Flush()
    {
    }

    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }

    // The central directory says where the local header of an entry is, and that how long its own name and extra field are.
    private static IEnumerable<(long Start, long End)> FindEntries(byte[] package, Predicate<string> isCounted)
    {
        string[] names;
        long[] lengths;
        using (var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read))
        {
            names = [.. archive.Entries.Select(static entry => entry.FullName)];
            lengths = [.. archive.Entries.Select(static entry => entry.CompressedLength)];
        }

        // The end record is the last thing of a file without a comment; the directory starts where it says.
        int at = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(package.AsSpan(package.Length - 6)));
        for (int i = 0; i < names.Length; i++)
        {
            ReadOnlySpan<byte> header = package.AsSpan(at);
            int local = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(header[42..]));
            if (BinaryPrimitives.ReadUInt32LittleEndian(header) != CentralHeader || BinaryPrimitives.ReadUInt32LittleEndian(package.AsSpan(local)) != LocalHeader)
            {
                throw new InvalidDataException("The directory of the package is not where it was looked for.");
            }

            int start = local + 30 + BinaryPrimitives.ReadUInt16LittleEndian(package.AsSpan(local + 26)) + BinaryPrimitives.ReadUInt16LittleEndian(package.AsSpan(local + 28));
            at += 46 + BinaryPrimitives.ReadUInt16LittleEndian(header[28..]) + BinaryPrimitives.ReadUInt16LittleEndian(header[30..]) + BinaryPrimitives.ReadUInt16LittleEndian(header[32..]);
            if (isCounted(names[i]))
            {
                yield return (start, start + lengths[i]);
            }
        }
    }
}

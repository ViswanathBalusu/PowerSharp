// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Diagnostics;

namespace PowerSharp.Text.Fonts.OpenType;

/// <summary>
/// The bytes of one font file, read by range (chapter 12 section 4.1, FR-LYT-003). Opening a face reads only the table directory;
/// every table is read on its first use and then kept, so that the faces of a collection share the data of the tables they share,
/// and a font in a blob store is never copied into memory as a whole.
/// </summary>
/// <remarks>
/// <para>
/// A source is built over memory or over a blob (<see cref="IBlobSource"/>). A blob that is resident in memory is used in place
/// and nothing is copied. A blob that is not resident (a range of the source package or a temporary file) is read through
/// independent streams, one range at a time. Reads of tables are cached by range; all members are safe to call from several threads
/// at once.
/// </para>
/// <para>
/// The size of the file is checked against <see cref="MaxFileSize"/> when the source is created (FR-LYT-430, FR-LYT-043). The
/// limits of chapter 12 section 8.2 are not in the catalog of <c>ResourceLimits</c> (they use dotted names); <see cref="TextLimits"/>
/// holds them.
/// </para>
/// </remarks>
internal sealed class TableSource
{
    /// <summary>The largest font file that is read, in bytes: <c>Font.MaxFileSize</c>, 512 MiB (chapter 12 section 8.2).</summary>
    public const long MaxFileSize = TextLimits.MaxFileSize;

    private readonly ReadOnlyMemory<byte> _memory;
    private readonly IBlobSource? _blob;
    private readonly ConcurrentDictionary<ulong, Lazy<byte[]>>? _tables;

    private TableSource(ReadOnlyMemory<byte> memory, IBlobSource? blob, long length, string? name)
    {
        _memory = memory;
        _blob = blob;
        _tables = blob is null ? null : new ConcurrentDictionary<ulong, Lazy<byte[]>>();
        Length = length;
        Name = name;
    }

    /// <summary>Gets the length of the font file in bytes.</summary>
    public long Length { get; }

    /// <summary>Gets the name that diagnostics give for the file (a file name or part name), or <see langword="null"/>.</summary>
    public string? Name { get; }

    /// <summary>Gets a value indicating whether the whole file is in memory, so that no read copies or caches anything.</summary>
    public bool IsResident => _blob is null;

    /// <summary>Creates a source over memory. The memory is used in place and must not change.</summary>
    /// <param name="data">The font file.</param>
    /// <param name="reporter">The reporter that receives PS1201 when the file is larger than <see cref="MaxFileSize"/>.</param>
    /// <param name="name">The name for diagnostics, or <see langword="null"/>.</param>
    /// <returns>The source.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">The data is larger than <see cref="MaxFileSize"/> (PS1201, reported first).</exception>
    public static TableSource FromMemory(ReadOnlyMemory<byte> data, DiagnosticsReporter reporter, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        FontFaults.RequireFileSize(reporter, name, data.Length);
        return new TableSource(data, null, data.Length, name);
    }

    /// <summary>Creates a source over a blob. A resident blob is used in place; any other is read by range, on demand.</summary>
    /// <param name="blob">The font file.</param>
    /// <param name="reporter">The reporter that receives PS1201 when the file is larger than <see cref="MaxFileSize"/>.</param>
    /// <param name="name">The name for diagnostics, or <see langword="null"/>.</param>
    /// <returns>The source.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="blob"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">The blob is larger than <see cref="MaxFileSize"/> (PS1201, reported first).</exception>
    public static TableSource FromBlob(IBlobSource blob, DiagnosticsReporter reporter, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(blob);
        ArgumentNullException.ThrowIfNull(reporter);
        long length = blob.Length;
        FontFaults.RequireFileSize(reporter, name, length);
        if (blob.TryGetMemory(out ReadOnlyMemory<byte> memory))
        {
            return new TableSource(memory, null, memory.Length, name);
        }

        return new TableSource(default, blob, length, name);
    }

    /// <summary>Reads a range of the file. Small structures (headers, directories) are read this way and are not cached.</summary>
    /// <param name="offset">The offset from the start of the file.</param>
    /// <param name="length">The number of bytes.</param>
    /// <param name="data">The bytes, valid while the source lives; empty when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the range lies inside the file; <see langword="false"/> otherwise (no read happens).</returns>
    public bool TryRead(long offset, long length, out ReadOnlyMemory<byte> data)
    {
        if (!FontDataReader.IsRangeValid(Length, offset, length))
        {
            data = default;
            return false;
        }

        if (_blob is null)
        {
            data = _memory.Slice((int)offset, (int)length);
            return true;
        }

        data = Load(offset, (int)length);
        return true;
    }

    /// <summary>
    /// Gets the data of a table: sliced from memory when the file is resident, otherwise read on first use and kept, so that every
    /// face that lists the same range gets the same array.
    /// </summary>
    /// <param name="record">The table record.</param>
    /// <param name="data">The table data, empty for a table of length 0 or when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the range of the record lies inside the file.</returns>
    public bool TryGetTable(SfntTableRecord record, out ReadOnlyMemory<byte> data)
    {
        if (!FontDataReader.IsRangeValid(Length, record.Offset, record.Length))
        {
            data = default;
            return false;
        }

        if (record.Length == 0)
        {
            data = default;
            return true;
        }

        if (_blob is null)
        {
            data = _memory.Slice((int)record.Offset, (int)record.Length);
            return true;
        }

        ulong key = ((ulong)record.Offset << 32) | record.Length;
        Lazy<byte[]> lazy = _tables!.GetOrAdd(
            key,
            static (_, state) => new Lazy<byte[]>(() => state.Source.Load(state.Offset, (int)state.Length), LazyThreadSafetyMode.PublicationOnly),
            (Source: this, record.Offset, record.Length));
        data = lazy.Value;
        return true;
    }

    /// <summary>
    /// Computes the SHA-256 hash of the whole file (the content hash of <see cref="FontFaceId"/>). A resident file is hashed in place; a
    /// blob is streamed, so that the file is never copied into memory as a whole (FR-LYT-003).
    /// </summary>
    /// <returns>The 32 bytes of the hash.</returns>
    public byte[] ComputeSha256()
    {
        if (_blob is null)
        {
            return SHA256.HashData(_memory.Span);
        }

        if (_blob is FontFileBlob file)
        {
            return file.ComputeSha256();
        }

        using Stream stream = _blob.OpenRead();
        return SHA256.HashData(stream);
    }

    private byte[] Load(long offset, int length)
    {
        if (length == 0)
        {
            return [];
        }

        byte[] buffer = GC.AllocateUninitializedArray<byte>(length);
        if (_blob is FontFileBlob file)
        {
            file.Read(offset, buffer);
            return buffer;
        }

        using Stream stream = _blob!.OpenRead();
        stream.Seek(offset, SeekOrigin.Begin);
        stream.ReadExactly(buffer);
        return buffer;
    }
}

/// <summary>The diagnostics of font parsing (chapter 12 section 8.1): PS1201 with an exception, PS1202 without.</summary>
internal static class FontFaults
{
    /// <summary>Reports PS1201 and throws <see cref="CorruptDocumentException"/> (FR-DIA-112): the file or face cannot be used.</summary>
    /// <param name="reporter">The reporter.</param>
    /// <param name="partName">The name of the file, or <see langword="null"/>.</param>
    /// <param name="offset">The offset in the file where the problem is, or <see langword="null"/>.</param>
    /// <param name="reason">What is wrong, in one sentence without document text.</param>
    [DoesNotReturn]
    public static void ThrowUnusable(DiagnosticsReporter reporter, string? partName, long? offset, string reason)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.FontFileOrFaceUnusable;
        var location = new DiagnosticLocation(PartName: partName, ByteOffset: offset);
        reporter.ReportAndThrow(descriptor, new CorruptDocumentException(descriptor.Code, reason, location), location, [new("reason", reason)]);
    }

    /// <summary>Reports PS1201 and throws <see cref="UnsupportedFormatException"/> (FR-DIA-112): the format is not an sfnt font.</summary>
    /// <param name="reporter">The reporter.</param>
    /// <param name="partName">The name of the file, or <see langword="null"/>.</param>
    /// <param name="offset">The offset in the file where the problem is, or <see langword="null"/>.</param>
    /// <param name="reason">What is not supported, in one sentence without document text.</param>
    [DoesNotReturn]
    public static void ThrowUnsupported(DiagnosticsReporter reporter, string? partName, long? offset, string reason)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.FontFileOrFaceUnusable;
        var location = new DiagnosticLocation(PartName: partName, ByteOffset: offset);
        reporter.ReportAndThrow(descriptor, new UnsupportedFormatException(descriptor.Code, reason, location), location, [new("reason", reason)]);
    }

    /// <summary>Reports PS1202: a table or structure has a fault that was repaired, or it is ignored.</summary>
    /// <param name="reporter">The reporter.</param>
    /// <param name="partName">The name of the file, or <see langword="null"/>.</param>
    /// <param name="offset">The offset in the file of the faulty structure, or <see langword="null"/>.</param>
    /// <param name="structure">The faulty structure, such as <c>face 0/DSIG</c>; only characters from fonts that <see cref="SfntTag.ToText"/> made printable.</param>
    /// <param name="fault">The fault and what was done, in one sentence.</param>
    public static void ReportFault(DiagnosticsReporter reporter, string? partName, long? offset, string structure, string fault)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.FontTableFaultRepairedOrBroken;
        if (!reporter.IsEnabled(descriptor))
        {
            return;
        }

        var location = new DiagnosticLocation(PartName: partName, ByteOffset: offset, RecordPath: structure);
        reporter.Report(descriptor, location, [new("table", structure), new("fault", fault)], deduplicationKey: string.Create(CultureInfo.InvariantCulture, $"{structure}@{offset}: {fault}"));
    }

    /// <summary>Checks the size of a font file against <see cref="TableSource.MaxFileSize"/> and reports PS1201 when it is larger.</summary>
    /// <param name="reporter">The reporter.</param>
    /// <param name="partName">The name of the file, or <see langword="null"/>.</param>
    /// <param name="length">The length of the file.</param>
    public static void RequireFileSize(DiagnosticsReporter reporter, string? partName, long length)
    {
        if (length > TableSource.MaxFileSize)
        {
            ThrowUnusable(reporter, partName, null, "The font file is larger than Font.MaxFileSize (512 MiB).");
        }
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Text;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Vba.Compression;

namespace PowerSharp.Vba.Dir;

/// <summary>
/// Reads the records of the decompressed <c>dir</c> stream of a VBA project, and from them the project information
/// (FR-VBA-020 to FR-VBA-026, SR-VBA-002; [MS-OVBA] 2.3.4.2).
/// </summary>
/// <remarks>
/// <para>
/// The stream is a sequence of records, each a 16-bit id, a 32-bit size and that many bytes of data. The reader is a cursor over
/// that sequence: <see cref="ReadProjectInformation"/> consumes the PROJECTINFORMATION records at the start and stops in front of the
/// first record of a later section (the references, the modules or the terminator), where <see cref="Position"/> then stands for the
/// reference and module readers of T33.01.03 and T33.01.04, which continue with <see cref="TryPeekId"/> and <see cref="ReadRecord"/>.
/// </para>
/// <para>
/// A record whose id the project information does not know is skipped by its size and kept in
/// <see cref="DirProjectInformation.UnknownRecords"/>, so the project can be written back unchanged (FR-VBA-025). A record whose size
/// runs past the end of the stream, and a header cut short by it, fail with <c>CorruptDocumentException</c> and PS3303; so does a
/// stream with more than <see cref="VbaLimits.MaxDirRecords"/> records. Sizes are checked against the bytes that remain before anything is sliced
/// or allocated (FR-VBA-181).
/// </para>
/// <para>
/// MBCS strings are decoded with the code page of <c>PROJECTCODEPAGE</c> through <see cref="CodePagesEncodingProvider"/>, without
/// registering the provider. A code page that is absent or that no encoding is available for is replaced by Windows-1252 and PS3302
/// is reported once (FR-VBA-021). The specification names the system ANSI page for this case; that page depends on the machine and
/// would make the decoded text, and so the output, depend on where the code runs, so the fixed page of the default project
/// (FR-VBA-087) is used instead.
/// </para>
/// <para>
/// The reader owns nothing but the pooled buffer that <see cref="Open"/> decompressed into; <see cref="Dispose"/> returns it, after
/// which the <see cref="DirRecord.Data"/> views of records that were not copied are invalid.
/// </para>
/// </remarks>
internal sealed class DirStreamReader : IDisposable
{
    /// <summary>The part name that diagnostics of the <c>dir</c> stream carry.</summary>
    internal const string DefaultPartName = "VBA/dir";

    /// <summary>The code page used when the declared one is absent or unavailable.</summary>
    internal const int FallbackCodePage = 1252;

    private const int FixedFourBytes = 4;
    private const int FixedTwoBytes = 2;
    private const int VersionTailLength = 2;

    private readonly ReadOnlyMemory<byte> _data;
    private readonly OperationScope _scope;
    private readonly string _partName;
    private IDisposable? _owner;
    private int _position;
    private int _recordCount;
    private ushort _lastId;
    private Encoding? _encoding;
    private bool _read;

    /// <summary>Initializes a reader over decompressed <c>dir</c> bytes.</summary>
    /// <param name="data">The decompressed stream. It must stay valid as long as the reader and the records it returned are used.</param>
    /// <param name="scope">The operation scope for diagnostics and cancellation.</param>
    /// <param name="partName">The part name for diagnostics, <see cref="DefaultPartName"/> when <see langword="null"/>.</param>
    /// <param name="owner">An object that holds <paramref name="data"/> and is disposed with the reader, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    internal DirStreamReader(ReadOnlyMemory<byte> data, OperationScope scope, string? partName = null, IDisposable? owner = null)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _data = data;
        _scope = scope;
        _partName = partName ?? DefaultPartName;
        _owner = owner;
    }

    /// <summary>Gets the offset of the next record in the decompressed stream.</summary>
    internal int Position => _position;

    /// <summary>Gets the operation scope of the reader, for the section readers that continue it.</summary>
    internal OperationScope Scope => _scope;

    /// <summary>Gets the part name that the diagnostics of the reader carry.</summary>
    internal string PartName => _partName;

    /// <summary>Gets the number of bytes of the decompressed stream.</summary>
    internal int Length => _data.Length;

    /// <summary>Gets the decompressed stream, whatever was read of it. Valid until the reader is disposed.</summary>
    internal ReadOnlyMemory<byte> Data => _data;

    /// <summary>Gets a value indicating whether every byte of the stream was read.</summary>
    internal bool AtEnd => _position >= _data.Length;

    /// <summary>
    /// Gets the encoding of the MBCS strings: that of the project code page, or the fallback. Available once
    /// <see cref="ReadProjectInformation"/> has run.
    /// </summary>
    /// <exception cref="InvalidOperationException">The project information was not read yet.</exception>
    internal Encoding Encoding => _encoding ?? throw new InvalidOperationException("The project information must be read before the code page is known.");

    /// <summary>
    /// Opens the <c>dir</c> stream of a project: reads it, decompresses it ([MS-OVBA] 2.4.1) and returns a reader over the records.
    /// </summary>
    /// <param name="dirStream">The <c>VBA/dir</c> stream.</param>
    /// <param name="scope">The operation scope.</param>
    /// <returns>The reader; the caller disposes it.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">The stream cannot be read, or its compression is corrupt or exceeds a limit (PS3301).</exception>
    /// <exception cref="ResourceLimitExceededException">The stream is longer than <see cref="VbaLimits.MaxDecompressedStreamBytes"/> can compress to, or than <c>MaxCfbStreamBytes</c> (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static DirStreamReader Open(CfbStreamEntry dirStream, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(dirStream);
        ArgumentNullException.ThrowIfNull(scope);
        scope.Cancellation.ThrowIfCancellationRequested();

        // A stream that is longer than the largest content can be when it is stored would only be refused after it was read (FR-VBA-181).
        long length = dirStream.Length;
        long maxCompressed = VbaDecompressor.MaxCompressedBytes(VbaLimits.MaxDecompressedStreamBytes);
        if (length > maxCompressed)
        {
            scope.Diagnostics.ThrowLimitExceeded(new LimitId(VbaLimits.DecompressedStreamBytesName), maxCompressed, length, new DiagnosticLocation(PartName: DefaultPartName));
        }

        byte[] compressed = new byte[(int)length];
        using (Stream content = dirStream.OpenRead())
        {
            content.ReadExactly(compressed);
        }

        VbaDecompressedBuffer buffer;
        try
        {
            buffer = VbaDecompressor.Decompress(compressed);
        }
        catch (InvalidDataException exception)
        {
            DiagnosticDescriptor descriptor = DiagnosticDescriptors.VBACompressionStreamCorrupt;
            var location = new DiagnosticLocation(PartName: DefaultPartName);
            scope.Diagnostics.ReportAndThrow(
                descriptor,
                new CorruptDocumentException(descriptor.Code, exception.Message, location, exception),
                location);
            throw;
        }

        return new DirStreamReader(buffer.Memory, scope, DefaultPartName, buffer);
    }

    /// <summary>Returns the pooled buffer of <see cref="Open"/>; records that were not copied are invalid afterwards.</summary>
    public void Dispose()
    {
        IDisposable? owner = _owner;
        _owner = null;
        owner?.Dispose();
    }

    /// <summary>Reads the id of the next record without consuming it.</summary>
    /// <param name="id">The id, or 0 at the end of the stream.</param>
    /// <returns><see langword="true"/> when there is a next record; <see langword="false"/> at the end of the stream.</returns>
    /// <exception cref="CorruptDocumentException">One byte remains, which cannot hold an id (PS3303).</exception>
    internal bool TryPeekId(out ushort id)
    {
        int remaining = _data.Length - _position;
        if (remaining == 0)
        {
            id = 0;
            return false;
        }

        if (remaining < sizeof(ushort))
        {
            ThrowOverrun(_position, "a single byte remains where a record id is expected");
        }

        id = BinaryPrimitives.ReadUInt16LittleEndian(_data.Span.Slice(_position, sizeof(ushort)));
        return true;
    }

    /// <summary>Reads the next record: its id, its size and that many bytes of data.</summary>
    /// <returns>The record, a view into the stream.</returns>
    /// <exception cref="CorruptDocumentException">The header is cut short, the size runs past the end of the stream, or the stream has more than <see cref="VbaLimits.MaxDirRecords"/> records (PS3303).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal DirRecord ReadRecord()
    {
        CountRecord();
        int start = _position;
        int remaining = _data.Length - start;
        if (remaining < DirRecord.HeaderLength)
        {
            ThrowOverrun(start, "the record header is cut short by the end of the stream");
        }

        ReadOnlySpan<byte> span = _data.Span;
        ushort id = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(start, sizeof(ushort)));
        uint size = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(start + sizeof(ushort), sizeof(uint)));
        if (size > (uint)(remaining - DirRecord.HeaderLength))
        {
            ThrowOverrun(
                start,
                string.Create(CultureInfo.InvariantCulture, $"record 0x{id:X4} declares {size} bytes but only {remaining - DirRecord.HeaderLength} remain"));
        }

        var record = new DirRecord(id, start, _data.Slice(start + DirRecord.HeaderLength, (int)size), _lastId);
        _position = start + record.TotalLength;
        _lastId = id;
        return record;
    }

    /// <summary>
    /// Reads the PROJECTINFORMATION records at the start of the stream and stops in front of the first record of a later section or
    /// at the end of the stream (FR-VBA-020, FR-VBA-025, FR-VBA-026).
    /// </summary>
    /// <returns>The project information; unknown records are in <see cref="DirProjectInformation.UnknownRecords"/>.</returns>
    /// <exception cref="InvalidOperationException">The project information was already read.</exception>
    /// <exception cref="CorruptDocumentException">A record overruns the stream (PS3303).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal DirProjectInformation ReadProjectInformation()
    {
        if (_read)
        {
            throw new InvalidOperationException("The project information was already read.");
        }

        _read = true;
        var fields = new RawFields();
        var unknown = new List<DirRecord>();
        while (TryPeekId(out ushort id) && !DirRecordIds.StartsLaterSection(id))
        {
            DirRecord record = ReadRecord();
            if (!Accept(record, ref fields))
            {
                unknown.Add(record.ToOwned());
            }
        }

        return Decode(in fields, unknown);
    }

    // Stores the record in its field. A record that is not recognised, is repeated or has a size its id does not allow is refused.
    private bool Accept(DirRecord record, ref RawFields fields)
    {
        ReadOnlySpan<byte> data = record.Data.Span;
        switch (record.Id)
        {
            case DirRecordIds.SysKind:
                return TryTakeUInt32(data, ref fields.SysKind);
            case DirRecordIds.CompatVersion:
                return TryTakeUInt32(data, ref fields.CompatVersion);
            case DirRecordIds.Lcid:
                return TryTakeUInt32(data, ref fields.Lcid);
            case DirRecordIds.LcidInvoke:
                return TryTakeUInt32(data, ref fields.LcidInvoke);
            case DirRecordIds.HelpContext:
                return TryTakeUInt32(data, ref fields.HelpContext);
            case DirRecordIds.LibFlags:
                return TryTakeUInt32(data, ref fields.LibFlags);
            case DirRecordIds.CodePage:
                if (fields.CodePage is not null || data.Length != FixedTwoBytes)
                {
                    return false;
                }

                fields.CodePage = BinaryPrimitives.ReadUInt16LittleEndian(data);
                fields.CodePageOffset = record.Offset;
                return true;
            case DirRecordIds.Version:
                return TryTakeVersion(record, ref fields);
            case DirRecordIds.Name:
                return TryTakeBytes(record, ref fields.Name);
            case DirRecordIds.DocString:
                return TryTakeBytes(record, ref fields.DocString);
            case DirRecordIds.DocStringUnicode:
                return TryTakeBytes(record, ref fields.DocStringUnicode);
            case DirRecordIds.HelpFile1:
                return TryTakeBytes(record, ref fields.HelpFile1);
            case DirRecordIds.HelpFile2:
                return TryTakeBytes(record, ref fields.HelpFile2);
            case DirRecordIds.Constants:
                return TryTakeBytes(record, ref fields.Constants);
            case DirRecordIds.ConstantsUnicode:
                return TryTakeBytes(record, ref fields.ConstantsUnicode);
            default:
                return false;
        }
    }

    // PROJECTVERSION is the one record whose size field (a fixed 4) does not cover all of its data: VersionMinor follows it.
    private bool TryTakeVersion(DirRecord record, ref RawFields fields)
    {
        if (fields.Version is not null || record.Data.Length != FixedFourBytes)
        {
            return false;
        }

        int tailStart = _position;
        if (_data.Length - tailStart < VersionTailLength)
        {
            ThrowOverrun(record.Offset, "PROJECTVERSION is cut short before VersionMinor");
        }

        uint major = BinaryPrimitives.ReadUInt32LittleEndian(record.Data.Span);
        ushort minor = BinaryPrimitives.ReadUInt16LittleEndian(_data.Span.Slice(tailStart, VersionTailLength));
        _position = tailStart + VersionTailLength;
        fields.Version = new VbaProjectVersion(major, minor);
        return true;
    }

    private static bool TryTakeUInt32(ReadOnlySpan<byte> data, ref uint? field)
    {
        if (field is not null || data.Length != FixedFourBytes)
        {
            return false;
        }

        field = BinaryPrimitives.ReadUInt32LittleEndian(data);
        return true;
    }

    private static bool TryTakeBytes(DirRecord record, ref ReadOnlyMemory<byte>? field)
    {
        if (field is not null)
        {
            return false;
        }

        field = record.Data;
        return true;
    }

    private DirProjectInformation Decode(in RawFields fields, List<DirRecord> unknown)
    {
        Encoding encoding = ResolveEncoding(fields.CodePage, fields.CodePageOffset, out bool fellBack);
        _encoding = encoding;

        string? constantsMbcs = DecodeMbcs(fields.Constants, encoding);
        string? constantsUnicode = DecodeUnicode(fields.ConstantsUnicode);
        return new DirProjectInformation
        {
            SysKind = fields.SysKind,
            CompatVersion = fields.CompatVersion,
            Lcid = fields.Lcid,
            LcidInvoke = fields.LcidInvoke,
            CodePage = fields.CodePage,
            CodePageFellBack = fellBack,
            EffectiveCodePage = fellBack ? FallbackCodePage : fields.CodePage.GetValueOrDefault(),
            Name = DecodeMbcs(fields.Name, encoding),
            DocString = DecodeMbcs(fields.DocString, encoding),
            DocStringUnicode = DecodeUnicode(fields.DocStringUnicode),
            HelpFile1 = DecodeMbcs(fields.HelpFile1, encoding),
            HelpFile2 = DecodeMbcs(fields.HelpFile2, encoding),
            HelpContext = fields.HelpContext is { } context ? unchecked((int)context) : null,
            LibFlags = fields.LibFlags,
            Version = fields.Version,
            Constants = constantsMbcs,
            ConstantsUnicode = constantsUnicode,
            ConstantList = ParseConstants(constantsUnicode ?? constantsMbcs),
            UnknownRecords = unknown,
        };
    }

    /// <summary>
    /// Resolves the encoding of a code page. A page that is not declared, or that no encoding is available for, gives Windows-1252
    /// and PS3302 (FR-VBA-021).
    /// </summary>
    private Encoding ResolveEncoding(int? codePage, int offset, out bool fellBack)
    {
        Encoding? encoding = codePage is { } declared ? TryGetEncoding(declared) : null;
        fellBack = encoding is null;
        if (encoding is not null)
        {
            return encoding;
        }

        _scope.Diagnostics.Report(
            DiagnosticDescriptors.ProjectCodePageUnavailable,
            new DiagnosticLocation(PartName: _partName, ByteOffset: offset));
        return TryGetEncoding(FallbackCodePage) ?? Encoding.Latin1;
    }

    // The wide encodings are not MBCS: a project that names one has an unusable code page.
    private static Encoding? TryGetEncoding(int codePage)
    {
        if (codePage is 1200 or 1201 or 12000 or 12001 or 0)
        {
            return null;
        }

        Encoding? encoding = CodePagesEncodingProvider.Instance.GetEncoding(codePage);
        if (encoding is not null)
        {
            return encoding;
        }

        try
        {
            return Encoding.GetEncoding(codePage);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
        {
            // ArgumentException: no such code page. NotSupportedException: one the framework knows and disables (UTF-7, SYSLIB0001).
            return null;
        }
    }

    private static string? DecodeMbcs(ReadOnlyMemory<byte>? bytes, Encoding encoding)
    {
        return bytes is { } value ? encoding.GetString(value.Span) : null;
    }

    // An odd size cannot be UTF-16: the last byte is dropped rather than the record refused.
    private static string? DecodeUnicode(ReadOnlyMemory<byte>? bytes)
    {
        if (bytes is not { } value)
        {
            return null;
        }

        return Encoding.Unicode.GetString(value.Span[..(value.Length & ~1)]);
    }

    // The constants are "Name = Value" items separated by ':'. A ':' inside a quoted value does not separate.
    private static List<VbaProjectConstant> ParseConstants(string? text)
    {
        var constants = new List<VbaProjectConstant>();
        if (string.IsNullOrWhiteSpace(text))
        {
            return constants;
        }

        int itemStart = 0;
        bool quoted = false;
        for (int i = 0; i <= text.Length; i++)
        {
            if (i < text.Length)
            {
                if (text[i] == '"')
                {
                    quoted = !quoted;
                }

                if (text[i] != ':' || quoted)
                {
                    continue;
                }
            }

            AddConstant(constants, text.AsSpan(itemStart, i - itemStart));
            itemStart = i + 1;
        }

        return constants;
    }

    private static void AddConstant(List<VbaProjectConstant> constants, ReadOnlySpan<char> item)
    {
        int equals = item.IndexOf('=');
        if (equals <= 0)
        {
            return;
        }

        ReadOnlySpan<char> name = item[..equals].Trim();
        if (name.IsEmpty)
        {
            return;
        }

        constants.Add(new VbaProjectConstant(name.ToString(), item[(equals + 1)..].Trim().ToString()));
    }

    private void CountRecord()
    {
        _recordCount++;
        if (_recordCount > VbaLimits.MaxDirRecords)
        {
            ThrowOverrun(_position, string.Create(CultureInfo.InvariantCulture, $"the stream has more than {VbaLimits.MaxDirRecords} records"));
        }

        if (_recordCount % VbaLimits.DirRecordsPerCancellationCheck == 1)
        {
            _scope.Cancellation.ThrowIfCancellationRequested();
        }
    }

    /// <summary>Reports PS3303 and throws <see cref="CorruptDocumentException"/> for a record, or a field inside one, that overruns the stream.</summary>
    /// <param name="offset">The offset of the record in the decompressed stream.</param>
    /// <param name="reason">What overruns, for the message.</param>
    [DoesNotReturn]
    internal void ThrowOverrun(int offset, string reason)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.DirRecordOverrunsStream;
        var location = new DiagnosticLocation(PartName: _partName, ByteOffset: offset);
        _scope.Diagnostics.ReportAndThrow(
            descriptor,
            new CorruptDocumentException(descriptor.Code, "A record of the dir stream overruns it: " + reason + ".", location),
            location);
    }

    // The values of the known records before they are decoded: the code page decides how the strings read, and it may come after them.
    private struct RawFields
    {
        internal uint? SysKind;
        internal uint? CompatVersion;
        internal uint? Lcid;
        internal uint? LcidInvoke;
        internal int? CodePage;
        internal int CodePageOffset;
        internal uint? HelpContext;
        internal uint? LibFlags;
        internal VbaProjectVersion? Version;
        internal ReadOnlyMemory<byte>? Name;
        internal ReadOnlyMemory<byte>? DocString;
        internal ReadOnlyMemory<byte>? DocStringUnicode;
        internal ReadOnlyMemory<byte>? HelpFile1;
        internal ReadOnlyMemory<byte>? HelpFile2;
        internal ReadOnlyMemory<byte>? Constants;
        internal ReadOnlyMemory<byte>? ConstantsUnicode;
    }
}

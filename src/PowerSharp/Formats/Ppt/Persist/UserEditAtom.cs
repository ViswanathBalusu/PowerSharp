// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Persist;

/// <summary>Why no usable <see cref="UserEditAtom"/> starts at an offset of the <c>PowerPoint Document</c> stream (FR-PPT-020).</summary>
internal enum UserEditParseError
{
    /// <summary>The atom was read.</summary>
    None = 0,

    /// <summary>The offset is negative or leaves fewer than 8 bytes for a record header before the end of the stream.</summary>
    OutsideStream,

    /// <summary>The record that starts at the offset is not an <c>RT_UserEditAtom</c> (<c>recType</c> 0x0FF5).</summary>
    NotUserEditAtom,

    /// <summary>The body inside the stream is shorter than the 28 bytes of the fixed fields; PS2204 was reported.</summary>
    TooShort,
}

/// <summary>
/// One <c>UserEditAtom</c> of the <c>PowerPoint Document</c> stream ([MS-PPT] 2.3.3): one save of the presentation, where its persist
/// directory lies, where the edit before it lies and which persist object is the document (FR-PPT-020, FR-PPT-024).
/// </summary>
/// <remarks>
/// <para>
/// The record has <c>recVer</c> 0, <c>recInstance</c> 0, <c>recType</c> 0x0FF5 and <c>recLen</c> 0x1C, or 0x20 when the optional
/// <c>encryptSessionPersistIdRef</c> is present. The body holds, from its first byte: <c>lastSlideIdRef</c> (4 bytes), <c>version</c>
/// (2 bytes, 0), <c>minorVersion</c> (1 byte, 0), <c>majorVersion</c> (1 byte, 3), <c>offsetLastEdit</c> (4 bytes, 0 for the oldest edit),
/// <c>offsetPersistDirectory</c> (4 bytes), <c>docPersistIdRef</c> (4 bytes, 1), <c>persistIdSeed</c> (4 bytes), <c>lastView</c> (2 bytes),
/// two unused bytes and, at 28, <c>encryptSessionPersistIdRef</c> (4 bytes).
/// </para>
/// <para>
/// <see cref="TryRead"/> rejects only what makes the atom unreadable (see <see cref="UserEditParseError"/>). A <c>recVer</c>,
/// <c>recInstance</c>, <c>recLen</c>, <c>version</c>, <c>minorVersion</c> or <c>majorVersion</c> other than the value [MS-PPT] gives is
/// accepted and reported as PS2206 (FR-PPT-014). <c>encryptSessionPersistIdRef</c> is read when the body inside the stream holds its
/// 4 bytes, whatever <c>recLen</c> states; a <c>recLen</c> that reaches beyond the stream is clamped with PS2204 by the record reader.
/// The offsets are the values of the file: <see cref="PersistDirectory"/> checks them against the stream.
/// </para>
/// </remarks>
/// <param name="Offset">The offset of the record header in the <c>PowerPoint Document</c> stream.</param>
/// <param name="LastSlideIdRef"><c>lastSlideIdRef</c>: the slide that was shown last.</param>
/// <param name="Version"><c>version</c>; 0 in a file written by PowerPoint.</param>
/// <param name="MinorVersion"><c>minorVersion</c>; 0 in a file written by PowerPoint.</param>
/// <param name="MajorVersion"><c>majorVersion</c>; 3 in a file written by PowerPoint.</param>
/// <param name="OffsetLastEdit"><c>offsetLastEdit</c>: the offset of the previous <c>UserEditAtom</c>, or 0 when this edit is the oldest.</param>
/// <param name="OffsetPersistDirectory"><c>offsetPersistDirectory</c>: the offset of the <c>PersistDirectoryAtom</c> of this edit.</param>
/// <param name="DocPersistIdRef"><c>docPersistIdRef</c>: the persist identifier of the <c>DocumentContainer</c>; 1 per [MS-PPT].</param>
/// <param name="PersistIdSeed"><c>persistIdSeed</c>: the persist identifier to give the next new persist object.</param>
/// <param name="LastView"><c>lastView</c>: the view the presentation was saved in.</param>
/// <param name="EncryptSessionPersistIdRef">
/// <c>encryptSessionPersistIdRef</c>, the persist identifier of the <c>CryptSession10Container</c>, or <see langword="null"/> when the atom
/// does not carry the field (FR-PPT-027).
/// </param>
internal sealed record UserEditAtom(
    long Offset,
    uint LastSlideIdRef,
    ushort Version,
    byte MinorVersion,
    byte MajorVersion,
    uint OffsetLastEdit,
    uint OffsetPersistDirectory,
    uint DocPersistIdRef,
    uint PersistIdSeed,
    ushort LastView,
    uint? EncryptSessionPersistIdRef)
{
    /// <summary>The <c>recLen</c> of an atom without <c>encryptSessionPersistIdRef</c>: the size of the fixed fields.</summary>
    internal const int FixedLength = 0x1C;

    /// <summary>The <c>recLen</c> of an atom with <c>encryptSessionPersistIdRef</c>.</summary>
    internal const int EncryptedLength = 0x20;

    /// <summary>The <c>docPersistIdRef</c> that [MS-PPT] requires (FR-PPT-024).</summary>
    internal const uint ExpectedDocPersistIdRef = 1;

    /// <summary>The <c>majorVersion</c> that [MS-PPT] requires.</summary>
    internal const byte ExpectedMajorVersion = 3;

    private const int LastSlideIdRefOffset = 0;
    private const int VersionOffset = 4;
    private const int MinorVersionOffset = 6;
    private const int MajorVersionOffset = 7;
    private const int OffsetLastEditOffset = 8;
    private const int OffsetPersistDirectoryOffset = 12;
    private const int DocPersistIdRefOffset = 16;
    private const int PersistIdSeedOffset = 20;
    private const int LastViewOffset = 24;
    private const int EncryptSessionOffset = 28;

    /// <summary>Gets a value indicating whether the atom carries <c>encryptSessionPersistIdRef</c>, which marks an encrypted presentation (FR-PPT-027).</summary>
    internal bool HasEncryptSession => EncryptSessionPersistIdRef is not null;

    /// <summary>Reads the <c>UserEditAtom</c> that starts at an offset of the <c>PowerPoint Document</c> stream (FR-PPT-020).</summary>
    /// <param name="reader">The record reader over the <c>PowerPoint Document</c> stream.</param>
    /// <param name="offset">The offset of the record header, as the file states it.</param>
    /// <param name="reporter">The reporter of the load operation, for PS2206.</param>
    /// <param name="atom">The atom, or <see langword="null"/> when the method returns <see langword="false"/>.</param>
    /// <param name="error">Why no atom was read, or <see cref="UserEditParseError.None"/>.</param>
    /// <returns><see langword="true"/> when a usable atom starts at <paramref name="offset"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The record is the one after <see cref="PptLimits.MaxRecordCount"/> of the reader.</exception>
    internal static bool TryRead(
        RecordReader reader,
        long offset,
        DiagnosticsReporter reporter,
        [NotNullWhen(true)] out UserEditAtom? atom,
        out UserEditParseError error)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(reporter);
        atom = null;

        // The type is checked before the record is walked, so an offset that points into other data is not clamped or counted as a record.
        if (!reader.TryPeekHeader(offset, out RecordHeader peeked))
        {
            error = UserEditParseError.OutsideStream;
            return false;
        }

        if (peeked.Type != (ushort)RecordType.UserEditAtom)
        {
            error = UserEditParseError.NotUserEditAtom;
            return false;
        }

        RecordReader.RecordWalk walk = reader.Walk(offset, reader.Length);
        _ = walk.MoveNext();
        RecordEntry record = walk.Current;
        if (!reader.TryGetBody(record, FixedLength, out ReadOnlySequence<byte> body))
        {
            error = UserEditParseError.TooShort;
            return false;
        }

        _ = reader.CheckVersionAndInstance(record, 0, 0);

        Span<byte> data = stackalloc byte[EncryptedLength];
        int length = (int)Math.Min(body.Length, EncryptedLength);
        body.Slice(0, length).CopyTo(data);
        data = data[..length];

        atom = new UserEditAtom(
            offset,
            BinaryPrimitives.ReadUInt32LittleEndian(data[LastSlideIdRefOffset..]),
            BinaryPrimitives.ReadUInt16LittleEndian(data[VersionOffset..]),
            data[MinorVersionOffset],
            data[MajorVersionOffset],
            BinaryPrimitives.ReadUInt32LittleEndian(data[OffsetLastEditOffset..]),
            BinaryPrimitives.ReadUInt32LittleEndian(data[OffsetPersistDirectoryOffset..]),
            BinaryPrimitives.ReadUInt32LittleEndian(data[DocPersistIdRefOffset..]),
            BinaryPrimitives.ReadUInt32LittleEndian(data[PersistIdSeedOffset..]),
            BinaryPrimitives.ReadUInt16LittleEndian(data[LastViewOffset..]),
            length >= EncryptedLength ? BinaryPrimitives.ReadUInt32LittleEndian(data[EncryptSessionOffset..]) : null);

        ReportUnexpectedValues(reporter, atom, record.Header.Length);
        error = UserEditParseError.None;
        return true;
    }

    private static void ReportUnexpectedValues(DiagnosticsReporter reporter, UserEditAtom atom, uint statedLength)
    {
        if (!reporter.IsEnabled(DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate))
        {
            return;
        }

        if (statedLength is not (FixedLength or EncryptedLength))
        {
            ReportUnexpected(reporter, atom.Offset, "recLen");
        }

        if (atom.Version != 0)
        {
            ReportUnexpected(reporter, atom.Offset, "version");
        }

        if (atom.MinorVersion != 0)
        {
            ReportUnexpected(reporter, atom.Offset, "minorVersion");
        }

        if (atom.MajorVersion != ExpectedMajorVersion)
        {
            ReportUnexpected(reporter, atom.Offset, "majorVersion");
        }
    }

    private static void ReportUnexpected(DiagnosticsReporter reporter, long offset, string field)
    {
        reporter.Report(
            DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate,
            new DiagnosticLocation(PartName: PptStreamSet.PowerPointDocumentName, ByteOffset: offset),
            default,
            string.Create(CultureInfo.InvariantCulture, $"{field}@{offset}"));
    }
}

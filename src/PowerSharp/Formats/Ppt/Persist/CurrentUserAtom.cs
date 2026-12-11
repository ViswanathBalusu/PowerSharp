// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Persist;

/// <summary>
/// Why a <c>Current User</c> stream is not a usable <see cref="CurrentUserAtom"/> (FR-PPT-002). The reader of the user-edit chain treats
/// every value other than <see cref="None"/> as "no usable Current User stream" and applies the recovery scan of FR-PPT-026 (PS2201).
/// </summary>
internal enum CurrentUserParseError
{
    /// <summary>The stream parsed.</summary>
    None = 0,

    /// <summary>The stream is shorter than the fixed part of the atom (28 bytes), so not even the header token can be read.</summary>
    TooShort,

    /// <summary>The first record is not an <c>RT_CurrentUserAtom</c> (<c>recType</c> 0x0FF6).</summary>
    NotCurrentUserAtom,

    /// <summary>The <c>size</c> field is not 0x14, so the layout of the atom cannot be trusted.</summary>
    InvalidSize,

    /// <summary><c>headerToken</c> is neither 0xE391C05F (plain) nor 0xF3D1C4DF (encrypted), so it is unknown whether the file is encrypted.</summary>
    UnknownHeaderToken,

    /// <summary><c>lenUserName</c> is above 255, the largest value [MS-PPT] allows.</summary>
    UserNameTooLong,

    /// <summary>The stream ends before the ANSI user name that <c>lenUserName</c> announces.</summary>
    TruncatedUserName,

    /// <summary>The stream ends before <c>relVersion</c>, which follows the ANSI user name.</summary>
    TruncatedVersion,
}

/// <summary>
/// The <c>CurrentUserAtom</c> of the <c>Current User</c> stream ([MS-PPT] 2.3.2): where the newest <c>UserEditAtom</c> lies in the
/// <c>PowerPoint Document</c> stream, whether the file is encrypted, who saved it last and which PowerPoint version wrote it (FR-PPT-002).
/// </summary>
/// <remarks>
/// <para>
/// The stream is one record: an 8-byte record header (<c>recType</c> 0x0FF6, version 0, instance 0), then at offset 8 <c>size</c> (always
/// 0x14, the size of the fixed fields from <c>size</c> up to and including <c>unused</c>), at 12 <c>headerToken</c> (0xE391C05F or, for an
/// encrypted file, 0xF3D1C4DF), at 16 <c>offsetToCurrentEdit</c>, at 20 <c>lenUserName</c> (2 bytes, at most 255), at 22 <c>docFinalVersion</c>
/// (2 bytes, 0x03F4), at 24 <c>majorVersion</c> (3), at 25 <c>minorVersion</c> (0), at 26 two unused bytes and at 28 the ANSI user name of
/// <c>lenUserName</c> bytes. <c>relVersion</c> (4 bytes, 8 or 9) follows the ANSI name, and the optional Unicode user name of
/// <c>lenUserName</c> UTF-16LE characters follows <c>relVersion</c>.
/// </para>
/// <para>
/// <see cref="TryParse"/> rejects what makes the layout or the encryption state unknowable (see <see cref="CurrentUserParseError"/>) and
/// accepts the rest. A value that [MS-PPT] fixes but that does not change how the atom is read (<c>recVer</c>, <c>recInstance</c>,
/// <c>docFinalVersion</c>, <c>majorVersion</c>, <c>minorVersion</c> and a <c>relVersion</c> other than 8 or 9) is read as it is and
/// reported once as PS2206, the way FR-PPT-014 treats an unexpected record version. The stated <c>recLen</c> is not used to bound the
/// fields, because a producer that states it wrongly would lose a readable <c>offsetToCurrentEdit</c>; the fields are bounded by the
/// stream, and a <c>recLen</c> that reaches beyond the stream is clamped and reported as PS2204 by the record reader. A Unicode name that
/// the stream holds only in part is dropped with PS2204 (the atom is shorter than its structure), and a stream that ends after
/// <c>relVersion</c> has no Unicode name, which is not an error. The ANSI name is decoded as code page 1252 (SR-PPT-009).
/// </para>
/// <para>
/// <see cref="OffsetToCurrentEdit"/> is the value of the file; whether it points at a record header of <c>RT_UserEditAtom</c> inside the
/// <c>PowerPoint Document</c> stream is checked where that stream is read (FR-PPT-020).
/// </para>
/// </remarks>
/// <param name="HeaderToken"><c>headerToken</c>: <see cref="PlainHeaderToken"/> or <see cref="EncryptedHeaderToken"/>.</param>
/// <param name="OffsetToCurrentEdit">The offset of the newest <c>UserEditAtom</c> in the <c>PowerPoint Document</c> stream, as the file states it.</param>
/// <param name="AnsiUserName">The user name that saved the file last, in code page 1252; empty when <c>lenUserName</c> is 0.</param>
/// <param name="UnicodeUserName">The same name in UTF-16, or <see langword="null"/> when the stream has no Unicode copy.</param>
/// <param name="DocFinalVersion"><c>docFinalVersion</c>; 0x03F4 in a file written by PowerPoint.</param>
/// <param name="MajorVersion"><c>majorVersion</c>; 3 in a file written by PowerPoint.</param>
/// <param name="MinorVersion"><c>minorVersion</c>; 0 in a file written by PowerPoint.</param>
/// <param name="RelVersion"><c>relVersion</c>; 8 or 9.</param>
internal sealed record CurrentUserAtom(
    uint HeaderToken,
    uint OffsetToCurrentEdit,
    string AnsiUserName,
    string? UnicodeUserName,
    ushort DocFinalVersion,
    byte MajorVersion,
    byte MinorVersion,
    uint RelVersion)
{
    /// <summary>The <c>headerToken</c> of a presentation that is not encrypted.</summary>
    internal const uint PlainHeaderToken = 0xE391C05F;

    /// <summary>The <c>headerToken</c> of an encrypted presentation (FR-PPT-027).</summary>
    internal const uint EncryptedHeaderToken = 0xF3D1C4DF;

    /// <summary>The value of the <c>size</c> field: the byte count of the fields from <c>size</c> up to and including <c>unused</c>.</summary>
    internal const uint Size = 0x14;

    /// <summary>The largest <c>lenUserName</c> that [MS-PPT] allows.</summary>
    internal const int MaxUserNameLength = 255;

    /// <summary>The <c>docFinalVersion</c> that [MS-PPT] requires.</summary>
    internal const ushort ExpectedDocFinalVersion = 0x03F4;

    /// <summary>The <c>majorVersion</c> that [MS-PPT] requires.</summary>
    internal const byte ExpectedMajorVersion = 3;

    /// <summary>The <c>minorVersion</c> that [MS-PPT] requires.</summary>
    internal const byte ExpectedMinorVersion = 0;

    // Offsets in the stream, counted from its start (the record header takes the first 8 bytes).
    private const int SizeOffset = RecordHeader.Size;
    private const int HeaderTokenOffset = 12;
    private const int OffsetToCurrentEditOffset = 16;
    private const int UserNameLengthOffset = 20;
    private const int DocFinalVersionOffset = 22;
    private const int MajorVersionOffset = 24;
    private const int MinorVersionOffset = 25;
    private const int AnsiUserNameOffset = 28;
    private const int MaxLength = AnsiUserNameOffset + MaxUserNameLength + sizeof(uint) + (2 * MaxUserNameLength);

    private static readonly Encoding s_ansiEncoding = CodePagesEncodingProvider.Instance.GetEncoding(1252) ?? Encoding.Latin1;

    /// <summary>Gets a value indicating whether <see cref="HeaderToken"/> says the presentation is encrypted (FR-PPT-027).</summary>
    internal bool IsEncrypted => HeaderToken == EncryptedHeaderToken;

    /// <summary>Gets the user name to show: the Unicode name when the stream has one, otherwise the ANSI name.</summary>
    internal string UserName => UnicodeUserName ?? AnsiUserName;

    /// <summary>Parses the <c>Current User</c> stream (FR-PPT-002).</summary>
    /// <param name="stream">The bytes of the <c>Current User</c> stream.</param>
    /// <param name="reporter">The reporter of the load operation, for PS2204 and PS2206.</param>
    /// <param name="atom">The atom, or <see langword="null"/> when the method returns <see langword="false"/>.</param>
    /// <param name="error">Why the stream is not usable, or <see cref="CurrentUserParseError.None"/>.</param>
    /// <returns><see langword="true"/> when the stream holds a usable atom.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is <see langword="null"/>.</exception>
    internal static bool TryParse(
        ReadOnlySequence<byte> stream,
        DiagnosticsReporter reporter,
        [NotNullWhen(true)] out CurrentUserAtom? atom,
        out CurrentUserParseError error)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        atom = null;
        if (stream.Length < AnsiUserNameOffset)
        {
            error = CurrentUserParseError.TooShort;
            return false;
        }

        // The header is read by the record reader so that an overlong recLen is clamped and reported like every other record (FR-PPT-013).
        var records = new RecordReader(stream, reporter, PptStreamSet.CurrentUserName);
        RecordReader.RecordWalk walk = records.Root();
        if (!walk.MoveNext() || walk.Current.Header.Type != (ushort)RecordType.CurrentUserAtom)
        {
            error = CurrentUserParseError.NotCurrentUserAtom;
            return false;
        }

        RecordEntry header = walk.Current;

        // The atom is at most 797 bytes, so it is copied to the stack once and every field is read from there with explicit bounds.
        Span<byte> data = stackalloc byte[MaxLength];
        int length = (int)Math.Min(stream.Length, MaxLength);
        stream.Slice(0, length).CopyTo(data);
        data = data[..length];

        if (BinaryPrimitives.ReadUInt32LittleEndian(data[SizeOffset..]) != Size)
        {
            error = CurrentUserParseError.InvalidSize;
            return false;
        }

        uint token = BinaryPrimitives.ReadUInt32LittleEndian(data[HeaderTokenOffset..]);
        if (token is not (PlainHeaderToken or EncryptedHeaderToken))
        {
            error = CurrentUserParseError.UnknownHeaderToken;
            return false;
        }

        int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(data[UserNameLengthOffset..]);
        if (nameLength > MaxUserNameLength)
        {
            error = CurrentUserParseError.UserNameTooLong;
            return false;
        }

        int relVersionOffset = AnsiUserNameOffset + nameLength;
        if (relVersionOffset > length)
        {
            error = CurrentUserParseError.TruncatedUserName;
            return false;
        }

        if (relVersionOffset + sizeof(uint) > length)
        {
            error = CurrentUserParseError.TruncatedVersion;
            return false;
        }

        uint offsetToCurrentEdit = BinaryPrimitives.ReadUInt32LittleEndian(data[OffsetToCurrentEditOffset..]);
        ushort docFinalVersion = BinaryPrimitives.ReadUInt16LittleEndian(data[DocFinalVersionOffset..]);
        byte majorVersion = data[MajorVersionOffset];
        byte minorVersion = data[MinorVersionOffset];
        uint relVersion = BinaryPrimitives.ReadUInt32LittleEndian(data[relVersionOffset..]);
        string ansiName = s_ansiEncoding.GetString(data.Slice(AnsiUserNameOffset, nameLength));

        string? unicodeName = null;
        int unicodeOffset = relVersionOffset + sizeof(uint);
        int unicodeBytes = nameLength * 2;
        int available = length - unicodeOffset;
        if (nameLength > 0 && available >= unicodeBytes)
        {
            unicodeName = Encoding.Unicode.GetString(data.Slice(unicodeOffset, unicodeBytes));
        }
        else if (available > 0 && nameLength > 0)
        {
            ReportPartialUnicodeName(reporter, unicodeOffset);
        }

        ReportUnexpectedValues(reporter, header, docFinalVersion, majorVersion, minorVersion, relVersion);
        atom = new CurrentUserAtom(token, offsetToCurrentEdit, ansiName, unicodeName, docFinalVersion, majorVersion, minorVersion, relVersion);
        error = CurrentUserParseError.None;
        return true;
    }

    private static void ReportUnexpectedValues(
        DiagnosticsReporter reporter,
        in RecordEntry header,
        ushort docFinalVersion,
        byte majorVersion,
        byte minorVersion,
        uint relVersion)
    {
        if (!reporter.IsEnabled(DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate))
        {
            return;
        }

        if (header.Header.Version != 0 || header.Header.Instance != 0)
        {
            ReportUnexpected(reporter, "recVer/recInstance");
        }

        if (docFinalVersion != ExpectedDocFinalVersion)
        {
            ReportUnexpected(reporter, "docFinalVersion");
        }

        if (majorVersion != ExpectedMajorVersion)
        {
            ReportUnexpected(reporter, "majorVersion");
        }

        if (minorVersion != ExpectedMinorVersion)
        {
            ReportUnexpected(reporter, "minorVersion");
        }

        if (relVersion is not (8 or 9))
        {
            ReportUnexpected(reporter, "relVersion");
        }
    }

    private static void ReportUnexpected(DiagnosticsReporter reporter, string field)
    {
        reporter.Report(
            DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate,
            new DiagnosticLocation(PartName: PptStreamSet.CurrentUserName),
            default,
            field);
    }

    private static void ReportPartialUnicodeName(DiagnosticsReporter reporter, int offset)
    {
        if (reporter.IsEnabled(DiagnosticDescriptors.RecordLengthExceedsItsParent))
        {
            reporter.Report(
                DiagnosticDescriptors.RecordLengthExceedsItsParent,
                new DiagnosticLocation(PartName: PptStreamSet.CurrentUserName, ByteOffset: offset),
                default,
                "unicodeUserName");
        }
    }
}

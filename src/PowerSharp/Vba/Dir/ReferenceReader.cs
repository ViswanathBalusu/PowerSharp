// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Vba.Dir;

/// <summary>
/// Reads the PROJECTREFERENCES records of the <c>dir</c> stream, from the cursor where
/// <see cref="DirStreamReader.ReadProjectInformation"/> stopped to the PROJECTMODULES or terminator record
/// (FR-VBA-022, [MS-OVBA] 2.3.4.2.2).
/// </summary>
/// <remarks>
/// <para>
/// Each reference is an optional name (<c>REFERENCENAME</c> and its Unicode companion <c>0x003E</c>) followed by one of
/// <c>REFERENCEREGISTERED</c> (a <see cref="VbaRegisteredReference"/>), <c>REFERENCEPROJECT</c> (a <see cref="VbaProjectReference"/>),
/// <c>REFERENCECONTROL</c> (a <see cref="VbaControlReference"/>, optionally preceded by <c>REFERENCEORIGINAL</c>) or a
/// <c>REFERENCEORIGINAL</c> that no control follows. A control is three parts: the twiddled record (<c>0x002F</c>), an optional second
/// name and the extended record (<c>0x0030</c>) with the original type library GUID and the cookie. The name is the Unicode name when
/// that is not empty, else the MBCS name decoded with the project code page, cut at the first NUL character; a reference without a
/// name record has the empty name.
/// </para>
/// <para>
/// The original-type-lib form has no class of its own in the model of chapter 33, so it becomes a <see cref="VbaRegisteredReference"/>
/// (its payload is a LibidReference as well) and <see cref="DirReference.Kind"/> says which record it came from.
/// </para>
/// <para>
/// A field whose size runs past the end of the record that holds it (a libid longer than the record, a control without its GUID and
/// cookie) fails with <c>CorruptDocumentException</c> and PS3303, like a record that overruns the stream. Records that are merely out
/// of place (an unknown id, a name without a reference, a control without its extended record) are kept in
/// <see cref="DirReferences.UnknownRecords"/> and produce no reference. The section ends at <c>PROJECTMODULES</c>, at the terminator
/// or at the end of the stream; more than <see cref="MaxReferences"/> references fail with PS0511.
/// </para>
/// </remarks>
internal sealed class ReferenceReader
{
    /// <summary>The most references the reader accepts (FR-VBA-180). T33.10.01 moves the bound into the VBA limits.</summary>
    internal const int MaxReferences = 10_000;

    /// <summary>The name of the limit that PS0511 reports.</summary>
    internal const string LimitName = "MaxVbaReferences";

    // SizeOfLibid (4), Reserved4 (4), Reserved5 (2), OriginalTypeLib (16) and Cookie (4) make up the extended record around its libid.
    private const int SizeFieldLength = sizeof(uint);
    private const int ExtendedTailLength = sizeof(uint) + sizeof(ushort) + 16 + sizeof(uint);
    private const int ExtendedGuidOffset = sizeof(uint) + sizeof(ushort);
    private const int ProjectVersionLength = sizeof(uint) + sizeof(ushort);

    private static readonly LimitId s_limit = new(LimitName);

    private readonly DirStreamReader _reader;
    private readonly List<DirReference> _items = [];
    private readonly List<DirRecord> _unknown = [];
    private PendingName? _pendingName;

    private ReferenceReader(DirStreamReader reader)
    {
        _reader = reader;
    }

    /// <summary>
    /// Reads the references. The cursor of <paramref name="reader"/> afterwards stands in front of <c>PROJECTMODULES</c>, the
    /// terminator or the end of the stream.
    /// </summary>
    /// <param name="reader">The reader, after <see cref="DirStreamReader.ReadProjectInformation"/> (which fixes the code page).</param>
    /// <returns>The references and the records that belong to none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The project information was not read yet.</exception>
    /// <exception cref="CorruptDocumentException">A record or a field of a reference overruns its bytes (PS3303).</exception>
    /// <exception cref="ResourceLimitExceededException">The stream has more than <see cref="MaxReferences"/> references (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static DirReferences Read(DirStreamReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _ = reader.Encoding;
        return new ReferenceReader(reader).ReadAll();
    }

    private DirReferences ReadAll()
    {
        while (_reader.TryPeekId(out ushort id) && id is not (DirRecordIds.Modules or DirRecordIds.Terminator))
        {
            switch (id)
            {
                case DirRecordIds.ReferenceName:
                    // A name that is followed by another name belongs to no reference.
                    KeepUnknown(TakePendingRecords());
                    _pendingName = ReadName();
                    break;
                case DirRecordIds.ReferenceOriginal:
                    ReadOriginal();
                    break;
                case DirRecordIds.ReferenceControl:
                    ReadControl(null);
                    break;
                case DirRecordIds.ReferenceRegistered:
                    ReadRegistered();
                    break;
                case DirRecordIds.ReferenceProject:
                    ReadProject();
                    break;
                default:
                    _unknown.Add(_reader.ReadRecord().ToOwned());
                    break;
            }
        }

        KeepUnknown(TakePendingRecords());
        return new DirReferences(_items, _unknown);
    }

    // REFERENCEREGISTERED: SizeOfLibid, Libid, Reserved1 (4 bytes), Reserved2 (2 bytes).
    private void ReadRegistered()
    {
        DirRecord record = _reader.ReadRecord();
        string libId = ReadSizedString(record, 0, out _);
        string name = TakeName(out _);
        Add(new DirReference(new VbaRegisteredReference(name, libId), DirReferenceKind.Registered, record.Offset));
    }

    // REFERENCEPROJECT: SizeOfLibidAbsolute, LibidAbsolute, SizeOfLibidRelative, LibidRelative, MajorVersion (4), MinorVersion (2).
    private void ReadProject()
    {
        DirRecord record = _reader.ReadRecord();
        string absolute = ReadSizedString(record, 0, out int next);
        string relative = ReadSizedString(record, next, out next);
        uint? major = null;
        ushort? minor = null;
        if (record.Data.Length - next >= ProjectVersionLength)
        {
            ReadOnlySpan<byte> tail = record.Data.Span[next..];
            major = BinaryPrimitives.ReadUInt32LittleEndian(tail);
            minor = BinaryPrimitives.ReadUInt16LittleEndian(tail[sizeof(uint)..]);
        }

        string name = TakeName(out _);
        Add(new DirReference(new VbaProjectReference(name, absolute, relative), DirReferenceKind.Project, record.Offset)
        {
            ProjectMajorVersion = major,
            ProjectMinorVersion = minor,
        });
    }

    // REFERENCEORIGINAL: the record data is LibidOriginal. A control record after it makes it part of that control.
    private void ReadOriginal()
    {
        DirRecord record = _reader.ReadRecord();
        string libIdOriginal = Decode(record.Data.Span);
        if (_reader.TryPeekId(out ushort next) && next == DirRecordIds.ReferenceControl)
        {
            ReadControl((record, libIdOriginal));
            return;
        }

        string name = TakeName(out _);
        Add(new DirReference(new VbaRegisteredReference(name, libIdOriginal), DirReferenceKind.Original, record.Offset)
        {
            LibIdOriginal = libIdOriginal,
        });
    }

    // REFERENCECONTROL: the twiddled record, an optional second name and the extended record.
    private void ReadControl((DirRecord Record, string LibId)? original)
    {
        string name = TakeName(out List<DirRecord> consumed);
        if (original is { } preceding)
        {
            consumed.Add(preceding.Record);
        }

        // SizeOfLibidTwiddled, LibidTwiddled, Reserved1 (4 bytes), Reserved2 (2 bytes).
        DirRecord twiddled = _reader.ReadRecord();
        consumed.Add(twiddled);
        string libIdTwiddled = ReadSizedString(twiddled, 0, out _);

        string? extendedName = null;
        if (_reader.TryPeekId(out ushort id) && id == DirRecordIds.ReferenceName)
        {
            PendingName second = ReadName();
            extendedName = second.Text;
            consumed.AddRange(second.Records);
        }

        if (!_reader.TryPeekId(out id) || id != DirRecordIds.ReferenceControlExtended)
        {
            // Without its second half the control is not a reference; what was read of it is kept.
            KeepUnknown(consumed);
            return;
        }

        // SizeOfLibidExtended, LibidExtended, Reserved4 (4 bytes), Reserved5 (2 bytes), OriginalTypeLib (a GUID), Cookie (4 bytes).
        DirRecord extended = _reader.ReadRecord();
        string libIdExtended = ReadSizedString(extended, 0, out int next);
        if (extended.Data.Length - next < ExtendedTailLength)
        {
            _reader.ThrowOverrun(extended.Offset, "REFERENCECONTROL is cut short before its original type library and cookie");
        }

        ReadOnlySpan<byte> tail = extended.Data.Span[next..];
        var originalTypeLib = new Guid(tail.Slice(ExtendedGuidOffset, 16));
        uint cookie = BinaryPrimitives.ReadUInt32LittleEndian(tail[(ExtendedGuidOffset + 16)..]);
        var control = new VbaControlReference(name, libIdTwiddled, libIdExtended, originalTypeLib, cookie);
        Add(new DirReference(control, DirReferenceKind.Control, twiddled.Offset)
        {
            LibIdOriginal = original?.LibId,
            ExtendedName = extendedName,
        });
    }

    // REFERENCENAME: the MBCS name, then the Unicode companion (0x003E) when it is there.
    private PendingName ReadName()
    {
        DirRecord mbcs = _reader.ReadRecord();
        var records = new List<DirRecord> { mbcs };
        string text = Decode(mbcs.Data.Span);
        if (_reader.TryPeekId(out ushort id) && id == DirRecordIds.ReferenceNameUnicode)
        {
            DirRecord unicode = _reader.ReadRecord();
            records.Add(unicode);
            ReadOnlySpan<byte> wide = unicode.Data.Span;
            string unicodeText = Encoding.Unicode.GetString(wide[..(wide.Length & ~1)]);
            if (unicodeText.Length > 0)
            {
                text = unicodeText;
            }
        }

        int nul = text.IndexOf('\0', StringComparison.Ordinal);
        return new PendingName(nul < 0 ? text : text[..nul], records);
    }

    // The name that came in front of the reference, or the empty name. Its records go to the caller for the case the reference fails.
    private string TakeName(out List<DirRecord> records)
    {
        PendingName? name = _pendingName;
        _pendingName = null;
        records = name is null ? [] : name.Records;
        return name?.Text ?? string.Empty;
    }

    private List<DirRecord> TakePendingRecords()
    {
        _ = TakeName(out List<DirRecord> records);
        return records;
    }

    private void KeepUnknown(List<DirRecord> records)
    {
        foreach (DirRecord record in records)
        {
            _unknown.Add(record.ToOwned());
        }
    }

    // A 32-bit size and that many MBCS bytes at a position inside the data of a record. The size is checked against the record first.
    private string ReadSizedString(DirRecord record, int position, out int next)
    {
        ReadOnlySpan<byte> data = record.Data.Span;
        if (data.Length - position < SizeFieldLength)
        {
            _reader.ThrowOverrun(record.Offset, string.Create(CultureInfo.InvariantCulture, $"record 0x{record.Id:X4} is cut short before a string size"));
        }

        uint size = BinaryPrimitives.ReadUInt32LittleEndian(data[position..]);
        int start = position + SizeFieldLength;
        if (size > (uint)(data.Length - start))
        {
            _reader.ThrowOverrun(
                record.Offset,
                string.Create(CultureInfo.InvariantCulture, $"record 0x{record.Id:X4} holds a string of {size} bytes but only {data.Length - start} remain in it"));
        }

        next = start + (int)size;
        return Decode(data.Slice(start, (int)size));
    }

    private string Decode(ReadOnlySpan<byte> bytes)
    {
        return _reader.Encoding.GetString(bytes);
    }

    private void Add(DirReference reference)
    {
        if (_items.Count >= MaxReferences)
        {
            _reader.Scope.Diagnostics.ThrowLimitExceeded(
                s_limit,
                MaxReferences,
                (long)_items.Count + 1,
                new DiagnosticLocation(PartName: _reader.PartName, ByteOffset: reference.Offset));
        }

        _items.Add(reference);
    }

    private sealed record PendingName(string Text, List<DirRecord> Records);
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Persist;

/// <summary>
/// The kinds of persist object that the record type at the offset of a persist directory entry tells (FR-PPT-030). The members are bit
/// flags so that a reference that may name more than one kind (a master list entry may be a main master) states them together.
/// </summary>
/// <remarks>
/// <c>ExOleObjStg</c>, <c>VbaProjectStg</c> and <c>ExControlStg</c> share the record type <c>RT_ExternalOleObjectStg</c> (0x1011) in
/// [MS-PPT], so the record cannot tell them apart: all three classify as <see cref="Storage"/>, and the record that refers to the object
/// says which one it expects.
/// </remarks>
[Flags]
internal enum PersistObjectRecordKind
{
    /// <summary>The record type is none that a persist object has: not a kind at all, or, as an expectation, nothing is accepted.</summary>
    None = 0,

    /// <summary>A <c>DocumentContainer</c> (<c>RT_Document</c>, 0x03E8).</summary>
    Document = 1,

    /// <summary>A <c>SlideContainer</c> (<c>RT_Slide</c>, 0x03EE).</summary>
    Slide = 2,

    /// <summary>A <c>MainMasterContainer</c> (<c>RT_MainMaster</c>, 0x03F8).</summary>
    MainMaster = 4,

    /// <summary>A <c>NotesContainer</c> (<c>RT_Notes</c>, 0x03F0): a notes slide or the notes master.</summary>
    Notes = 8,

    /// <summary>A <c>HandoutContainer</c> (<c>RT_Handout</c>, 0x0FC9).</summary>
    Handout = 16,

    /// <summary>An <c>ExOleObjStg</c>, <c>VbaProjectStg</c> or <c>ExControlStg</c> (<c>RT_ExternalOleObjectStg</c>, 0x1011).</summary>
    Storage = 32,

    /// <summary>A <c>CryptSession10Container</c> (<c>RT_CryptSession10Container</c>, 0x2F14): the encryption session.</summary>
    CryptSession = 64,

    /// <summary>Every kind: a reference that accepts any persist object.</summary>
    Any = Document | Slide | MainMaster | Notes | Handout | Storage | CryptSession,
}

/// <summary>The result of looking up a persist object in a <see cref="PersistObjectStore"/>.</summary>
internal enum PersistLookupStatus
{
    /// <summary>The object exists and has an expected kind.</summary>
    Found = 0,

    /// <summary>The identifier is 0 (no reference) or the directory has no entry for it; the dangling reference was reported as PS2203 unless the identifier is 0.</summary>
    NotInDirectory,

    /// <summary>The record at the offset of the identifier is not of an expected kind; PS2203 was reported and the reference is dropped (FR-PPT-030).</summary>
    KindMismatch,

    /// <summary>
    /// The file is encrypted and the record header of the object is encrypted with it, so its kind is unknown until a decryptor hands the
    /// object over (FR-PPT-027). Nothing was reported.
    /// </summary>
    Encrypted,
}

/// <summary>One persist object found by <see cref="PersistObjectStore.TryGet"/>.</summary>
/// <param name="PersistId">The persist identifier.</param>
/// <param name="Kind">The kind of the object; exactly one flag of <see cref="PersistObjectRecordKind"/>.</param>
/// <param name="Offset">The offset of the object's record header in the <c>PowerPoint Document</c> stream.</param>
/// <param name="Record">The top-level record of the object, as the reader walked it; use <see cref="RecordReader.Children"/> to parse it.</param>
internal readonly record struct PersistObject(uint PersistId, PersistObjectRecordKind Kind, long Offset, RecordEntry Record);

/// <summary>
/// Gives access to the persist objects of a PPT file one at a time (FR-PPT-025, FR-PPT-030): the kind of an object comes from the record
/// type at its offset in the <see cref="PersistDirectory"/>, and the object is read only when something asks for it.
/// </summary>
/// <remarks>
/// <para>
/// The first access to an identifier classifies it: the 8-byte record header at its offset is peeked, which reads and counts nothing else,
/// and the kind is kept. The record itself is read (walked) the first time a caller asks for the object with a kind it accepts, and is kept
/// too, so each object costs one record of <see cref="PptLimits.MaxRecordCount"/> however often it is used. A caller that refers to an
/// object states the kind it expects; an object of another kind, or an identifier the directory does not have, is reported as PS2203 and
/// the reference is dropped, so a damaged reference never makes the parser read a record as the wrong structure. Identifier 0 means "no
/// reference" in the fields of [MS-PPT] and is answered quietly.
/// </para>
/// <para>
/// In an encrypted file the record headers of the persist objects are encrypted: only the encryption session named by
/// <c>encryptSessionPersistIdRef</c> can be classified. Every other identifier answers <see cref="PersistLookupStatus.Encrypted"/>; the
/// decryptor hand-off of FR-PPT-027 is the place where such an object becomes readable.
/// </para>
/// <para>
/// The store also holds the values of the newest <c>UserEditAtom</c> that the model and the writer need: <see cref="PersistIdSeed"/>,
/// <see cref="LastSlideIdRef"/> and <see cref="LastView"/> with its model value <see cref="LastViewType"/> (table 5.2.2, see
/// <see cref="LastViewTable"/>). Memory is bounded by the number of objects the caller touches, itself bounded by
/// <see cref="PptLimits.MaxPersistObjects"/>. The store is not thread-safe.
/// </para>
/// </remarks>
internal sealed class PersistObjectStore
{
    private readonly RecordReader _reader;
    private readonly PersistDirectory _directory;
    private readonly DiagnosticsReporter _reporter;
    private readonly Dictionary<uint, Entry> _entries = [];

    /// <summary>Initializes a store over the stream and the directory built from it.</summary>
    /// <param name="reader">The record reader over the <c>PowerPoint Document</c> stream the directory was built from.</param>
    /// <param name="directory">The persist directory.</param>
    /// <param name="reporter">The reporter of the load operation, for PS2203.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal PersistObjectStore(RecordReader reader, PersistDirectory directory, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(reporter);
        _reader = reader;
        _directory = directory;
        _reporter = reporter;
    }

    /// <summary>Gets the directory the store reads.</summary>
    internal PersistDirectory Directory => _directory;

    /// <summary>Gets <c>persistIdSeed</c> of the newest user edit: the identifier for the next new persist object (FR-PPT-025).</summary>
    internal uint PersistIdSeed => _directory.CurrentEdit.PersistIdSeed;

    /// <summary>Gets <c>lastSlideIdRef</c> of the newest user edit (FR-PPT-025).</summary>
    internal uint LastSlideIdRef => _directory.CurrentEdit.LastSlideIdRef;

    /// <summary>Gets <c>lastView</c> of the newest user edit as stored: a <c>ViewTypeEnum</c> value (FR-PPT-025).</summary>
    internal ushort LastView => _directory.CurrentEdit.LastView;

    /// <summary>Gets <see cref="LastView"/> as the model's last view (table 5.2.2, FR-PPT-025).</summary>
    internal ViewType LastViewType => LastViewTable.ToViewType(LastView);

    /// <summary>Gets the number of persist objects whose kind has been classified: those that were accessed at least once.</summary>
    internal int ClassifiedCount => _entries.Count;

    /// <summary>Gets the number of persist objects whose record was read: those that were found with an expected kind at least once.</summary>
    internal int ParsedCount { get; private set; }

    /// <summary>Classifies a persist object by the record type at its offset, without reading the record (FR-PPT-030).</summary>
    /// <param name="persistId">The persist identifier.</param>
    /// <param name="kind">
    /// The kind: <see cref="PersistObjectRecordKind.None"/> when the record is none that a persist object has, or when the lookup failed.
    /// </param>
    /// <returns>
    /// <see cref="PersistLookupStatus.Found"/> when the object was classified (also when its kind is <see cref="PersistObjectRecordKind.None"/>),
    /// <see cref="PersistLookupStatus.NotInDirectory"/> or <see cref="PersistLookupStatus.Encrypted"/>; nothing is reported.
    /// </returns>
    internal PersistLookupStatus TryClassify(uint persistId, out PersistObjectRecordKind kind)
    {
        PersistLookupStatus status = GetEntry(persistId, out Entry? entry);
        kind = entry?.Kind ?? PersistObjectRecordKind.None;
        return status;
    }

    /// <summary>
    /// Gets a persist object that the caller expects to be of a kind (FR-PPT-030). The object is classified on the first access and its
    /// record is read on the first successful one.
    /// </summary>
    /// <param name="persistId">The persist identifier as the referencing record states it.</param>
    /// <param name="expected">The kinds the referencing record accepts.</param>
    /// <param name="persistObject">The object, or <see langword="default"/> when the method does not return <see cref="PersistLookupStatus.Found"/>.</param>
    /// <returns>
    /// The status. <see cref="PersistLookupStatus.KindMismatch"/> and a dangling reference (<see cref="PersistLookupStatus.NotInDirectory"/>
    /// for an identifier other than 0) were reported as PS2203; the caller drops the reference.
    /// </returns>
    internal PersistLookupStatus TryGet(uint persistId, PersistObjectRecordKind expected, out PersistObject persistObject)
    {
        persistObject = default;
        PersistLookupStatus status = GetEntry(persistId, out Entry? entry);
        if (status != PersistLookupStatus.Found)
        {
            if (status == PersistLookupStatus.NotInDirectory && persistId != 0)
            {
                Report(persistId, expected, null, "dangling");
            }

            return status;
        }

        if ((entry!.Kind & expected) == 0)
        {
            Report(persistId, expected, entry.Offset, "kind");
            return PersistLookupStatus.KindMismatch;
        }

        if (entry.Record is not RecordEntry record)
        {
            RecordReader.RecordWalk walk = _reader.Walk(entry.Offset, _reader.Length);
            if (!walk.MoveNext())
            {
                // The header was peeked a moment ago, so this cannot happen for a reader over the same stream; stay safe anyway.
                return PersistLookupStatus.NotInDirectory;
            }

            record = walk.Current;
            entry.Record = record;
            ParsedCount++;
        }

        persistObject = new PersistObject(persistId, entry.Kind, entry.Offset, record);
        return PersistLookupStatus.Found;
    }

    /// <summary>Gets the kind that a record type has as a persist object.</summary>
    /// <param name="recordType">The <c>recType</c> at the offset of the persist object.</param>
    /// <returns>The kind, or <see cref="PersistObjectRecordKind.None"/>.</returns>
    internal static PersistObjectRecordKind KindOf(ushort recordType)
    {
        return recordType switch
        {
            (ushort)RecordType.Document => PersistObjectRecordKind.Document,
            (ushort)RecordType.Slide => PersistObjectRecordKind.Slide,
            (ushort)RecordType.MainMaster => PersistObjectRecordKind.MainMaster,
            (ushort)RecordType.Notes => PersistObjectRecordKind.Notes,
            (ushort)RecordType.Handout => PersistObjectRecordKind.Handout,
            (ushort)RecordType.ExternalOleObjectStg => PersistObjectRecordKind.Storage,
            (ushort)RecordType.CryptSession10Container => PersistObjectRecordKind.CryptSession,
            _ => PersistObjectRecordKind.None,
        };
    }

    private PersistLookupStatus GetEntry(uint persistId, out Entry? entry)
    {
        entry = null;
        if (_entries.TryGetValue(persistId, out entry))
        {
            return PersistLookupStatus.Found;
        }

        if (persistId == 0 || !_directory.TryGetOffset(persistId, out long offset))
        {
            return PersistLookupStatus.NotInDirectory;
        }

        if (_directory.IsEncrypted && persistId != _directory.CurrentEdit.EncryptSessionPersistIdRef)
        {
            return PersistLookupStatus.Encrypted;
        }

        if (!_reader.TryPeekHeader(offset, out RecordHeader header))
        {
            // The directory checked the offset: a reader over another stream is the only way here.
            return PersistLookupStatus.NotInDirectory;
        }

        entry = new Entry(KindOf(header.Type), offset);
        _entries.Add(persistId, entry);
        return PersistLookupStatus.Found;
    }

    private void Report(uint persistId, PersistObjectRecordKind expected, long? offset, string key)
    {
        if (!_reporter.IsEnabled(DiagnosticDescriptors.InvalidPersistDirectoryEntryOrPersist))
        {
            return;
        }

        _reporter.Report(
            DiagnosticDescriptors.InvalidPersistDirectoryEntryOrPersist,
            new DiagnosticLocation(PartName: PptStreamSet.PowerPointDocumentName, ByteOffset: offset),
            default,
            string.Create(CultureInfo.InvariantCulture, $"{key} persistId={persistId} expected={(int)expected}"));
    }

    private sealed class Entry
    {
        internal Entry(PersistObjectRecordKind kind, long offset)
        {
            Kind = kind;
            Offset = offset;
        }

        internal PersistObjectRecordKind Kind { get; }

        internal long Offset { get; }

        internal RecordEntry? Record { get; set; }
    }
}

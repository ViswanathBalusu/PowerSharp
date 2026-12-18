// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Progress;
using PowerSharp.Security;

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
    /// object over (FR-PPT-027): the store has no <see cref="IPptPersistDecryptor"/>. Nothing was reported.
    /// </summary>
    Encrypted,
}

/// <summary>One persist object found by <see cref="PersistObjectStore.TryGet"/>.</summary>
/// <param name="PersistId">The persist identifier.</param>
/// <param name="Kind">The kind of the object; exactly one flag of <see cref="PersistObjectRecordKind"/>.</param>
/// <param name="Offset">The offset of the object's record header in the <c>PowerPoint Document</c> stream.</param>
/// <param name="Record">
/// The top-level record of the object, as <paramref name="Reader"/> walked it; use <see cref="RecordReader.Children"/> of
/// <paramref name="Reader"/> to parse it.
/// </param>
/// <param name="Reader">
/// The reader that <paramref name="Record"/> belongs to. For an object that was not encrypted it is the reader of the stream and
/// <c>Record.Offset</c> equals <paramref name="Offset"/>; for an object that a decryptor decrypted it is a reader over the plaintext of
/// that one object, whose offsets start at 0 (so <c>Record.Offset</c> is 0 and the offsets of its children are relative to the object).
/// </param>
internal readonly record struct PersistObject(uint PersistId, PersistObjectRecordKind Kind, long Offset, RecordEntry Record, RecordReader Reader);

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
/// <c>encryptSessionPersistIdRef</c> can be classified without a decryptor. Without an <see cref="IPptPersistDecryptor"/> every other
/// identifier answers <see cref="PersistLookupStatus.Encrypted"/>.
/// </para>
/// <para>
/// With a decryptor the store is the hand-off of FR-PPT-027. The file is encrypted when the <c>headerToken</c> of the <c>Current User</c>
/// stream says so or the newest user edit has <c>encryptSessionPersistIdRef</c> (<see cref="IsEncrypted"/>, known from the directory before
/// any persist object is read). <see cref="OpenEncryptionSession"/> is the explicit step of the load pipeline (spec 22 section 6.1, step 4);
/// every other access to an encrypted file does it first when it has not been done. It reads the session object, which is not encrypted,
/// rejects a scheme other than RC4 CryptoAPI (PS3207, <see cref="EncryptedContainerDetector.ClassifyCryptSession"/>) and a session that is
/// missing or too short to hold its version (PS3208), and calls <see cref="IPptPersistDecryptor.OpenSession"/>, which finds and verifies
/// the password. Only after that does any other persist object go to <see cref="IPptPersistDecryptor.DecryptPersistObject"/>, one object
/// at a time on its first access: the plaintext is kept with the object, classified by its decrypted header and walked on demand like a
/// plain one (<see cref="PersistObject.Reader"/>). Without a decryptor, <see cref="OpenEncryptionSession"/> throws
/// <see cref="EncryptedDocumentException"/>, which is what a load without a password gets.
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
    private readonly IPptPersistDecryptor? _decryptor;
    private readonly PptLimits _limits;
    private readonly CancellationCheckpoint _cancellation;
    private readonly Dictionary<uint, Entry> _entries = [];
    private bool _sessionOpen;

    /// <summary>Initializes a store over the stream and the directory built from it.</summary>
    /// <param name="reader">The record reader over the <c>PowerPoint Document</c> stream the directory was built from.</param>
    /// <param name="directory">The persist directory.</param>
    /// <param name="reporter">The reporter of the load operation, for PS2203, PS3207 and PS3208.</param>
    /// <param name="decryptor">
    /// The decryptor of an encrypted file (FR-PPT-027), or <see langword="null"/> when none is available; the caller keeps its ownership.
    /// It is not used when the file is not encrypted.
    /// </param>
    /// <param name="limits">The limits of the load for the readers over decrypted objects; <see cref="PptLimits.Default"/> when <see langword="null"/>.</param>
    /// <param name="cancellation">
    /// The checkpoint of the load operation, looked at once for every persist object on its first access (FR-PPT-434); the default
    /// checkpoint watches nothing.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/>, <paramref name="directory"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="limits"/> is invalid (see <see cref="PptLimits.Validate"/>).</exception>
    internal PersistObjectStore(
        RecordReader reader,
        PersistDirectory directory,
        DiagnosticsReporter reporter,
        IPptPersistDecryptor? decryptor = null,
        PptLimits? limits = null,
        CancellationCheckpoint cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(reporter);
        limits ??= PptLimits.Default;
        limits.Validate();
        _reader = reader;
        _directory = directory;
        _reporter = reporter;
        _decryptor = decryptor;
        _limits = limits;
        _cancellation = cancellation;
    }

    /// <summary>Gets the directory the store reads.</summary>
    internal PersistDirectory Directory => _directory;

    /// <summary>
    /// Gets a value indicating whether the presentation is encrypted: the <c>headerToken</c> of the <c>Current User</c> stream says so, or
    /// the newest edit carries <c>encryptSessionPersistIdRef</c> (FR-PPT-027). Known before any persist object is read.
    /// </summary>
    internal bool IsEncrypted => _directory.IsEncrypted;

    /// <summary>Gets the number of user edits the file holds, for <c>LoadReport</c> and <c>DeckView</c> (<c>ppt.userEdits</c>, FR-PPT-028).</summary>
    internal int UserEditCount => _directory.UserEditCount;

    /// <summary>Gets a value indicating whether the decryptor opened the encryption session (the password was found and verified).</summary>
    internal bool IsSessionOpen => _sessionOpen;

    /// <summary>Gets the number of persist objects that were handed to <see cref="IPptPersistDecryptor.DecryptPersistObject"/>.</summary>
    internal int DecryptedCount { get; private set; }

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
            // A decrypted object has its own reader, whose source is the plaintext of that object alone.
            RecordReader.RecordWalk walk = entry.Reader.Walk(entry.Reader == _reader ? entry.Offset : 0, entry.Reader.Length);
            if (!walk.MoveNext())
            {
                // The header was peeked a moment ago, so this cannot happen for a reader over the same stream; stay safe anyway.
                return PersistLookupStatus.NotInDirectory;
            }

            record = walk.Current;
            entry.Record = record;
            ParsedCount++;
        }

        persistObject = new PersistObject(persistId, entry.Kind, entry.Offset, record, entry.Reader);
        return PersistLookupStatus.Found;
    }

    /// <summary>
    /// Opens the encryption session of an encrypted file: the explicit step of the load pipeline that comes after the persist directory is
    /// built and before any persist object other than the session is parsed (spec 22 section 6.1, step 4; FR-PPT-027). It does nothing when
    /// the file is not encrypted or the session is open already.
    /// </summary>
    /// <exception cref="EncryptedDocumentException">The file is encrypted and the store has no decryptor, or the decryptor found no password.</exception>
    /// <exception cref="InvalidPasswordException">The decryptor rejected the password.</exception>
    /// <exception cref="UnsupportedFormatException">The session names an encryption scheme other than RC4 CryptoAPI (PS3207).</exception>
    /// <exception cref="CorruptDocumentException">The newest edit names no usable session, or the session is too short (PS3208).</exception>
    internal void OpenEncryptionSession()
    {
        if (!_directory.IsEncrypted || _sessionOpen)
        {
            return;
        }

        if (_decryptor is null)
        {
            ThrowNoDecryptor();
        }

        OpenSession(_decryptor);
    }

    private void OpenSession(IPptPersistDecryptor decryptor)
    {
        uint sessionId = _directory.CurrentEdit.EncryptSessionPersistIdRef ?? 0;
        if (sessionId == 0)
        {
            ThrowSessionDamaged("The presentation is encrypted but its newest user edit names no encryption session.", null);
        }

        // The session is not encrypted, so it is read like any persist object. A reference that is not a session is reported as PS2203 too.
        if (TryGet(sessionId, PersistObjectRecordKind.CryptSession, out PersistObject session) != PersistLookupStatus.Found)
        {
            ThrowSessionDamaged("The encryption session of the presentation is missing or is not a CryptSession10Container.", null);
        }

        ReadOnlySequence<byte> body = session.Reader.Body(session.Record);
        if (body.Length < EncryptedContainerDetector.EncryptionInfoHeadLength)
        {
            ThrowSessionDamaged("The encryption session of the presentation is too short to hold its version and flags.", session.Offset);
        }

        Span<byte> head = stackalloc byte[EncryptedContainerDetector.EncryptionInfoHeadLength];
        body.Slice(0, head.Length).CopyTo(head);
        ushort major = BinaryPrimitives.ReadUInt16LittleEndian(head);
        ushort minor = BinaryPrimitives.ReadUInt16LittleEndian(head[sizeof(ushort)..]);
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(head[(2 * sizeof(ushort))..]);
        EncryptedContainerInfo scheme = EncryptedContainerDetector.ClassifyCryptSession(major, minor, flags);
        EncryptedContainerDetector.ThrowIfRejected(scheme, _reporter);

        decryptor.OpenSession(new PptEncryptionSession(sessionId, session.Offset, body, scheme));
        _sessionOpen = true;
    }

    [DoesNotReturn]
    private void ThrowNoDecryptor()
    {
        // The registry has no code of its own for a missing password; the code of the password resolution is the one the loaders use.
        const string Message = "The presentation is encrypted and no password was given.";
        var location = new DiagnosticLocation(PartName: PptStreamSet.PowerPointDocumentName);
        var diagnostic = new Diagnostic
        {
            Code = PasswordResolution.FailureCode,
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.Security,
            Message = Message,
            Location = location,
        };
        _reporter.ReportAndThrow(diagnostic, new EncryptedDocumentException(PasswordResolution.FailureCode, Message, location));
    }

    [DoesNotReturn]
    private void ThrowSessionDamaged(string message, long? offset)
    {
        PptErrors.ThrowCorrupt(
            _reporter,
            DiagnosticDescriptors.InvalidEncryptionParametersOrStructure,
            message,
            PptStreamSet.PowerPointDocumentName,
            offset,
            "CryptSession10Container");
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

        // FR-PPT-434: once per persist object, on its first access (the later accesses are answered from the entry above).
        _cancellation.Check();

        if (_directory.IsEncrypted && persistId != _directory.CurrentEdit.EncryptSessionPersistIdRef)
        {
            if (_decryptor is null)
            {
                return PersistLookupStatus.Encrypted;
            }

            return ClassifyEncrypted(_decryptor, persistId, offset, out entry);
        }

        if (!_reader.TryPeekHeader(offset, out RecordHeader header))
        {
            // The directory checked the offset: a reader over another stream is the only way here.
            return PersistLookupStatus.NotInDirectory;
        }

        entry = new Entry(KindOf(header.Type), offset, _reader);
        _entries.Add(persistId, entry);
        return PersistLookupStatus.Found;
    }

    // Hands one encrypted persist object to the decryptor, after the session is open, and classifies the plaintext (FR-PPT-027, FR-PPT-030).
    private PersistLookupStatus ClassifyEncrypted(IPptPersistDecryptor decryptor, uint persistId, long offset, out Entry? entry)
    {
        OpenEncryptionSession();

        ReadOnlySequence<byte> encrypted = _reader.Tail(offset);
        ReadOnlyMemory<byte> plain = decryptor.DecryptPersistObject(persistId, encrypted);
        DecryptedCount++;
        if (plain.Length > encrypted.Length)
        {
            // A decryptor never returns more than it was given; cut what is not in the stream so that no reader sees invented bytes.
            plain = plain[..(int)encrypted.Length];
        }

        var reader = new RecordReader(new ReadOnlySequence<byte>(plain), _reporter, PptStreamSet.PowerPointDocumentName, _limits, _cancellation);
        PersistObjectRecordKind kind = reader.TryPeekHeader(0, out RecordHeader header) ? KindOf(header.Type) : PersistObjectRecordKind.None;
        entry = new Entry(kind, offset, reader);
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
        internal Entry(PersistObjectRecordKind kind, long offset, RecordReader reader)
        {
            Kind = kind;
            Offset = offset;
            Reader = reader;
        }

        internal PersistObjectRecordKind Kind { get; }

        internal long Offset { get; }

        /// <summary>The reader the record is read from: the reader of the stream, or one over the plaintext of a decrypted object.</summary>
        internal RecordReader Reader { get; }

        internal RecordEntry? Record { get; set; }
    }
}

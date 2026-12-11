// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Persist;

/// <summary>
/// Why the user-edit chain that starts at an offset gives no usable persist directory. The caller treats every value other than
/// <see cref="None"/> as an invalid <c>offsetToCurrentEdit</c> and applies the recovery scan of FR-PPT-026 (PS2201) or throws
/// <see cref="CorruptDocumentException"/>.
/// </summary>
internal enum PersistDirectoryError
{
    /// <summary>The directory was built.</summary>
    None = 0,

    /// <summary>No usable <c>UserEditAtom</c> starts at the offset of the newest edit, or the offset is 0 (FR-PPT-020).</summary>
    InvalidCurrentEdit,

    /// <summary>The <c>offsetPersistDirectory</c> of the newest edit does not point at a <c>PersistDirectoryAtom</c> (<c>recType</c> 0x1772).</summary>
    InvalidCurrentPersistDirectory,

    /// <summary>
    /// The directory has no valid entry for the <c>docPersistIdRef</c> of the newest edit, or (in a file that is not encrypted) the record
    /// there is not a <c>DocumentContainer</c> (FR-PPT-024).
    /// </summary>
    DocumentNotFound,
}

/// <summary>
/// The persist object directory of a PPT file (FR-PPT-021 to FR-PPT-024, FR-PPT-029): for each persist identifier, the offset in the
/// <c>PowerPoint Document</c> stream of its newest version, built by walking the user-edit chain from the newest edit to the oldest.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="TryBuild"/> follows the algorithm of spec 22 section 6.2. It reads the <c>UserEditAtom</c> at the offset of the newest edit,
/// then each one that <c>offsetLastEdit</c> names until <c>offsetLastEdit</c> is 0. The <c>PersistDirectoryAtom</c> of each edit is a
/// sequence of <c>PersistDirectoryEntry</c> structures (a 4-byte word whose low 20 bits are <c>persistId</c> and whose high 12 bits are
/// <c>cPersist</c>, then <c>cPersist</c> 4-byte offsets for the identifiers <c>persistId</c> to <c>persistId + cPersist - 1</c>). An
/// identifier that a newer edit already gave a valid offset keeps it, so the newest entry wins and the objects of superseded entries are
/// never read or preserved (FR-PPT-029).
/// </para>
/// <para>
/// Damage is handled the way chapter 22 describes. An offset that was visited before (a cycle) or a chain longer than
/// <see cref="PptLimits.MaxUserEdits"/> stops the walk with the directory built so far and PS2202 (FR-PPT-022). An entry whose offset
/// leaves no room for a record header in the stream, or (when the file is not encrypted) whose record type is not one that [MS-PPT] or
/// [MS-ODRAW] lets lie at the top level of a stream, is ignored with PS2203 (FR-PPT-023), so an older valid entry for the identifier may
/// still be used, as the algorithm of section 6.2 says. In an encrypted file the record headers of the persist objects are encrypted too,
/// so their offsets are checked against the stream only. An identifier that one persist directory lists twice keeps its first offset and
/// the repeat is ignored with PS2203. An older edit whose <c>offsetPersistDirectory</c> does not point at a <c>PersistDirectoryAtom</c>
/// adds nothing and an <c>offsetLastEdit</c> that does not point at a <c>UserEditAtom</c> ends the walk, each with PS2203. An entry that the
/// atom holds only in part is skipped with PS2204. The newest edit must be readable and must have a persist directory, and the document
/// must resolve through its <c>docPersistIdRef</c>: otherwise the method fails with a <see cref="PersistDirectoryError"/> so that the
/// caller can recover (FR-PPT-026). A <c>docPersistIdRef</c> other than 1 is accepted with PS2206 (FR-PPT-024).
/// </para>
/// <para>
/// Nothing is allocated from a length or count of the file: entries are read one at a time from the record body, the directory grows by
/// one entry per valid identifier and stops the load with <see cref="ResourceLimitExceededException"/> at
/// <see cref="PptLimits.MaxPersistObjects"/>, and the set of visited offsets is bounded by <see cref="PptLimits.MaxUserEdits"/>. The walk
/// checks for cancellation once per user edit (FR-PPT-434). The directory is immutable after it is built, and its identifiers are kept in
/// ascending order so that every enumeration is deterministic.
/// </para>
/// </remarks>
internal sealed class PersistDirectory
{
    private const int PersistIdBits = 20;
    private const uint PersistIdMask = (1u << PersistIdBits) - 1;
    private const int EntryHeaderSize = sizeof(uint);
    private const int OffsetSize = sizeof(uint);

    private readonly uint[] _persistIds;
    private readonly uint[] _offsets;

    private PersistDirectory(uint[] persistIds, uint[] offsets, UserEditAtom currentEdit, int userEditCount, bool isEncrypted, long documentOffset)
    {
        _persistIds = persistIds;
        _offsets = offsets;
        CurrentEdit = currentEdit;
        UserEditCount = userEditCount;
        IsEncrypted = isEncrypted;
        DocumentOffset = documentOffset;
    }

    /// <summary>Gets the newest <c>UserEditAtom</c>: the one at the offset the walk started from.</summary>
    internal UserEditAtom CurrentEdit { get; }

    /// <summary>Gets the number of user edits that the walk read, the newest included (FR-PPT-028).</summary>
    internal int UserEditCount { get; }

    /// <summary>
    /// Gets a value indicating whether the presentation is encrypted: the <c>headerToken</c> of the <c>Current User</c> stream says so, or the
    /// newest edit carries <c>encryptSessionPersistIdRef</c> (FR-PPT-027).
    /// </summary>
    internal bool IsEncrypted { get; }

    /// <summary>Gets the persist identifier of the <c>DocumentContainer</c>: the <c>docPersistIdRef</c> of the newest edit (FR-PPT-024).</summary>
    internal uint DocumentPersistId => CurrentEdit.DocPersistIdRef;

    /// <summary>Gets the offset of the <c>DocumentContainer</c> in the <c>PowerPoint Document</c> stream (FR-PPT-024).</summary>
    internal long DocumentOffset { get; }

    /// <summary>Gets the number of persist identifiers in the directory.</summary>
    internal int Count => _persistIds.Length;

    /// <summary>Gets the persist identifiers of the directory in ascending order.</summary>
    internal ReadOnlySpan<uint> PersistIds => _persistIds;

    /// <summary>Gets the offset of the newest valid version of a persist object.</summary>
    /// <param name="persistId">The persist identifier.</param>
    /// <param name="offset">The offset of the record header in the <c>PowerPoint Document</c> stream, or 0 when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the directory has the identifier.</returns>
    internal bool TryGetOffset(uint persistId, out long offset)
    {
        int index = Array.BinarySearch(_persistIds, persistId);
        if (index < 0)
        {
            offset = 0;
            return false;
        }

        offset = _offsets[index];
        return true;
    }

    /// <summary>Walks the user-edit chain from the newest edit and builds the persist object directory (spec 22 section 6.2).</summary>
    /// <param name="reader">The record reader over the <c>PowerPoint Document</c> stream.</param>
    /// <param name="currentEditOffset">
    /// The offset of the newest <c>UserEditAtom</c>: <c>CurrentUserAtom.offsetToCurrentEdit</c>, or a candidate of the recovery scan.
    /// </param>
    /// <param name="encryptedHeaderToken">Whether the <c>headerToken</c> of the <c>Current User</c> stream marks the file as encrypted.</param>
    /// <param name="reporter">The reporter of the load operation, for PS2202, PS2203, PS2204 and PS2206.</param>
    /// <param name="limits">The limits of the load; <see cref="PptLimits.Default"/> when <see langword="null"/>.</param>
    /// <param name="cancellationToken">The token of the load operation, checked once per user edit.</param>
    /// <param name="directory">The directory, or <see langword="null"/> when the method returns <see langword="false"/>.</param>
    /// <param name="error">Why no directory was built, or <see cref="PersistDirectoryError.None"/>.</param>
    /// <returns><see langword="true"/> when the directory was built and the document container resolves.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="limits"/> is invalid (see <see cref="PptLimits.Validate"/>).</exception>
    /// <exception cref="ResourceLimitExceededException">The directory would hold more than <see cref="PptLimits.MaxPersistObjects"/> identifiers, or the reader's record limit is exceeded.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    internal static bool TryBuild(
        RecordReader reader,
        long currentEditOffset,
        bool encryptedHeaderToken,
        DiagnosticsReporter reporter,
        PptLimits? limits,
        CancellationToken cancellationToken,
        [NotNullWhen(true)] out PersistDirectory? directory,
        out PersistDirectoryError error)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(reporter);
        limits ??= PptLimits.Default;
        limits.Validate();
        directory = null;

        cancellationToken.ThrowIfCancellationRequested();
        if (currentEditOffset == 0 || !UserEditAtom.TryRead(reader, currentEditOffset, reporter, out UserEditAtom? currentEdit, out _))
        {
            error = PersistDirectoryError.InvalidCurrentEdit;
            return false;
        }

        var builder = new Builder(reader, reporter, limits, encryptedHeaderToken || currentEdit.HasEncryptSession);
        if (!builder.TryAddEdit(currentEdit, editIndex: 0))
        {
            error = PersistDirectoryError.InvalidCurrentPersistDirectory;
            return false;
        }

        int edits = 1;
        var visited = new HashSet<long> { currentEditOffset };
        long offset = currentEdit.OffsetLastEdit;
        while (offset != 0)
        {
            if (edits >= limits.MaxUserEdits || !visited.Add(offset))
            {
                // A cycle and a chain longer than the limit end the same way: the edits read so far make the directory (FR-PPT-022).
                Report(reporter, DiagnosticDescriptors.UserEditChainCycleOrOverflow, offset, "offsetLastEdit");
                break;
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (!UserEditAtom.TryRead(reader, offset, reporter, out UserEditAtom? edit, out _))
            {
                Report(reporter, DiagnosticDescriptors.InvalidPersistDirectoryEntryOrPersist, offset, "offsetLastEdit");
                break;
            }

            if (!builder.TryAddEdit(edit, edits))
            {
                Report(reporter, DiagnosticDescriptors.InvalidPersistDirectoryEntryOrPersist, edit.OffsetPersistDirectory, "offsetPersistDirectory");
            }

            edits++;
            offset = edit.OffsetLastEdit;
        }

        if (currentEdit.DocPersistIdRef != UserEditAtom.ExpectedDocPersistIdRef)
        {
            Report(reporter, DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate, currentEdit.Offset, "docPersistIdRef");
        }

        if (!builder.TryResolveDocument(currentEdit.DocPersistIdRef, out long documentOffset))
        {
            error = PersistDirectoryError.DocumentNotFound;
            return false;
        }

        builder.ToArrays(out uint[] persistIds, out uint[] offsets);
        directory = new PersistDirectory(persistIds, offsets, currentEdit, edits, builder.IsEncrypted, documentOffset);
        error = PersistDirectoryError.None;
        return true;
    }

    private static void Report(DiagnosticsReporter reporter, DiagnosticDescriptor descriptor, long offset, string key)
    {
        if (reporter.IsEnabled(descriptor))
        {
            reporter.Report(
                descriptor,
                new DiagnosticLocation(PartName: PptStreamSet.PowerPointDocumentName, ByteOffset: offset),
                default,
                string.Create(CultureInfo.InvariantCulture, $"{key}@{offset}"));
        }
    }

    /// <summary>The directory while the chain is walked: each identifier with its offset and the edit that gave it.</summary>
    private sealed class Builder
    {
        private readonly RecordReader _reader;
        private readonly DiagnosticsReporter _reporter;
        private readonly PptLimits _limits;
        private readonly Dictionary<uint, (uint Offset, int Edit)> _entries = [];

        internal Builder(RecordReader reader, DiagnosticsReporter reporter, PptLimits limits, bool isEncrypted)
        {
            _reader = reader;
            _reporter = reporter;
            _limits = limits;
            IsEncrypted = isEncrypted;
        }

        internal bool IsEncrypted { get; }

        // Reads the PersistDirectoryAtom of an edit and adds the identifiers that no newer edit has. Returns false when there is no atom.
        internal bool TryAddEdit(UserEditAtom edit, int editIndex)
        {
            long atomOffset = edit.OffsetPersistDirectory;
            if (!_reader.TryPeekHeader(atomOffset, out RecordHeader peeked) || peeked.Type != (ushort)RecordType.PersistDirectoryAtom)
            {
                return false;
            }

            RecordReader.RecordWalk walk = _reader.Walk(atomOffset, _reader.Length);
            _ = walk.MoveNext();
            RecordEntry record = walk.Current;
            _ = _reader.CheckVersionAndInstance(record, 0, 0);

            var body = new SequenceReader<byte>(_reader.Body(record));
            while (body.Remaining >= EntryHeaderSize)
            {
                long entryOffset = record.BodyOffset + body.Consumed;
                _ = body.TryReadLittleEndian(out int word);
                uint persistId = (uint)word & PersistIdMask;
                int count = (int)((uint)word >> PersistIdBits);
                if (body.Remaining < (long)count * OffsetSize)
                {
                    // The entry announces more offsets than the atom holds: the atom is shorter than its structure (FR-PPT-013).
                    ReportShort(entryOffset);
                    return true;
                }

                for (int i = 0; i < count; i++)
                {
                    long offsetPosition = record.BodyOffset + body.Consumed;
                    _ = body.TryReadLittleEndian(out int objectOffset);
                    Add(persistId + (uint)i, (uint)objectOffset, editIndex, offsetPosition);
                }
            }

            if (body.Remaining > 0)
            {
                ReportShort(record.BodyOffset + body.Consumed);
            }

            return true;
        }

        // The document resolves through docPersistIdRef; in a file that is not encrypted the record there must be a DocumentContainer.
        internal bool TryResolveDocument(uint documentPersistId, out long documentOffset)
        {
            documentOffset = 0;
            if (!_entries.TryGetValue(documentPersistId, out (uint Offset, int Edit) entry))
            {
                return false;
            }

            if (!IsEncrypted && (!_reader.TryPeekHeader(entry.Offset, out RecordHeader header) || header.Type != (ushort)RecordType.Document))
            {
                Report(_reporter, DiagnosticDescriptors.InvalidPersistDirectoryEntryOrPersist, entry.Offset, "docPersistIdRef");
                return false;
            }

            documentOffset = entry.Offset;
            return true;
        }

        internal void ToArrays(out uint[] persistIds, out uint[] offsets)
        {
            persistIds = new uint[_entries.Count];
            _entries.Keys.CopyTo(persistIds, 0);
            Array.Sort(persistIds);
            offsets = new uint[persistIds.Length];
            for (int i = 0; i < persistIds.Length; i++)
            {
                offsets[i] = _entries[persistIds[i]].Offset;
            }
        }

        private void Add(uint persistId, uint objectOffset, int editIndex, long entryPosition)
        {
            if (_entries.TryGetValue(persistId, out (uint Offset, int Edit) existing))
            {
                // A newer edit gave the identifier a valid offset: this entry is superseded and ignored (FR-PPT-029). The same persist
                // directory listing it twice is damage, and the first offset is kept.
                if (existing.Edit == editIndex)
                {
                    Report(_reporter, DiagnosticDescriptors.InvalidPersistDirectoryEntryOrPersist, entryPosition, "duplicate");
                }

                return;
            }

            if (!IsValidObjectOffset(objectOffset))
            {
                Report(_reporter, DiagnosticDescriptors.InvalidPersistDirectoryEntryOrPersist, entryPosition, "offset");
                return;
            }

            if (_entries.Count >= _limits.MaxPersistObjects)
            {
                PptLimits.Require(
                    _reporter,
                    PptLimits.PersistObjectsId,
                    _limits.MaxPersistObjects,
                    _entries.Count + 1L,
                    new DiagnosticLocation(PartName: PptStreamSet.PowerPointDocumentName, ByteOffset: entryPosition));
            }

            _entries.Add(persistId, (objectOffset, editIndex));
        }

        // FR-PPT-023: the offset must leave room for a record header, and the header must be one that may start a persist object. The
        // header of an encrypted persist object is encrypted, so only the bounds are checked then.
        private bool IsValidObjectOffset(uint objectOffset)
        {
            if (!_reader.TryPeekHeader(objectOffset, out RecordHeader header))
            {
                return false;
            }

            return IsEncrypted
                || (RecordTypeTable.TryGet(header.Type, out RecordTypeInfo info) && info.IsAllowedIn(RecordTypeTable.RootParent));
        }

        private void ReportShort(long offset)
        {
            Report(_reporter, DiagnosticDescriptors.RecordLengthExceedsItsParent, offset, "persistDirectoryEntry");
        }
    }
}

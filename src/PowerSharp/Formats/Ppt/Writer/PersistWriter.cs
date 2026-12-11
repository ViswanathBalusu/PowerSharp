// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// The kinds of persist object that get a persist identifier after the document container, in the order in which FR-PPT-312 allocates
/// them. The numeric order is the allocation order: every identifier of a kind is smaller than every identifier of the next kind.
/// </summary>
internal enum PersistObjectKind
{
    /// <summary>A main master, content master or title master (zero or more).</summary>
    Master = 1,

    /// <summary>The notes master (at most one).</summary>
    NotesMaster,

    /// <summary>The handout master (at most one).</summary>
    HandoutMaster,

    /// <summary>A slide (zero or more).</summary>
    Slide,

    /// <summary>A notes slide (zero or more).</summary>
    Notes,

    /// <summary>An external object storage: an embedded OLE object, control or media blob (zero or more).</summary>
    ExternalObjectStorage,

    /// <summary>The VBA project storage (at most one).</summary>
    VbaStorage,

    /// <summary>The encryption session of an encrypted presentation (at most one, the last persist object).</summary>
    EncryptionSession,
}

/// <summary>Where <see cref="PersistWriter.Complete"/> put the single user edit of a PPT file.</summary>
/// <param name="PersistDirectoryOffset">The offset of the <c>PersistDirectoryAtom</c> in the <c>PowerPoint Document</c> stream.</param>
/// <param name="UserEditOffset">The offset of the <c>UserEditAtom</c>, which is the <c>offsetToCurrentEdit</c> of the <c>Current User</c> stream.</param>
/// <param name="PersistIdSeed">The <c>persistIdSeed</c> that was written: one more than the largest persist identifier.</param>
/// <param name="PersistObjectCount">The number of persist objects in the directory.</param>
/// <param name="RunCount">The number of <c>PersistDirectoryEntry</c> runs that the directory has.</param>
internal readonly record struct PersistWriteResult(
    uint PersistDirectoryOffset,
    uint UserEditOffset,
    uint PersistIdSeed,
    int PersistObjectCount,
    int RunCount);

/// <summary>
/// Allocates the persist identifiers of a PPT file and writes its single user edit: the <c>PersistDirectoryAtom</c>, the
/// <c>UserEditAtom</c> and the <c>CurrentUserAtom</c> of the <c>Current User</c> stream (FR-PPT-311, FR-PPT-312, FR-PPT-314).
/// </summary>
/// <remarks>
/// <para>
/// The save pipeline of spec 22 section 6.8 uses it in three steps over the <see cref="RecordWriter"/> of the temporary
/// <c>PowerPoint Document</c> blob. First <see cref="Allocate"/> hands out the identifiers: the document container always has
/// <see cref="DocumentPersistId"/> (1), and the other objects follow in the order of <see cref="PersistObjectKind"/> (masters, notes
/// master, handout master, slides, notes, external object storages, VBA storage, encryption session), so the same model always gets the same
/// identifiers. Then, for each persist object in identifier order, <see cref="BeginObject"/> records the offset at which the object's
/// top-level record starts and the caller writes the record through the <see cref="RecordWriter"/>. At last <see cref="Complete"/> appends
/// the directory and the user edit and returns where they are.
/// </para>
/// <para>
/// The directory lists the identifiers 1 to N as <c>PersistDirectoryEntry</c> runs: a packed 32-bit value of the first <c>persistId</c>
/// (low 20 bits) and <c>cPersist</c> (high 12 bits) followed by <c>cPersist</c> offsets. A run holds at most 4095 entries, the largest
/// <c>cPersist</c>, so 5,000 objects take two runs. The <c>UserEditAtom</c> is 28 bytes, or 32 when the presentation has an encryption
/// session, whose identifier it then names; <c>offsetLastEdit</c> is 0 because the file has one user edit only, and <c>persistIdSeed</c>
/// is the largest identifier plus one.
/// </para>
/// <para>
/// Every offset is stored in 32 bits. A persist object, the directory or the user edit that would start above <see cref="uint.MaxValue"/>
/// stops the save with <see cref="ResourceLimitExceededException"/> (PS0511) naming <see cref="PersistOffsetId"/>; a persist object of
/// more than <see cref="int.MaxValue"/> bytes is refused by the <see cref="RecordWriter"/> before this check matters. The number of
/// persist objects is bounded by <see cref="PptLimits.MaxPersistObjects"/>, and never above 1,048,575, the largest 20-bit identifier.
/// </para>
/// <para>
/// Nothing in the output depends on the environment, the clock or the order of calls beyond the sequence described above. The user name
/// of the <c>CurrentUserAtom</c> is the "last modified by" property the caller passes to <see cref="BuildCurrentUser"/> (empty when it is
/// absent), never the name of the current user of the machine (FR-PPT-314). The writer is not thread-safe.
/// </para>
/// </remarks>
internal sealed class PersistWriter
{
    /// <summary>The persist identifier of the document container (<c>docPersistIdRef</c>, FR-PPT-311).</summary>
    internal const uint DocumentPersistId = 1;

    /// <summary>The most entries of one <c>PersistDirectoryEntry</c> run: <c>cPersist</c> has 12 bits (FR-PPT-312).</summary>
    internal const int MaxRunLength = 4095;

    /// <summary>The largest persist identifier: <c>persistId</c> has 20 bits.</summary>
    internal const uint MaxPersistId = 0xFFFFF;

    /// <summary>The <c>relVersion</c> that the writer states in the <c>CurrentUserAtom</c> (8 or 9 per [MS-PPT]).</summary>
    internal const uint RelVersion = 8;

    /// <summary>The size of a <c>UserEditAtom</c> body without <c>encryptSessionPersistIdRef</c>.</summary>
    internal const int UserEditBodyLength = 0x1C;

    /// <summary>The size of a <c>UserEditAtom</c> body with <c>encryptSessionPersistIdRef</c>.</summary>
    internal const int UserEditEncryptedBodyLength = 0x20;

    private const uint UserEditMajorVersion = 3;
    private const int PackedCountShift = 20;
    private const int OffsetSize = sizeof(uint);

    private static readonly Encoding s_ansiEncoding = CreateAnsiEncoding();

    private readonly RecordWriter _records;
    private readonly DiagnosticsReporter _reporter;
    private readonly string _partName;
    private readonly uint _maxPersistId;
    private readonly List<uint> _offsets = [];
    private uint _allocated = DocumentPersistId;
    private PersistObjectKind _lastKind;
    private uint? _encryptionSessionId;
    private bool _singleKindTaken;
    private bool _completed;

    /// <summary>Initializes a writer over the record writer of the <c>PowerPoint Document</c> blob.</summary>
    /// <param name="records">The record writer; the persist objects are written through it, and its <see cref="RecordWriter.Position"/> is the offset the directory stores.</param>
    /// <param name="reporter">The reporter of the save operation, for PS0511.</param>
    /// <param name="limits">The limits of the operation; <see cref="PptLimits.Default"/> when <see langword="null"/>.</param>
    /// <param name="partName">The stream path that locates diagnostics; <see cref="RecordWriter.DefaultPartName"/> when <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="records"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="limits"/> is invalid (see <see cref="PptLimits.Validate"/>).</exception>
    internal PersistWriter(RecordWriter records, DiagnosticsReporter reporter, PptLimits? limits = null, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(reporter);
        limits ??= PptLimits.Default;
        limits.Validate();
        _records = records;
        _reporter = reporter;
        _partName = partName ?? RecordWriter.DefaultPartName;
        _maxPersistId = (uint)Math.Min(limits.MaxPersistObjects, MaxPersistId);
    }

    /// <summary>Gets the identifier of the limit that a 32-bit stream offset above <see cref="uint.MaxValue"/> exceeds.</summary>
    internal static LimitId PersistOffsetId { get; } = new("MaxPersistOffset");

    /// <summary>Gets the number of persist identifiers allocated so far, including the document container's.</summary>
    internal int AllocatedCount => (int)_allocated;

    /// <summary>Gets the number of persist objects whose offset was recorded by <see cref="BeginObject"/>.</summary>
    internal int RegisteredCount => _offsets.Count;

    /// <summary>Allocates the next persist identifier (FR-PPT-312).</summary>
    /// <param name="kind">The kind of the object; kinds must be requested in the order of <see cref="PersistObjectKind"/>.</param>
    /// <returns>The identifier: one more than the previous one.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined kind.</exception>
    /// <exception cref="InvalidOperationException">The kind comes before one already allocated, a single-instance kind is allocated twice, the user edit was written, or a persist object was already registered.</exception>
    /// <exception cref="ResourceLimitExceededException">The presentation has more persist objects than <see cref="PptLimits.MaxPersistObjects"/> (PS0511).</exception>
    internal uint Allocate(PersistObjectKind kind)
    {
        if (kind is < PersistObjectKind.Master or > PersistObjectKind.EncryptionSession)
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind is not a persist object kind.");
        }

        RequireNotCompleted();
        if (_offsets.Count > 0)
        {
            throw new InvalidOperationException("The identifiers are allocated before the first persist object is written.");
        }

        if (kind < _lastKind)
        {
            throw new InvalidOperationException("Persist identifiers are allocated in the order masters, notes master, handout master, slides, notes, external objects, VBA storage and encryption session.");
        }

        bool single = kind is PersistObjectKind.NotesMaster or PersistObjectKind.HandoutMaster or PersistObjectKind.VbaStorage or PersistObjectKind.EncryptionSession;
        if (single && kind == _lastKind && _singleKindTaken)
        {
            throw new InvalidOperationException("A presentation has at most one object of this kind.");
        }

        uint id = _allocated + 1;
        PptLimits.Require(_reporter, PptLimits.PersistObjectsId, _maxPersistId, id, new DiagnosticLocation(PartName: _partName));
        _allocated = id;
        _singleKindTaken = single;
        _lastKind = kind;
        if (kind == PersistObjectKind.EncryptionSession)
        {
            _encryptionSessionId = id;
        }

        return id;
    }

    /// <summary>
    /// Records that the persist object with the given identifier starts at the current position of the record writer. The caller writes the
    /// top-level record of the object next. The objects are registered in identifier order (1, 2, 3 and so on), which is the order in which
    /// the save pipeline serializes them.
    /// </summary>
    /// <param name="persistId">The identifier; it must be the next one that was not registered yet and it must have been allocated.</param>
    /// <returns>The offset of the object in the <c>PowerPoint Document</c> stream.</returns>
    /// <exception cref="InvalidOperationException">The identifier is not the next one in order or was not allocated, the previous object wrote nothing, a record is open, or the user edit was written.</exception>
    /// <exception cref="ResourceLimitExceededException">The offset is above <see cref="uint.MaxValue"/> (PS0511).</exception>
    internal long BeginObject(uint persistId)
    {
        RequireNotCompleted();
        RequireNoOpenRecord();
        if (persistId != _offsets.Count + 1 || persistId > _allocated)
        {
            throw new InvalidOperationException("Persist objects are written in identifier order, each identifier once and only after it was allocated.");
        }

        long offset = _records.Position;
        if (_offsets.Count > 0 && offset == _offsets[^1])
        {
            throw new InvalidOperationException("The previous persist object wrote no record.");
        }

        _offsets.Add(CheckOffset(offset));
        return offset;
    }

    /// <summary>
    /// Writes the <c>PersistDirectoryAtom</c> and the <c>UserEditAtom</c> that follow the persist objects (FR-PPT-311) and returns where they
    /// are.
    /// </summary>
    /// <param name="lastSlideIdRef"><c>lastSlideIdRef</c>: the slide identifier (the <c>slideId</c> of the slide list, 256 or more) of the slide last viewed, or 0 when there is none.</param>
    /// <param name="lastView"><c>lastView</c>: the <c>ViewTypeEnum</c> value of the view last used (1, slide view, for a new presentation).</param>
    /// <returns>The offsets of the two atoms and the values that were written.</returns>
    /// <exception cref="InvalidOperationException">An identifier was allocated and not written, the last object wrote no record, a record is open, or the user edit was already written.</exception>
    /// <exception cref="ResourceLimitExceededException">An offset is above <see cref="uint.MaxValue"/> (PS0511).</exception>
    internal PersistWriteResult Complete(uint lastSlideIdRef, ushort lastView)
    {
        RequireNotCompleted();
        RequireNoOpenRecord();
        if (_offsets.Count != _allocated)
        {
            throw new InvalidOperationException("Every allocated persist identifier must be written before the directory.");
        }

        long directoryPosition = _records.Position;
        if (directoryPosition == _offsets[^1])
        {
            throw new InvalidOperationException("The last persist object wrote no record.");
        }

        uint directoryOffset = CheckOffset(directoryPosition);
        (byte[] directory, int runs) = BuildDirectory();
        _records.WriteAtom((ushort)RecordType.PersistDirectoryAtom, directory);

        uint userEditOffset = CheckOffset(_records.Position);
        uint seed = _allocated + 1;
        _records.WriteAtom((ushort)RecordType.UserEditAtom, BuildUserEdit(lastSlideIdRef, lastView, directoryOffset, seed));
        _completed = true;
        return new PersistWriteResult(directoryOffset, userEditOffset, seed, (int)_allocated, runs);
    }

    /// <summary>
    /// Builds the <c>Current User</c> stream: one <c>CurrentUserAtom</c> that points at the user edit (FR-PPT-311, FR-PPT-314, SR-PPT-009).
    /// </summary>
    /// <param name="lastModifiedBy">The "last modified by" property of the presentation; <see langword="null"/> or empty when it is absent. It is cut to 255 characters, the most that <c>lenUserName</c> allows.</param>
    /// <param name="offsetToCurrentEdit">The offset of the <c>UserEditAtom</c>, <see cref="PersistWriteResult.UserEditOffset"/>.</param>
    /// <param name="encrypted"><see langword="true"/> to write the <c>headerToken</c> of an encrypted presentation (FR-PPT-027).</param>
    /// <returns>
    /// The bytes of the stream: the ANSI user name in code page 1252 with <c>?</c> for every character it cannot represent, and, when the
    /// name is not empty, the same name in UTF-16LE after <c>relVersion</c>.
    /// </returns>
    internal static byte[] BuildCurrentUser(string? lastModifiedBy, uint offsetToCurrentEdit, bool encrypted = false)
    {
        ReadOnlySpan<char> name = FitUserName(lastModifiedBy);
        int length = name.Length;
        int unicodeBytes = length * sizeof(char);
        int bodyLength = (int)CurrentUserAtom.Size + length + sizeof(uint) + unicodeBytes;
        byte[] bytes = new byte[RecordHeader.Size + bodyLength];
        Span<byte> data = bytes;

        BinaryPrimitives.WriteUInt16LittleEndian(data, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(data[2..], (ushort)RecordType.CurrentUserAtom);
        BinaryPrimitives.WriteUInt32LittleEndian(data[4..], (uint)bodyLength);
        BinaryPrimitives.WriteUInt32LittleEndian(data[8..], CurrentUserAtom.Size);
        BinaryPrimitives.WriteUInt32LittleEndian(data[12..], encrypted ? CurrentUserAtom.EncryptedHeaderToken : CurrentUserAtom.PlainHeaderToken);
        BinaryPrimitives.WriteUInt32LittleEndian(data[16..], offsetToCurrentEdit);
        BinaryPrimitives.WriteUInt16LittleEndian(data[20..], (ushort)length);
        BinaryPrimitives.WriteUInt16LittleEndian(data[22..], CurrentUserAtom.ExpectedDocFinalVersion);
        data[24] = CurrentUserAtom.ExpectedMajorVersion;
        data[25] = CurrentUserAtom.ExpectedMinorVersion;

        // Bytes 26 and 27 are the unused field and stay zero; the ANSI name starts at 28.
        Span<byte> ansi = data.Slice(28, length);
        Span<char> one = stackalloc char[1];
        for (int i = 0; i < length; i++)
        {
            one[0] = name[i];
            _ = s_ansiEncoding.GetBytes(one, ansi.Slice(i, 1));
        }

        int relVersionOffset = 28 + length;
        BinaryPrimitives.WriteUInt32LittleEndian(data[relVersionOffset..], RelVersion);
        Span<byte> unicode = data[(relVersionOffset + sizeof(uint))..];
        for (int i = 0; i < length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(unicode[(i * sizeof(char))..], name[i]);
        }

        return bytes;
    }

    // The name that lenUserName can carry: at most 255 UTF-16 code units, and a surrogate pair is never cut in half.
    private static ReadOnlySpan<char> FitUserName(string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return default;
        }

        int length = Math.Min(name.Length, CurrentUserAtom.MaxUserNameLength);
        if (length < name.Length && char.IsHighSurrogate(name[length - 1]))
        {
            length--;
        }

        return name.AsSpan(0, length);
    }

    private static Encoding CreateAnsiEncoding()
    {
        // Code page 1252 with a fixed replacement ('?'): the default of the provider maps to the "best fit" character, which would turn
        // some characters into look-alikes and not into the question mark that SR-PPT-009 requires.
        return CodePagesEncodingProvider.Instance.GetEncoding(1252, new EncoderReplacementFallback("?"), new DecoderReplacementFallback("?"))
            ?? Encoding.Latin1;
    }

    private (byte[] Bytes, int Runs) BuildDirectory()
    {
        int count = (int)_allocated;
        int runs = (count + MaxRunLength - 1) / MaxRunLength;
        byte[] bytes = new byte[checked((count + runs) * OffsetSize)];
        Span<byte> data = bytes;
        int next = 0;
        while (next < count)
        {
            int run = Math.Min(MaxRunLength, count - next);
            uint packed = (uint)(next + 1) | ((uint)run << PackedCountShift);
            BinaryPrimitives.WriteUInt32LittleEndian(data, packed);
            data = data[OffsetSize..];
            for (int i = 0; i < run; i++)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(data, _offsets[next + i]);
                data = data[OffsetSize..];
            }

            next += run;
        }

        return (bytes, runs);
    }

    private byte[] BuildUserEdit(uint lastSlideIdRef, ushort lastView, uint directoryOffset, uint seed)
    {
        int length = _encryptionSessionId.HasValue ? UserEditEncryptedBodyLength : UserEditBodyLength;
        byte[] bytes = new byte[length];
        Span<byte> data = bytes;
        BinaryPrimitives.WriteUInt32LittleEndian(data, lastSlideIdRef);

        // version (2 bytes, 0), minorVersion (0) and majorVersion (3) at 4..7; offsetLastEdit (0) at 8..11.
        data[7] = (byte)UserEditMajorVersion;
        BinaryPrimitives.WriteUInt32LittleEndian(data[12..], directoryOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(data[16..], DocumentPersistId);
        BinaryPrimitives.WriteUInt32LittleEndian(data[20..], seed);
        BinaryPrimitives.WriteUInt16LittleEndian(data[24..], lastView);

        // unused (2 bytes, 0) at 26..27.
        if (_encryptionSessionId is uint session)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(data[28..], session);
        }

        return bytes;
    }

    private uint CheckOffset(long offset)
    {
        PptLimits.Require(_reporter, PersistOffsetId, uint.MaxValue, offset, new DiagnosticLocation(PartName: _partName, ByteOffset: offset));
        return (uint)offset;
    }

    private void RequireNotCompleted()
    {
        if (_completed)
        {
            throw new InvalidOperationException("The user edit was written; a file has one.");
        }
    }

    private void RequireNoOpenRecord()
    {
        if (_records.OpenRecordCount != 0)
        {
            throw new InvalidOperationException("A record is open; a persist object is a complete top-level record.");
        }
    }
}

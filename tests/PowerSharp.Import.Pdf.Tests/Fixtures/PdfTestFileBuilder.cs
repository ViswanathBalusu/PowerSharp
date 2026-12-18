// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace PowerSharp.Import.Pdf.Tests.Fixtures;

/// <summary>The form of the cross-reference section that closes a revision (ISO 32000-2 sections 7.5.4, 7.5.8 and 7.5.8.4).</summary>
internal enum PdfXrefForm
{
    /// <summary>A classic <c>xref</c> table followed by <c>trailer</c> and a dictionary.</summary>
    Table,

    /// <summary>A cross-reference stream (<c>/Type /XRef</c>), whose dictionary is the trailer.</summary>
    Stream,

    /// <summary>A hybrid-reference section: a table whose trailer has <c>/XRefStm</c>, naming a stream that lists the compressed objects.</summary>
    Hybrid,
}

/// <summary>The bytes that end an entry of a classic table; the entry itself is 10 digits, a space, 5 digits, a space and <c>n</c> or <c>f</c>.</summary>
internal enum PdfXrefEntryStyle
{
    /// <summary>Space and line feed: the conforming 20-byte entry.</summary>
    SpaceLf,

    /// <summary>Space and carriage return: the other conforming 20-byte entry.</summary>
    SpaceCr,

    /// <summary>Carriage return and line feed: the third conforming 20-byte entry.</summary>
    CrLf,

    /// <summary>A line feed alone: a 19-byte entry that producers write by mistake.</summary>
    Lf,

    /// <summary>Space, carriage return and line feed: a 21-byte entry that producers write by mistake.</summary>
    SpaceCrLf,
}

/// <summary>What a cross-reference entry says about an object.</summary>
internal enum PdfEntryKind
{
    /// <summary>The object is free (type 0, or <c>f</c> in a table).</summary>
    Free,

    /// <summary>The object is at a byte offset (type 1, or <c>n</c> in a table).</summary>
    InUse,

    /// <summary>The object is in an object stream (type 2).</summary>
    Compressed,
}

/// <summary>The part an object plays in the file structure.</summary>
internal enum PdfObjectRole
{
    /// <summary>An ordinary object.</summary>
    Plain,

    /// <summary>An object stream (<c>/Type /ObjStm</c>).</summary>
    ObjectStream,

    /// <summary>A cross-reference stream (<c>/Type /XRef</c>), also the <c>/XRefStm</c> stream of a hybrid section.</summary>
    XrefStream,
}

/// <summary>
/// What a reader has to find for one object number: an entry of the cross-reference data, or after damage the result of scanning the file. Offsets are
/// file offsets of the bytes as they are in <see cref="PdfTestFile.Bytes"/>.
/// </summary>
internal sealed record PdfExpectedObject(int Number, int Generation, PdfEntryKind Kind)
{
    /// <summary>Gets the offset of the object number of <c>N G obj</c>; -1 unless the object is in use.</summary>
    public long Offset { get; init; } = -1;

    /// <summary>Gets the offset after the <c>endobj</c> keyword; -1 unless the object is in use.</summary>
    public long EndOffset { get; init; } = -1;

    /// <summary>Gets the number of the object stream that holds a compressed object; 0 otherwise.</summary>
    public int ObjectStreamNumber { get; init; }

    /// <summary>Gets the index of a compressed object in its object stream; -1 otherwise.</summary>
    public int IndexInObjectStream { get; init; } = -1;

    /// <summary>Gets the object number that follows a free entry in the free list (0 ends the list).</summary>
    public int NextFree { get; init; }

    /// <summary>Gets the part the object plays in the file structure.</summary>
    public PdfObjectRole Role { get; init; }

    /// <summary>Gets the text of the value as written: the dictionary for a stream; <see langword="null"/> for a free entry.</summary>
    public string? Body { get; init; }

    /// <summary>Gets the bytes of a stream as they are in the file (after any filter); <see langword="null"/> for other objects.</summary>
    public byte[]? StreamData { get; init; }

    /// <summary>Gets the bytes of a stream before the filter; <see langword="null"/> for other objects.</summary>
    public byte[]? OriginalData { get; init; }

    /// <summary>Gets the value of <c>/Length</c> as written; -1 for objects that are not streams.</summary>
    public long DeclaredLength { get; init; } = -1;

    /// <summary>Gets the index of the revision that wrote the object.</summary>
    public int Revision { get; init; }
}

/// <summary>An object stored in an object stream: its number, its index in the stream and the text of its value.</summary>
internal readonly record struct PdfMember(int Number, int Index, string Body);

/// <summary>An indirect object as it was written to the file: where its bytes are, for damage that works on the bytes.</summary>
internal sealed record PdfFileObject(
    int Number,
    int Generation,
    int Revision,
    PdfObjectRole Role,
    string Body,
    byte[]? StreamData,
    byte[]? OriginalData,
    long Offset,
    long EndObjOffset,
    long LengthValueOffset,
    long DeclaredLength,
    IReadOnlyList<PdfMember> Members)
{
    /// <summary>Gets the offset after the <c>endobj</c> keyword.</summary>
    public long EndOffset => EndObjOffset + 6;

    /// <summary>Returns the entry that an intact file's cross-reference data has for the object.</summary>
    public PdfExpectedObject ToExpected()
    {
        return new PdfExpectedObject(Number, Generation, PdfEntryKind.InUse)
        {
            Offset = Offset,
            EndOffset = EndOffset,
            Role = Role,
            Body = Body,
            StreamData = StreamData,
            OriginalData = OriginalData,
            DeclaredLength = DeclaredLength,
            Revision = Revision,
        };
    }

    /// <summary>Returns the entries of the objects that this object stream holds.</summary>
    public IEnumerable<PdfExpectedObject> MemberEntries()
    {
        foreach (PdfMember member in Members)
        {
            yield return new PdfExpectedObject(member.Number, 0, PdfEntryKind.Compressed)
            {
                ObjectStreamNumber = Number,
                IndexInObjectStream = member.Index,
                Body = member.Body,
                Revision = Revision,
            };
        }
    }

    /// <summary>Returns the object moved by a number of bytes.</summary>
    public PdfFileObject Shifted(long delta)
    {
        return this with
        {
            Offset = Offset + delta,
            EndObjOffset = EndObjOffset + delta,
            LengthValueOffset = LengthValueOffset < 0 ? -1 : LengthValueOffset + delta,
        };
    }
}

/// <summary>One cross-reference section with its trailer and <c>startxref</c>, as written: positions are physical, claims are what the bytes say.</summary>
internal sealed record PdfExpectedRevision(int Index, PdfXrefForm Form)
{
    /// <summary>Gets the offset of the <c>xref</c> keyword, or of the cross-reference stream object for <see cref="PdfXrefForm.Stream"/>.</summary>
    public long XrefOffset { get; init; }

    /// <summary>Gets the object number of the cross-reference stream: the section itself, or the <c>/XRefStm</c> stream of a hybrid section; 0 for a table.</summary>
    public int XrefStreamNumber { get; init; }

    /// <summary>Gets the offset of the <c>/XRefStm</c> stream of a hybrid section; -1 otherwise.</summary>
    public long XrefStmOffset { get; init; } = -1;

    /// <summary>Gets the value of <c>/Size</c>.</summary>
    public int Size { get; init; }

    /// <summary>Gets the value of <c>/Prev</c>, the offset of the previous section; -1 for the first revision.</summary>
    public long PreviousOffset { get; init; } = -1;

    /// <summary>Gets the offset that the <c>startxref</c> of the revision states; -1 when the keyword is gone.</summary>
    public long StartXrefValue { get; init; } = -1;

    /// <summary>Gets the offset of the <c>startxref</c> keyword; -1 when it is gone.</summary>
    public long StartXrefKeywordOffset { get; init; } = -1;

    /// <summary>Gets the offset of the first digit after <c>startxref</c>; -1 when the keyword is gone.</summary>
    public long StartXrefValueOffset { get; init; } = -1;

    /// <summary>Gets the number of digits after <c>startxref</c>.</summary>
    public int StartXrefValueWidth { get; init; }

    /// <summary>Gets the offset of the <c>trailer</c> keyword; -1 for <see cref="PdfXrefForm.Stream"/>, whose dictionary is the stream's.</summary>
    public long TrailerOffset { get; init; } = -1;

    /// <summary>Gets the offset after the trailer dictionary, or after the cross-reference stream object.</summary>
    public long TrailerEnd { get; init; }

    /// <summary>Gets the entries that the section states (for a hybrid section both the table and the stream), in object-number order.</summary>
    public IReadOnlyList<PdfExpectedObject> Entries { get; init; } = [];

    /// <summary>Gets the offset of each entry of the table, by object number (empty without a table).</summary>
    public IReadOnlyDictionary<int, long> TableEntryOffsets { get; init; } = new Dictionary<int, long>();

    /// <summary>Returns the revision moved by a number of bytes; claimed offsets are not changed.</summary>
    public PdfExpectedRevision Shifted(long delta)
    {
        return this with
        {
            XrefOffset = XrefOffset + delta,
            XrefStmOffset = XrefStmOffset < 0 ? -1 : XrefStmOffset + delta,
            StartXrefKeywordOffset = StartXrefKeywordOffset < 0 ? -1 : StartXrefKeywordOffset + delta,
            StartXrefValueOffset = StartXrefValueOffset < 0 ? -1 : StartXrefValueOffset + delta,
            TrailerOffset = TrailerOffset < 0 ? -1 : TrailerOffset + delta,
            TrailerEnd = TrailerEnd + delta,
            TableEntryOffsets = TableEntryOffsets.ToDictionary(pair => pair.Key, pair => pair.Value + delta),
        };
    }
}

/// <summary>A generated PDF with the expectations of the reader: the bytes, the object map, the sections and the damage notes.</summary>
internal sealed class PdfTestFile
{
    private readonly byte[] _bytes;

    internal PdfTestFile(
        byte[] bytes,
        int headerLength,
        IReadOnlyList<PdfFileObject> definitions,
        IReadOnlyList<PdfExpectedRevision> revisions,
        IReadOnlyDictionary<int, PdfExpectedObject> objects,
        int rootNumber,
        int infoNumber,
        bool requiresRepair,
        IReadOnlyList<string> notes)
    {
        _bytes = bytes;
        HeaderLength = headerLength;
        Definitions = definitions;
        Revisions = revisions;
        Objects = objects;
        RootNumber = rootNumber;
        InfoNumber = infoNumber;
        RequiresRepair = requiresRepair;
        Notes = notes;
    }

    /// <summary>Gets the bytes of the file.</summary>
    public ReadOnlyMemory<byte> Bytes => _bytes;

    /// <summary>Gets the length of the file in bytes.</summary>
    public int Length => _bytes.Length;

    /// <summary>Gets the length of the header: the <c>%PDF-</c> line and the binary comment line.</summary>
    public int HeaderLength { get; }

    /// <summary>
    /// Gets the objects that a reader must be able to resolve, by object number. For an intact file this is the newest cross-reference entry of every
    /// number: in-use entries with their offsets, compressed entries with their object stream and index, and free entries with the free list. When
    /// <see cref="RequiresRepair"/> is set it is the result of scanning the file: the last definition of every number (objects inside intact object
    /// streams count as defined where the stream is), without free entries, which a scan cannot see.
    /// </summary>
    public IReadOnlyDictionary<int, PdfExpectedObject> Objects { get; }

    /// <summary>Gets the cross-reference sections that are still intact, oldest first; their entries are what the bytes of each section say.</summary>
    public IReadOnlyList<PdfExpectedRevision> Revisions { get; }

    /// <summary>Gets every indirect object that is physically in the file, in file order, including superseded ones.</summary>
    public IReadOnlyList<PdfFileObject> Definitions { get; }

    /// <summary>Gets the object number of the catalog.</summary>
    public int RootNumber { get; }

    /// <summary>Gets the object number of the information dictionary; 0 without one.</summary>
    public int InfoNumber { get; }

    /// <summary>Gets a value that tells whether a reader has to repair the file (rebuild the cross-reference data by scanning, and report PS3101).</summary>
    public bool RequiresRepair { get; }

    /// <summary>Gets what damage did to the file, one line per operation.</summary>
    public IReadOnlyList<string> Notes { get; }

    /// <summary>Finds the expected entry of an object by number and generation.</summary>
    /// <param name="number">The object number.</param>
    /// <param name="generation">The generation.</param>
    /// <returns>The entry, or <see langword="null"/> when the number is absent or has another generation.</returns>
    public PdfExpectedObject? Find(int number, int generation = 0)
    {
        return Objects.TryGetValue(number, out PdfExpectedObject? entry) && entry.Generation == generation ? entry : null;
    }

    /// <summary>Returns the bytes as text, one character per byte.</summary>
    public string AsText()
    {
        return Encoding.Latin1.GetString(_bytes);
    }

    /// <summary>Returns the file with other bytes and bookkeeping; used by <see cref="PdfDamage"/>.</summary>
    internal PdfTestFile With(
        byte[] bytes,
        IReadOnlyList<PdfFileObject> definitions,
        IReadOnlyList<PdfExpectedRevision> revisions,
        IReadOnlyDictionary<int, PdfExpectedObject> objects,
        bool requiresRepair,
        string note)
    {
        return new PdfTestFile(bytes, Math.Min(HeaderLength, bytes.Length), definitions, revisions, objects, RootNumber, InfoNumber, requiresRepair, [.. Notes, note]);
    }
}

/// <summary>
/// Writes PDF files for tests of the file-structure reader (spec 31 TR-IMP-002): classic cross-reference tables, cross-reference streams, hybrid-reference
/// sections, incremental updates and object streams, with the expected object map. The output is deterministic: no dates, identifiers or generators of any
/// kind, and objects in the order they are added.
/// </summary>
/// <remarks>
/// <para>
/// A file is a list of revisions. The first revision starts with the header; each later one is an incremental update (section 7.5.6) that appends its
/// objects and a cross-reference section whose <c>/Prev</c> names the one before. A revision lists only the objects it defines or frees; the free list of
/// section 7.5.4 (object 0 and every free object, in number order) is written by the first revision and by every revision that changes it.
/// </para>
/// <para>
/// A cross-reference stream or hybrid section takes an object number of its own. It is the lowest number above everything used before it that no revision
/// uses, unless <see cref="UseXrefStreamNumber"/> names one. In a hybrid section the table lists the objects that are not in object streams and shows the
/// compressed ones as free (section 7.5.8.4), and the <c>/XRefStm</c> stream lists the compressed ones, so the stream is what makes them visible.
/// </para>
/// </remarks>
internal sealed class PdfTestFileBuilder
{
    private const int FreeGenerationOfZero = 65535;
    private const string IdBase = "000102030405060708090A0B0C0D0E";

    private readonly List<RevisionPlan> _revisions = [];
    private int _root;
    private int _info;

    /// <summary>Initializes a builder whose first revision closes with a cross-reference section of the given form.</summary>
    /// <param name="form">The form of the first revision.</param>
    public PdfTestFileBuilder(PdfXrefForm form = PdfXrefForm.Table)
    {
        _revisions.Add(new RevisionPlan(form));
    }

    /// <summary>Gets or sets the version of the header, <c>1.7</c> or <c>2.0</c>.</summary>
    public string Version { get; set; } = "1.7";

    /// <summary>Gets or sets how the entries of classic tables end.</summary>
    public PdfXrefEntryStyle TableEntryStyle { get; set; } = PdfXrefEntryStyle.SpaceLf;

    /// <summary>Gets or sets a value that tells whether cross-reference streams use <c>/FlateDecode</c> (through <see cref="ZLibStream"/>).</summary>
    public bool CompressXrefStreams { get; set; } = true;

    /// <summary>Gets or sets a value that tells whether compressed cross-reference streams use the PNG Up predictor (<c>/Predictor 12</c>).</summary>
    public bool UsePngPredictor { get; set; }

    /// <summary>Gets or sets the compression level of every deflated stream.</summary>
    public CompressionLevel FlateLevel { get; set; } = CompressionLevel.Optimal;

    /// <summary>Gets or sets the widths of the three fields of cross-reference stream entries (<c>/W</c>), each 0 to 8; <see langword="null"/> for the narrowest that fit.</summary>
    public IReadOnlyList<int>? XrefStreamWidths { get; set; }

    /// <summary>Gets or sets a value that tells whether <c>/Index</c> is left out when it would be the default <c>[0 Size]</c>.</summary>
    public bool OmitIndexWhenDefault { get; set; }

    private RevisionPlan Current => _revisions[^1];

    /// <summary>Creates a builder with a catalog (1), a page tree (2), a page (3) and a content stream (4); the catalog is the root.</summary>
    /// <param name="form">The form of the first revision.</param>
    /// <returns>The builder, for the caller to extend.</returns>
    public static PdfTestFileBuilder CreateMinimal(PdfXrefForm form = PdfXrefForm.Table)
    {
        return new PdfTestFileBuilder(form)
            .AddObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .AddObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .AddObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Contents 4 0 R >>")
            .AddStream(4, string.Empty, Encoding.Latin1.GetBytes("0 0 m 100 100 l S"))
            .SetRoot(1);
    }

    /// <summary>Sets the object number of the catalog, which every trailer names.</summary>
    /// <param name="number">The object number.</param>
    /// <returns>This builder.</returns>
    public PdfTestFileBuilder SetRoot(int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        _root = number;
        return this;
    }

    /// <summary>Sets the object number of the information dictionary, which every trailer names.</summary>
    /// <param name="number">The object number.</param>
    /// <returns>This builder.</returns>
    public PdfTestFileBuilder SetInfo(int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        _info = number;
        return this;
    }

    /// <summary>Adds an object to the current revision; in a later revision that is an update of the object if it was defined before.</summary>
    /// <param name="number">The object number, 1 or more.</param>
    /// <param name="body">The text of the value, for example <c>&lt;&lt; /Type /Catalog &gt;&gt;</c>.</param>
    /// <param name="generation">The generation, 0 to 65534.</param>
    /// <returns>This builder.</returns>
    public PdfTestFileBuilder AddObject(int number, string body, int generation = 0)
    {
        ArgumentNullException.ThrowIfNull(body);
        Current.Add(new ObjectPlan(number, generation, ObjectKind.Plain, body));
        return this;
    }

    /// <summary>Adds a stream object to the current revision, with <c>/Length</c> written for the data as it is stored.</summary>
    /// <param name="number">The object number, 1 or more.</param>
    /// <param name="dictionaryEntries">The entries of the dictionary except <c>/Length</c> and <c>/Filter</c>, or an empty string.</param>
    /// <param name="data">The data, before any filter.</param>
    /// <param name="flate">Whether the data is stored with <c>/FlateDecode</c>.</param>
    /// <param name="generation">The generation, 0 to 65534.</param>
    /// <returns>This builder.</returns>
    public PdfTestFileBuilder AddStream(int number, string dictionaryEntries, byte[] data, bool flate = false, int generation = 0)
    {
        ArgumentNullException.ThrowIfNull(dictionaryEntries);
        ArgumentNullException.ThrowIfNull(data);
        Current.Add(new ObjectPlan(number, generation, ObjectKind.Stream, dictionaryEntries) { Data = data, Flate = flate });
        return this;
    }

    /// <summary>
    /// Adds an object stream (section 7.5.7) to the current revision, which must close with a cross-reference stream or a hybrid section. The members are
    /// compressed objects: generation 0, never streams, with the index they have in the list.
    /// </summary>
    /// <param name="number">The object number of the stream.</param>
    /// <param name="members">The numbers and value texts of the compressed objects.</param>
    /// <param name="extends">The object number of the object stream that this one extends, or <see langword="null"/>.</param>
    /// <param name="flate">Whether the stream is stored with <c>/FlateDecode</c>.</param>
    /// <returns>This builder.</returns>
    public PdfTestFileBuilder AddObjectStream(int number, IReadOnlyList<(int Number, string Body)> members, int? extends = null, bool flate = false)
    {
        ArgumentNullException.ThrowIfNull(members);
        if (Current.Form == PdfXrefForm.Table)
        {
            throw new InvalidOperationException("A classic table cannot refer to objects in object streams; use a stream or hybrid revision.");
        }

        Current.Add(new ObjectPlan(number, 0, ObjectKind.ObjectStream, string.Empty) { Members = members, Extends = extends, Flate = flate });
        foreach ((int memberNumber, string _) in members)
        {
            Current.Reserve(memberNumber);
        }

        return this;
    }

    /// <summary>Frees an object in the current revision.</summary>
    /// <param name="number">The object number, 1 or more.</param>
    /// <param name="generation">The generation of the free entry, which is the generation that a reuse of the number must have (0 to 65535).</param>
    /// <returns>This builder.</returns>
    public PdfTestFileBuilder AddFree(int number, int generation)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(generation, FreeGenerationOfZero);
        Current.Reserve(number);
        Current.Frees.Add((number, generation));
        return this;
    }

    /// <summary>Starts an incremental update: the objects added from now on belong to a new revision that closes with a section of the given form.</summary>
    /// <param name="form">The form of the section of the new revision.</param>
    /// <returns>This builder.</returns>
    public PdfTestFileBuilder BeginRevision(PdfXrefForm form)
    {
        _revisions.Add(new RevisionPlan(form));
        return this;
    }

    /// <summary>Names the object number of the cross-reference stream of the current revision, instead of the automatic one.</summary>
    /// <param name="number">The object number, which no other object of the file may use.</param>
    /// <returns>This builder.</returns>
    public PdfTestFileBuilder UseXrefStreamNumber(int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        if (Current.Form == PdfXrefForm.Table)
        {
            throw new InvalidOperationException("A classic table revision has no cross-reference stream.");
        }

        Current.XrefStreamNumber = number;
        return this;
    }

    /// <summary>Writes the file.</summary>
    /// <returns>The bytes with the expected object map and sections.</returns>
    /// <exception cref="InvalidOperationException">No root was set, an object number is used twice, or a cross-reference stream is not given room.</exception>
    public PdfTestFile Build()
    {
        if (_root == 0)
        {
            throw new InvalidOperationException("SetRoot must be called before Build.");
        }

        int[] xrefNumbers = AllocateXrefNumbers();
        using var output = new MemoryStream();
        Append(output, "%PDF-" + Version + "\n%\u00E2\u00E3\u00CF\u00D3\n");
        int headerLength = (int)output.Length;
        var definitions = new List<PdfFileObject>();
        var revisions = new List<PdfExpectedRevision>();
        var effective = new SortedDictionary<int, PdfExpectedObject>();
        var freeState = new SortedDictionary<int, int>();
        int size = 1;
        long previous = -1;
        for (int index = 0; index < _revisions.Count; index++)
        {
            RevisionPlan plan = _revisions[index];
            var entries = new List<PdfExpectedObject>();
            bool freeChanged = index == 0;
            foreach ((int number, int generation) in plan.Frees)
            {
                freeState[number] = generation;
                freeChanged = true;
                size = Math.Max(size, number + 1);
            }

            foreach (ObjectPlan item in plan.Objects)
            {
                PdfFileObject definition = WriteObject(output, item, index);
                definitions.Add(definition);
                entries.Add(definition.ToExpected());
                freeChanged |= freeState.Remove(item.Number);
                size = Math.Max(size, item.Number + 1);
                foreach (PdfExpectedObject member in definition.MemberEntries())
                {
                    entries.Add(member);
                    freeChanged |= freeState.Remove(member.Number);
                    size = Math.Max(size, member.Number + 1);
                }
            }

            if (freeChanged)
            {
                AddFreeList(entries, freeState);
            }

            int xrefNumber = xrefNumbers[index];
            if (xrefNumber != 0)
            {
                size = Math.Max(size, xrefNumber + 1);
            }

            PdfExpectedRevision revision = WriteSection(output, plan.Form, index, xrefNumber, size, previous, entries, definitions);
            revisions.Add(revision);
            foreach (PdfExpectedObject entry in revision.Entries)
            {
                effective[entry.Number] = entry;
            }

            previous = revision.XrefOffset;
        }

        return new PdfTestFile(output.ToArray(), headerLength, definitions, revisions, effective, _root, _info, requiresRepair: false, []);
    }

    private static void Append(MemoryStream output, string text)
    {
        output.Write(Encoding.Latin1.GetBytes(text));
    }

    private static string Int(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static byte[] Deflate(byte[] data, CompressionLevel level)
    {
        using var buffer = new MemoryStream();
        using (var zlib = new ZLibStream(buffer, level, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return buffer.ToArray();
    }

    // The free list of section 7.5.4: object 0 and every free object in number order, each naming the next, the last naming 0.
    private static void AddFreeList(List<PdfExpectedObject> entries, SortedDictionary<int, int> freeState)
    {
        int[] numbers = [.. freeState.Keys];
        entries.Add(new PdfExpectedObject(0, FreeGenerationOfZero, PdfEntryKind.Free) { NextFree = numbers.Length > 0 ? numbers[0] : 0 });
        for (int i = 0; i < numbers.Length; i++)
        {
            entries.Add(new PdfExpectedObject(numbers[i], freeState[numbers[i]], PdfEntryKind.Free) { NextFree = i + 1 < numbers.Length ? numbers[i + 1] : 0 });
        }
    }

    private static int BytesFor(long value)
    {
        return value == 0 ? 1 : ((64 - System.Numerics.BitOperations.LeadingZeroCount((ulong)value)) + 7) / 8;
    }

    private static void WriteBigEndian(MemoryStream output, long value, int width)
    {
        if (width < 8 && (value >> (8 * width)) != 0)
        {
            throw new InvalidOperationException("The value " + Int(value) + " does not fit " + Int(width) + " bytes.");
        }

        for (int i = width - 1; i >= 0; i--)
        {
            output.WriteByte((byte)(value >> (8 * i)));
        }
    }

    private int[] AllocateXrefNumbers()
    {
        var used = new HashSet<int>();
        foreach (RevisionPlan plan in _revisions)
        {
            used.UnionWith(plan.Numbers);
            if (plan.XrefStreamNumber is { } explicitNumber && !used.Add(explicitNumber))
            {
                throw new InvalidOperationException("Object number " + Int(explicitNumber) + " is used by the cross-reference stream and by another object.");
            }
        }

        int[] result = new int[_revisions.Count];
        int highest = 0;
        for (int i = 0; i < _revisions.Count; i++)
        {
            RevisionPlan plan = _revisions[i];
            highest = Math.Max(highest, plan.Numbers.Count == 0 ? 0 : plan.Numbers.Max());
            if (plan.Form == PdfXrefForm.Table)
            {
                continue;
            }

            if (plan.XrefStreamNumber is { } number)
            {
                result[i] = number;
            }
            else
            {
                int candidate = highest + 1;
                while (used.Contains(candidate))
                {
                    candidate++;
                }

                used.Add(candidate);
                result[i] = candidate;
            }

            highest = Math.Max(highest, result[i]);
        }

        return result;
    }

    private PdfFileObject WriteObject(MemoryStream output, ObjectPlan item, int revision)
    {
        switch (item.Kind)
        {
            case ObjectKind.Stream:
                byte[] stored = item.Flate ? Deflate(item.Data!, FlateLevel) : item.Data!;
                string entries = item.Flate ? item.Body + (item.Body.Length > 0 ? " " : string.Empty) + "/Filter /FlateDecode" : item.Body;
                return WriteStreamObject(output, item.Number, item.Generation, entries, stored, item.Data, PdfObjectRole.Plain, revision, []);

            case ObjectKind.ObjectStream:
                return WriteObjectStream(output, item, revision);

            default:
                long offset = output.Length;
                Append(output, Int(item.Number) + " " + Int(item.Generation) + " obj\n" + item.Body + "\n");
                long endObj = output.Length;
                Append(output, "endobj\n");
                return new PdfFileObject(item.Number, item.Generation, revision, PdfObjectRole.Plain, item.Body, null, null, offset, endObj, -1, -1, []);
        }
    }

    private PdfFileObject WriteObjectStream(MemoryStream output, ObjectPlan item, int revision)
    {
        IReadOnlyList<(int Number, string Body)> members = item.Members!;
        var pairs = new StringBuilder();
        var bodies = new StringBuilder();
        var list = new List<PdfMember>();
        for (int i = 0; i < members.Count; i++)
        {
            if (i > 0)
            {
                bodies.Append('\n');
            }

            pairs.Append(Int(members[i].Number)).Append(' ').Append(Int(bodies.Length)).Append(i + 1 < members.Count ? " " : "\n");
            bodies.Append(members[i].Body);
            list.Add(new PdfMember(members[i].Number, i, members[i].Body));
        }

        byte[] original = Encoding.Latin1.GetBytes(pairs.ToString() + bodies);
        string text = "/Type /ObjStm /N " + Int(members.Count) + " /First " + Int(pairs.Length) + (item.Extends is { } extends ? " /Extends " + Int(extends) + " 0 R" : string.Empty);
        byte[] stored = original;
        if (item.Flate)
        {
            stored = Deflate(original, FlateLevel);
            text += " /Filter /FlateDecode";
        }

        return WriteStreamObject(output, item.Number, 0, text, stored, original, PdfObjectRole.ObjectStream, revision, list);
    }

    // The length is written in a field of ten characters, so that damage can replace it by any number without moving the bytes after it.
    private static PdfFileObject WriteStreamObject(
        MemoryStream output,
        int number,
        int generation,
        string entries,
        byte[] stored,
        byte[]? original,
        PdfObjectRole role,
        int revision,
        IReadOnlyList<PdfMember> members)
    {
        long offset = output.Length;
        string prefix = Int(number) + " " + Int(generation) + " obj\n<< " + (entries.Length > 0 ? entries + " " : string.Empty) + "/Length ";
        Append(output, prefix);
        long lengthOffset = output.Length;
        string length = Int(stored.Length).PadRight(10);
        Append(output, length + " >>\nstream\n");
        output.Write(stored);
        Append(output, "\nendstream\n");
        long endObj = output.Length;
        Append(output, "endobj\n");
        string body = "<< " + (entries.Length > 0 ? entries + " " : string.Empty) + "/Length " + length + " >>";
        return new PdfFileObject(number, generation, revision, role, body, stored, original, offset, endObj, lengthOffset, stored.Length, members);
    }

    private PdfExpectedRevision WriteSection(
        MemoryStream output,
        PdfXrefForm form,
        int index,
        int xrefNumber,
        int size,
        long previous,
        List<PdfExpectedObject> entries,
        List<PdfFileObject> definitions)
    {
        long xrefOffset;
        long stmOffset = -1;
        long trailerOffset = -1;
        long trailerEnd;
        var tableOffsets = new Dictionary<int, long>();
        List<PdfExpectedObject> tableEntries = [];
        if (form == PdfXrefForm.Stream)
        {
            xrefOffset = output.Length;
            PdfFileObject self = WriteXrefStream(output, xrefNumber, index, size, entries, TrailerKeys(index, previous), includesSelf: true, definitions);
            trailerEnd = self.EndOffset;
            entries.Add(self.ToExpected());
        }
        else
        {
            string stmKey = string.Empty;
            if (form == PdfXrefForm.Hybrid)
            {
                List<PdfExpectedObject> compressed = [.. entries.Where(entry => entry.Kind == PdfEntryKind.Compressed)];
                if (compressed.Count == 0)
                {
                    throw new InvalidOperationException("A hybrid revision needs at least one object in an object stream.");
                }

                stmOffset = output.Length;
                PdfFileObject stm = WriteXrefStream(output, xrefNumber, index, size, compressed, string.Empty, includesSelf: false, definitions);
                entries.Add(stm.ToExpected());
                stmKey = " /XRefStm " + Int(stmOffset);
                tableEntries.AddRange(compressed.Select(entry => new PdfExpectedObject(entry.Number, 0, PdfEntryKind.Free)));
            }

            tableEntries.AddRange(entries.Where(entry => entry.Kind != PdfEntryKind.Compressed));
            tableEntries.Sort((a, b) => a.Number.CompareTo(b.Number));
            xrefOffset = output.Length;
            WriteTable(output, tableEntries, tableOffsets);
            trailerOffset = output.Length;
            Append(output, "trailer\n<< /Size " + Int(size) + " " + TrailerKeys(index, previous) + stmKey + " >>");
            trailerEnd = output.Length;
            Append(output, "\n");
        }

        entries.Sort((a, b) => a.Number.CompareTo(b.Number));
        long keyword = output.Length;
        Append(output, "startxref\n");
        long valueOffset = output.Length;
        string value = Int(xrefOffset);
        Append(output, value + "\n%%EOF\n");
        return new PdfExpectedRevision(index, form)
        {
            XrefOffset = xrefOffset,
            XrefStreamNumber = xrefNumber,
            XrefStmOffset = stmOffset,
            Size = size,
            PreviousOffset = previous,
            StartXrefValue = xrefOffset,
            StartXrefKeywordOffset = keyword,
            StartXrefValueOffset = valueOffset,
            StartXrefValueWidth = value.Length,
            TrailerOffset = trailerOffset,
            TrailerEnd = trailerEnd,
            Entries = entries,
            TableEntryOffsets = tableOffsets,
        };
    }

    // The keys that a trailer has besides /Size and /XRefStm: the root, the information dictionary, the identifiers and the previous section.
    private string TrailerKeys(int index, long previous)
    {
        StringBuilder text = new StringBuilder("/Root ").Append(Int(_root)).Append(" 0 R");
        if (_info != 0)
        {
            text.Append(" /Info ").Append(Int(_info)).Append(" 0 R");
        }

        text.Append(" /ID [<").Append(IdBase).Append("0F> <").Append(IdBase).Append(((0xA0 + index) & 0xFF).ToString("X2", CultureInfo.InvariantCulture)).Append(">]");

        if (previous >= 0)
        {
            text.Append(" /Prev ").Append(Int(previous));
        }

        return text.ToString();
    }

    private void WriteTable(MemoryStream output, List<PdfExpectedObject> entries, Dictionary<int, long> entryOffsets)
    {
        string end = TableEntryStyle switch
        {
            PdfXrefEntryStyle.SpaceLf => " \n",
            PdfXrefEntryStyle.SpaceCr => " \r",
            PdfXrefEntryStyle.CrLf => "\r\n",
            PdfXrefEntryStyle.Lf => "\n",
            _ => " \r\n",
        };
        Append(output, "xref\n");
        int i = 0;
        while (i < entries.Count)
        {
            int run = 1;
            while (i + run < entries.Count && entries[i + run].Number == entries[i].Number + run)
            {
                run++;
            }

            Append(output, Int(entries[i].Number) + " " + Int(run) + "\n");
            for (int k = i; k < i + run; k++)
            {
                PdfExpectedObject entry = entries[k];
                entryOffsets[entry.Number] = output.Length;
                bool inUse = entry.Kind == PdfEntryKind.InUse;
                long field = inUse ? entry.Offset : entry.NextFree;
                Append(
                    output,
                    field.ToString("D10", CultureInfo.InvariantCulture) + " " + entry.Generation.ToString("D5", CultureInfo.InvariantCulture) + (inUse ? " n" : " f") + end);
            }

            i += run;
        }
    }

    // Section 7.5.8: the rows are (type, field 2, field 3) in number order; /Index lists the runs of consecutive numbers.
    private PdfFileObject WriteXrefStream(
        MemoryStream output,
        int number,
        int revision,
        int size,
        List<PdfExpectedObject> rowEntries,
        string trailerKeys,
        bool includesSelf,
        List<PdfFileObject> definitions)
    {
        long offset = output.Length;
        var all = new List<PdfExpectedObject>(rowEntries);
        if (includesSelf)
        {
            // The cross-reference stream of a revision lists itself.
            all.Add(new PdfExpectedObject(number, 0, PdfEntryKind.InUse) { Offset = offset });
        }

        all.Sort((a, b) => a.Number.CompareTo(b.Number));
        (long Type, long Field2, long Field3)[] rows = [.. all.Select(Row)];
        int[] widths = ChooseWidths(rows);
        int rowWidth = widths.Sum();
        using var raw = new MemoryStream();
        foreach ((long type, long field2, long field3) in rows)
        {
            if (widths[0] == 0 && type != 1)
            {
                throw new InvalidOperationException("A first width of 0 means type 1 for every entry.");
            }

            if (widths[0] != 0)
            {
                WriteBigEndian(raw, type, widths[0]);
            }

            WriteBigEndian(raw, field2, widths[1]);
            WriteBigEndian(raw, field3, widths[2]);
        }

        var index = new StringBuilder();
        int runs = 0;
        int i = 0;
        while (i < all.Count)
        {
            int run = 1;
            while (i + run < all.Count && all[i + run].Number == all[i].Number + run)
            {
                run++;
            }

            index.Append(runs++ > 0 ? " " : string.Empty).Append(Int(all[i].Number)).Append(' ').Append(Int(run));
            i += run;
        }

        bool defaultIndex = runs == 1 && all[0].Number == 0 && all.Count == size;
        StringBuilder text = new StringBuilder("/Type /XRef /Size ").Append(Int(size)).Append(" /W [").Append(Int(widths[0])).Append(' ').Append(Int(widths[1])).Append(' ').Append(Int(widths[2])).Append(']');
        if (!(defaultIndex && OmitIndexWhenDefault))
        {
            text.Append(" /Index [").Append(index).Append(']');
        }

        if (trailerKeys.Length > 0)
        {
            text.Append(' ').Append(trailerKeys);
        }

        byte[] stored = raw.ToArray();
        if (UsePngPredictor && !CompressXrefStreams)
        {
            throw new InvalidOperationException("The predictor is applied to compressed cross-reference streams only.");
        }

        if (CompressXrefStreams)
        {
            byte[] predicted = UsePngPredictor ? ApplyPngUp(stored, rowWidth) : stored;
            stored = Deflate(predicted, FlateLevel);
            text.Append(" /Filter /FlateDecode");
            if (UsePngPredictor)
            {
                text.Append(" /DecodeParms << /Columns ").Append(Int(rowWidth)).Append(" /Predictor 12 >>");
            }
        }

        PdfFileObject definition = WriteStreamObject(output, number, 0, text.ToString(), stored, raw.ToArray(), PdfObjectRole.XrefStream, revision, []);
        definitions.Add(definition);
        return definition;
    }

    private static (long Type, long Field2, long Field3) Row(PdfExpectedObject entry)
    {
        return entry.Kind switch
        {
            PdfEntryKind.Free => (0, entry.NextFree, entry.Generation),
            PdfEntryKind.InUse => (1, entry.Offset, entry.Generation),
            _ => (2, entry.ObjectStreamNumber, entry.IndexInObjectStream),
        };
    }

    private int[] ChooseWidths((long Type, long Field2, long Field3)[] rows)
    {
        if (XrefStreamWidths is { } given)
        {
            if (given.Count != 3 || given.Any(width => width is < 0 or > 8))
            {
                throw new InvalidOperationException("XrefStreamWidths needs three widths from 0 to 8.");
            }

            return [.. given];
        }

        return [1, BytesFor(rows.Max(row => row.Field2)), BytesFor(rows.Max(row => row.Field3))];
    }

    // PNG filter type 2 (Up) on every row, as /Predictor 12 describes (ISO 32000-2 section 7.4.4.4).
    private static byte[] ApplyPngUp(byte[] data, int columns)
    {
        int rows = data.Length / columns;
        byte[] result = new byte[rows * (columns + 1)];
        for (int row = 0; row < rows; row++)
        {
            result[row * (columns + 1)] = 2;
            for (int column = 0; column < columns; column++)
            {
                byte above = row == 0 ? (byte)0 : data[((row - 1) * columns) + column];
                result[(row * (columns + 1)) + 1 + column] = (byte)(data[(row * columns) + column] - above);
            }
        }

        return result;
    }

    private enum ObjectKind
    {
        Plain,
        Stream,
        ObjectStream,
    }

    private sealed record ObjectPlan(int Number, int Generation, ObjectKind Kind, string Body)
    {
        public byte[]? Data { get; init; }

        public bool Flate { get; init; }

        public IReadOnlyList<(int Number, string Body)>? Members { get; init; }

        public int? Extends { get; init; }
    }

    private sealed class RevisionPlan(PdfXrefForm form)
    {
        public PdfXrefForm Form { get; } = form;

        public List<ObjectPlan> Objects { get; } = [];

        public List<(int Number, int Generation)> Frees { get; } = [];

        public HashSet<int> Numbers { get; } = [];

        public int? XrefStreamNumber { get; set; }

        public void Add(ObjectPlan item)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(item.Number, 1);
            ArgumentOutOfRangeException.ThrowIfNegative(item.Generation);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(item.Generation, FreeGenerationOfZero - 1);
            Reserve(item.Number);
            Objects.Add(item);
        }

        public void Reserve(int number)
        {
            if (!Numbers.Add(number))
            {
                throw new InvalidOperationException("Object number " + number.ToString(CultureInfo.InvariantCulture) + " is used twice in one revision.");
            }
        }
    }
}

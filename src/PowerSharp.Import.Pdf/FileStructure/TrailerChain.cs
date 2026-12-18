// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Pdf.FileStructure;

/// <summary>What <see cref="TrailerChain.TryRead"/> made of the cross-reference information of a file; every value except <see cref="Read"/> means that the file is repaired.</summary>
internal enum TrailerChainStatus : byte
{
    /// <summary>The chain was read, merged and validated.</summary>
    Read = 0,

    /// <summary>
    /// A cross-reference section that the chain leads to (the one that <c>startxref</c> names, a <c>/Prev</c> or an <c>/XRefStm</c>) cannot be read: it is not
    /// at its offset, it is damaged, it is a stream and there is no <see cref="IXrefStreamReader"/>, or the entry that names it is not an offset. The objects
    /// of the sections that were read are not used, because a chain that stops early silently drops the objects of the older revisions.
    /// </summary>
    SectionUnreadable,

    /// <summary>
    /// The bytes after the <c>startxref</c> that was found hold a later cross-reference section: a newer revision lost its own <c>startxref</c>, so the
    /// one found names an older revision, and reading it would drop the changes of the newer ones without a sign.
    /// </summary>
    LaterRevisionFound,

    /// <summary>The newest trailer has no <c>/Root</c> that is a reference to an object the cross-reference information lists as in use.</summary>
    RootMissing,
}

/// <summary>
/// One entry of a cross-reference stream section: an object number and what the stream says about it (ISO 32000-2 section 7.5.8.3). The stream reader
/// (FR-IMP-043) supplies them to the <see cref="TrailerChain"/> through <see cref="XrefStreamSection"/>.
/// </summary>
/// <param name="ObjectNumber">The object number, from <c>/Index</c> and the position of the row.</param>
/// <param name="Entry">The entry: free, in use at an offset, or compressed in an object stream.</param>
internal readonly record struct XrefStreamEntry(int ObjectNumber, PdfXrefEntry Entry);

/// <summary>One cross-reference stream as an <see cref="IXrefStreamReader"/> read it: its entries and its dictionary, which is the trailer of the section.</summary>
internal sealed class XrefStreamSection
{
    private readonly XrefStreamEntry[] _entries;

    /// <summary>Initializes a section.</summary>
    /// <param name="offset">The offset of the object header of the stream.</param>
    /// <param name="trailer">The dictionary of the stream (<c>/Size</c>, <c>/Root</c>, <c>/Prev</c> and the other keys of a trailer).</param>
    /// <param name="entries">The entries of all <c>/Index</c> ranges; the section takes over the array.</param>
    /// <exception cref="ArgumentNullException"><paramref name="trailer"/> or <paramref name="entries"/> is <see langword="null"/>.</exception>
    public XrefStreamSection(long offset, PdfDictionary trailer, XrefStreamEntry[] entries)
    {
        ArgumentNullException.ThrowIfNull(trailer);
        ArgumentNullException.ThrowIfNull(entries);
        Offset = offset;
        Trailer = trailer;
        _entries = entries;
    }

    /// <summary>Gets the offset of the object header of the stream.</summary>
    public long Offset { get; }

    /// <summary>Gets the dictionary of the stream, which holds the keys of a trailer.</summary>
    public PdfDictionary Trailer { get; }

    /// <summary>Gets the entries of the stream.</summary>
    public IReadOnlyList<XrefStreamEntry> Entries => _entries;
}

/// <summary>
/// Reads the cross-reference stream (ISO 32000-2 section 7.5.8) at an offset: the seam through which the <see cref="TrailerChain"/> follows sections that are
/// not classic tables. The reader of FR-IMP-043 implements it; until it exists the chain treats such a section as unreadable.
/// </summary>
internal interface IXrefStreamReader
{
    /// <summary>Reads the cross-reference stream whose object header is at an offset.</summary>
    /// <param name="file">The whole file.</param>
    /// <param name="offset">The offset of the object header of the stream, from <c>startxref</c>, <c>/Prev</c> or <c>/XRefStm</c>.</param>
    /// <param name="names">The name table of the document.</param>
    /// <param name="guard">The guard of the import.</param>
    /// <param name="limits">The limits of the import.</param>
    /// <param name="section">The section, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when a cross-reference stream was read; <see langword="false"/> when the bytes are not one or it is damaged, which the chain reports as unreadable and the caller repairs.</returns>
    bool TryRead(ReadOnlySpan<byte> file, long offset, PdfNameTable names, LimitGuard guard, PdfImportLimits limits, out XrefStreamSection? section);
}

/// <summary>One cross-reference section of a <see cref="TrailerChain"/>, newest first in <see cref="TrailerChain.Sections"/>.</summary>
/// <param name="Offset">The offset at which the section was read.</param>
/// <param name="IsStream">
/// <see langword="true"/> for a cross-reference stream; <see langword="false"/> for a classic table, hybrid sections included.
/// </param>
/// <param name="HybridStreamOffset">The offset of the <c>/XRefStm</c> stream of a hybrid-reference section, or -1.</param>
/// <param name="Trailer">The trailer dictionary of the section as written, or the dictionary of the stream.</param>
/// <param name="EntryCount">The number of entries that the section lists, the stream of a hybrid section included.</param>
internal sealed record TrailerChainSection(long Offset, bool IsStream, long HybridStreamOffset, PdfDictionary Trailer, int EntryCount);

/// <summary>
/// The cross-reference information of a whole file (ISO 32000-2 sections 7.5.5, 7.5.6 and 7.5.8.4, spec 31 FR-IMP-042, FR-IMP-044): the sections that
/// <c>startxref</c> and the <c>/Prev</c> entries lead to, merged so that later sections override earlier ones, and the entries of the newest trailer.
/// It is the <see cref="IPdfObjectLocator"/> of the <see cref="PdfObjectStore"/>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="TryRead"/> starts at the section that <c>startxref</c> names and follows <c>/Prev</c> to older and older ones. The first entry that the walk
/// meets for an object number wins, so a newer revision overrides an older one, and a free entry of a newer revision hides the object of an older one. A
/// hybrid-reference section (a table whose trailer has <c>/XRefStm</c>) is read as one section whose stream entries take precedence over its table
/// entries (FR-IMP-044), and the <c>/Prev</c> of the table trailer, not any entry of the stream, leads on. Cross-reference streams and <c>/XRefStm</c>
/// streams are read through an <see cref="IXrefStreamReader"/>.
/// </para>
/// <para>
/// <c>/Root</c>, <c>/Info</c>, <c>/Encrypt</c>, <c>/ID</c> and <c>/Size</c> come from the newest trailer only: an incremental update repeats the keys that
/// still apply (section 7.5.6), so a key that the newest trailer lacks is absent, and a stale value of an older revision is never used. <c>/Root</c> is
/// required: it must be an indirect reference whose entry in the merged information is in use (or compressed) with that generation. A <c>/Size</c> that is
/// missing, not a positive integer or below the highest object number listed is replaced by that number plus one, and <c>/Info</c>, <c>/Encrypt</c> and
/// <c>/ID</c> of the wrong kind are dropped; all of this is reported once as PS3104 with the number of deviations.
/// </para>
/// <para>
/// A <c>/Prev</c> that returns to a section already read ends the walk with PS3104 (FR-IMP-503); a chain of more than
/// <see cref="PdfImportLimits.MaxXrefSections"/> sections ignores the rest with PS3119; <c>/Prev 0</c>, which no file has a section at, ends the chain with
/// PS3104; an integral real is taken as the integer. The number of distinct objects the sections list is checked against
/// <see cref="PdfImportLimits.MaxObjects"/> after every section, which throws <see cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException"/>.
/// </para>
/// <para>
/// What cannot be read is a <see cref="TrailerChainStatus"/> other than <see cref="TrailerChainStatus.Read"/>, with no PS3101 and no chain: the caller
/// repairs the file by scanning it (FR-IMP-050), which reports PS3101. Besides a section that cannot be read and a missing <c>/Root</c>, the chain detects a
/// <c>startxref</c> that names an older revision because a newer one lost its <c>startxref</c> (open question 27 of spec 31): a <c>trailer</c> keyword at the
/// start of a line, or a <c>/Type /XRef</c> dictionary, after the <c>startxref</c> that was found.
/// </para>
/// </remarks>
internal sealed class TrailerChain : IPdfObjectLocator
{
    private static ReadOnlySpan<byte> StartXrefKeyword => "startxref"u8;

    private static ReadOnlySpan<byte> TrailerKeyword => "trailer"u8;

    private static ReadOnlySpan<byte> XrefTypeValue => "/XRef"u8;

    private static ReadOnlySpan<byte> TypeKey => "/Type"u8;

    private readonly Dictionary<int, PdfXrefEntry> _entries;
    private readonly TrailerChainSection[] _sections;

    private TrailerChain(
        Dictionary<int, PdfXrefEntry> entries,
        TrailerChainSection[] sections,
        PdfNameTable names,
        int size,
        PdfReference root,
        PdfObject? info,
        PdfObject? encrypt,
        PdfArray? id,
        int toleratedCount)
    {
        _entries = entries;
        _sections = sections;
        Names = names;
        Size = size;
        Root = root;
        Info = info;
        Encrypt = encrypt;
        Id = id;
        ToleratedCount = toleratedCount;
    }

    /// <summary>Gets the name table that the chain read with, for the object store of the document to share.</summary>
    public PdfNameTable Names { get; }

    /// <summary>Gets the sections that were read, newest first; there is at least one.</summary>
    public IReadOnlyList<TrailerChainSection> Sections => _sections;

    /// <summary>Gets the trailer dictionary of the newest section, as written.</summary>
    public PdfDictionary Trailer => _sections[0].Trailer;

    /// <summary>Gets one more than the highest object number: the <c>/Size</c> of the newest trailer, raised to the highest object number listed plus one when that is more.</summary>
    public int Size { get; }

    /// <summary>Gets the number of distinct objects (object 0 excepted) that the merged sections list, free ones included.</summary>
    public int ListedCount => _entries.Count;

    /// <summary>Gets the catalog: the <c>/Root</c> of the newest trailer.</summary>
    public PdfReference Root { get; }

    /// <summary>Gets the <c>/Info</c> of the newest trailer, a reference or a dictionary, or <see langword="null"/> when it has none.</summary>
    public PdfObject? Info { get; }

    /// <summary>Gets the <c>/Encrypt</c> of the newest trailer, a reference or a dictionary, or <see langword="null"/> when the file is not encrypted.</summary>
    public PdfObject? Encrypt { get; }

    /// <summary>Gets the <c>/ID</c> array of the newest trailer, or <see langword="null"/> when it has none.</summary>
    public PdfArray? Id { get; }

    /// <summary>Gets the number of deviations from the standard that were tolerated and reported as one PS3104 (the tolerated entries of the tables are reported by the table reader).</summary>
    public int ToleratedCount { get; }

    /// <summary>Reads the chain of cross-reference sections that <c>startxref</c> starts.</summary>
    /// <param name="file">The whole file.</param>
    /// <param name="start">The last <c>startxref</c> of the file, from <see cref="StartXrefLocator.TryFind"/>.</param>
    /// <param name="names">The name table of the document, or <see langword="null"/> for a new one (it is <see cref="Names"/> of the chain).</param>
    /// <param name="guard">The guard of the import: it checks <see cref="PdfImportLimits.MaxXrefSections"/> and <see cref="PdfImportLimits.MaxObjects"/> and cancellation, and its aggregator receives PS3104 and PS3119.</param>
    /// <param name="limits">The limits of the import, or <see langword="null"/> for the defaults.</param>
    /// <param name="streams">The reader of cross-reference streams, or <see langword="null"/> when there is none, which makes every stream section and every <c>/XRefStm</c> unreadable.</param>
    /// <param name="chain">The chain, when the method returns <see cref="TrailerChainStatus.Read"/>.</param>
    /// <returns><see cref="TrailerChainStatus.Read"/>, or what is wrong, which the caller repairs.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="guard"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The sections list more distinct objects than <see cref="PdfImportLimits.MaxObjects"/>, or the time budget of the operation is spent.</exception>
    /// <exception cref="OperationCanceledException">The token of the guard is cancelled.</exception>
    public static TrailerChainStatus TryRead(
        ReadOnlySpan<byte> file,
        PdfStartXref start,
        PdfNameTable? names,
        LimitGuard guard,
        PdfImportLimits? limits,
        IXrefStreamReader? streams,
        out TrailerChain? chain)
    {
        ArgumentNullException.ThrowIfNull(guard);
        chain = null;
        limits ??= PdfImportLimits.Default;
        names ??= new PdfNameTable(limits, guard);
        if (HasLaterRevision(file, start, guard))
        {
            return TrailerChainStatus.LaterRevisionFound;
        }

        ImportLimit maxSections = limits[PdfLimitKind.MaxXrefSections];
        ImportLimit maxObjects = limits[PdfLimitKind.MaxObjects];
        var entries = new Dictionary<int, PdfXrefEntry>();
        var sections = new List<TrailerChainSection>();
        var visited = new HashSet<long>();
        int tolerated = 0;
        long next = start.Offset;
        while (true)
        {
            guard.Tick();
            if (!visited.Add(next))
            {
                // FR-IMP-503: the chain came back to a section it has read; the older ones are behind it.
                tolerated++;
                break;
            }

            if (guard.Check(maxSections, sections.Count + 1) != LimitDecision.WithinLimit)
            {
                break;
            }

            if (!TryReadSection(file, next, names, guard, limits, streams, visited, entries, out TrailerChainSection? section))
            {
                return TrailerChainStatus.SectionUnreadable;
            }

            sections.Add(section!);
            _ = guard.Check(maxObjects, entries.Count);
            PrevKind kind = ReadPrev(section!.Trailer, file.Length, ref tolerated, out long previous);
            if (kind == PrevKind.Invalid)
            {
                return TrailerChainStatus.SectionUnreadable;
            }

            if (kind == PrevKind.None)
            {
                break;
            }

            next = previous;
        }

        return Complete(entries, sections, names, guard, ref tolerated, out chain);
    }

    /// <inheritdoc />
    public PdfXrefEntry GetEntry(int objectNumber)
    {
        return _entries.TryGetValue(objectNumber, out PdfXrefEntry entry) ? entry : PdfXrefEntry.Free;
    }

    // The validation of the newest trailer against the merged information, and the report of the tolerated deviations.
    private static TrailerChainStatus Complete(
        Dictionary<int, PdfXrefEntry> entries,
        List<TrailerChainSection> sections,
        PdfNameTable names,
        LimitGuard guard,
        ref int tolerated,
        out TrailerChain? chain)
    {
        chain = null;
        PdfDictionary newest = sections[0].Trailer;
        long needed = 1;
        foreach (int number in entries.Keys)
        {
            needed = Math.Max(needed, (long)number + 1);
        }

        int size = (int)Math.Min(needed, int.MaxValue);
        long declared = newest.Get("Size"u8)?.AsInteger() ?? -1;
        if (declared >= needed && declared <= int.MaxValue)
        {
            size = (int)declared;
        }
        else
        {
            // /Size is missing, is not an integer, or is below the objects that the sections list: it is corrected, not trusted.
            tolerated++;
        }

        PdfReference? root = newest.Get("Root"u8)?.AsReference();
        if (root is null || root.ObjectNumber < 1 || root.ObjectNumber >= size || !entries.TryGetValue(root.ObjectNumber, out PdfXrefEntry rootEntry) || !Refers(rootEntry, root))
        {
            return TrailerChainStatus.RootMissing;
        }

        PdfObject? info = ReferenceOrDictionary(newest.Get("Info"u8), ref tolerated);
        PdfObject? encrypt = ReferenceOrDictionary(newest.Get("Encrypt"u8), ref tolerated);
        PdfArray? id = null;
        if (newest.Get("ID"u8) is { } idValue)
        {
            id = idValue.AsArray();
            if (id is null)
            {
                tolerated++;
            }
        }

        if (tolerated > 0)
        {
            guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered, count: tolerated);
        }

        chain = new TrailerChain(entries, [.. sections], names, size, root, info, encrypt, id, tolerated);
        return TrailerChainStatus.Read;
    }

    // An entry leads to the object that a reference names when it is in use with the generation of the reference, or compressed (generation 0).
    private static bool Refers(PdfXrefEntry entry, PdfReference reference)
    {
        return (entry.Kind == PdfXrefEntryKind.InUse && entry.Generation == reference.Generation)
            || (entry.Kind == PdfXrefEntryKind.Compressed && reference.Generation == 0);
    }

    private static PdfObject? ReferenceOrDictionary(PdfObject? value, ref int tolerated)
    {
        if (value is null or PdfReference or PdfDictionary)
        {
            return value;
        }

        tolerated++;
        return null;
    }

    // One section, from a table or a stream, merged into the entries; the stream of a hybrid section first, so that its entries win over its table.
    private static bool TryReadSection(
        ReadOnlySpan<byte> file,
        long offset,
        PdfNameTable names,
        LimitGuard guard,
        PdfImportLimits limits,
        IXrefStreamReader? streams,
        HashSet<long> visited,
        Dictionary<int, PdfXrefEntry> entries,
        out TrailerChainSection? section)
    {
        section = null;
        XrefTableStatus status = XrefTableReader.TryRead(file, offset, names, guard, limits, out XrefTableSection? table);
        if (status == XrefTableStatus.Read)
        {
            PdfDictionary trailer = table!.Trailer;
            int count = table.Entries.Count;
            long hybrid = -1;
            if (trailer.Get("XRefStm"u8) is { } stmValue)
            {
                if (!TryReadHybridStream(file, stmValue, names, guard, limits, streams, visited, entries, out hybrid, out int streamCount))
                {
                    return false;
                }

                count += streamCount;
            }

            foreach (XrefTableEntry entry in table.Entries)
            {
                guard.Tick();
                Merge(entries, entry.ObjectNumber, entry.ToEntry());
            }

            section = new TrailerChainSection(offset, IsStream: false, hybrid, trailer, count);
            return true;
        }

        if (status == XrefTableStatus.NotATable && streams is not null && streams.TryRead(file, offset, names, guard, limits, out XrefStreamSection? stream) && stream is not null)
        {
            foreach (XrefStreamEntry entry in stream.Entries)
            {
                guard.Tick();
                Merge(entries, entry.ObjectNumber, entry.Entry);
            }

            section = new TrailerChainSection(offset, IsStream: true, -1, stream.Trailer, stream.Entries.Count);
            return true;
        }

        return false;
    }

    // The /XRefStm of a hybrid-reference section (section 7.5.8.4): an offset of a cross-reference stream that lists the compressed objects.
    private static bool TryReadHybridStream(
        ReadOnlySpan<byte> file,
        PdfObject value,
        PdfNameTable names,
        LimitGuard guard,
        PdfImportLimits limits,
        IXrefStreamReader? streams,
        HashSet<long> visited,
        Dictionary<int, PdfXrefEntry> entries,
        out long offset,
        out int count)
    {
        offset = -1;
        count = 0;
        long? stated = value.AsInteger();
        if (stated is not { } position || position < 1 || position >= file.Length || streams is null || !visited.Add(position))
        {
            return false;
        }

        if (!streams.TryRead(file, position, names, guard, limits, out XrefStreamSection? stream) || stream is null)
        {
            return false;
        }

        foreach (XrefStreamEntry entry in stream.Entries)
        {
            guard.Tick();
            Merge(entries, entry.ObjectNumber, entry.Entry);
        }

        offset = position;
        count = stream.Entries.Count;
        return true;
    }

    // The first entry for a number wins, because the sections are read newest first; object 0 heads the free list and is never an entry.
    private static void Merge(Dictionary<int, PdfXrefEntry> entries, int objectNumber, PdfXrefEntry entry)
    {
        if (objectNumber > 0)
        {
            _ = entries.TryAdd(objectNumber, entry);
        }
    }

    private static PrevKind ReadPrev(PdfDictionary trailer, int fileLength, ref int tolerated, out long offset)
    {
        offset = 0;
        PdfObject? value = trailer.Get("Prev"u8);
        if (value is null)
        {
            return PrevKind.None;
        }

        long position;
        if (value.AsInteger() is { } integer)
        {
            position = integer;
        }
        else if (value is PdfReal { Value: var real } && double.IsFinite(real) && real >= 0 && real < fileLength && real == Math.Floor(real))
        {
            // Some producers write the offset as a real number: 1234.0.
            tolerated++;
            position = (long)real;
        }
        else
        {
            return PrevKind.Invalid;
        }

        if (position == 0)
        {
            // Offset 0 is the header: no section is there, and some producers write it for "no previous section".
            tolerated++;
            return PrevKind.None;
        }

        if (position < 0)
        {
            return PrevKind.Invalid;
        }

        offset = position;
        return PrevKind.Offset;
    }

    // A newer revision that lost its startxref: after the startxref that was found, a trailer keyword at the start of a line, or a dictionary of /Type /XRef.
    private static bool HasLaterRevision(ReadOnlySpan<byte> file, PdfStartXref start, LimitGuard guard)
    {
        long tailStart = start.KeywordOffset + StartXrefKeyword.Length;
        if (tailStart < 0 || tailStart >= file.Length)
        {
            return false;
        }

        ReadOnlySpan<byte> tail = file.Slice((int)tailStart);
        int from = 0;
        while (from < tail.Length)
        {
            guard.Tick();
            int hit = tail.Slice(from).IndexOf(TrailerKeyword);
            if (hit < 0)
            {
                break;
            }

            int at = from + hit;
            int end = at + TrailerKeyword.Length;
            bool atLineStart = at > 0 && tail[at - 1] is (byte)'\n' or (byte)'\r';
            if (atLineStart && (end >= tail.Length || !PdfLexer.IsRegular(tail[end])))
            {
                return true;
            }

            from = end;
        }

        from = 0;
        while (from < tail.Length)
        {
            guard.Tick();
            int hit = tail.Slice(from).IndexOf(XrefTypeValue);
            if (hit < 0)
            {
                break;
            }

            int at = from + hit;
            int end = at + XrefTypeValue.Length;
            if ((end >= tail.Length || !PdfLexer.IsRegular(tail[end])) && EndsWithTypeKey(tail, at))
            {
                return true;
            }

            from = end;
        }

        return false;
    }

    // The bytes before the position, without the white space, end with the key /Type.
    private static bool EndsWithTypeKey(ReadOnlySpan<byte> tail, int position)
    {
        int end = position;
        while (end > 0 && PdfLexer.IsWhiteSpace(tail[end - 1]))
        {
            end--;
        }

        return tail.Slice(0, end).EndsWith(TypeKey);
    }

    private enum PrevKind : byte
    {
        None,
        Offset,
        Invalid,
    }
}

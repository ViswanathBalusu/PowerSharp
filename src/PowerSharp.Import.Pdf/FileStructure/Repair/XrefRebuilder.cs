// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Import.Pdf.FileStructure.Repair;

/// <summary>
/// The cross-reference information of a file rebuilt by scanning it (spec 31 section 6.2, FR-IMP-050 to FR-IMP-053): the last definition of every object
/// number, and the dictionaries that <see cref="TrailerReconstructor"/> makes a trailer of.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Scan"/> finds the headers <c>N G obj</c>; an object ends where the next header starts, so a missing <c>endobj</c> does no harm. The data of a
/// stream whose <c>/Length</c> is right is skipped, so that a PDF file embedded in it is not taken for a part of this one. The objects in object streams
/// are added by <see cref="AddCompressedObjects"/>, which needs a store that can decrypt them. What comes later in the file wins; the objects of an object
/// stream count as defined where the stream is.
/// </para>
/// <para>
/// The scan costs a constant number of passes over the file whatever it holds, reads at most <see cref="PdfImportLimits.MaxRepairScanBytes"/> (throws), and
/// reports no syntax problems, because the objects are parsed again when they are used.
/// </para>
/// </remarks>
internal sealed class XrefRebuilder : IPdfObjectLocator
{
    private const int MaxNumberDigits = 10;

    // The white space that is accepted between the parts of a header and before endstream; more would let damaged files cost a scan for each object.
    private const int MaxGap = 32;

    private readonly Dictionary<int, Definition> _objects = [];
    private readonly List<(long Offset, PdfDictionary Dictionary)> _trailers = [];
    private readonly List<Candidate> _objectStreams = [];
    private readonly List<Candidate> _catalogs = [];
    private readonly List<Candidate> _informations = [];
    private readonly List<Candidate> _encryptions = [];
    private readonly LimitGuard _guard;
    private readonly PdfImportLimits _limits;
    private bool _expanded;

    private XrefRebuilder(LimitGuard guard, PdfImportLimits limits)
    {
        _guard = guard;
        _limits = limits;
    }

    /// <inheritdoc />
    public int Size { get; private set; } = 1;

    /// <summary>Gets the number of objects found.</summary>
    public int RecoveredCount => _objects.Count;

    /// <summary>Gets the dictionaries of the trailers and cross-reference streams, the last in the file first.</summary>
    public IReadOnlyList<PdfDictionary> Trailers { get; private set; } = [];

    /// <summary>Gets the catalogs with a page tree that are stored directly in the file, in file order.</summary>
    public IEnumerable<PdfReference> Catalogs => Current(_catalogs);

    /// <summary>Gets the dictionaries that look like document information, in file order.</summary>
    public IEnumerable<PdfReference> Informations => Current(_informations);

    /// <summary>Gets the dictionaries of the standard security handler, in file order.</summary>
    public IEnumerable<PdfReference> Encryptions => Current(_encryptions);

    /// <summary>Gets the numbers of the objects that are stored in object streams, in ascending order.</summary>
    public IEnumerable<int> CompressedNumbers
    {
        get
        {
            List<int> numbers = [];
            foreach (KeyValuePair<int, Definition> item in _objects)
            {
                if (item.Value.Entry.Kind == PdfXrefEntryKind.Compressed)
                {
                    numbers.Add(item.Key);
                }
            }

            numbers.Sort();
            return numbers;
        }
    }

    /// <summary>Scans a file.</summary>
    /// <param name="file">The whole file.</param>
    /// <param name="names">The name table of the document.</param>
    /// <param name="guard">The guard of the import.</param>
    /// <param name="limits">The limits of the import.</param>
    /// <returns>What was found, which may be nothing.</returns>
    /// <exception cref="ResourceLimitExceededException">The file is longer than <see cref="PdfImportLimits.MaxRepairScanBytes"/> or has more objects than <see cref="PdfImportLimits.MaxObjects"/>.</exception>
    public static XrefRebuilder Scan(ReadOnlySpan<byte> file, PdfNameTable names, LimitGuard guard, PdfImportLimits limits)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(guard);
        ArgumentNullException.ThrowIfNull(limits);
        _ = guard.Check(limits[PdfLimitKind.MaxRepairScanBytes], file.Length);
        var result = new XrefRebuilder(guard, limits);
        ImportDiagnosticAggregator? aggregator = guard.Aggregator;
        guard.Aggregator = new ImportDiagnosticAggregator(new DiagnosticsReporter(SilentSink.Instance) { EmitTelemetry = false }, "repair");
        try
        {
            result.ScanObjects(file, names);
        }
        finally
        {
            guard.Aggregator = aggregator;
        }

        return result;
    }

    /// <inheritdoc />
    public PdfXrefEntry GetEntry(int objectNumber)
    {
        return _objects.TryGetValue(objectNumber, out Definition definition) ? definition.Entry : PdfXrefEntry.Free;
    }

    /// <summary>Adds the objects of the object streams; the second call does nothing.</summary>
    /// <param name="store">A store over this locator, which decrypts when the file is encrypted.</param>
    /// <param name="reader">The reader of object streams that the store uses.</param>
    public void AddCompressedObjects(PdfObjectStore store, ObjectStreamReader reader)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(reader);
        if (_expanded)
        {
            return;
        }

        _expanded = true;
        HashSet<int> containers = [];
        foreach (PdfReference container in Current(_objectStreams))
        {
            _ = containers.Add(container.ObjectNumber);
        }

        foreach (PdfReference container in Current(_objectStreams))
        {
            // Section 7.5.7: the generation of an object stream is 0.
            if (container.Generation != 0 || store.Resolve(container).AsStream() is not { } stream)
            {
                continue;
            }

            long position = _objects[container.ObjectNumber].Position;
            ReadOnlySpan<ObjectStreamMember> members = reader.ReadMembers(store, stream, container.ObjectNumber);
            for (int i = 0; i < members.Length; i++)
            {
                _guard.Tick();
                int number = members[i].Number;
                if (number > 0 && !containers.Contains(number) && (!_objects.TryGetValue(number, out Definition other) || other.Position <= position))
                {
                    Add(number, new Definition(PdfXrefEntry.Compressed(container.ObjectNumber, i), position));
                }
            }
        }
    }

    private static bool IsNamed(PdfObject? value, ReadOnlySpan<byte> name)
    {
        return value is PdfName actual && actual.Equals(name);
    }

    // The next header N G obj at or after a position: its first byte, the byte after obj, and its numbers.
    private static bool TryFindHeader(ReadOnlySpan<byte> file, int from, LimitGuard guard, out Header header)
    {
        int position = from;
        while (position < file.Length)
        {
            guard.Tick();
            int hit = file[position..].IndexOf("obj"u8);
            if (hit < 0)
            {
                break;
            }

            int keyword = position + hit;
            position = keyword + 3;
            if (position < file.Length && PdfLexer.IsRegular(file[position]))
            {
                continue;
            }

            int cursor = keyword;
            if (TryReadBack(file, from, ref cursor, out int generation) && TryReadBack(file, from, ref cursor, out int number) && number > 0)
            {
                header = new Header(cursor, position, number, generation);
                return true;
            }
        }

        header = default;
        return false;
    }

    // A number before the cursor, with white space between the two; the cursor moves to its first digit.
    private static bool TryReadBack(ReadOnlySpan<byte> file, int from, ref int cursor, out int value)
    {
        value = 0;
        int end = cursor;
        while (end > from && cursor - end < MaxGap && PdfLexer.IsWhiteSpace(file[end - 1]))
        {
            end--;
        }

        int start = end;
        while (start > from && end - start <= MaxNumberDigits && file[start - 1] is >= (byte)'0' and <= (byte)'9')
        {
            start--;
        }

        if (end == cursor || start == end || end - start > MaxNumberDigits
            || !long.TryParse(file[start..end], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long parsed)
            || parsed > int.MaxValue - 1)
        {
            return false;
        }

        value = (int)parsed;
        cursor = start;
        return true;
    }

    private IEnumerable<PdfReference> Current(List<Candidate> candidates)
    {
        // A candidate that a later definition of its number replaced is out of date.
        foreach (Candidate candidate in candidates)
        {
            if (GetEntry(candidate.Number) is { Kind: PdfXrefEntryKind.InUse } entry && entry.Offset == candidate.Offset)
            {
                yield return new PdfReference(candidate.Number, entry.Generation);
            }
        }
    }

    private void Add(int number, Definition definition)
    {
        _objects[number] = definition;
        _ = _guard.Check(_limits[PdfLimitKind.MaxObjects], _objects.Count);
        Size = Math.Max(Size, number + 1);
    }

    private void ScanObjects(ReadOnlySpan<byte> file, PdfNameTable names)
    {
        int between = 0;
        bool more = TryFindHeader(file, 0, _guard, out Header header);
        while (more)
        {
            ScanTrailers(file, between, header.Start, names);
            int resume = header.End;
            more = TryFindHeader(file, resume, _guard, out Header next);
            int end = more ? next.Start : file.Length;
            Add(header.Number, new Definition(PdfXrefEntry.InUse(header.Start, header.Generation), header.Start));
            if (TryReadDictionary(file[..end], resume, names, out PdfDictionary? dictionary, out int after))
            {
                int dataEnd = Classify(file, header, dictionary!, after);
                if (dataEnd > end)
                {
                    // The headers up to there belong to the data of the stream.
                    resume = dataEnd;
                    more = TryFindHeader(file, resume, _guard, out next);
                }
                else if (dataEnd >= 0)
                {
                    resume = dataEnd;
                }
            }

            between = resume;
            header = next;
        }

        ScanTrailers(file, between, file.Length, names);
        _trailers.Reverse();
        Trailers = _trailers.ConvertAll(static trailer => trailer.Dictionary);
    }

    // The trailers between two objects; the end of an object is searched too, because its endobj may be missing.
    private void ScanTrailers(ReadOnlySpan<byte> file, int from, int end, PdfNameTable names)
    {
        ReadOnlySpan<byte> part = file[..end];
        int next = from + Math.Max(-1, part[from..].IndexOf("trailer"u8));
        while (next >= from && part[next..].StartsWith("trailer"u8))
        {
            int start = next + "trailer"u8.Length;
            int following = part[start..].IndexOf("trailer"u8);
            int limit = following < 0 ? end : start + following;
            if (TryReadDictionary(part[..limit], start, names, out PdfDictionary? dictionary, out _))
            {
                _trailers.Add((next, dictionary!));
            }

            if (following < 0)
            {
                break;
            }

            next = limit;
        }
    }

    private bool TryReadDictionary(ReadOnlySpan<byte> part, int start, PdfNameTable names, out PdfDictionary? dictionary, out int end)
    {
        dictionary = null;
        end = start;
        int position = start;
        while (position < part.Length && PdfLexer.IsWhiteSpace(part[position]))
        {
            position++;
        }

        if (!part[position..].StartsWith("<<"u8))
        {
            return false;
        }

        var parser = new PdfObjectParser(part, names, _guard, _limits);
        parser.Seek(position);
        dictionary = parser.ReadObject().AsDictionary();
        end = parser.Position;
        return dictionary is not null;
    }

    // Records what the object may be needed for. Returns the end of the data when the object is a stream whose length is right, otherwise -1.
    private int Classify(ReadOnlySpan<byte> file, Header header, PdfDictionary dictionary, int after)
    {
        var candidate = new Candidate(header.Number, header.Start);
        PdfObject? type = dictionary.Get("Type"u8);
        int cursor = after;
        while (cursor < file.Length && cursor - after < MaxGap && PdfLexer.IsWhiteSpace(file[cursor]))
        {
            cursor++;
        }

        if (file[cursor..].StartsWith("stream"u8))
        {
            if (IsNamed(type, "XRef"u8))
            {
                _trailers.Add((header.Start, dictionary));
            }
            else if (IsNamed(type, "ObjStm"u8))
            {
                _objectStreams.Add(candidate);
            }

            return EndOfData(file, cursor + "stream"u8.Length, dictionary.Get("Length"u8)?.AsInteger());
        }

        if (IsNamed(type, "Catalog"u8) && dictionary.ContainsKey("Pages"u8))
        {
            _catalogs.Add(candidate);
        }
        else if (IsNamed(dictionary.Get("Filter"u8), "Standard"u8) && dictionary.ContainsKey("O"u8) && dictionary.ContainsKey("U"u8))
        {
            _encryptions.Add(candidate);
        }
        else if (type is null && (dictionary.ContainsKey("Producer"u8) || dictionary.ContainsKey("CreationDate"u8)))
        {
            _informations.Add(candidate);
        }

        return -1;
    }

    private static int EndOfData(ReadOnlySpan<byte> file, int start, long? length)
    {
        if (file[start..].StartsWith("\r\n"u8))
        {
            start += 2;
        }
        else if (start < file.Length && file[start] is (byte)'\n' or (byte)'\r')
        {
            start++;
        }

        if (length is not { } count || count < 0 || count > file.Length - start)
        {
            return -1;
        }

        int end = start + (int)count;
        int cursor = end;
        while (cursor < file.Length && cursor - end < MaxGap && PdfLexer.IsWhiteSpace(file[cursor]))
        {
            cursor++;
        }

        return file[cursor..].StartsWith("endstream"u8) ? cursor + "endstream"u8.Length : -1;
    }

    private readonly record struct Header(int Start, int End, int Number, int Generation);

    private readonly record struct Definition(PdfXrefEntry Entry, long Position);

    private readonly record struct Candidate(int Number, long Offset);

    // The scan parses with an aggregator of its own, which is never completed; this sink is what its reporter has to have.
    private sealed class SilentSink : IDiagnosticsSink
    {
        public static SilentSink Instance { get; } = new();

        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            return DiagnosticAction.Continue;
        }
    }
}

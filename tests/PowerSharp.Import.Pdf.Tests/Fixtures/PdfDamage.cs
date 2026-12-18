// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PowerSharp.Import.Pdf.Tests.Fixtures;

/// <summary>
/// Damage that real files have (spec 31 TR-IMP-002): each operation takes a <see cref="PdfTestFile"/> and returns a new one with the bytes changed and the
/// expectations updated, so operations can be combined. Operations that leave the cross-reference data unusable set
/// <see cref="PdfTestFile.RequiresRepair"/> and replace <see cref="PdfTestFile.Objects"/> by what scanning the remaining bytes finds (FR-IMP-050); the others
/// leave the objects as they are, because the cross-reference data still leads to them (FR-IMP-052, FR-IMP-030). Operations that blank bytes write spaces,
/// so that nothing else moves.
/// </summary>
internal static class PdfDamage
{
    /// <summary>
    /// Cuts the file. When the <c>startxref</c> of the newest section is cut, the file needs repair, and the objects and sections that end after the cut are
    /// gone.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="length">The new length, from 0 to the length of the file.</param>
    /// <returns>The shorter file.</returns>
    public static PdfTestFile Truncate(PdfTestFile file, int length)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, file.Length);
        PdfExpectedRevision? last = file.Revisions.Count > 0 ? file.Revisions[^1] : null;
        bool lostStartXref = last is null || last.StartXrefKeywordOffset < 0 || last.StartXrefValueOffset + last.StartXrefValueWidth > length;
        List<PdfFileObject> definitions = [.. file.Definitions.Where(definition => definition.EndOffset <= length)];
        List<PdfExpectedRevision> revisions = [];
        foreach (PdfExpectedRevision revision in file.Revisions.Where(revision => revision.TrailerEnd <= length))
        {
            bool startXrefIntact = revision.StartXrefKeywordOffset >= 0 && revision.StartXrefValueOffset + revision.StartXrefValueWidth <= length;
            revisions.Add(startXrefIntact ? revision : revision with { StartXrefKeywordOffset = -1, StartXrefValueOffset = -1, StartXrefValue = -1, StartXrefValueWidth = 0 });
        }

        return Finish(file, file.Bytes.Span[..length].ToArray(), definitions, revisions, file.RequiresRepair || lostStartXref, "Truncated to " + Int(length) + " of " + Int(file.Length) + " bytes.");
    }

    /// <summary>
    /// Inserts a comment line after the header, so that every object, section and keyword after it is <paramref name="delta"/> bytes further on while the
    /// offsets in the cross-reference data, the <c>/Prev</c> entries and <c>startxref</c> are unchanged: all of them point <paramref name="delta"/> bytes too
    /// early.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="delta">The number of bytes to insert, 2 or more.</param>
    /// <returns>The file with stale offsets; the claims of <see cref="PdfTestFile.Revisions"/> keep the old values.</returns>
    public static PdfTestFile ShiftOffsets(PdfTestFile file, int delta)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentOutOfRangeException.ThrowIfLessThan(delta, 2);
        byte[] filler = Encoding.Latin1.GetBytes("%" + new string('x', delta - 2) + "\n");
        byte[] bytes = [.. file.Bytes.Span[..file.HeaderLength], .. filler, .. file.Bytes.Span[file.HeaderLength..]];
        List<PdfFileObject> definitions = [.. file.Definitions.Select(definition => definition.Shifted(delta))];
        List<PdfExpectedRevision> revisions = [.. file.Revisions.Select(revision => revision.Shifted(delta))];
        return Finish(file, bytes, definitions, revisions, true, "Inserted " + Int(delta) + " bytes after the header; every offset of the file structure is " + Int(delta) + " too small.");
    }

    /// <summary>
    /// Rewrites the offset of one entry of a classic table (the newest table that lists the object as in use), so that it leads to another place while the
    /// object stays where it is (FR-IMP-046).
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="number">The object number.</param>
    /// <param name="newOffset">The offset that the entry states, 0 to 9,999,999,999.</param>
    /// <returns>The file with the entry changed; the claim of the section keeps the new offset.</returns>
    public static PdfTestFile RedirectTableEntry(PdfTestFile file, int number, long newOffset)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentOutOfRangeException.ThrowIfNegative(newOffset);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(newOffset, 9_999_999_999);
        PdfExpectedRevision revision = file.Revisions.LastOrDefault(candidate => candidate.TableEntryOffsets.ContainsKey(number)
            && candidate.Entries.Any(entry => entry.Number == number && entry.Kind == PdfEntryKind.InUse))
            ?? throw new InvalidOperationException("No intact table lists object " + Int(number) + " as in use.");
        byte[] bytes = file.Bytes.ToArray();
        Encoding.Latin1.GetBytes(newOffset.ToString("D10", CultureInfo.InvariantCulture)).CopyTo(bytes, revision.TableEntryOffsets[number]);
        List<PdfExpectedObject> entries = [.. revision.Entries.Select(entry => entry.Number == number && entry.Kind == PdfEntryKind.InUse ? entry with { Offset = newOffset } : entry)];
        List<PdfExpectedRevision> revisions = [.. file.Revisions.Select(candidate => candidate.Index == revision.Index ? candidate with { Entries = entries } : candidate)];
        return Finish(file, bytes, [.. file.Definitions], revisions, true, "The table entry of object " + Int(number) + " states offset " + Int(newOffset) + " instead of its place.");
    }

    /// <summary>
    /// Blanks the trailer of the newest section: the <c>trailer</c> keyword and its dictionary, or for a cross-reference stream the whole stream object, whose
    /// dictionary is the trailer. The section is no longer intact and <c>startxref</c> still points at it.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The file without that trailer.</returns>
    public static PdfTestFile RemoveTrailer(PdfTestFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        PdfExpectedRevision revision = file.Revisions.Count > 0 ? file.Revisions[^1] : throw new InvalidOperationException("The file has no intact section.");
        byte[] bytes = file.Bytes.ToArray();
        List<PdfFileObject> definitions = [.. file.Definitions];
        if (revision.Form == PdfXrefForm.Stream)
        {
            PdfFileObject stream = definitions.Last(definition => definition.Role == PdfObjectRole.XrefStream && definition.Offset == revision.XrefOffset);
            Blank(bytes, stream.Offset, stream.EndOffset);
            definitions.Remove(stream);
        }
        else
        {
            Blank(bytes, revision.TrailerOffset, revision.TrailerEnd);
        }

        return Finish(file, bytes, definitions, [.. file.Revisions.Take(file.Revisions.Count - 1)], true, "The trailer of section " + Int(revision.Index) + " is blank.");
    }

    /// <summary>Blanks <c>startxref</c> and its offset in the newest section, leaving the end-of-file marker.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The file without that <c>startxref</c>.</returns>
    public static PdfTestFile RemoveStartXref(PdfTestFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        PdfExpectedRevision revision = file.Revisions.Count > 0 && file.Revisions[^1].StartXrefKeywordOffset >= 0
            ? file.Revisions[^1]
            : throw new InvalidOperationException("The file has no startxref.");
        byte[] bytes = file.Bytes.ToArray();
        Blank(bytes, revision.StartXrefKeywordOffset, revision.StartXrefValueOffset + revision.StartXrefValueWidth);
        List<PdfExpectedRevision> revisions = [.. file.Revisions.Take(file.Revisions.Count - 1), revision with { StartXrefKeywordOffset = -1, StartXrefValueOffset = -1, StartXrefValue = -1, StartXrefValueWidth = 0 }];
        return Finish(file, bytes, [.. file.Definitions], revisions, true, "The startxref of section " + Int(revision.Index) + " is blank.");
    }

    /// <summary>
    /// Writes another value for <c>/Length</c> of a stream (the newest definition of the object). The data stays where it is; a reader that trusts the length
    /// reads other bytes (FR-IMP-030). The cross-reference data stays valid, so no repair is needed.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="number">The object number of a stream.</param>
    /// <param name="declaredLength">The value to write, 0 to 9,999,999,999.</param>
    /// <returns>The file with the wrong length.</returns>
    public static PdfTestFile WrongLength(PdfTestFile file, int number, long declaredLength)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentOutOfRangeException.ThrowIfNegative(declaredLength);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(declaredLength, 9_999_999_999);
        int position = FindDefinition(file, number);
        PdfFileObject definition = file.Definitions[position];
        if (definition.LengthValueOffset < 0)
        {
            throw new InvalidOperationException("Object " + Int(number) + " is not a stream.");
        }

        byte[] bytes = file.Bytes.ToArray();
        Encoding.Latin1.GetBytes(Int(declaredLength).PadRight(10)).CopyTo(bytes, definition.LengthValueOffset);
        List<PdfFileObject> definitions = [.. file.Definitions];
        definitions[position] = definition with { DeclaredLength = declaredLength, Body = definition.Body.Replace("/Length " + Int(definition.DeclaredLength).PadRight(10), "/Length " + Int(declaredLength).PadRight(10), StringComparison.Ordinal) };
        return Finish(
            file,
            bytes,
            definitions,
            [.. file.Revisions],
            file.RequiresRepair,
            "Object " + Int(number) + " declares /Length " + Int(declaredLength) + " for " + Int(definition.StreamData!.Length) + " bytes of data.");
    }

    /// <summary>
    /// Blanks the <c>endobj</c> keyword of an object (the newest definition of the number). The cross-reference data stays valid, so no repair is needed
    /// (FR-IMP-052).
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="number">The object number.</param>
    /// <returns>The file with the object not closed.</returns>
    public static PdfTestFile RemoveEndObj(PdfTestFile file, int number)
    {
        ArgumentNullException.ThrowIfNull(file);
        PdfFileObject definition = file.Definitions[FindDefinition(file, number)];
        byte[] bytes = file.Bytes.ToArray();
        Blank(bytes, definition.EndObjOffset, definition.EndOffset);
        return Finish(file, bytes, [.. file.Definitions], [.. file.Revisions], file.RequiresRepair, "Object " + Int(number) + " has no endobj.");
    }

    // The objects that scanning finds: the last definition of every number, in file order; the objects of an object stream count where the stream is.
    private static Dictionary<int, PdfExpectedObject> Scan(IEnumerable<PdfFileObject> definitions)
    {
        var map = new Dictionary<int, PdfExpectedObject>();
        foreach (PdfFileObject definition in definitions.OrderBy(definition => definition.Offset))
        {
            map[definition.Number] = definition.ToExpected();
            foreach (PdfExpectedObject member in definition.MemberEntries())
            {
                map[member.Number] = member;
            }
        }

        return map;
    }

    private static PdfTestFile Finish(
        PdfTestFile file,
        byte[] bytes,
        IReadOnlyList<PdfFileObject> definitions,
        IReadOnlyList<PdfExpectedRevision> revisions,
        bool requiresRepair,
        string note)
    {
        IReadOnlyDictionary<int, PdfExpectedObject> objects = requiresRepair ? Scan(definitions) : UpdateLengths(file.Objects, definitions);
        return file.With(bytes, definitions, revisions, objects, requiresRepair, note);
    }

    // Without repair the entries stay, except that a stream whose length was changed says so.
    private static Dictionary<int, PdfExpectedObject> UpdateLengths(IReadOnlyDictionary<int, PdfExpectedObject> objects, IReadOnlyList<PdfFileObject> definitions)
    {
        var map = new Dictionary<int, PdfExpectedObject>(objects);
        foreach (PdfFileObject definition in definitions)
        {
            if (map.TryGetValue(definition.Number, out PdfExpectedObject? entry) && entry.Kind == PdfEntryKind.InUse && entry.Offset == definition.Offset)
            {
                map[definition.Number] = entry with { DeclaredLength = definition.DeclaredLength, Body = definition.Body };
            }
        }

        return map;
    }

    private static int FindDefinition(PdfTestFile file, int number)
    {
        for (int i = file.Definitions.Count - 1; i >= 0; i--)
        {
            if (file.Definitions[i].Number == number)
            {
                return i;
            }
        }

        throw new InvalidOperationException("The file has no object " + Int(number) + ".");
    }

    private static void Blank(byte[] bytes, long start, long end)
    {
        bytes.AsSpan((int)start, (int)(end - start)).Fill((byte)' ');
    }

    private static string Int(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}

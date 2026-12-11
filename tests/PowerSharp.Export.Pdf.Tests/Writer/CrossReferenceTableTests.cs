// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Writer;

/// <summary>
/// Tests of the file header, the classic cross-reference table and the trailer (T27.01.03). The expected bytes are written by hand from
/// ISO 32000-2 sections 7.5.2 to 7.5.5 and spec 27 FR-PDF-020, FR-PDF-024, FR-PDF-025 and FR-PDF-039, and the table is read back with a
/// small reader in this file that follows <c>startxref</c> the way a PDF consumer does, so the offsets are checked against the bytes of the
/// file and not against the writer's own bookkeeping.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CrossReferenceTableTests
{
    private static readonly byte[] s_identifier = [0x01, 0x23, 0x45, 0x67, 0x89, 0xAB, 0xCD, 0xEF, 0xFE, 0xDC, 0xBA, 0x98, 0x76, 0x54, 0x32, 0x10];

    private const string IdentifierHex = "0123456789ABCDEFFEDCBA9876543210";

    // Writes a complete file: header, the catalog, the page tree root, extra dictionary objects of a given count, and the tail.
    private static byte[] BuildFile(
        int extraObjects = 0,
        int infoObject = -1,
        int encryptObject = -1,
        Stream? destination = null,
        int bufferSize = CountingOutput.DefaultBufferSize,
        int major = 1,
        int minor = 7)
    {
        MemoryStream memory = new();
        using CountingOutput output = new(destination ?? memory, bufferSize);
        PdfObjectWriter objects = new(output);
        PdfFileStructure.WriteHeader(output, major, minor);

        int[] extra = new int[extraObjects];
        for (int index = 0; index < extraObjects; index++)
        {
            extra[index] = objects.AllocateObjectNumber();
        }

        WriteDictionary(objects, 1, "Catalog");
        WriteDictionary(objects, 2, "Pages");
        foreach (int number in extra)
        {
            WriteDictionary(objects, number, "Extra");
        }

        PdfFileStructure.WriteTrailer(
            objects,
            s_identifier,
            infoObject < 0 ? 0 : extra[infoObject],
            encryptObject < 0 ? 0 : extra[encryptObject]);
        output.Flush();
        return memory.ToArray();
    }

    private static void WriteDictionary(PdfObjectWriter objects, int number, string type)
    {
        PdfValueWriter values = objects.BeginObject(number);
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName(type);
        values.EndDictionary();
        objects.EndObject();
    }

    private static string Latin1(byte[] bytes)
    {
        return Encoding.Latin1.GetString(bytes);
    }

    private sealed record ParsedTail(long StartXref, int First, int Count, List<string> Entries, string TrailerText);

    // Reads the tail the way a consumer does: from the end to "startxref", to the table, its entries, the trailer.
    private static ParsedTail ParseTail(byte[] file)
    {
        string text = Latin1(file);
        int startxref = text.LastIndexOf("startxref\n", StringComparison.Ordinal);
        Assert.IsGreaterThanOrEqualTo(0, startxref, "No startxref found.");
        int offsetStart = startxref + "startxref\n".Length;
        int offsetEnd = text.IndexOf('\n', offsetStart);
        long tableOffset = long.Parse(text.AsSpan(offsetStart, offsetEnd - offsetStart), CultureInfo.InvariantCulture);

        Assert.IsTrue(text.AsSpan((int)tableOffset).StartsWith("xref\n"), "startxref does not point at the keyword xref.");
        int lineStart = (int)tableOffset + 5;
        int lineEnd = text.IndexOf('\n', lineStart);
        string[] subsection = text[lineStart..lineEnd].Split(' ');
        Assert.HasCount(2, subsection, "The subsection header must be 'first count'.");
        int first = int.Parse(subsection[0], CultureInfo.InvariantCulture);
        int count = int.Parse(subsection[1], CultureInfo.InvariantCulture);

        List<string> entries = [];
        int position = lineEnd + 1;
        for (int index = 0; index < count; index++)
        {
            entries.Add(text.Substring(position, 20));
            position += 20;
        }

        Assert.IsTrue(text.AsSpan(position).StartsWith("trailer\n"), "The trailer must follow the last entry directly.");
        int trailerStart = position + "trailer\n".Length;
        return new ParsedTail(tableOffset, first, count, entries, text[trailerStart..startxref]);
    }

    // Header -----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-020")]
    [DataRow(1, 4, "%PDF-1.4\n")]
    [DataRow(1, 5, "%PDF-1.5\n")]
    [DataRow(1, 6, "%PDF-1.6\n")]
    [DataRow(1, 7, "%PDF-1.7\n")]
    [DataRow(2, 0, "%PDF-2.0\n")]
    public void WriteHeader_ForEveryVersion_WritesTheVersionLineAndTheBinaryComment(int major, int minor, string versionLine)
    {
        MemoryStream memory = new();
        using CountingOutput output = new(memory);

        PdfFileStructure.WriteHeader(output, major, minor);
        output.Flush();

        byte[] expected = [.. Encoding.ASCII.GetBytes(versionLine), (byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n'];
        CollectionAssert.AreEqual(expected, memory.ToArray());
        Assert.AreEqual(expected.Length, output.Position);
    }

    [TestMethod]
    [Requirement("FR-PDF-020")]
    [DataRow(1, 3)]
    [DataRow(1, 8)]
    [DataRow(1, 0)]
    [DataRow(2, 1)]
    [DataRow(3, 0)]
    [DataRow(0, 7)]
    public void WriteHeader_ForAnUndefinedVersion_Throws(int major, int minor)
    {
        using CountingOutput output = new(new MemoryStream());

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PdfFileStructure.WriteHeader(output, major, minor));

        Assert.AreEqual(0, output.Position);
    }

    [TestMethod]
    [Requirement("FR-PDF-020")]
    public void WriteHeader_AfterOtherBytes_Throws()
    {
        using CountingOutput output = new(new MemoryStream());
        output.WriteByte((byte)' ');

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => PdfFileStructure.WriteHeader(output, 1, 7));
    }

    // Table ------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-020")]
    [Requirement("FR-PDF-021")]
    [Requirement("FR-PDF-024")]
    [Requirement("FR-PDF-025")]
    [Requirement("FR-PDF-039")]
    public void WriteTrailer_OfTheSmallestFile_MatchesTheHandWrittenBytes()
    {
        // The header is 15 bytes. Object 1 is "1 0 obj\n" (8), "<</Type/Catalog>>" (17) and "\nendobj\n" (8), so it spans 15 to 48; object 2
        // is 8 + 15 + 8 bytes, so it starts at 48 and the table starts at 79.
        string expected =
            "%PDF-1.7\n%âãÏÓ\n" +
            "1 0 obj\n<</Type/Catalog>>\nendobj\n" +
            "2 0 obj\n<</Type/Pages>>\nendobj\n";
        byte[] file = BuildFile();
        string text = Latin1(file);

        string tail =
            "xref\n0 3\n" +
            "0000000000 65535 f \n" +
            "0000000015 00000 n \n" +
            "0000000048 00000 n \n" +
            "trailer\n<</Size 3/Root 1 0 R/ID[<" + IdentifierHex + "><" + IdentifierHex + ">]>>\n" +
            "startxref\n79\n%%EOF\n";
        Assert.AreEqual(expected + tail, text);
        Assert.AreEqual(79, expected.Length);
    }

    [TestMethod]
    [Requirement("FR-PDF-024")]
    public void WriteTrailer_EveryEntry_IsTwentyBytesAndEntryZeroIsTheFreeHead()
    {
        byte[] file = BuildFile(extraObjects: 700);

        ParsedTail tail = ParseTail(file);

        Assert.AreEqual(0, tail.First);
        Assert.AreEqual(703, tail.Count);
        Assert.HasCount(703, tail.Entries);
        Assert.AreEqual("0000000000 65535 f \n", tail.Entries[0]);
        foreach (string entry in tail.Entries)
        {
            Assert.AreEqual(20, entry.Length);
            Assert.IsTrue(entry.EndsWith(" \n", StringComparison.Ordinal), "An entry must end in space and LF.");
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-024")]
    [Requirement("FR-PDF-039")]
    public void WriteTrailer_OffsetsOfAllEntries_PointAtTheirObjectsAndNoOtherEntryIsFree()
    {
        // 700 extra objects: more than two batches of the table writer, with a small output buffer so writes straddle flushes.
        byte[] file = BuildFile(extraObjects: 700, bufferSize: 97);
        string text = Latin1(file);

        ParsedTail tail = ParseTail(file);

        long previous = -1;
        for (int number = 1; number < tail.Count; number++)
        {
            string entry = tail.Entries[number];
            Assert.AreEqual(" 00000 n \n", entry[10..], "Entry " + number + " must be in use, generation 0.");
            Assert.IsFalse(entry.AsSpan(0, 10).ContainsAnyExceptInRange('0', '9'), "Offsets are ten ASCII digits.");
            long offset = long.Parse(entry.AsSpan(0, 10), CultureInfo.InvariantCulture);
            Assert.IsTrue(
                text.AsSpan((int)offset).StartsWith(number.ToString(CultureInfo.InvariantCulture) + " 0 obj\n"),
                "Entry " + number + " at offset " + offset + " does not point at '" + number + " 0 obj'.");
            Assert.IsTrue(offset != previous);
            previous = offset;
        }

        Assert.AreEqual(1, tail.Entries.Count(static entry => entry.Contains(" f ", StringComparison.Ordinal)), "Only entry 0 may be free.");
    }

    [TestMethod]
    [Requirement("FR-PDF-025")]
    public void WriteTrailer_StartXref_IsTheOffsetOfTheKeywordXref()
    {
        byte[] file = BuildFile(extraObjects: 40);
        string text = Latin1(file);

        ParsedTail tail = ParseTail(file);

        Assert.AreEqual(text.IndexOf("\nxref\n", StringComparison.Ordinal) + 1, tail.StartXref);
        Assert.AreEqual(1, Regex.Count(text, "\nxref\n"), "A file with one table and no incremental update has exactly one xref section.");
        Assert.AreEqual(1, Regex.Count(text, "startxref\n"));
        Assert.AreEqual(1, Regex.Count(text, "%%EOF"));
    }

    [TestMethod]
    [Requirement("FR-PDF-021")]
    public void WriteTrailer_EndsTheFileWithEofAndExactlyOneLineFeed()
    {
        byte[] file = BuildFile(extraObjects: 3);

        string text = Latin1(file);
        Assert.IsTrue(text.EndsWith("\n%%EOF\n", StringComparison.Ordinal));
        Assert.IsFalse(text.EndsWith("\n\n", StringComparison.Ordinal));
        Assert.IsFalse(text.Contains('\r'), "LF is the only line ending.");
    }

    [TestMethod]
    [Requirement("FR-PDF-025")]
    public void WriteTrailer_WithoutInfoAndEncrypt_HasSizeRootAndIdOnly()
    {
        ParsedTail tail = ParseTail(BuildFile(extraObjects: 4));

        Assert.AreEqual(
            "<</Size 7/Root 1 0 R/ID[<" + IdentifierHex + "><" + IdentifierHex + ">]>>\n",
            tail.TrailerText);
        Assert.IsFalse(tail.TrailerText.Contains("/Info", StringComparison.Ordinal));
        Assert.IsFalse(tail.TrailerText.Contains("/Encrypt", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-PDF-025")]
    public void WriteTrailer_WithInfoAndEncrypt_NamesBothAfterTheId()
    {
        // The extra objects are 3, 4 and 5; index 0 is the information dictionary and index 2 the encryption dictionary.
        ParsedTail tail = ParseTail(BuildFile(extraObjects: 3, infoObject: 0, encryptObject: 2));

        Assert.AreEqual(
            "<</Size 6/Root 1 0 R/ID[<" + IdentifierHex + "><" + IdentifierHex + ">]/Info 3 0 R/Encrypt 5 0 R>>\n",
            tail.TrailerText);
    }

    [TestMethod]
    [Requirement("FR-PDF-025")]
    public void WriteTrailer_WithInfoOnly_OmitsEncrypt()
    {
        ParsedTail tail = ParseTail(BuildFile(extraObjects: 1, infoObject: 0));

        Assert.AreEqual("<</Size 4/Root 1 0 R/ID[<" + IdentifierHex + "><" + IdentifierHex + ">]/Info 3 0 R>>\n", tail.TrailerText);
    }

    [TestMethod]
    [Requirement("FR-PDF-025")]
    public void WriteTrailer_SizeIsTheHighestObjectNumberPlusOne_AndEqualsTheEntryCount()
    {
        byte[] file = BuildFile(extraObjects: 9);

        ParsedTail tail = ParseTail(file);

        Assert.AreEqual(12, tail.Count);
        Assert.IsTrue(tail.TrailerText.StartsWith("<</Size 12/", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-PDF-025")]
    public void WriteTrailer_ReturnsTheOffsetOfTheTable()
    {
        MemoryStream memory = new();
        using CountingOutput output = new(memory);
        PdfObjectWriter objects = new(output);
        PdfFileStructure.WriteHeader(output, 2, 0);
        WriteDictionary(objects, 1, "Catalog");
        WriteDictionary(objects, 2, "Pages");
        long before = output.Position;

        long tableOffset = PdfFileStructure.WriteTrailer(objects, s_identifier);

        Assert.AreEqual(before, tableOffset);
        output.Flush();
        Assert.IsTrue(Latin1(memory.ToArray()).AsSpan((int)tableOffset).StartsWith("xref\n"));
    }

    [TestMethod]
    [Requirement("FR-PDF-038")]
    public void WriteTrailer_OnANonSeekableStream_ProducesTheBytesOfAMemoryStream()
    {
        byte[] expected = BuildFile(extraObjects: 300);
        MemoryStream sink = new();
        NonSeekableStream pipe = new(sink);

        _ = BuildFile(extraObjects: 300, destination: pipe, bufferSize: 61);

        CollectionAssert.AreEqual(expected, sink.ToArray());
    }

    [TestMethod]
    [Requirement("FR-PDF-007")]
    public void WriteTrailer_TwiceWithTheSameInput_GivesIdenticalBytes()
    {
        CollectionAssert.AreEqual(BuildFile(extraObjects: 12, infoObject: 3), BuildFile(extraObjects: 12, infoObject: 3));
    }

    // Entries ----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-024")]
    [DataRow(0L, "0000000000 00000 n \n")]
    [DataRow(15L, "0000000015 00000 n \n")]
    [DataRow(1234567890L, "1234567890 00000 n \n")]
    [DataRow(9_999_999_999L, "9999999999 00000 n \n")]
    public void FormatInUseEntry_Offset_IsTenDigitsAndGenerationZero(long offset, string expected)
    {
        Span<byte> entry = stackalloc byte[CrossReferenceTable.EntryLength];

        CrossReferenceTable.FormatInUseEntry(offset, entry);

        Assert.AreEqual(expected, Encoding.ASCII.GetString(entry));
    }

    [TestMethod]
    [Requirement("FR-PDF-024")]
    public void FormatFreeEntry_WritesTheHeadOfTheFreeList()
    {
        byte[] entry = new byte[CrossReferenceTable.EntryLength];

        CrossReferenceTable.FormatFreeEntry(entry);

        Assert.AreEqual("0000000000 65535 f \n", Encoding.ASCII.GetString(entry));
    }

    [TestMethod]
    [Requirement("FR-PDF-024")]
    public void FormatEntry_WithAnOutOfRangeOffsetOrAShortDestination_Throws()
    {
        byte[] entry = new byte[CrossReferenceTable.EntryLength];

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CrossReferenceTable.FormatInUseEntry(10_000_000_000L, entry));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CrossReferenceTable.FormatInUseEntry(-1, entry));
        _ = Assert.ThrowsExactly<ArgumentException>(() => CrossReferenceTable.FormatInUseEntry(1, new byte[19]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => CrossReferenceTable.FormatFreeEntry(new byte[19]));
    }

    // Misuse -----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-039")]
    public void WriteTrailer_WithAnAllocatedObjectThatIsNotWritten_ThrowsBeforeWritingAnything()
    {
        using CountingOutput output = new(new MemoryStream());
        PdfObjectWriter objects = new(output);
        WriteDictionary(objects, 1, "Catalog");
        WriteDictionary(objects, 2, "Pages");
        _ = objects.AllocateObjectNumber();
        long before = output.Position;

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => PdfFileStructure.WriteTrailer(objects, s_identifier));

        Assert.AreEqual(before, output.Position, "A rejected tail must leave the output untouched.");
    }

    [TestMethod]
    [Requirement("FR-PDF-025")]
    public void WriteTrailer_WhileAnObjectIsOpen_Throws()
    {
        using CountingOutput output = new(new MemoryStream());
        PdfObjectWriter objects = new(output);
        WriteDictionary(objects, 1, "Catalog");
        _ = objects.BeginObject(2);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => PdfFileStructure.WriteTrailer(objects, s_identifier));
    }

    [TestMethod]
    [Requirement("FR-PDF-025")]
    public void WriteTrailer_WithoutTheCatalog_Throws()
    {
        using CountingOutput output = new(new MemoryStream());
        PdfObjectWriter objects = new(output);
        WriteDictionary(objects, 2, "Pages");

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => PdfFileStructure.WriteTrailer(objects, s_identifier));
    }

    [TestMethod]
    [Requirement("FR-PDF-025")]
    public void WriteTrailer_WithAnInfoOrEncryptObjectThatIsNotWritten_Throws()
    {
        using CountingOutput output = new(new MemoryStream());
        PdfObjectWriter objects = new(output);
        WriteDictionary(objects, 1, "Catalog");
        WriteDictionary(objects, 2, "Pages");
        int pending = objects.AllocateObjectNumber();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => PdfFileStructure.WriteTrailer(objects, s_identifier, infoObjectNumber: pending));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => PdfFileStructure.WriteTrailer(objects, s_identifier, encryptObjectNumber: pending));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PdfFileStructure.WriteTrailer(objects, s_identifier, infoObjectNumber: pending + 1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PdfFileStructure.WriteTrailer(objects, s_identifier, encryptObjectNumber: -1));
    }

    [TestMethod]
    [Requirement("FR-PDF-029")]
    [DataRow(0)]
    [DataRow(15)]
    [DataRow(17)]
    public void WriteTrailer_WithAnIdentifierThatIsNotSixteenBytes_Throws(int length)
    {
        using CountingOutput output = new(new MemoryStream());
        PdfObjectWriter objects = new(output);
        WriteDictionary(objects, 1, "Catalog");
        WriteDictionary(objects, 2, "Pages");
        byte[] identifier = new byte[length];

        _ = Assert.ThrowsExactly<ArgumentException>(() => PdfFileStructure.WriteTrailer(objects, identifier));
    }
}

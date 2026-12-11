// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Writer;

/// <summary>
/// Tests of the cross-reference stream (T27.01.04, spec 27 FR-PDF-026, ISO 32000-2 section 7.5.8). The stream is decoded with the
/// independent reader of <see cref="DecodedXrefStream"/>, and the offsets it lists are checked against the bytes of the file by scanning
/// for object headers, not against the writer's own bookkeeping.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class CrossReferenceStreamTests
{
    // The top-level objects of a file as a consumer would find them: "n 0 obj" at the start of a line.
    private static Dictionary<int, long> ScanTopLevelObjects(byte[] file)
    {
        string text = Encoding.Latin1.GetString(file);
        Dictionary<int, long> found = [];
        foreach (Match match in TopLevelObjectHeader().Matches(text))
        {
            found.Add(int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), match.Index);
        }

        return found;
    }

    private static int MinimalWidth(long maximum)
    {
        int width = 1;
        while (maximum >= 256)
        {
            maximum /= 256;
            width++;
        }

        return width;
    }

    // Applies the Up predictor of the PNG specification to the entries, with the widths of /W, as the reference for the encoder.
    private static byte[] PredictUp(List<XrefEntry> entries, int[] widths)
    {
        int columns = widths.Sum();
        List<byte> result = [];
        byte[] previous = new byte[columns];
        foreach (XrefEntry entry in entries)
        {
            List<byte> row = [];
            (long Value, int Width)[] fields = [((long)entry.Type, widths[0]), (entry.Field2, widths[1]), (entry.Field3, widths[2])];
            foreach ((long value, int width) in fields)
            {
                for (int shift = (width - 1) * 8; shift >= 0; shift -= 8)
                {
                    row.Add((byte)((value >> shift) & 0xFF));
                }
            }

            result.Add(2);
            for (int index = 0; index < columns; index++)
            {
                result.Add(unchecked((byte)(row[index] - previous[index])));
            }

            previous = [.. row];
        }

        return [.. result];
    }

    [GeneratedRegex(@"(?m)^(\d+) 0 obj$")]
    private static partial Regex TopLevelObjectHeader();

    // Widths -----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-026")]
    [DataRow(0L, 1)]
    [DataRow(1L, 1)]
    [DataRow(255L, 1)]
    [DataRow(256L, 2)]
    [DataRow(65_535L, 2)]
    [DataRow(65_536L, 3)]
    [DataRow(16_777_215L, 3)]
    [DataRow(16_777_216L, 4)]
    [DataRow(4_294_967_295L, 4)]
    [DataRow(4_294_967_296L, 5)]
    [DataRow(1_099_511_627_775L, 5)]
    [DataRow(1_099_511_627_776L, 6)]
    [DataRow(long.MaxValue, 8)]
    public void BytesFor_ReturnsTheFewestBytesThatHoldTheValue(long value, int expected)
    {
        Assert.AreEqual(expected, CrossReferenceStream.BytesFor(value));
    }

    [TestMethod]
    public void BytesFor_ForANegativeValue_Throws()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CrossReferenceStream.BytesFor(-1));
    }

    // Round trip -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-026")]
    [Requirement("FR-PDF-025")]
    [Requirement("FR-PDF-021")]
    public void Write_ForFivePackedObjects_ListsEveryObjectAndWritesTheTrailerKeysInTheStreamDictionary()
    {
        using PackedFile file = new();
        file.WriteObjects(5);
        byte[] bytes = file.Finish();
        var xref = DecodedXrefStream.Read(bytes);
        Dictionary<int, long> topLevel = ScanTopLevelObjects(bytes);

        // Objects 1 to 5 are packed into stream 6; the cross-reference stream is object 7; Size is 8.
        Assert.AreEqual(8, xref.Size);
        Assert.AreEqual(7, xref.Number);
        Assert.AreEqual(new XrefEntry(0, 0, 65535), xref.Entries[0]);
        for (int number = 1; number <= 5; number++)
        {
            Assert.AreEqual(new XrefEntry(2, 6, number - 1), xref.Entries[number]);
        }

        Assert.AreEqual(new XrefEntry(1, topLevel[6], 0), xref.Entries[6]);
        Assert.AreEqual(new XrefEntry(1, xref.StartXref, 0), xref.Entries[7], "The stream lists itself.");
        int[] expectedNumbers = [6, 7];
        CollectionAssert.AreEquivalent(expectedNumbers, topLevel.Keys.ToArray(), "Only the object stream and the cross-reference stream are at the top level.");
        Assert.AreEqual(topLevel[7], xref.StartXref);

        // The widths are the fewest bytes for the largest value of each column: field 3 holds 65535 of entry 0.
        long max2 = xref.Entries.Max(entry => entry.Field2);
        long max3 = xref.Entries.Max(entry => entry.Field3);
        int[] expectedWidths = [1, MinimalWidth(max2), MinimalWidth(max3)];
        CollectionAssert.AreEqual(expectedWidths, xref.Widths);
        Assert.AreEqual(2, xref.Widths[2]);

        string expectedDictionary =
            "<</Type/XRef/Size 8/Root 1 0 R/ID[<" + PackedFile.IdentifierHex + "><" + PackedFile.IdentifierHex + ">]" +
            "/W[" + string.Join(' ', xref.Widths) + "]/Index[0 8]" +
            "/DecodeParms<</Columns " + xref.Columns.ToString(CultureInfo.InvariantCulture) + "/Predictor 12>>" +
            "/Filter/FlateDecode/Length " + xref.Length.ToString(CultureInfo.InvariantCulture) + ">>";
        Assert.AreEqual(expectedDictionary, xref.Dictionary);
    }

    [TestMethod]
    [Requirement("FR-PDF-026")]
    public void Write_AppliesThePngUpPredictorToEveryRow()
    {
        using PackedFile file = new(maxPerStream: 7);
        file.WriteObjects(40);
        byte[] bytes = file.Finish();
        var xref = DecodedXrefStream.Read(bytes);

        // The reader checked the tag of each row and undid the predictor; encode its entries again independently and compare the bytes.
        CollectionAssert.AreEqual(PredictUp(xref.Entries, xref.Widths), xref.Predicted);
        Assert.AreEqual(xref.Size * (xref.Columns + 1), xref.Predicted.Length);
    }

    [TestMethod]
    [Requirement("FR-PDF-026")]
    public void Write_ForFiveThousandPackedObjects_ListsEveryObjectAtItsPlace()
    {
        using PackedFile file = new();
        file.WriteObjects(5000);
        byte[] bytes = file.Finish();
        var xref = DecodedXrefStream.Read(bytes);
        Dictionary<int, long> topLevel = ScanTopLevelObjects(bytes);

        // 5,000 objects in groups of 100 give streams 5001 to 5050; the cross-reference stream is 5051.
        Assert.AreEqual(5052, xref.Size);
        Assert.AreEqual(5051, xref.Number);
        for (int number = 1; number <= 5000; number++)
        {
            Assert.AreEqual(new XrefEntry(2, 5001 + ((number - 1) / 100), (number - 1) % 100), xref.Entries[number], "Object " + number.ToString(CultureInfo.InvariantCulture));
        }

        for (int number = 5001; number <= 5051; number++)
        {
            Assert.AreEqual(new XrefEntry(1, topLevel[number], 0), xref.Entries[number], "Object " + number.ToString(CultureInfo.InvariantCulture));
        }

        Assert.HasCount(51, topLevel);
        CollectionAssert.AreEqual(PredictUp(xref.Entries, xref.Widths), xref.Predicted);
    }

    [TestMethod]
    [Requirement("FR-PDF-026")]
    [DataRow(70_000, 3)]
    [DataRow(17_000_000, 4)]
    public void Write_ForLargeOffsets_WidensFieldTwoToTheFewestBytes(int paddingBytes, int expectedWidth)
    {
        using PackedFile file = new();
        while (file.Objects.ObjectCount <= 3)
        {
            _ = file.Objects.AllocateObjectNumber();
        }

        file.WriteTestObject(1);
        file.WriteTestObject(2);
        file.WriteStream(3, new byte[paddingBytes]);
        byte[] bytes = file.Finish();
        var xref = DecodedXrefStream.Read(bytes);

        Assert.AreEqual(expectedWidth, xref.Widths[1]);
        Assert.AreEqual(expectedWidth, MinimalWidth(xref.StartXref));
        Assert.AreEqual(new XrefEntry(1, xref.StartXref, 0), xref.Entries[xref.Number]);
        Assert.AreEqual(new XrefEntry(1, ScanTopLevelObjects(bytes)[4], 0), xref.Entries[4], "The object stream follows the padding stream.");
        CollectionAssert.AreEqual(PredictUp(xref.Entries, xref.Widths), xref.Predicted);
    }

    [TestMethod]
    [Requirement("FR-PDF-026")]
    public void Write_WhenTheObjectStreamsAreFewAndTheOffsetsSmall_UsesOneByteForFieldTwo()
    {
        using PackedFile file = new();
        file.WriteObjects(2);
        byte[] bytes = file.Finish();
        var xref = DecodedXrefStream.Read(bytes);

        // The file is a few hundred bytes at most, but the width follows the data: one byte only when every offset is below 256.
        Assert.AreEqual(MinimalWidth(xref.Entries.Max(entry => entry.Field2)), xref.Widths[1]);
        Assert.AreEqual(1, xref.Widths[0]);
    }

    // Trailer keys -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-025")]
    [Requirement("FR-PDF-026")]
    public void Write_WithInformationAndEncryptionDictionaries_ListsThemInTheStreamDictionary()
    {
        using PackedFile file = new();
        while (file.Objects.ObjectCount <= 4)
        {
            _ = file.Objects.AllocateObjectNumber();
        }

        file.WriteTestObject(1);
        file.WriteTestObject(2);
        file.WriteTestObject(3);
        file.WriteTestObject(4, ObjectStreamExclusion.EncryptionDictionary);
        byte[] bytes = file.Finish(info: 3, encrypt: 4);
        var xref = DecodedXrefStream.Read(bytes);

        Assert.Contains("/Root 1 0 R/ID[<" + PackedFile.IdentifierHex + "><" + PackedFile.IdentifierHex + ">]/Info 3 0 R/Encrypt 4 0 R/W[", xref.Dictionary);
        Assert.AreEqual(1, xref.Entries[4].Type, "The encryption dictionary stays at the top level.");
        Assert.AreEqual(2, xref.Entries[3].Type, "The information dictionary may be packed.");
    }

    [TestMethod]
    [Requirement("FR-PDF-025")]
    public void Write_WithoutInformationAndEncryptionDictionaries_OmitsTheirKeys()
    {
        using PackedFile file = new();
        file.WriteObjects(2);
        byte[] bytes = file.Finish();
        var xref = DecodedXrefStream.Read(bytes);

        Assert.DoesNotContain("/Info", xref.Dictionary);
        Assert.DoesNotContain("/Encrypt", xref.Dictionary);
        Assert.DoesNotContain("/Prev", xref.Dictionary);
    }

    // Errors -----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_WithObjectsStillPending_Throws()
    {
        using PackedFile file = new();
        file.WriteObjects(2);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => CrossReferenceStream.Write(file.Objects, file.Streams, file.Packer, PackedFile.Identifier));
    }

    [TestMethod]
    public void Write_WithAnObjectOpen_Throws()
    {
        using PackedFile file = new();
        file.WriteObjects(2);
        file.Packer.Flush();
        _ = file.Objects.AllocateObjectNumber();
        _ = file.Objects.BeginObject(4);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => CrossReferenceStream.Write(file.Objects, file.Streams, file.Packer, PackedFile.Identifier));
    }

    [TestMethod]
    [Requirement("FR-PDF-039")]
    public void Write_WithAnAllocatedObjectThatIsNotWritten_Throws()
    {
        using PackedFile file = new();
        file.WriteObjects(2);
        _ = file.Objects.AllocateObjectNumber();
        file.Packer.Flush();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => CrossReferenceStream.Write(file.Objects, file.Streams, file.Packer, PackedFile.Identifier));
    }

    [TestMethod]
    public void Write_WithoutTheCatalog_Throws()
    {
        using PackedFile file = new();
        _ = file.Objects.AllocateObjectNumber();
        _ = file.Objects.AllocateObjectNumber();
        _ = file.Objects.AllocateObjectNumber();
        file.WriteTestObject(2);
        file.WriteTestObject(3);
        file.Packer.Flush();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => CrossReferenceStream.Write(file.Objects, file.Streams, file.Packer, PackedFile.Identifier));
    }

    [TestMethod]
    [Requirement("FR-PDF-027")]
    public void Write_WithTheEncryptionDictionaryPacked_Throws()
    {
        using PackedFile file = new();
        file.WriteObjects(3);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => file.Finish(encrypt: 3));
    }

    [TestMethod]
    public void Write_WithAnInformationDictionaryThatIsNotWritten_Throws()
    {
        using PackedFile file = new();
        file.WriteObjects(2);
        _ = file.Objects.AllocateObjectNumber();
        file.Packer.Flush();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => CrossReferenceStream.Write(file.Objects, file.Streams, file.Packer, PackedFile.Identifier, infoObjectNumber: 3));
    }

    [TestMethod]
    public void Write_WithAnObjectBothPackedAndWrittenAtTheTopLevel_Throws()
    {
        using PackedFile file = new();
        file.WriteObjects(2);
        file.Packer.Flush();
        PdfValueWriter values = file.Objects.BeginObject(1);
        values.WriteInteger(1);
        file.Objects.EndObject();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => CrossReferenceStream.Write(file.Objects, file.Streams, file.Packer, PackedFile.Identifier));
    }

    [TestMethod]
    public void Write_WithBadArguments_Throws()
    {
        using PackedFile file = new();
        file.WriteObjects(2);
        file.Packer.Flush();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => CrossReferenceStream.Write(null!, file.Streams, file.Packer, PackedFile.Identifier));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => CrossReferenceStream.Write(file.Objects, null!, file.Packer, PackedFile.Identifier));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => CrossReferenceStream.Write(file.Objects, file.Streams, null!, PackedFile.Identifier));
        _ = Assert.ThrowsExactly<ArgumentException>(() => CrossReferenceStream.Write(file.Objects, file.Streams, file.Packer, new byte[15]));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CrossReferenceStream.Write(file.Objects, file.Streams, file.Packer, PackedFile.Identifier, infoObjectNumber: -1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CrossReferenceStream.Write(file.Objects, file.Streams, file.Packer, PackedFile.Identifier, encryptObjectNumber: -1));
    }

    [TestMethod]
    [Requirement("FR-PDF-038")]
    public void Write_ToANonSeekableOutput_GivesTheSameBytesAsAMemoryStream()
    {
        using PackedFile seekable = new(maxPerStream: 9);
        seekable.WriteObjects(120);
        byte[] expected = seekable.Finish();

        using PackedFile pipe = new(maxPerStream: 9, wrap: inner => new NonSeekableStream(inner), bufferSize: 100);
        pipe.WriteObjects(120);
        byte[] actual = pipe.Finish();

        CollectionAssert.AreEqual(expected, actual);
        Assert.AreEqual(DecodedXrefStream.Read(expected).StartXref, DecodedXrefStream.Read(actual).StartXref);
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Writer;

/// <summary>
/// Tests of the object streams (T27.01.04, spec 27 FR-PDF-027 and FR-PDF-028, ISO 32000-2 section 7.5.7). Every test object is
/// <c>&lt;&lt;/Type/Test/Value n&gt;&gt;</c>, 22 bytes plus a line feed for a one-digit n, so the offsets inside an object stream are written down by
/// hand. The streams are read back with the independent reader of <see cref="DecodedObjectStream"/>, which follows the cross-reference
/// stream the way a consumer does.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ObjectStreamTests
{
    private const string Header = "%PDF-1.7\n%âãÏÓ\n";

    private static string Body(int value)
    {
        return "<</Type/Test/Value " + value.ToString(CultureInfo.InvariantCulture) + ">>\n";
    }

    private static DecodedObjectStream ReadStream(byte[] file, DecodedXrefStream xref, int streamNumber)
    {
        XrefEntry entry = xref.Entries[streamNumber];
        Assert.AreEqual(1, entry.Type, "An object stream is a top-level object.");
        return DecodedObjectStream.ReadAt(file, entry.Field2, streamNumber);
    }

    // Decision ---------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-026")]
    [DataRow(1, 4, true, false, "DisabledByVersion")]
    [DataRow(1, 5, true, false, "Enabled")]
    [DataRow(1, 6, true, false, "Enabled")]
    [DataRow(1, 7, true, false, "Enabled")]
    [DataRow(2, 0, true, false, "Enabled")]
    [DataRow(1, 7, false, false, "DisabledByOption")]
    [DataRow(1, 4, false, false, "DisabledByOption")]
    [DataRow(1, 4, true, true, "DisabledByPdfA1")]
    [DataRow(1, 7, true, true, "DisabledByPdfA1")]
    public void Decide_ForTheVersionOptionAndProfile_FollowsTheProfileTable(int major, int minor, bool option, bool pdfA1, string expected)
    {
        Assert.AreEqual(Enum.Parse<ObjectStreamDecision>(expected), ObjectStreamPacker.Decide(major, minor, option, pdfA1));
    }

    [TestMethod]
    [Requirement("FR-PDF-026")]
    public void Decide_ForANegativeVersion_Throws()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ObjectStreamPacker.Decide(-1, 5, true, false));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ObjectStreamPacker.Decide(1, -5, true, false));
    }

    // Construction -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("IR-PDF-002")]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(1001)]
    public void Constructor_ForALimitOutsideOneToAThousand_Throws(int limit)
    {
        using CountingOutput output = new(new MemoryStream());
        PdfObjectWriter objects = new(output);
        using PdfStreamWriter streams = new(objects);

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ObjectStreamPacker(objects, streams, limit));
    }

    [TestMethod]
    [Requirement("IR-PDF-002")]
    [DataRow(1)]
    [DataRow(1000)]
    public void Constructor_ForTheLimitsOfTheRange_Succeeds(int limit)
    {
        using CountingOutput output = new(new MemoryStream());
        PdfObjectWriter objects = new(output);
        using PdfStreamWriter streams = new(objects);

        using ObjectStreamPacker packer = new(objects, streams, limit);

        Assert.AreEqual(limit, packer.MaxObjectsPerStream);
    }

    [TestMethod]
    public void Constructor_ForNullArguments_Throws()
    {
        using CountingOutput output = new(new MemoryStream());
        PdfObjectWriter objects = new(output);
        using PdfStreamWriter streams = new(objects);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new ObjectStreamPacker(null!, streams));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new ObjectStreamPacker(objects, null!));
    }

    // Packing ----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-027")]
    [Requirement("FR-PDF-028")]
    public void EndObject_WhenTheGroupIsFull_WritesTheObjectStreamAtOnce()
    {
        using PackedFile file = new(maxPerStream: 3);
        file.WriteObjects(7);
        long beforeFlush = file.Output.Position;

        // Seven objects are numbered 1 to 7, so the streams get 8, 9 and 10 when they are written: 1-3 and 4-6 as soon as they are full.
        Assert.AreEqual(2, file.Packer.StreamCount);
        Assert.AreEqual(1, file.Packer.PendingCount);
        Assert.IsTrue(file.Objects.IsWritten(8));
        Assert.IsTrue(file.Objects.IsWritten(9));
        Assert.AreEqual(10, file.Objects.ObjectCount, "The third stream has no number before it is written.");
        Assert.IsGreaterThan(Header.Length, beforeFlush);

        file.Packer.Flush();

        Assert.AreEqual(3, file.Packer.StreamCount);
        Assert.AreEqual(0, file.Packer.PendingCount);
        Assert.AreEqual(11, file.Objects.ObjectCount);
        Assert.IsTrue(file.Objects.IsWritten(10));
        Assert.IsGreaterThan(beforeFlush, file.Output.Position);
    }

    [TestMethod]
    [Requirement("FR-PDF-028")]
    public void EndObject_BeforeTheGroupIsFull_WritesNothing()
    {
        using PackedFile file = new(maxPerStream: 3);
        file.WriteObjects(2);

        Assert.AreEqual(0, file.Packer.StreamCount);
        Assert.AreEqual(2, file.Packer.PendingCount);
        Assert.AreEqual(Header.Length, file.Output.Position);
        Assert.IsFalse(file.Packer.TryGetLocation(1, out _, out _), "A pending object has no place yet.");
        Assert.IsTrue(file.Packer.IsPacked(1));
    }

    [TestMethod]
    [Requirement("FR-PDF-027")]
    [Requirement("FR-PDF-028")]
    public void Flush_ForSevenObjectsAndALimitOfThree_WritesGroupsOfThreeThreeAndOneInOrder()
    {
        using PackedFile file = new(maxPerStream: 3);
        file.WriteObjects(7);
        byte[] bytes = file.Finish();
        var xref = DecodedXrefStream.Read(bytes);

        DecodedObjectStream first = ReadStream(bytes, xref, 8);
        DecodedObjectStream second = ReadStream(bytes, xref, 9);
        DecodedObjectStream third = ReadStream(bytes, xref, 10);

        // Each body is 23 bytes with its line feed: offsets 0, 23, 46. The header "1 0\n2 23\n3 46\n" is 14 bytes long.
        Assert.AreEqual("1 0\n2 23\n3 46\n" + Body(1) + Body(2) + Body(3), first.Data);
        Assert.AreEqual("4 0\n5 23\n6 46\n" + Body(4) + Body(5) + Body(6), second.Data);
        Assert.AreEqual("7 0\n" + Body(7), third.Data);
        Assert.AreEqual(3, first.Count);
        Assert.AreEqual(14, first.First);
        Assert.AreEqual(1, third.Count);
        Assert.AreEqual(4, third.First);
        Assert.AreEqual("<</Type/ObjStm/N 3/First 14/Filter/FlateDecode/Length " + first.Length.ToString(CultureInfo.InvariantCulture) + ">>", first.Dictionary);

        // The cross-reference stream sends consumers to the right stream and index.
        for (int number = 1; number <= 7; number++)
        {
            int expectedStream = 8 + ((number - 1) / 3);
            Assert.AreEqual(new XrefEntry(2, expectedStream, (number - 1) % 3), xref.Entries[number], "Object " + number.ToString(CultureInfo.InvariantCulture));
            Assert.IsTrue(file.Packer.TryGetLocation(number, out int streamNumber, out int index));
            Assert.AreEqual(expectedStream, streamNumber);
            Assert.AreEqual((number - 1) % 3, index);
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-028")]
    public void Flush_FollowsTheOrderOfSubmissionNotTheOrderOfNumbers()
    {
        using PackedFile other = new(maxPerStream: 10);
        while (other.Objects.ObjectCount <= 5)
        {
            _ = other.Objects.AllocateObjectNumber();
        }

        int[] order = [4, 2, 5, 1, 3];
        foreach (int number in order)
        {
            other.WriteTestObject(number);
        }

        byte[] bytes = other.Finish();
        var xref = DecodedXrefStream.Read(bytes);
        DecodedObjectStream stream = ReadStream(bytes, xref, 6);

        int[] expectedNumbers = [4, 2, 5, 1, 3];
        CollectionAssert.AreEqual(expectedNumbers, stream.Pairs.Select(pair => pair.Number).ToArray());
        Assert.AreEqual(new XrefEntry(2, 6, 3), xref.Entries[1]);
    }

    [TestMethod]
    [Requirement("FR-PDF-028")]
    public void EndObject_AtTheLimit_PlacesTheStreamBetweenTheTopLevelObjectsAroundIt()
    {
        using PackedFile file = new(maxPerStream: 2);
        while (file.Objects.ObjectCount <= 4)
        {
            _ = file.Objects.AllocateObjectNumber();
        }

        file.WriteTestObject(1);
        file.WriteTestObject(2);
        file.WriteTestObject(3, ObjectStreamExclusion.SignatureDictionary);
        file.WriteTestObject(4);
        byte[] bytes = file.Finish();
        var xref = DecodedXrefStream.Read(bytes);

        // The first stream (5) was written the moment object 2 filled it, so it precedes object 3; the second (6) is written at the end.
        Assert.IsLessThan(xref.Entries[3].Field2, xref.Entries[5].Field2);
        Assert.IsLessThan(xref.Entries[6].Field2, xref.Entries[3].Field2);
        Assert.IsLessThan(xref.StartXref, xref.Entries[6].Field2);
    }

    [TestMethod]
    [Requirement("FR-PDF-027")]
    public void Flush_WithAThousandObjectsPerStream_HoldsAThousandAndStartsAnotherForTheNext()
    {
        using PackedFile file = new(maxPerStream: 1000);
        file.WriteObjects(1001);
        byte[] bytes = file.Finish();
        var xref = DecodedXrefStream.Read(bytes);

        DecodedObjectStream first = ReadStream(bytes, xref, 1002);
        DecodedObjectStream second = ReadStream(bytes, xref, 1003);

        Assert.AreEqual(1000, first.Count);
        Assert.AreEqual(1, second.Count);
        int offset = 0;
        for (int index = 0; index < 1000; index++)
        {
            Assert.AreEqual((index + 1, offset), first.Pairs[index]);
            Assert.AreEqual(Body(index + 1), first.Body(index));
            offset += Body(index + 1).Length;
        }

        Assert.AreEqual(1001, second.Pairs[0].Number);
    }

    [TestMethod]
    [Requirement("FR-PDF-027")]
    public void WriteStream_BetweenPackedObjects_LeavesTheStreamAtTheTopLevelAndOutOfTheGroup()
    {
        using PackedFile mixed = new(maxPerStream: 100);
        while (mixed.Objects.ObjectCount <= 4)
        {
            _ = mixed.Objects.AllocateObjectNumber();
        }

        mixed.WriteTestObject(1);
        mixed.WriteStream(3, [1, 2, 3, 4, 5]);
        mixed.WriteTestObject(2);
        mixed.WriteTestObject(4);
        Assert.AreEqual(3, mixed.Packer.PendingCount, "The stream is not in the group.");
        byte[] bytes = mixed.Finish();
        var xref = DecodedXrefStream.Read(bytes);

        Assert.AreEqual(1, xref.Entries[3].Type);
        string text = Encoding.Latin1.GetString(bytes);
        Assert.IsTrue(text.AsSpan((int)xref.Entries[3].Field2).StartsWith("3 0 obj\n<</Length 5>>\nstream\n"));
        DecodedObjectStream stream = ReadStream(bytes, xref, 5);
        int[] expectedNumbers = [1, 2, 4];
        CollectionAssert.AreEqual(expectedNumbers, stream.Pairs.Select(pair => pair.Number).ToArray());
    }

    // Exclusions -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-027")]
    [DataRow("EncryptionDictionary")]
    [DataRow("SignatureDictionary")]
    [DataRow("SignatureField")]
    public void BeginObject_ForAnExcludedObject_WritesItAtTheTopLevel(string exclusionName)
    {
        ObjectStreamExclusion exclusion = Enum.Parse<ObjectStreamExclusion>(exclusionName);
        using PackedFile file = new(maxPerStream: 100);
        while (file.Objects.ObjectCount <= 4)
        {
            _ = file.Objects.AllocateObjectNumber();
        }

        file.WriteTestObject(1);
        file.WriteTestObject(2);
        file.WriteTestObject(3, exclusion);
        file.WriteTestObject(4);
        Assert.AreEqual(3, file.Packer.PendingCount);
        Assert.IsTrue(file.Objects.IsWritten(3), "An excluded object is written at once.");
        Assert.IsFalse(file.Packer.IsPacked(3));
        byte[] bytes = file.Finish(encrypt: exclusion == ObjectStreamExclusion.EncryptionDictionary ? 3 : 0);
        var xref = DecodedXrefStream.Read(bytes);

        Assert.AreEqual(1, xref.Entries[3].Type);
        string text = Encoding.Latin1.GetString(bytes);
        Assert.IsTrue(text.AsSpan((int)xref.Entries[3].Field2).StartsWith("3 0 obj\n" + Body(3).TrimEnd('\n') + "\nendobj\n"));
        DecodedObjectStream stream = ReadStream(bytes, xref, 5);
        int[] expectedNumbers = [1, 2, 4];
        CollectionAssert.AreEqual(expectedNumbers, stream.Pairs.Select(pair => pair.Number).ToArray());
        Assert.DoesNotContain(Body(3), stream.Data);
    }

    [TestMethod]
    [Requirement("FR-PDF-027")]
    public void BeginObject_ForAnExcludedObject_DoesNotCountTowardsTheLimit()
    {
        using PackedFile file = new(maxPerStream: 2);
        while (file.Objects.ObjectCount <= 3)
        {
            _ = file.Objects.AllocateObjectNumber();
        }

        file.WriteTestObject(1);
        file.WriteTestObject(2, ObjectStreamExclusion.SignatureDictionary);

        Assert.AreEqual(1, file.Packer.PendingCount);
        Assert.AreEqual(0, file.Packer.StreamCount);
    }

    // Disabled mode ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-026")]
    public void BeginObject_WhenNotEnabled_WritesEveryObjectAtTheTopLevel()
    {
        using PackedFile file = new(enabled: false);
        file.WriteObjects(4);

        StringBuilder expected = new(Header);
        for (int number = 1; number <= 4; number++)
        {
            expected.Append(number.ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n").Append(Body(number).TrimEnd('\n')).Append("\nendobj\n");
        }

        Assert.AreEqual(expected.ToString(), Encoding.Latin1.GetString(file.Bytes()));
        Assert.IsFalse(file.Packer.Enabled);
        Assert.AreEqual(0, file.Packer.PendingCount);
        Assert.AreEqual(0, file.Packer.StreamCount);
        Assert.IsFalse(file.Packer.IsPacked(1));
        Assert.IsFalse(file.Packer.TryGetLocation(1, out _, out _));
    }

    [TestMethod]
    [Requirement("FR-PDF-026")]
    public void Finish_WhenNotEnabled_RefusesToWriteACrossReferenceStream()
    {
        using PackedFile file = new(enabled: false);
        file.WriteObjects(2);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => file.Finish());
    }

    // Compression and encryption ---------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-393")]
    public void Flush_AlwaysWritesAFlateStream()
    {
        using PackedFile file = new();
        file.WriteObjects(3);
        byte[] bytes = file.Finish();
        var xref = DecodedXrefStream.Read(bytes);

        DecodedObjectStream stream = ReadStream(bytes, xref, 4);

        Assert.Contains("/Filter/FlateDecode", stream.Dictionary);
        Assert.AreEqual(0x78, bytes[(int)xref.Entries[4].Field2 + ("4 0 obj\n" + stream.Dictionary + "\nstream\n").Length], "A zlib stream starts with 0x78 (RFC 1950).");
    }

    [TestMethod]
    [Requirement("FR-PDF-371")]
    public void Flush_PassesTheWholeObjectStreamToTheEncryptionHookAndNeverTheCrossReferenceStream()
    {
        using PackedFile file = new(maxPerStream: 2);
        RecordingEncryptionHook hook = new();
        file.Objects.EncryptionHook = hook;
        file.WriteObjects(4);
        byte[] bytes = file.Finish();
        var xref = DecodedXrefStream.Read(bytes);

        // Objects 1 to 4, object streams 5 and 6, cross-reference stream 7.
        int[] expectedNumbers = [5, 6];
        CollectionAssert.AreEqual(expectedNumbers, hook.ObjectNumbers);
        Assert.AreEqual(7, xref.Number);
    }

    // Errors -----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void BeginObject_ForAnUndefinedExclusion_Throws()
    {
        using PackedFile file = new();
        file.WriteObjects(2);
        _ = file.Objects.AllocateObjectNumber();

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => file.Packer.BeginObject(3, (ObjectStreamExclusion)99));
    }

    [TestMethod]
    public void BeginObject_ForANumberThatIsNotAllocated_Throws()
    {
        using PackedFile file = new();
        file.WriteObjects(2);

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => file.Packer.BeginObject(3));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => file.Packer.BeginObject(0));
    }

    [TestMethod]
    public void BeginObject_WhileAnotherObjectIsOpen_Throws()
    {
        using PackedFile file = new();
        file.WriteObjects(1);
        _ = file.Objects.AllocateObjectNumber();
        _ = file.Objects.AllocateObjectNumber();
        _ = file.Packer.BeginObject(2);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => file.Packer.BeginObject(3));
    }

    [TestMethod]
    public void BeginObject_WhileATopLevelObjectIsOpen_Throws()
    {
        using PackedFile file = new();
        _ = file.Objects.AllocateObjectNumber();
        _ = file.Objects.AllocateObjectNumber();
        _ = file.Objects.BeginObject(1);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => file.Packer.BeginObject(2));
    }

    [TestMethod]
    public void BeginObject_ForAnObjectThatIsPackedOrWrittenAlready_Throws()
    {
        using PackedFile file = new();
        file.WriteObjects(2);
        _ = file.Objects.AllocateObjectNumber();
        PdfValueWriter values = file.Objects.BeginObject(3);
        values.WriteInteger(1);
        file.Objects.EndObject();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => file.Packer.BeginObject(1), "packed already");
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => file.Packer.BeginObject(3), "written at the top level already");
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => file.Packer.BeginObject(3, ObjectStreamExclusion.SignatureField), "excluded and written already");
    }

    [TestMethod]
    public void EndObject_WithoutAnOpenObject_Throws()
    {
        using PackedFile file = new();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => file.Packer.EndObject());
    }

    [TestMethod]
    public void EndObject_ForAnEmptyBody_Throws()
    {
        using PackedFile file = new();
        file.WriteObjects(2);
        _ = file.Objects.AllocateObjectNumber();
        _ = file.Packer.BeginObject(3);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => file.Packer.EndObject());
    }

    [TestMethod]
    public void EndObject_WithADictionaryStillOpen_Throws()
    {
        using PackedFile file = new();
        file.WriteObjects(2);
        _ = file.Objects.AllocateObjectNumber();
        PdfValueWriter values = file.Packer.BeginObject(3);
        values.BeginDictionary();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => file.Packer.EndObject());
    }

    [TestMethod]
    public void Flush_WhileAnObjectIsOpen_Throws()
    {
        using PackedFile file = new();
        file.WriteObjects(2);
        _ = file.Objects.AllocateObjectNumber();
        _ = file.Packer.BeginObject(3);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => file.Packer.Flush());
    }

    [TestMethod]
    public void Flush_WithNothingPending_WritesNothing()
    {
        using PackedFile file = new();

        file.Packer.Flush();

        Assert.AreEqual(Header.Length, file.Output.Position);
        Assert.AreEqual(0, file.Packer.StreamCount);
    }

    // Determinism ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-038")]
    public void Finish_ForTheSameObjects_GivesTheSameBytesOnRepeatAndOnANonSeekableOutput()
    {
        static byte[] Build(Func<Stream, Stream>? wrap, int bufferSize)
        {
            using PackedFile file = new(maxPerStream: 17, wrap: wrap, bufferSize: bufferSize);
            file.WriteObjects(250);
            return file.Finish();
        }

        byte[] first = Build(null, CountingOutput.DefaultBufferSize);
        byte[] second = Build(null, CountingOutput.DefaultBufferSize);
        byte[] nonSeekable = Build(inner => new NonSeekableStream(inner), 64);

        CollectionAssert.AreEqual(first, second);
        CollectionAssert.AreEqual(first, nonSeekable);
    }
}

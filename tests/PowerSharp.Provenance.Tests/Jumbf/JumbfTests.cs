using System.Buffers.Binary;
using System.Text;
using PowerSharp.Provenance.Jumbf;

namespace PowerSharp.Provenance.Tests.Jumbf;

/// <summary>Tests of the JUMBF box model, writer and reader (T40.22.01, FR-ENH-160, FR-ENH-408).</summary>
[TestClass]
public sealed class JumbfTests
{
    private static readonly byte[] s_cborUuid = [0x63, 0x62, 0x6F, 0x72, 0x00, 0x11, 0x00, 0x10, 0x80, 0x00, 0x00, 0xAA, 0x00, 0x38, 0x9B, 0x71];

    [TestMethod]
    public void Write_CborSuperbox_ProducesTheDocumentedBytes()
    {
        var box = JumbfBox.CreateSuperbox(
            new JumbfDescription(JumbfContentTypes.Cbor, "test", requestable: true),
            [JumbfBox.CreateCbor(new byte[] { 0xA0 })]);

        byte[] bytes = JumbfWriter.Write(box);

        byte[] expected =
        [
            0x00, 0x00, 0x00, 0x2F, (byte)'j', (byte)'u', (byte)'m', (byte)'b',
            0x00, 0x00, 0x00, 0x1E, (byte)'j', (byte)'u', (byte)'m', (byte)'d',
            .. s_cborUuid,
            0x03,
            (byte)'t', (byte)'e', (byte)'s', (byte)'t', 0x00,
            0x00, 0x00, 0x00, 0x09, (byte)'c', (byte)'b', (byte)'o', (byte)'r', 0xA0,
        ];
        CollectionAssert.AreEqual(expected, bytes);
        Assert.AreEqual(expected.Length, JumbfWriter.GetEncodedLength(box));
    }

    [TestMethod]
    public void Write_Twice_IsDeterministic()
    {
        JumbfBox box = BuildRichTree();

        CollectionAssert.AreEqual(JumbfWriter.Write(box), JumbfWriter.Write(box));
    }

    [TestMethod]
    public void RoundTrip_SuperboxWithAllDescriptionFields_PreservesEverything()
    {
        byte[] digest = new byte[32];
        for (int i = 0; i < digest.Length; i++)
        {
            digest[i] = (byte)(i * 7);
        }

        var privateBox = JumbfBox.CreateContent(JumbfBoxTypes.Private, new byte[] { 1, 2, 3 });
        var original = JumbfBox.CreateSuperbox(
            new JumbfDescription(JumbfContentTypes.Json, "c2pa.assertions", requestable: true, id: 0xDEADBEEF, sha256: digest, privateBox: privateBox),
            [JumbfBox.CreateJson(Encoding.UTF8.GetBytes("{\"a\":1}"))]);

        JumbfBox read = JumbfReader.ReadSingle(JumbfWriter.Write(original));

        Assert.IsTrue(read.IsSuperbox);
        JumbfDescription description = read.Description!;
        Assert.AreEqual(JumbfContentTypes.Json, description.TypeUuid);
        Assert.AreEqual("c2pa.assertions", description.Label);
        Assert.IsTrue(description.Requestable);
        Assert.AreEqual(0xDEADBEEFu, description.Id);
        CollectionAssert.AreEqual(digest, description.Sha256.ToArray());
        Assert.AreEqual((byte)0x1F, description.Toggles);
        Assert.AreEqual(JumbfBoxTypes.Private, description.PrivateBox!.Type);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, description.PrivateBox.Payload.ToArray());
        Assert.HasCount(1, read.Children);
        Assert.AreEqual(JumbfBoxTypes.Json, read.Children[0].Type);
        Assert.AreEqual("{\"a\":1}", Encoding.UTF8.GetString(read.Children[0].Payload.Span));
    }

    [TestMethod]
    public void RoundTrip_DescriptionWithoutOptionalFields_HasOnlyTypeAndToggles()
    {
        var original = JumbfBox.CreateSuperbox(new JumbfDescription(JumbfContentTypes.Cbor));

        byte[] bytes = JumbfWriter.Write(original);
        JumbfBox read = JumbfReader.ReadSingle(bytes);

        Assert.AreEqual(8 + 8 + 17, bytes.Length);
        Assert.IsNull(read.Description!.Label);
        Assert.IsNull(read.Description.Id);
        Assert.IsFalse(read.Description.HasSha256);
        Assert.IsFalse(read.Description.Requestable);
        Assert.AreEqual((byte)0, read.Description.Toggles);
        Assert.IsEmpty(read.Children);
    }

    [TestMethod]
    public void RoundTrip_NestedSuperboxes_RewritesToIdenticalBytes()
    {
        byte[] bytes = JumbfWriter.Write(BuildRichTree());

        IReadOnlyList<JumbfBox> boxes = JumbfReader.Read(bytes);

        Assert.HasCount(1, boxes);
        JumbfBox store = boxes[0];
        Assert.AreEqual("c2pa", store.Label);
        Assert.IsTrue(store.TryGetChildByLabel("urn:uuid:manifest-1", out JumbfBox manifest));
        Assert.IsTrue(manifest.TryGetChildByLabel("c2pa.assertions", out JumbfBox assertions));
        Assert.IsTrue(assertions.TryGetChildByLabel("c2pa.actions", out JumbfBox actions));
        Assert.IsTrue(actions.TryGetChild(JumbfBoxTypes.Cbor, out JumbfBox cbor));
        CollectionAssert.AreEqual(new byte[] { 0xA1, 0x61, 0x61, 0x01 }, cbor.Payload.ToArray());
        Assert.IsFalse(store.TryGetChildByLabel("missing", out _));
        CollectionAssert.AreEqual(bytes, JumbfWriter.Write(boxes[0]));
    }

    [TestMethod]
    public void Read_SequenceOfTopLevelBoxes_ReturnsAllInOrder()
    {
        byte[] first = JumbfWriter.Write(JumbfBox.CreateCborSuperbox("one", new byte[] { 0x01 }));
        byte[] second = JumbfWriter.Write(JumbfBox.CreateContent(JumbfBoxTypes.Padding, new byte[4]));

        IReadOnlyList<JumbfBox> boxes = JumbfReader.Read(first.Concat(second).ToArray());

        Assert.HasCount(2, boxes);
        Assert.AreEqual("one", boxes[0].Label);
        Assert.AreEqual(JumbfBoxTypes.Padding, boxes[1].Type);
        Assert.AreEqual(4, boxes[1].Payload.Length);
        Assert.Throws<FormatException>(() => JumbfReader.ReadSingle(first.Concat(second).ToArray()));
    }

    [TestMethod]
    public void Read_EmptyInput_ReturnsNoBoxes()
    {
        Assert.IsEmpty(JumbfReader.Read(ReadOnlyMemory<byte>.Empty));
    }

    [TestMethod]
    public void RoundTrip_ForcedExtendedLengths_UsesXLBoxForEveryBox()
    {
        JumbfBox original = BuildRichTree();

        byte[] compact = JumbfWriter.Write(original);
        byte[] extended = JumbfWriter.Write(original, forceExtendedLengths: true);

        Assert.AreEqual(1u, BinaryPrimitives.ReadUInt32BigEndian(extended));
        Assert.AreEqual((ulong)extended.Length, BinaryPrimitives.ReadUInt64BigEndian(extended.AsSpan(8)));
        Assert.IsGreaterThan(compact.Length, extended.Length);
        Assert.AreEqual(extended.Length, JumbfWriter.GetEncodedLength(original, forceExtendedLengths: true));

        JumbfBox read = JumbfReader.ReadSingle(extended);

        // Reading the extended form and writing the compact form gives back the compact bytes.
        CollectionAssert.AreEqual(compact, JumbfWriter.Write(read));
    }

    [TestMethod]
    public void Read_HandBuiltExtendedLengthBox_IsAccepted()
    {
        byte[] bytes =
        [
            0x00, 0x00, 0x00, 0x01, (byte)'f', (byte)'r', (byte)'e', (byte)'e',
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x12,
            0xAA, 0xBB,
        ];

        JumbfBox box = JumbfReader.ReadSingle(bytes);

        Assert.AreEqual(JumbfBoxTypes.Padding, box.Type);
        CollectionAssert.AreEqual(new byte[] { 0xAA, 0xBB }, box.Payload.ToArray());
    }

    [TestMethod]
    public void Read_LengthZero_ExtendsToTheEndOfTheData()
    {
        byte[] bytes = [0x00, 0x00, 0x00, 0x00, (byte)'f', (byte)'r', (byte)'e', (byte)'e', 1, 2, 3];

        JumbfBox box = JumbfReader.ReadSingle(bytes);

        Assert.AreEqual(3, box.Payload.Length);
    }

    [TestMethod]
    public void ExtendedHeader_IsChosenExactlyWhenTheShortLengthWouldOverflow()
    {
        Assert.IsFalse(JumbfWriter.RequiresExtendedLength(0));
        Assert.IsFalse(JumbfWriter.RequiresExtendedLength(uint.MaxValue - 8));
        Assert.IsTrue(JumbfWriter.RequiresExtendedLength(uint.MaxValue - 7));
        Assert.IsTrue(JumbfWriter.RequiresExtendedLength(5UL * 1024 * 1024 * 1024));

        byte[] header = new byte[16];
        const ulong Payload = 5UL * 1024 * 1024 * 1024;
        int length = JumbfWriter.WriteHeader(header, JumbfBoxTypes.BinaryData, Payload, forceExtendedLengths: false);

        Assert.AreEqual(16, length);
        Assert.AreEqual(1u, BinaryPrimitives.ReadUInt32BigEndian(header));
        Assert.AreEqual(JumbfBoxTypes.BinaryData, BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(4)));
        Assert.AreEqual(Payload + 16, BinaryPrimitives.ReadUInt64BigEndian(header.AsSpan(8)));

        length = JumbfWriter.WriteHeader(header, JumbfBoxTypes.BinaryData, 10, forceExtendedLengths: false);
        Assert.AreEqual(8, length);
        Assert.AreEqual(18u, BinaryPrimitives.ReadUInt32BigEndian(header));
    }

    [TestMethod]
    public void Read_Truncated_EveryProperPrefixIsRejected()
    {
        byte[] bytes = JumbfWriter.Write(BuildRichTree());

        for (int length = 1; length < bytes.Length; length++)
        {
            Assert.IsFalse(
                JumbfReader.TryRead(bytes.AsMemory(0, length), null, out _, out string? error),
                $"a prefix of {length} bytes must be rejected");
            Assert.IsNotNull(error);
        }
    }

    [TestMethod]
    public void Read_Truncated_ErrorNamesTheOffset()
    {
        byte[] bytes = JumbfWriter.Write(JumbfBox.CreateCborSuperbox("x", new byte[] { 1, 2, 3 }));

        Assert.IsFalse(JumbfReader.TryRead(bytes.AsMemory(0, bytes.Length - 1), null, out IReadOnlyList<JumbfBox> boxes, out string? error));

        Assert.IsEmpty(boxes);
        Assert.Contains("byte 0", error);
        Assert.Contains("exceeds the available data", error);
        FormatException ex = Assert.Throws<FormatException>(() => JumbfReader.Read(bytes.AsMemory(0, bytes.Length - 1)));
        Assert.AreEqual(error, ex.Message);
    }

    [TestMethod]
    [DataRow(2u)]
    [DataRow(7u)]
    public void Read_LengthSmallerThanTheHeader_IsRejected(uint length)
    {
        byte[] bytes = new byte[12];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, length);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(4), JumbfBoxTypes.Padding);

        Assert.IsFalse(JumbfReader.TryRead(bytes, null, out _, out string? error));
        Assert.Contains("smaller than the box header", error);
    }

    [TestMethod]
    public void Read_ExtendedLengthSmallerThanTheExtendedHeader_IsRejected()
    {
        byte[] bytes = new byte[16];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, 1);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(4), JumbfBoxTypes.Padding);
        BinaryPrimitives.WriteUInt64BigEndian(bytes.AsSpan(8), 15);

        Assert.IsFalse(JumbfReader.TryRead(bytes, null, out _, out string? error));
        Assert.Contains("smaller than the extended header", error);
    }

    [TestMethod]
    [DataRow(ulong.MaxValue)]
    [DataRow(0x1_0000_0000UL)]
    [DataRow(17UL)]
    public void Read_ExtendedLengthBeyondTheData_IsRejected(ulong length)
    {
        byte[] bytes = new byte[16];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, 1);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(4), JumbfBoxTypes.Padding);
        BinaryPrimitives.WriteUInt64BigEndian(bytes.AsSpan(8), length);

        Assert.IsFalse(JumbfReader.TryRead(bytes, null, out _, out string? error));
        Assert.Contains("exceeds the available data", error);
    }

    [TestMethod]
    public void Read_HeaderCutOffMidway_IsRejected()
    {
        Assert.IsFalse(JumbfReader.TryRead(new byte[] { 0, 0, 0, 12, (byte)'f', (byte)'r' }, null, out _, out string? error));
        Assert.Contains("Truncated box header", error);
        Assert.IsFalse(JumbfReader.TryRead(new byte[] { 0, 0, 0, 1, (byte)'f', (byte)'r', (byte)'e', (byte)'e', 0, 0 }, null, out _, out error));
        Assert.Contains("Truncated extended box header", error);
    }

    [TestMethod]
    public void Read_ChildLongerThanItsSuperbox_IsRejected()
    {
        byte[] bytes = JumbfWriter.Write(JumbfBox.CreateCborSuperbox("x", new byte[] { 1, 2, 3 }));
        int childLengthOffset = bytes.Length - (8 + 3);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(childLengthOffset), 200);

        Assert.IsFalse(JumbfReader.TryRead(bytes, null, out _, out string? error));
        Assert.Contains("exceeds the available data", error);
    }

    [TestMethod]
    public void Read_SuperboxWithoutDescriptionBox_IsRejected()
    {
        byte[] empty = [0, 0, 0, 8, (byte)'j', (byte)'u', (byte)'m', (byte)'b'];
        byte[] wrongFirst = [0, 0, 0, 16, (byte)'j', (byte)'u', (byte)'m', (byte)'b', 0, 0, 0, 8, (byte)'c', (byte)'b', (byte)'o', (byte)'r'];

        Assert.IsFalse(JumbfReader.TryRead(empty, null, out _, out string? error));
        Assert.Contains("must start with a description box", error);
        Assert.IsFalse(JumbfReader.TryRead(wrongFirst, null, out _, out error));
        Assert.Contains("must start with a description box", error);
    }

    [TestMethod]
    public void Read_DescriptionBoxOutsideASuperbox_IsRejected()
    {
        byte[] bytes = [0, 0, 0, 8, (byte)'j', (byte)'u', (byte)'m', (byte)'d'];

        Assert.IsFalse(JumbfReader.TryRead(bytes, null, out _, out string? error));
        Assert.Contains("only valid as the first box of a superbox", error);
    }

    [TestMethod]
    public void Read_SecondDescriptionBoxInASuperbox_IsRejected()
    {
        var box = JumbfBox.CreateSuperbox(new JumbfDescription(JumbfContentTypes.Cbor));
        byte[] valid = JumbfWriter.Write(box);
        byte[] bytes = [.. valid, .. valid[8..]];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, (uint)bytes.Length);

        Assert.IsFalse(JumbfReader.TryRead(bytes, null, out _, out string? error));
        Assert.Contains("only valid as the first box of a superbox", error);
    }

    [TestMethod]
    public void Read_MalformedDescriptionBoxes_AreRejected()
    {
        // A description payload is UUID (16) + toggles + optional fields.
        AssertRejected(Description(), "shorter than its UUID and toggles");
        AssertRejected(Description([.. s_cborUuid]), "shorter than its UUID and toggles");
        AssertRejected(Description([.. s_cborUuid, 0x02, (byte)'a', (byte)'b']), "not null-terminated");
        AssertRejected(Description([.. s_cborUuid, 0x02, 0xFF, 0xFE, 0x00]), "not valid UTF-8");
        AssertRejected(Description([.. s_cborUuid, 0x04, 0x01, 0x02]), "truncated before its ID");
        AssertRejected(Description([.. s_cborUuid, 0x08, 0x01, 0x02, 0x03]), "truncated before its SHA-256 digest");
        AssertRejected(Description([.. s_cborUuid, 0x20]), "reserved toggle bits");
        AssertRejected(Description([.. s_cborUuid, 0x00, 0x99]), "unexpected trailing bytes");
        AssertRejected(Description([.. s_cborUuid, 0x10]), "exactly one private box");
        AssertRejected(Description([.. s_cborUuid, 0x10, 0, 0, 0, 8, (byte)'p', (byte)'r', (byte)'i', (byte)'v', 0xFF]), "Truncated box header");
        AssertRejected(Description([.. s_cborUuid, 0x10, 0, 0, 0, 20, (byte)'p', (byte)'r', (byte)'i', (byte)'v']), "exceeds the available data");

        static byte[] Description(params byte[] payload)
        {
            byte[] description = new byte[8 + payload.Length];
            BinaryPrimitives.WriteUInt32BigEndian(description, (uint)description.Length);
            BinaryPrimitives.WriteUInt32BigEndian(description.AsSpan(4), JumbfBoxTypes.Description);
            payload.CopyTo(description, 8);
            byte[] superbox = new byte[8 + description.Length];
            BinaryPrimitives.WriteUInt32BigEndian(superbox, (uint)superbox.Length);
            BinaryPrimitives.WriteUInt32BigEndian(superbox.AsSpan(4), JumbfBoxTypes.Superbox);
            description.CopyTo(superbox, 8);
            return superbox;
        }

        static void AssertRejected(byte[] bytes, string expectedMessage)
        {
            Assert.IsFalse(JumbfReader.TryRead(bytes, null, out _, out string? error));
            Assert.Contains(expectedMessage, error);
        }
    }

    [TestMethod]
    public void Read_DescriptionBoxLongerThanItsSuperbox_IsRejected()
    {
        byte[] bytes = JumbfWriter.Write(JumbfBox.CreateSuperbox(new JumbfDescription(JumbfContentTypes.Cbor, "x")));
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(8), 500);

        Assert.IsFalse(JumbfReader.TryRead(bytes, null, out _, out string? error));
        Assert.Contains("exceeds its superbox", error);
    }

    [TestMethod]
    public void Read_NestingBeyondTheLimit_IsRejected()
    {
        var box = JumbfBox.CreateSuperbox(new JumbfDescription(JumbfContentTypes.Cbor));
        for (int i = 1; i < 10; i++)
        {
            box = JumbfBox.CreateSuperbox(new JumbfDescription(JumbfContentTypes.Cbor), [box]);
        }

        byte[] bytes = JumbfWriter.Write(box);

        Assert.IsTrue(JumbfReader.TryRead(bytes, new JumbfReaderOptions { MaxNestingDepth = 10 }, out _, out _));
        Assert.IsFalse(JumbfReader.TryRead(bytes, new JumbfReaderOptions { MaxNestingDepth = 9 }, out _, out string? error));
        Assert.Contains("nest deeper than the limit of 9", error);
    }

    [TestMethod]
    public void Read_HugeNestingLimit_IsClampedSoTheStackSurvives()
    {
        // 5000 nested superboxes, each a 25-byte description plus an 8-byte header; built bottom-up as raw bytes.
        byte[] inner = JumbfWriter.Write(JumbfBox.CreateSuperbox(new JumbfDescription(JumbfContentTypes.Cbor)));
        const int Levels = 5000;
        byte[] description = JumbfWriter.Write(JumbfBox.CreateSuperbox(new JumbfDescription(JumbfContentTypes.Cbor)))[8..];
        byte[] current = inner;
        for (int i = 0; i < Levels; i++)
        {
            byte[] next = new byte[8 + description.Length + current.Length];
            BinaryPrimitives.WriteUInt32BigEndian(next, (uint)next.Length);
            BinaryPrimitives.WriteUInt32BigEndian(next.AsSpan(4), JumbfBoxTypes.Superbox);
            description.CopyTo(next, 8);
            current.CopyTo(next, 8 + description.Length);
            current = next;
        }

        Assert.IsFalse(JumbfReader.TryRead(current, new JumbfReaderOptions { MaxNestingDepth = int.MaxValue }, out _, out string? error));
        Assert.Contains("nest deeper than the limit of 256", error);
    }

    [TestMethod]
    public void Read_InputLargerThanTheSizeLimit_IsRejectedBeforeParsing()
    {
        byte[] bytes = JumbfWriter.Write(JumbfBox.CreateContent(JumbfBoxTypes.BinaryData, new byte[100]));

        Assert.IsTrue(JumbfReader.TryRead(bytes, new JumbfReaderOptions { MaxSize = bytes.Length }, out _, out _));
        Assert.IsFalse(JumbfReader.TryRead(bytes, new JumbfReaderOptions { MaxSize = bytes.Length - 1 }, out _, out string? error));
        Assert.Contains("the limit is", error);
        Assert.AreEqual(16 * 1024 * 1024, JumbfReaderOptions.Default.MaxSize);
    }

    [TestMethod]
    public void Read_MoreBoxesThanTheLimit_IsRejected()
    {
        byte[] one = JumbfWriter.Write(JumbfBox.CreateContent(JumbfBoxTypes.Padding, ReadOnlyMemory<byte>.Empty));
        byte[] bytes = Enumerable.Repeat(one, 10).SelectMany(static b => b).ToArray();

        Assert.IsTrue(JumbfReader.TryRead(bytes, new JumbfReaderOptions { MaxBoxCount = 10 }, out _, out _));
        Assert.IsFalse(JumbfReader.TryRead(bytes, new JumbfReaderOptions { MaxBoxCount = 9 }, out _, out string? error));
        Assert.Contains("more boxes than the limit of 9", error);
    }

    [TestMethod]
    public void Read_MutatedInput_NeverThrowsAndAcceptedResultsRewrite()
    {
        byte[] valid = JumbfWriter.Write(BuildRichTree());
        Random random = new(20261211);

        for (int iteration = 0; iteration < 3000; iteration++)
        {
            byte[] mutated = (byte[])valid.Clone();
            int edits = 1 + random.Next(4);
            for (int e = 0; e < edits; e++)
            {
                mutated[random.Next(mutated.Length)] = (byte)random.Next(256);
            }

            int length = random.Next(4) == 0 ? random.Next(mutated.Length + 1) : mutated.Length;
            if (JumbfReader.TryRead(mutated.AsMemory(0, length), null, out IReadOnlyList<JumbfBox> boxes, out string? error))
            {
                Assert.IsNull(error);
                foreach (JumbfBox box in boxes)
                {
                    // An accepted tree must be writable again.
                    Assert.IsGreaterThan(0, JumbfWriter.Write(box).Length);
                }
            }
            else
            {
                Assert.IsNotNull(error);
                Assert.IsEmpty(boxes);
            }
        }
    }

    [TestMethod]
    public void EmbeddedFile_RoundTrip_WithAndWithoutFileName()
    {
        byte[] data = [1, 2, 3, 4, 5];
        JumbfEmbeddedFile withName = new("image/png", data, "thumb.png");
        JumbfEmbeddedFile withoutName = new("application/octet-stream", data);

        foreach (JumbfEmbeddedFile file in new[] { withName, withoutName })
        {
            JumbfBox read = JumbfReader.ReadSingle(JumbfWriter.Write(file.ToBox("c2pa.thumbnail.claim")));

            Assert.AreEqual(JumbfContentTypes.EmbeddedFile, read.Description!.TypeUuid);
            Assert.AreEqual("c2pa.thumbnail.claim", read.Label);
            Assert.IsTrue(JumbfEmbeddedFile.TryParse(read, out JumbfEmbeddedFile? parsed));
            Assert.AreEqual(file.MediaType, parsed!.MediaType);
            Assert.AreEqual(file.FileName, parsed.FileName);
            Assert.IsFalse(parsed.IsExternal);
            CollectionAssert.AreEqual(data, parsed.Data.ToArray());
        }

        JumbfBox description = withName.ToBox().Children[0];
        Assert.AreEqual(JumbfBoxTypes.EmbeddedFileDescription, description.Type);
        byte[] expectedDescription = [0x01, .. Encoding.UTF8.GetBytes("image/png"), 0, .. Encoding.UTF8.GetBytes("thumb.png"), 0];
        CollectionAssert.AreEqual(expectedDescription, description.Payload.ToArray());
        Assert.AreEqual((byte)0x00, withoutName.ToBox().Children[0].Payload.Span[0]);
    }

    [TestMethod]
    public void EmbeddedFile_ExternalFlagIsPreserved()
    {
        JumbfBox box = new JumbfEmbeddedFile("text/uri-list", Encoding.UTF8.GetBytes("https://example.test/a"), isExternal: true).ToBox();

        Assert.IsTrue(JumbfEmbeddedFile.TryParse(JumbfReader.ReadSingle(JumbfWriter.Write(box)), out JumbfEmbeddedFile? parsed));
        Assert.IsTrue(parsed!.IsExternal);
        Assert.AreEqual((byte)0x02, box.Children[0].Payload.Span[0]);
    }

    [TestMethod]
    public void EmbeddedFile_MalformedStructures_AreNotParsed()
    {
        JumbfBox good = new JumbfEmbeddedFile("image/png", new byte[] { 1 }, "a.png").ToBox();
        Assert.IsTrue(JumbfEmbeddedFile.TryParse(good, out _));

        var wrongType = JumbfBox.CreateSuperbox(new JumbfDescription(JumbfContentTypes.Cbor), good.Children);
        var missingData = JumbfBox.CreateSuperbox(good.Description!, [good.Children[0]]);
        var notSuperbox = JumbfBox.CreateCbor(new byte[] { 0xA0 });
        JumbfBox reserved = WithDescription([0x80, (byte)'a', 0]);
        JumbfBox emptyMediaType = WithDescription([0x00, 0]);
        JumbfBox unterminated = WithDescription([0x00, (byte)'a']);
        JumbfBox missingFileName = WithDescription([0x01, (byte)'a', 0]);
        JumbfBox trailing = WithDescription([0x00, (byte)'a', 0, 0x42]);
        JumbfBox badUtf8 = WithDescription([0x00, 0xFF, 0]);

        foreach (JumbfBox box in new[] { wrongType, missingData, notSuperbox, reserved, emptyMediaType, unterminated, missingFileName, trailing, badUtf8 })
        {
            Assert.IsFalse(JumbfEmbeddedFile.TryParse(box, out JumbfEmbeddedFile? file));
            Assert.IsNull(file);
        }

        JumbfBox WithDescription(byte[] payload)
        {
            return JumbfBox.CreateSuperbox(
                good.Description!,
                [JumbfBox.CreateContent(JumbfBoxTypes.EmbeddedFileDescription, payload), good.Children[1]]);
        }
    }

    [TestMethod]
    public void EmbeddedFile_InvalidArguments_Throw()
    {
        Assert.Throws<ArgumentException>(() => new JumbfEmbeddedFile(string.Empty, default));
        Assert.Throws<ArgumentException>(() => new JumbfEmbeddedFile("a\0b", default));
        Assert.Throws<ArgumentException>(() => new JumbfEmbeddedFile("a/b", default, "x\0"));
        Assert.Throws<ArgumentException>(() => new JumbfEmbeddedFile("a/b", default, "\uD800"));
        Assert.Throws<ArgumentNullException>(() => new JumbfEmbeddedFile(null!, default));
    }

    [TestMethod]
    public void Description_InvalidArguments_Throw()
    {
        Assert.Throws<ArgumentException>(() => new JumbfDescription(Guid.Empty, "a\0b"));
        Assert.Throws<ArgumentException>(() => new JumbfDescription(Guid.Empty, "\uDC00"));
        Assert.Throws<ArgumentException>(() => new JumbfDescription(Guid.Empty, sha256: new byte[31]));
        Assert.Throws<ArgumentNullException>(() => JumbfBox.CreateSuperbox(null!));
        Assert.Throws<ArgumentException>(() => JumbfBox.CreateContent(JumbfBoxTypes.Superbox, default));
        Assert.Throws<ArgumentException>(() => JumbfBox.CreateContent(JumbfBoxTypes.Description, default));
        Assert.Throws<ArgumentNullException>(() => JumbfWriter.Write(null!));
    }

    [TestMethod]
    public void Description_UuidIsWrittenInTextualOrder()
    {
        byte[] bytes = JumbfWriter.Write(JumbfBox.CreateSuperbox(new JumbfDescription(JumbfContentTypes.EmbeddedFile)));

        CollectionAssert.AreEqual(
            new byte[] { 0x40, 0xCB, 0x0C, 0x32, 0xBB, 0x8A, 0x48, 0x9D, 0xA7, 0x0B, 0x2A, 0xD6, 0xF4, 0x7F, 0x43, 0x69 },
            bytes.AsSpan(16, 16).ToArray());
    }

    [TestMethod]
    public void Writer_RejectsExcessiveNesting()
    {
        var box = JumbfBox.CreateSuperbox(new JumbfDescription(JumbfContentTypes.Cbor));
        for (int i = 0; i < JumbfWriter.MaxNestingDepth + 1; i++)
        {
            box = JumbfBox.CreateSuperbox(new JumbfDescription(JumbfContentTypes.Cbor), [box]);
        }

        Assert.Throws<InvalidOperationException>(() => JumbfWriter.Write(box));
    }

    [TestMethod]
    public void BoxTypes_ConvertToAndFromText()
    {
        Assert.AreEqual(JumbfBoxTypes.Cbor, JumbfBoxTypes.FromString("cbor"));
        Assert.AreEqual(JumbfBoxTypes.Superbox, JumbfBoxTypes.FromString("jumb"));
        Assert.AreEqual(JumbfBoxTypes.EmbeddedFileDescription, JumbfBoxTypes.FromString("bfdb"));
        Assert.AreEqual("bidb", JumbfBoxTypes.ToText(JumbfBoxTypes.BinaryData));
        Assert.AreEqual("?ab?", JumbfBoxTypes.ToText(0x00616201));
        Assert.Throws<ArgumentException>(() => JumbfBoxTypes.FromString("abc"));
        Assert.Throws<ArgumentException>(() => JumbfBoxTypes.FromString("abéd"));
    }

    private static JumbfBox BuildRichTree()
    {
        byte[] digest = new byte[32];
        digest.AsSpan().Fill(0xAB);
        var actions = JumbfBox.CreateCborSuperbox("c2pa.actions", new byte[] { 0xA1, 0x61, 0x61, 0x01 });
        JumbfBox thumbnail = new JumbfEmbeddedFile("image/jpeg", new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 }, "t.jpg").ToBox("c2pa.thumbnail.claim.jpeg");
        var assertions = JumbfBox.CreateSuperbox(new JumbfDescription(JumbfContentTypes.Cbor, "c2pa.assertions", requestable: true), [actions, thumbnail]);
        var claim = JumbfBox.CreateJsonSuperbox("c2pa.claim", Encoding.UTF8.GetBytes("{}"));
        var manifest = JumbfBox.CreateSuperbox(
            new JumbfDescription(JumbfContentTypes.Cbor, "urn:uuid:manifest-1", id: 7, sha256: digest),
            [assertions, claim, JumbfBox.CreateContent(JumbfBoxTypes.Padding, new byte[3])]);
        return JumbfBox.CreateSuperbox(new JumbfDescription(JumbfContentTypes.Cbor, "c2pa", requestable: true), [manifest]);
    }
}

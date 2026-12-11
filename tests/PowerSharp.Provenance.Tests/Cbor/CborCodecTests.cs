using System.Formats.Cbor;
using PowerSharp.Provenance.Cbor;

namespace PowerSharp.Provenance.Tests.Cbor;

/// <summary>Tests of the deterministic CBOR codec (T40.22.02, FR-ENH-160, FR-ENH-408, RFC 8949 section 4.2).</summary>
[TestClass]
public sealed class CborCodecTests
{
    // RFC 8949 Appendix A examples that are valid in deterministic form.
    [TestMethod]
    [DataRow(0L, "00")]
    [DataRow(1L, "01")]
    [DataRow(10L, "0A")]
    [DataRow(23L, "17")]
    [DataRow(24L, "1818")]
    [DataRow(25L, "1819")]
    [DataRow(100L, "1864")]
    [DataRow(255L, "18FF")]
    [DataRow(256L, "190100")]
    [DataRow(1000L, "1903E8")]
    [DataRow(65535L, "19FFFF")]
    [DataRow(65536L, "1A00010000")]
    [DataRow(1000000L, "1A000F4240")]
    [DataRow(4294967295L, "1AFFFFFFFF")]
    [DataRow(4294967296L, "1B0000000100000000")]
    [DataRow(1000000000000L, "1B000000E8D4A51000")]
    [DataRow(long.MaxValue, "1B7FFFFFFFFFFFFFFF")]
    [DataRow(-1L, "20")]
    [DataRow(-10L, "29")]
    [DataRow(-24L, "37")]
    [DataRow(-25L, "3818")]
    [DataRow(-100L, "3863")]
    [DataRow(-1000L, "3903E7")]
    [DataRow(long.MinValue, "3B7FFFFFFFFFFFFFFF")]
    public void Encode_Integers_UseTheShortestForm(long value, string expectedHex)
    {
        Assert.AreEqual(expectedHex, Convert.ToHexString(CborCodec.Encode(CborValue.FromInteger(value))));
        Assert.AreEqual(value, CborCodec.Decode(Convert.FromHexString(expectedHex)).IntegerValue);
    }

    [TestMethod]
    [DataRow(0.0, "F90000")]
    [DataRow(1.0, "F93C00")]
    [DataRow(1.5, "F93E00")]
    [DataRow(65504.0, "F97BFF")]
    [DataRow(-4.0, "F9C400")]
    [DataRow(100000.0, "FA47C35000")]
    [DataRow(3.4028234663852886e+38, "FA7F7FFFFF")]
    [DataRow(1.1, "FB3FF199999999999A")]
    [DataRow(1.0e+300, "FB7E37E43C8800759C")]
    [DataRow(-4.1, "FBC010666666666666")]
    [DataRow(double.PositiveInfinity, "F97C00")]
    [DataRow(double.NegativeInfinity, "F9FC00")]
    [DataRow(5.960464477539063e-8, "F90001")]
    public void Encode_Floats_UseTheShortestPrecisionThatIsExact(double value, string expectedHex)
    {
        Assert.AreEqual(expectedHex, Convert.ToHexString(CborCodec.Encode(CborValue.FromFloat(value))));
        Assert.AreEqual(value, CborCodec.Decode(Convert.FromHexString(expectedHex)).FloatValue);
    }

    [TestMethod]
    public void Encode_NegativeZeroAndNaN_UseTheirPreferredForms()
    {
        Assert.AreEqual("F98000", Convert.ToHexString(CborCodec.Encode(CborValue.FromFloat(-0.0))));
        Assert.AreEqual("F97E00", Convert.ToHexString(CborCodec.Encode(CborValue.FromFloat(double.NaN))));
        Assert.IsTrue(double.IsNaN(CborCodec.Decode(Convert.FromHexString("F97E00")).FloatValue));
        Assert.IsTrue(double.IsNegative(CborCodec.Decode(Convert.FromHexString("F98000")).FloatValue));
    }

    [TestMethod]
    public void Encode_SimpleValuesStringsAndContainers_MatchRfcExamples()
    {
        AssertEncoding("F4", CborValue.FromBoolean(false));
        AssertEncoding("F5", CborValue.FromBoolean(true));
        AssertEncoding("F6", CborValue.Null);
        AssertEncoding("F7", CborValue.Undefined);
        AssertEncoding("60", CborValue.FromText(string.Empty));
        AssertEncoding("6161", CborValue.FromText("a"));
        AssertEncoding("6449455446", CborValue.FromText("IETF"));
        AssertEncoding("62C3BC", CborValue.FromText("ü"));
        AssertEncoding("63E6B0B4", CborValue.FromText("水"));
        AssertEncoding("64F0908591", CborValue.FromText("\U00010151"));
        AssertEncoding("40", CborValue.FromByteString(ReadOnlyMemory<byte>.Empty));
        AssertEncoding("4401020304", CborValue.FromByteString(new byte[] { 1, 2, 3, 4 }));
        AssertEncoding("80", CborValue.CreateArray([]));
        AssertEncoding("83010203", CborValue.CreateArray([Int(1), Int(2), Int(3)]));
        AssertEncoding("8301820203820405", CborValue.CreateArray([Int(1), CborValue.CreateArray([Int(2), Int(3)]), CborValue.CreateArray([Int(4), Int(5)])]));
        AssertEncoding("A0", CborValue.CreateMap([]));
        AssertEncoding("A201020304", CborValue.CreateMap([Pair(Int(1), Int(2)), Pair(Int(3), Int(4))]));
        AssertEncoding("C11A514B67B0", CborValue.CreateTag(1, Int(1363896240)));
        AssertEncoding("D818456449455446", CborValue.CreateTag(24, CborValue.FromByteString(new byte[] { 0x64, 0x49, 0x45, 0x54, 0x46 })));
    }

    [TestMethod]
    public void Encode_LongStrings_UseTheShortestLengthForm()
    {
        AssertEncoding("7818" + new string('4', 48), CborValue.FromText(new string('D', 24)));
        AssertEncoding("590100" + new string('0', 512), CborValue.FromByteString(new byte[256]));
        AssertEncoding("9819" + string.Concat(Enumerable.Repeat("00", 25)), CborValue.CreateArray(Enumerable.Repeat(Int(0), 25)));
    }

    [TestMethod]
    public void Encode_MapKeys_AreSortedBytewiseLexicographically()
    {
        var map = CborValue.CreateTextMap(
        [
            new KeyValuePair<string, CborValue>("b", Int(1)),
            new KeyValuePair<string, CborValue>("aa", Int(3)),
            new KeyValuePair<string, CborValue>("a", Int(2)),
        ]);

        // keys a (61 61), b (61 62), aa (62 61 61): the length prefix of the encoding comes first.
        Assert.AreEqual("A3616102616201626161" + "03", Convert.ToHexString(CborCodec.Encode(map)));
    }

    [TestMethod]
    public void Encode_RfcExampleMap_IsSortedAsInRfc8949()
    {
        // RFC 8949 Appendix A: {"a": "A", "b": "B", "c": "C", "d": "D", "e": "E"} written here in reverse.
        var map = CborValue.CreateTextMap(
            "edcba".Select(c => new KeyValuePair<string, CborValue>(c.ToString(), CborValue.FromText(char.ToUpperInvariant(c).ToString()))));

        Assert.AreEqual("A56161614161626142616361436164614461656145", Convert.ToHexString(CborCodec.Encode(map)));
    }

    [TestMethod]
    public void Encode_MixedKeyTypes_FollowRfc8949NotRfc7049()
    {
        // Encoded keys: 1 = 01, 24 = 18 18, -1 = 20, "a" = 61 61, h'00' = 41 00.
        // RFC 8949 section 4.2.1 sorts the encodings bytewise: 01, 1818, 20, 4100, 6161.
        // RFC 7049 section 3.9 (length first) would give: 01, 20, 4100, 6161, 1818 (the order of CborConformanceMode.Canonical).
        var map = CborValue.CreateMap(
        [
            Pair(CborValue.FromText("a"), Int(4)),
            Pair(Int(24), Int(2)),
            Pair(CborValue.FromByteString(new byte[] { 0 }), Int(5)),
            Pair(Int(-1), Int(3)),
            Pair(Int(1), Int(1)),
        ]);

        byte[] encoded = CborCodec.Encode(map);

        Assert.AreEqual("A5" + "01" + "01" + "1818" + "02" + "20" + "03" + "4100" + "05" + "6161" + "04", Convert.ToHexString(encoded));
    }

    [TestMethod]
    public void SystemFormatsCborCanonicalModes_AreNotRfc8949_WhichIsWhyTheCodecOrdersKeysItself()
    {
        // Documents the behaviour of the library modes that were NOT chosen. If a future version of
        // System.Formats.Cbor offered RFC 8949 ordering with tag support, this test fails and the codec can use it directly.
        var canonical = new CborWriter(CborConformanceMode.Canonical);
        canonical.WriteStartMap(2);
        canonical.WriteInt32(24);
        canonical.WriteInt32(2);
        canonical.WriteInt32(-1);
        canonical.WriteInt32(3);
        canonical.WriteEndMap();

        // RFC 7049 order: length first, so -1 (one byte) precedes 24 (two bytes).
        Assert.AreEqual("A2" + "20" + "03" + "1818" + "02", Convert.ToHexString(canonical.Encode()));

        // Ctap2Canonical sorts bytewise (RFC 8949 order) but refuses tagged values, which COSE_Sign1 needs.
        var ctap2 = new CborWriter(CborConformanceMode.Ctap2Canonical);
        Assert.Throws<InvalidOperationException>(() => ctap2.WriteTag(CborTag.DateTimeString));
    }

    [TestMethod]
    public void Encode_InsertionOrder_DoesNotChangeTheBytes()
    {
        KeyValuePair<string, CborValue>[] entries =
        [
            new("claim_generator", CborValue.FromText("PowerSharp/1.0")),
            new("instanceID", CborValue.FromText("xmp:iid:1")),
            new("alg", CborValue.FromText("sha256")),
            new("assertions", CborValue.CreateArray([CborValue.CreateTextMap([new KeyValuePair<string, CborValue>("url", CborValue.FromText("u")), new KeyValuePair<string, CborValue>("hash", CborValue.FromByteString(new byte[] { 1 }))])])),
        ];

        byte[] reference = CborCodec.Encode(CborValue.CreateTextMap(entries));
        Random random = new(7);
        for (int i = 0; i < 20; i++)
        {
            KeyValuePair<string, CborValue>[] shuffled = [.. entries.OrderBy(_ => random.Next())];
            CollectionAssert.AreEqual(reference, CborCodec.Encode(CborValue.CreateTextMap(shuffled)));
        }
    }

    [TestMethod]
    public void Encode_NestedMaps_AreSortedAtEveryLevel()
    {
        var inner = CborValue.CreateTextMap([new("z", Int(1)), new("y", Int(2))]);
        var outer = CborValue.CreateTextMap([new("k2", inner), new("k1", inner)]);

        Assert.AreEqual("A2626B31A2617902617A01626B32A2617902617A01", Convert.ToHexString(CborCodec.Encode(outer)));
    }

    [TestMethod]
    public void RoundTrip_ComplexTree_IsStableAndStructurePreserving()
    {
        var original = CborValue.CreateTag(
            18,
            CborValue.CreateArray(
            [
                CborValue.FromByteString(new byte[] { 0xA1, 0x01, 0x26 }),
                CborValue.CreateMap([Pair(Int(33), CborValue.CreateArray([CborValue.FromByteString(new byte[] { 9, 9 })]))]),
                CborValue.Null,
                CborValue.FromText("payload é \U0001F600"),
                CborValue.FromFloat(2.5),
                CborValue.FromBoolean(true),
                CborValue.Undefined,
                Int(long.MinValue),
            ]));

        byte[] encoded = CborCodec.Encode(original);
        CborValue decoded = CborCodec.Decode(encoded);

        CollectionAssert.AreEqual(encoded, CborCodec.Encode(decoded));
        Assert.AreEqual(CborKind.Tag, decoded.Kind);
        Assert.AreEqual(18UL, decoded.TagNumber);
        Assert.HasCount(8, decoded.TagContent.Items);
        Assert.AreEqual("payload é \U0001F600", decoded.TagContent.Items[3].TextValue);
        Assert.IsTrue(decoded.TagContent.Items[1].TryGetValue(33, out CborValue? chain));
        Assert.AreEqual(9, chain!.Items[0].ByteStringValue.Span[0]);
        Assert.AreEqual(long.MinValue, decoded.TagContent.Items[7].IntegerValue);
        Assert.AreEqual(CborKind.Undefined, decoded.TagContent.Items[6].Kind);
    }

    [TestMethod]
    public void Decode_ClaimLikeMap_ExposesTextKeyLookup()
    {
        CborValue map = CborCodec.Decode(CborCodec.Encode(CborValue.CreateTextMap(
        [
            new("claim_generator", CborValue.FromText("PowerSharp/1.0")),
            new("alg", CborValue.FromText("sha256")),
        ])));

        Assert.IsTrue(map.TryGetValue("alg", out CborValue? alg));
        Assert.AreEqual("sha256", alg!.TextValue);
        Assert.IsFalse(map.TryGetValue("missing", out _));
        Assert.IsFalse(map.TryGetValue(5, out _));
        Assert.IsFalse(Int(1).TryGetValue("alg", out _));
    }

    [TestMethod]
    public void Decode_NonDeterministicButWellFormedInput_IsAcceptedByDefaultAndNormalizedOnEncode()
    {
        // Indefinite-length array, non-shortest integer, unsorted map, double-precision 1.0.
        AssertNormalizes("9F0102FF", "82" + "01" + "02");
        AssertNormalizes("1800", "00");
        AssertNormalizes("1900FF", "18FF");
        AssertNormalizes("A2616202" + "616101", "A2" + "616101" + "616202");
        AssertNormalizes("FB3FF0000000000000", "F93C00");
        AssertNormalizes("5F41014102FF", "420102");
        AssertNormalizes("7F6161" + "6162FF", "626162");
        AssertNormalizes("BF616101FF", "A1616101");
    }

    [TestMethod]
    [DataRow("9F0102FF", "indefinite-length array")]
    [DataRow("1800", "non-shortest integer")]
    [DataRow("1B0000000000000001", "eight-byte form of a small integer")]
    [DataRow("A2616202616101", "unsorted map")]
    [DataRow("FB3FF0000000000000", "double-precision 1.0")]
    [DataRow("FA3F800000", "single-precision 1.0")]
    [DataRow("5F4101FF", "indefinite-length byte string")]
    [DataRow("7F6161FF", "indefinite-length text string")]
    [DataRow("F97E01", "NaN with a payload")]
    public void Decode_RequireDeterministic_RejectsNonDeterministicInput(string hex, string why)
    {
        CborDecodeOptions options = new() { RequireDeterministic = true };

        Assert.IsFalse(CborCodec.TryDecode(Convert.FromHexString(hex), options, out CborValue? value, out string? error), why);
        Assert.IsNull(value);
        Assert.Contains("deterministic", error);
    }

    [TestMethod]
    public void Decode_RequireDeterministic_AcceptsDeterministicInput()
    {
        byte[] encoded = CborCodec.Encode(CborValue.CreateTextMap([new("b", Int(1)), new("a", CborValue.FromFloat(0.1))]));

        Assert.IsTrue(CborCodec.TryDecode(encoded, new CborDecodeOptions { RequireDeterministic = true }, out CborValue? value, out _));
        Assert.IsNotNull(value);
    }

    [TestMethod]
    public void Decode_DuplicateMapKeys_AreRejected()
    {
        Assert.IsFalse(CborCodec.TryDecode(Convert.FromHexString("A2616101616102"), null, out _, out string? error));
        Assert.Contains("duplicate key", error);
        Assert.IsFalse(CborCodec.TryDecode(Convert.FromHexString("A201010102"), null, out _, out error));
        Assert.Contains("duplicate key", error);

        // 1 and 1.0 are different keys.
        Assert.IsTrue(CborCodec.TryDecode(Convert.FromHexString("A20101F93C0002"), null, out _, out _));
        Assert.Throws<ArgumentException>(() => CborValue.CreateMap([Pair(Int(1), Int(1)), Pair(Int(1), Int(2))]));
    }

    [TestMethod]
    [DataRow("", "empty input")]
    [DataRow("18", "integer cut off")]
    [DataRow("1A0001", "integer cut off")]
    [DataRow("62C3", "text cut off")]
    [DataRow("4401", "byte string cut off")]
    [DataRow("820102" + "03", "trailing item")]
    [DataRow("8301", "array cut off")]
    [DataRow("A10101" + "02", "trailing bytes after a map")]
    [DataRow("A101", "map missing its value")]
    [DataRow("9F01", "indefinite array without break")]
    [DataRow("FF", "stray break")]
    [DataRow("62C328", "invalid UTF-8")]
    [DataRow("61FF", "invalid UTF-8 lead byte")]
    [DataRow("1C", "reserved additional information")]
    [DataRow("F0", "unassigned simple value")]
    [DataRow("F8FF", "unassigned simple value, one-byte form")]
    [DataRow("1B8000000000000000", "integer above long.MaxValue")]
    [DataRow("3B8000000000000000", "integer below long.MinValue")]
    [DataRow("1BFFFFFFFFFFFFFFFF", "largest unsigned integer")]
    [DataRow("C1", "tag without content")]
    public void Decode_MalformedInput_IsRejectedWithoutThrowing(string hex, string why)
    {
        Assert.IsFalse(CborCodec.TryDecode(Convert.FromHexString(hex), null, out CborValue? value, out string? error), why);
        Assert.IsNull(value);
        Assert.IsNotNull(error);
        Assert.StartsWith("CBOR at byte", error);
        Assert.Throws<FormatException>(() => CborCodec.Decode(Convert.FromHexString(hex)));
    }

    [TestMethod]
    public void Decode_HugeDeclaredLengths_AreRejectedWithoutAllocating()
    {
        // Array and map counts and string lengths near 2^64 with almost no data behind them.
        string[] inputs = ["9BFFFFFFFFFFFFFFFF", "9B00000000FFFFFFFF", "BBFFFFFFFFFFFFFFFF", "5BFFFFFFFFFFFFFFFF", "5B00000000FFFFFFFF", "7B7FFFFFFFFFFFFFFF", "9AFFFFFFFF01"];

        foreach (string hex in inputs)
        {
            Assert.IsFalse(CborCodec.TryDecode(Convert.FromHexString(hex), null, out _, out string? error), hex);
            Assert.IsNotNull(error);
        }
    }

    [TestMethod]
    public void Decode_Depth_IsBounded()
    {
        byte[] atLimit = NestedArrays(CborDecodeOptions.DefaultMaxDepth);
        byte[] overLimit = NestedArrays(CborDecodeOptions.DefaultMaxDepth + 1);

        Assert.IsTrue(CborCodec.TryDecode(atLimit, null, out _, out _));
        Assert.IsFalse(CborCodec.TryDecode(overLimit, null, out _, out string? error));
        Assert.Contains("nests deeper than the limit of 32", error);
        Assert.IsTrue(CborCodec.TryDecode(overLimit, new CborDecodeOptions { MaxDepth = 33 }, out _, out _));
        Assert.IsFalse(CborCodec.TryDecode(atLimit, new CborDecodeOptions { MaxDepth = 31 }, out _, out _));
    }

    [TestMethod]
    public void Decode_DepthCountsMapsAndTags()
    {
        // {"a": 1(1)} nests map -> tag -> integer = depth 3.
        byte[] bytes = Convert.FromHexString("A16161C101");

        Assert.IsTrue(CborCodec.TryDecode(bytes, new CborDecodeOptions { MaxDepth = 3 }, out _, out _));
        Assert.IsFalse(CborCodec.TryDecode(bytes, new CborDecodeOptions { MaxDepth = 2 }, out _, out _));
    }

    [TestMethod]
    public void Decode_VeryDeepInput_DoesNotExhaustTheStack()
    {
        byte[] bytes = NestedArrays(200_000);

        Assert.IsFalse(CborCodec.TryDecode(bytes, new CborDecodeOptions { MaxDepth = int.MaxValue }, out _, out string? error));
        Assert.Contains("nests deeper than the limit of 64", error);
        Assert.IsFalse(CborCodec.TryDecode(bytes, null, out _, out _));
    }

    [TestMethod]
    public void Decode_Size_IsBounded()
    {
        byte[] bytes = CborCodec.Encode(CborValue.FromByteString(new byte[100]));

        Assert.IsTrue(CborCodec.TryDecode(bytes, new CborDecodeOptions { MaxSize = bytes.Length }, out _, out _));
        Assert.IsFalse(CborCodec.TryDecode(bytes, new CborDecodeOptions { MaxSize = bytes.Length - 1 }, out _, out string? error));
        Assert.Contains("the limit is", error);
        Assert.AreEqual(16 * 1024 * 1024, CborDecodeOptions.Default.MaxSize);
    }

    [TestMethod]
    public void Decode_ItemCount_IsBounded()
    {
        byte[] bytes = CborCodec.Encode(CborValue.CreateArray(Enumerable.Range(0, 10).Select(static i => Int(i))));

        Assert.IsTrue(CborCodec.TryDecode(bytes, new CborDecodeOptions { MaxItems = 11 }, out _, out _));
        Assert.IsFalse(CborCodec.TryDecode(bytes, new CborDecodeOptions { MaxItems = 10 }, out _, out string? error));
        Assert.Contains("more items than the limit of 10", error);
    }

    [TestMethod]
    public void Decode_RandomAndMutatedInput_NeverThrows()
    {
        Random random = new(8949);
        byte[] valid = CborCodec.Encode(CborValue.CreateTextMap(
        [
            new("a", CborValue.CreateArray([Int(1), CborValue.FromText("x"), CborValue.FromFloat(1.5), CborValue.Null])),
            new("b", CborValue.CreateTag(18, CborValue.FromByteString(new byte[] { 1, 2, 3 }))),
            new("c", CborValue.CreateMap([Pair(Int(-5), CborValue.FromBoolean(true))])),
        ]));

        for (int iteration = 0; iteration < 4000; iteration++)
        {
            byte[] data;
            if (iteration % 2 == 0)
            {
                data = new byte[random.Next(0, 40)];
                random.NextBytes(data);
            }
            else
            {
                data = (byte[])valid.Clone();
                for (int e = 0; e < 1 + random.Next(4); e++)
                {
                    data[random.Next(data.Length)] = (byte)random.Next(256);
                }
            }

            if (CborCodec.TryDecode(data, new CborDecodeOptions { MaxDepth = 8, MaxItems = 1000 }, out CborValue? value, out string? error))
            {
                Assert.IsNull(error);

                // Everything that decodes can be encoded, and the encoding decodes to itself.
                byte[] again = CborCodec.Encode(value);
                CollectionAssert.AreEqual(again, CborCodec.Encode(CborCodec.Decode(again)));
            }
            else
            {
                Assert.IsNull(value);
                Assert.IsNotNull(error);
            }
        }
    }

    [TestMethod]
    public void Encode_TooDeepTree_Throws()
    {
        CborValue value = Int(0);
        for (int i = 0; i < CborDecodeOptions.HardMaxDepth + 1; i++)
        {
            value = CborValue.CreateArray([value]);
        }

        Assert.Throws<InvalidOperationException>(() => CborCodec.Encode(value));
    }

    [TestMethod]
    public void Values_RejectWrongKindAccessAndBadInput()
    {
        Assert.Throws<InvalidOperationException>(() => _ = Int(1).TextValue);
        Assert.Throws<InvalidOperationException>(() => _ = CborValue.Null.Items);
        Assert.Throws<InvalidOperationException>(() => _ = CborValue.FromText("a").Entries);
        Assert.Throws<InvalidOperationException>(() => _ = CborValue.FromText("a").TagContent);
        Assert.Throws<ArgumentException>(() => CborValue.FromText("\uD800"));
        Assert.Throws<ArgumentNullException>(() => CborValue.FromText(null!));
        Assert.Throws<ArgumentNullException>(() => CborCodec.Encode(null!));
        Assert.Throws<ArgumentNullException>(() => CborValue.CreateArray([null!]));
        Assert.AreEqual("42", Int(42).ToString());
        Assert.AreEqual("null", CborValue.Null.ToString());
    }

    [TestMethod]
    public void Encode_SameValueTwice_IsByteIdentical()
    {
        var value = CborValue.CreateTextMap([new("x", CborValue.FromFloat(0.3)), new("y", CborValue.FromText("z"))]);

        CollectionAssert.AreEqual(CborCodec.Encode(value), CborCodec.Encode(value));
    }

    private static CborValue Int(long value)
    {
        return CborValue.FromInteger(value);
    }

    private static KeyValuePair<CborValue, CborValue> Pair(CborValue key, CborValue value)
    {
        return new KeyValuePair<CborValue, CborValue>(key, value);
    }

    private static void AssertEncoding(string expectedHex, CborValue value)
    {
        Assert.AreEqual(expectedHex, Convert.ToHexString(CborCodec.Encode(value)));
        Assert.AreEqual(expectedHex, Convert.ToHexString(CborCodec.Encode(CborCodec.Decode(Convert.FromHexString(expectedHex)))));
    }

    private static void AssertNormalizes(string inputHex, string expectedHex)
    {
        CborValue value = CborCodec.Decode(Convert.FromHexString(inputHex));

        Assert.AreEqual(expectedHex, Convert.ToHexString(CborCodec.Encode(value)));
    }

    private static byte[] NestedArrays(int depth)
    {
        // depth - 1 single-element arrays around an empty array: nesting depth equals <depth>.
        byte[] bytes = new byte[depth];
        Array.Fill(bytes, (byte)0x81, 0, depth - 1);
        bytes[depth - 1] = 0x80;
        return bytes;
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Embedding;

/// <summary>
/// The EOT codec (T12.06.04): the header fields of written files against values read independently from the raw tables of the bundled
/// test fonts, all three versions of the format built byte by byte by the test (the team has no PowerPoint <c>.fntdata</c> fixtures
/// yet, so the files are built from the W3C layout), XOR obfuscation, the hand-off for MicroType Express, damaged data, and loading
/// through <see cref="FontFace.Load(ReadOnlyMemory{byte}, FontLoadOptions?)"/>. Fonts are the bundled corpus fonts, never system fonts.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class EotCodecTests
{
    private const string NotoSans = "Noto Sans";
    private const string Hebrew = "Noto Sans Hebrew";
    private const string Thai = "Noto Sans Thai";
    private const uint FlagSubset = 0x1;
    private const uint FlagCompressed = 0x4;
    private const uint FlagXor = 0x10000000;

    // ------------------------------------------------------------------ encoding (FR-LYT-356, SR-LYT-014)

    [TestMethod]
    [Requirement("FR-LYT-356")]
    [Requirement("SR-LYT-014")]
    [DataRow(NotoSans)]
    [DataRow(Hebrew)]
    [DataRow(Thai)]
    public void Encode_WritesTheHeaderFieldsOfSrLyt014(string family)
    {
        byte[] font = TestFontFiles.Get(family).ReadAllBytes();
        List<(string Tag, byte[] Data)> tables = ReadTables(font);
        byte[] os2 = Table(tables, "OS/2");
        byte[] head = Table(tables, "head");
        byte[] name = Table(tables, "name");

        byte[] eot = EotCodec.Encode(font);

        ReadOnlySpan<byte> span = eot;
        Assert.AreEqual((uint)eot.Length, BinaryPrimitives.ReadUInt32LittleEndian(span));
        Assert.AreEqual((uint)font.Length, BinaryPrimitives.ReadUInt32LittleEndian(span[4..]));
        Assert.AreEqual(0x00020001u, BinaryPrimitives.ReadUInt32LittleEndian(span[8..]));
        Assert.AreEqual(0u, BinaryPrimitives.ReadUInt32LittleEndian(span[12..]), "A font that is not a subset has no flag.");
        CollectionAssert.AreEqual(os2[32..42], eot[16..26], "PANOSE");
        Assert.AreEqual((byte)1, eot[26], "Charset is DEFAULT_CHARSET.");
        Assert.AreEqual((byte)((BinaryPrimitives.ReadUInt16BigEndian(os2.AsSpan(62)) & 1) != 0 || (BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(44)) & 2) != 0 ? 1 : 0), eot[27], "Italic");
        Assert.AreEqual((uint)BinaryPrimitives.ReadUInt16BigEndian(os2.AsSpan(4)), BinaryPrimitives.ReadUInt32LittleEndian(span[28..]), "Weight");
        Assert.AreEqual(BinaryPrimitives.ReadUInt16BigEndian(os2.AsSpan(8)), BinaryPrimitives.ReadUInt16LittleEndian(span[32..]), "fsType");
        Assert.AreEqual((ushort)0x504C, BinaryPrimitives.ReadUInt16LittleEndian(span[34..]));
        for (int i = 0; i < 4; i++)
        {
            Assert.AreEqual(BinaryPrimitives.ReadUInt32BigEndian(os2.AsSpan(42 + (4 * i))), BinaryPrimitives.ReadUInt32LittleEndian(span[(36 + (4 * i))..]), "UnicodeRange" + (i + 1));
        }

        Assert.AreEqual(BinaryPrimitives.ReadUInt32BigEndian(os2.AsSpan(78)), BinaryPrimitives.ReadUInt32LittleEndian(span[52..]), "CodePageRange1");
        Assert.AreEqual(BinaryPrimitives.ReadUInt32BigEndian(os2.AsSpan(82)), BinaryPrimitives.ReadUInt32LittleEndian(span[56..]), "CodePageRange2");
        Assert.AreEqual(BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(8)), BinaryPrimitives.ReadUInt32LittleEndian(span[60..]), "CheckSumAdjustment");
        CollectionAssert.AreEqual(new byte[16], eot[64..80], "Reserved1 to Reserved4 are zero.");
        Assert.AreEqual((ushort)0, BinaryPrimitives.ReadUInt16LittleEndian(span[80..]), "Padding1");

        // The strings: UTF-16LE of name IDs 1, 2, 5 and 4 with a zero padding before each size from the second on.
        string[] expected = [WindowsName(name, 1), WindowsName(name, 2), WindowsName(name, 5), WindowsName(name, 4)];
        int position = 82;
        for (int i = 0; i < 4; i++)
        {
            if (i > 0)
            {
                Assert.AreEqual((ushort)0, BinaryPrimitives.ReadUInt16LittleEndian(span[position..]), "Padding" + (i + 1));
                position += 2;
            }

            int size = BinaryPrimitives.ReadUInt16LittleEndian(span[position..]);
            position += 2;
            Assert.AreEqual(expected[i], Encoding.Unicode.GetString(eot, position, size), "name " + i);
            Assert.AreEqual(expected[i].Length * 2, size);
            position += size;
        }

        Assert.AreEqual((ushort)0, BinaryPrimitives.ReadUInt16LittleEndian(span[position..]), "Padding5");
        Assert.AreEqual((ushort)0, BinaryPrimitives.ReadUInt16LittleEndian(span[(position + 2)..]), "The root string is empty.");
        position += 4;
        Assert.AreEqual(eot.Length - font.Length, position, "The font data follows the header and EOTSize is the sum.");
        CollectionAssert.AreEqual(font, eot[position..], "The font data is the sfnt as given: uncompressed and unobfuscated.");
    }

    [TestMethod]
    [Requirement("FR-LYT-356")]
    [Requirement("SR-LYT-008")]
    public void Encode_Subset_SetsTheSubsetFlagOnly()
    {
        byte[] font = TestFontFiles.Get(Hebrew).ReadAllBytes();

        byte[] plain = EotCodec.Encode(font, EotEncodeOptions.Default);
        byte[] subset = EotCodec.Encode(font, new EotEncodeOptions { IsSubset = true });

        Assert.AreEqual(FlagSubset, BinaryPrimitives.ReadUInt32LittleEndian(subset.AsSpan(12)));
        Assert.AreEqual(0u, BinaryPrimitives.ReadUInt32LittleEndian(plain.AsSpan(12)));
        subset[12] = 0;
        CollectionAssert.AreEqual(plain, subset, "The flag is the only difference.");
        Assert.IsTrue(EotCodec.Decode(EotCodec.Encode(font, new EotEncodeOptions { IsSubset = true })).IsSubset);
    }

    [TestMethod]
    [Requirement("FR-LYT-356")]
    public void Encode_IsDeterministic()
    {
        byte[] font = TestFontFiles.Get(Thai).ReadAllBytes();

        CollectionAssert.AreEqual(EotCodec.Encode(font), EotCodec.Encode(font));
    }

    [TestMethod]
    [Requirement("FR-LYT-356")]
    [Requirement("FR-LYT-354")]
    [Requirement("TR-LYT-010")]
    [DataRow(NotoSans)]
    [DataRow(Hebrew)]
    [DataRow("Noto Sans Arabic")]
    [DataRow("Noto Sans Devanagari")]
    [DataRow("Noto Sans CJK SC")]
    public void EncodeThenDecode_ReturnsTheInputFont(string family)
    {
        byte[] font = TestFontFiles.Get(family).ReadAllBytes();

        EotFont decoded = EotCodec.Decode(EotCodec.Encode(font));

        CollectionAssert.AreEqual(font, decoded.FontData.ToArray());
        Assert.AreEqual(0x00020001u, decoded.Version);
        Assert.AreEqual(EotAttributes.None, decoded.Flags);
        Assert.IsFalse(decoded.IsSubset);
        Assert.IsFalse(decoded.IsCompressed);
        Assert.IsFalse(decoded.IsObfuscated);
        Assert.AreEqual(WindowsName(Table(ReadTables(font), "name"), 1), decoded.FamilyName);
        Assert.AreEqual(string.Empty, decoded.RootString);
        Assert.IsNull(decoded.RootStringCheckSum);
        Assert.AreEqual((byte)1, decoded.Charset);
        Assert.AreEqual(BinaryPrimitives.ReadUInt32BigEndian(Table(ReadTables(font), "head").AsSpan(8)), decoded.CheckSumAdjustment);
    }

    [TestMethod]
    [Requirement("FR-LYT-356")]
    public void Encode_CollectionHoldsTheStandaloneFirstFace()
    {
        List<(string Tag, byte[] Data)> thai = ReadTables(TestFontFiles.Get(Thai).ReadAllBytes());
        List<(string Tag, byte[] Data)> hebrew = ReadTables(TestFontFiles.Get(Hebrew).ReadAllBytes());
        byte[] collection = SfntTestFonts.Collection(1, [thai, hebrew]);

        EotFont decoded = EotCodec.Decode(EotCodec.Encode(collection));

        byte[] data = decoded.FontData.ToArray();
        Assert.AreEqual(Thai, decoded.FamilyName);
        Assert.AreEqual(0x00010000u, BinaryPrimitives.ReadUInt32BigEndian(data));
        foreach ((string tag, byte[] table) in thai.Where(static t => t.Tag != "DSIG"))
        {
            byte[] actual = Table(ReadTables(data), tag);
            if (tag == "head")
            {
                // The standalone font has a fresh checkSumAdjustment (bytes 8 to 11 of head).
                table[8..12].CopyTo(actual, 8);
            }

            CollectionAssert.AreEqual(table, actual, tag);
        }

        Assert.AreEqual(Thai, FontFace.Load(data)[0].FamilyName);
    }

    [TestMethod]
    [Requirement("SR-LYT-014")]
    public void Encode_NameLongerThanTheSizeFieldTakes_IsCutToWhatFits()
    {
        // A Macintosh Roman name has one byte per character, so a 40,000 character name is 80,000 bytes of UTF-16, more than 0xFFFE.
        List<(string Tag, byte[] Data)> tables = ReadTables(TestFontFiles.Get(Hebrew).ReadAllBytes());
        byte[] name = new byte[6 + 12 + 40000];
        BinaryPrimitives.WriteUInt16BigEndian(name.AsSpan(2), 1);
        BinaryPrimitives.WriteUInt16BigEndian(name.AsSpan(4), 18);
        BinaryPrimitives.WriteUInt16BigEndian(name.AsSpan(6), 1);
        BinaryPrimitives.WriteUInt16BigEndian(name.AsSpan(12), 1);
        BinaryPrimitives.WriteUInt16BigEndian(name.AsSpan(14), 40000);
        name.AsSpan(18).Fill((byte)'a');
        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, [.. tables.Select(t => t.Tag == "name" ? (t.Tag, name) : t)]);

        byte[] eot = EotCodec.Encode(font);
        EotFont decoded = EotCodec.Decode(eot);

        Assert.AreEqual(32767, decoded.FamilyName.Length, "A name is cut to 0xFFFE bytes.");
        Assert.IsTrue(decoded.FamilyName.All(static c => c == 'a'));
        Assert.AreEqual(string.Empty, decoded.StyleName);
        Assert.AreEqual(font.Length + 82 + 2 + 0xFFFE + 4 + 4 + 4 + 4, eot.Length);
    }
    [TestMethod]
    [Requirement("SR-LYT-014")]
    public void Encode_FontWithoutOs2OrNames_UsesTheDefaults()
    {
        List<(string Tag, byte[] Data)> tables = ReadTables(TestFontFiles.Get(Hebrew).ReadAllBytes());
        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, [.. tables.Where(static t => t.Tag is "head" or "hhea" or "maxp")]);

        EotFont decoded = EotCodec.Decode(EotCodec.Encode(font));

        Assert.AreEqual(400u, decoded.Weight, "A font without OS/2 is regular unless head.macStyle says otherwise.");
        CollectionAssert.AreEqual(new byte[10], decoded.Panose.ToArray());
        Assert.AreEqual(string.Empty, decoded.FamilyName);
        Assert.AreEqual(string.Empty, decoded.FullName);
        Assert.AreEqual((ushort)0, decoded.FsType);
        CollectionAssert.AreEqual(font, decoded.FontData.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-356")]
    public void Encode_DataThatIsNotAnSfnt_ReportsPs1201AndThrows()
    {
        var sink = new CollectingDiagnosticsSink();
        byte[] woff = new byte[64];
        "wOFF"u8.CopyTo(woff);

        Assert.ThrowsExactly<UnsupportedFormatException>(() => EotCodec.Encode(woff, new EotEncodeOptions { Diagnostics = sink }));
        Assert.ThrowsExactly<CorruptDocumentException>(() => EotCodec.Encode([1, 2, 3], new EotEncodeOptions { Diagnostics = sink }));
        Assert.ThrowsExactly<CorruptDocumentException>(() => EotCodec.Encode([], new EotEncodeOptions { Diagnostics = sink }));
        Assert.HasCount(3, SfntTestFonts.Of(sink, "PS1201"), string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value)));

        byte[] noHead = SfntTestFonts.Font(SfntTestFonts.TrueType, [("name", new byte[6])]);
        Assert.ThrowsExactly<CorruptDocumentException>(() => EotCodec.Encode(noHead));
    }

    // ------------------------------------------------------------------ decoding every version (FR-LYT-354)

    [TestMethod]
    [Requirement("FR-LYT-354")]
    public void Decode_Version10000_ReadsEveryHeaderField()
    {
        byte[] font = TestFontFiles.Get(Hebrew).ReadAllBytes();
        EotSample sample = EotSample.Default with { Version = 0x00010000 };

        EotFont decoded = EotCodec.Decode(sample.Build(font));

        AssertCommonFields(sample, decoded);
        Assert.AreEqual(0x00010000u, decoded.Version);
        Assert.AreEqual(string.Empty, decoded.RootString, "Version 0x00010000 has no root string.");
        Assert.IsNull(decoded.RootStringCheckSum);
        Assert.AreEqual(0u, decoded.EudcCodePage);
        Assert.IsTrue(decoded.EudcFontData.IsEmpty);
        CollectionAssert.AreEqual(font, decoded.FontData.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-354")]
    public void Decode_Version20001_ReadsTheRootString()
    {
        byte[] font = TestFontFiles.Get(Hebrew).ReadAllBytes();
        EotSample sample = EotSample.Default with { Version = 0x00020001, RootString = "https://a.example/\0https://b.example/\0" };

        EotFont decoded = EotCodec.Decode(sample.Build(font));

        AssertCommonFields(sample, decoded);
        Assert.AreEqual("https://a.example/\0https://b.example/", decoded.RootString, "Trailing NUL characters are dropped.");
        Assert.IsNull(decoded.RootStringCheckSum);
        Assert.IsTrue(decoded.EudcFontData.IsEmpty);
        CollectionAssert.AreEqual(font, decoded.FontData.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-354")]
    public void Decode_Version20002_ReadsEudcAndRootStringFields()
    {
        byte[] font = TestFontFiles.Get(Hebrew).ReadAllBytes();
        byte[] eudc = [9, 8, 7, 6, 5, 4, 3, 2, 1];
        EotSample sample = EotSample.Default with { Version = 0x00020002, RootString = "https://a.example/", Eudc = eudc, EudcCodePage = 936, EudcFlags = 0x22 };

        var sink = new CollectingDiagnosticsSink();
        EotFont decoded = EotCodec.Decode(sample.Build(font), sink);

        AssertCommonFields(sample, decoded);
        Assert.AreEqual("https://a.example/", decoded.RootString);
        Assert.AreEqual(RootChecksum("https://a.example/"), decoded.RootStringCheckSum);
        Assert.AreEqual(936u, decoded.EudcCodePage);
        Assert.AreEqual(0x22u, decoded.EudcFlags);
        CollectionAssert.AreEqual(eudc, decoded.EudcFontData.ToArray());
        CollectionAssert.AreEqual(font, decoded.FontData.ToArray());
        Assert.AreEqual(0, sink.Diagnostics.Count, "A matching root string checksum is silent.");
    }

    [TestMethod]
    [Requirement("FR-LYT-354")]
    public void Decode_Version20002_WithoutRootString_AcceptsAnyChecksum()
    {
        byte[] font = TestFontFiles.Get(Thai).ReadAllBytes();
        EotSample sample = EotSample.Default with { Version = 0x00020002, RootString = string.Empty, RootChecksumOverride = 0 };
        var sink = new CollectingDiagnosticsSink();

        EotFont decoded = EotCodec.Decode(sample.Build(font), sink);

        Assert.AreEqual(0u, decoded.RootStringCheckSum);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-354")]
    public void Decode_RootStringChecksumMismatch_ReportsPs1202AndKeepsTheString()
    {
        byte[] font = TestFontFiles.Get(Thai).ReadAllBytes();
        EotSample sample = EotSample.Default with { Version = 0x00020002, RootString = "https://a.example/", RootChecksumOverride = 12345 };
        var sink = new CollectingDiagnosticsSink();

        EotFont decoded = EotCodec.Decode(sample.Build(font), sink);

        Assert.AreEqual("https://a.example/", decoded.RootString);
        Assert.AreEqual(12345u, decoded.RootStringCheckSum);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"));
    }

    [TestMethod]
    [Requirement("FR-LYT-354")]
    public void Decode_SubsetFlag_IsRecordedAndOtherFlagsAreKept()
    {
        byte[] font = TestFontFiles.Get(Thai).ReadAllBytes();
        EotSample sample = EotSample.Default with { Flags = FlagSubset | 0x80 | 0x10 };

        EotFont decoded = EotCodec.Decode(sample.Build(font));

        Assert.IsTrue(decoded.IsSubset);
        Assert.IsFalse(decoded.IsCompressed);
        Assert.AreEqual(EotAttributes.Subset | EotAttributes.WebObject | EotAttributes.FailIfVariationSimulated, decoded.Flags);
    }

    [TestMethod]
    [Requirement("FR-LYT-354")]
    [DataRow(0x00010000u)]
    [DataRow(0x00020001u)]
    [DataRow(0x00020002u)]
    public void Decode_XorObfuscation_IsUndoneWithKey0x50(uint version)
    {
        byte[] font = TestFontFiles.Get(Hebrew).ReadAllBytes();
        byte[] eudc = [1, 2, 3, 0x50, 0xFF];
        EotSample sample = EotSample.Default with { Version = version, Flags = FlagXor | FlagSubset, Eudc = version == 0x00020002 ? eudc : [] };

        byte[] file = sample.Build(font);
        EotFont decoded = EotCodec.Decode(file);

        Assert.IsTrue(decoded.IsObfuscated);
        Assert.IsTrue(decoded.IsSubset);
        CollectionAssert.AreEqual(font, decoded.FontData.ToArray());
        CollectionAssert.AreEqual(sample.Eudc, decoded.EudcFontData.ToArray(), "The EUDC font data is obfuscated too.");
        int fontStart = file.Length - font.Length;
        Assert.AreEqual((byte)(font[0] ^ 0x50), file[fontStart], "The test file really is obfuscated.");
    }

    // ------------------------------------------------------------------ MicroType Express hand-off

    [TestMethod]
    [Requirement("FR-LYT-354")]
    [Requirement("FR-LYT-355")]
    [DataRow(FlagCompressed, DisplayName = "compressed")]
    [DataRow(FlagCompressed | FlagXor, DisplayName = "compressed and obfuscated")]
    public void Decode_CompressedDataOfAnUnknownMtxVersion_IsRejectedAsUnsupported(uint flags)
    {
        // The first byte, 0, is not an MTX version (1 to 3).
        byte[] data = new byte[200];
        for (int i = 0; i < data.Length; i++)
        {
            data[i] = (byte)(i * 31);
        }

        var sink = new CollectingDiagnosticsSink();
        byte[] file = (EotSample.Default with { Flags = flags }).Build(data);

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => EotCodec.Decode(file, sink));

        Assert.Contains("MicroType Express", exception.Message);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"));
    }

    [TestMethod]
    [Requirement("FR-LYT-354")]
    [Requirement("FR-LYT-355")]
    [DataRow(FlagCompressed, DisplayName = "compressed")]
    [DataRow(FlagCompressed | FlagXor, DisplayName = "compressed and obfuscated")]
    public void Decode_CompressedFontData_IsExpandedByTheMtxDecoder(uint flags)
    {
        byte[] font = TestFontFiles.Get(Hebrew).ReadAllBytes();
        byte[] mtx = MtxTestEncoder.Encode(font, new MtxTestOptions { RunLength = true });
        var sink = new CollectingDiagnosticsSink();

        EotFont decoded = EotCodec.Decode((EotSample.Default with { Flags = flags }).Build(mtx), sink);
        IReadOnlyList<FontFace> faces = FontFace.Load((EotSample.Default with { Flags = flags }).Build(mtx), new FontLoadOptions { Diagnostics = sink });

        Assert.IsTrue(decoded.IsCompressed);
        CollectionAssert.AreEqual(MtxDecoder.Decode(mtx), decoded.FontData.ToArray());
        Assert.HasCount(1, faces);
        FontFace expected = FontFace.Load(font)[0];
        Assert.AreEqual(expected.GlyphCount, faces[0].GlyphCount);
        for (int g = 0; g < expected.GlyphCount; g++)
        {
            Assert.AreEqual(expected.GetOutline((ushort)g).Path, faces[0].GetOutline((ushort)g).Path, "glyph " + g);
        }

        Assert.AreEqual(0, sink.Diagnostics.Count, string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value)));
    }

    // ------------------------------------------------------------------ damaged data (FR-LYT-430, TR-LYT-002)

    [TestMethod]
    [Requirement("FR-LYT-354")]
    [Requirement("FR-LYT-430")]
    public void Decode_DamagedHeaderFields_ThrowAfterReportingPs1201()
    {
        byte[] font = TestFontFiles.Get(Thai).ReadAllBytes();
        byte[] valid = (EotSample.Default with { Version = 0x00020002 }).Build(font);

        (string Name, byte[] Data, Type Expected)[] cases =
        [
            ("empty", [], typeof(CorruptDocumentException)),
            ("shorter than the fixed header", valid[..81], typeof(CorruptDocumentException)),
            ("no magic number", With(valid, v => v[34] = 0), typeof(CorruptDocumentException)),
            ("unknown version", With(valid, v => v[8] = 3), typeof(UnsupportedFormatException)),
            ("version 0", With(valid, v => BinaryPrimitives.WriteUInt32LittleEndian(v.AsSpan(8), 0)), typeof(UnsupportedFormatException)),
            ("EOTSize beyond the data", With(valid, v => BinaryPrimitives.WriteUInt32LittleEndian(v, (uint)v.Length + 1)), typeof(CorruptDocumentException)),
            ("truncated file", valid[..^1], typeof(CorruptDocumentException)),
            ("FontDataSize beyond EOTSize", With(valid, v => BinaryPrimitives.WriteUInt32LittleEndian(v.AsSpan(4), (uint)v.Length + 1)), typeof(CorruptDocumentException)),
            ("FontDataSize of 4 GiB", With(valid, v => BinaryPrimitives.WriteUInt32LittleEndian(v.AsSpan(4), 0xFFFFFFFF)), typeof(CorruptDocumentException)),
            ("FontDataSize that leaves no header", With(valid, v => BinaryPrimitives.WriteUInt32LittleEndian(v.AsSpan(4), (uint)v.Length - 40)), typeof(CorruptDocumentException)),
            ("family name size past the header", With(valid, v => BinaryPrimitives.WriteUInt16LittleEndian(v.AsSpan(82), 0xFFFF)), typeof(CorruptDocumentException)),
            ("font data of zero bytes", Sized(With(valid[..^font.Length], v => BinaryPrimitives.WriteUInt32LittleEndian(v.AsSpan(4), 0))), typeof(CorruptDocumentException)),
            ("font data that is not an sfnt", With(valid, v => v[^font.Length] = 0x42), typeof(CorruptDocumentException)),
        ];

        foreach ((string name, byte[] data, Type expected) in cases)
        {
            var sink = new CollectingDiagnosticsSink();
            PowerSharpException thrown = Assert.Throws<PowerSharpException>(() => EotCodec.Decode(data, sink), name);
            Assert.AreEqual(expected, thrown.GetType(), name);
            Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"), name);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-354")]
    [Requirement("FR-LYT-430")]
    public void Decode_CutHeader_FailsAtEveryLength()
    {
        byte[] font = TestFontFiles.Get(Thai).ReadAllBytes();
        byte[] valid = (EotSample.Default with { Version = 0x00020002, RootString = "https://a.example/", Eudc = [1, 2, 3] }).Build(font);
        int headerLength = valid.Length - font.Length;

        for (int cut = 0; cut <= headerLength; cut++)
        {
            // The header is cut to 'cut' bytes and the font data follows, with the size fields saying so.
            byte[] data = [.. valid[..cut], .. font];
            if (cut >= 8)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(data, (uint)data.Length);
                BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), (uint)font.Length);
            }

            if (cut == headerLength)
            {
                CollectionAssert.AreEqual(font, EotCodec.Decode(data).FontData.ToArray());
                continue;
            }

            var sink = new CollectingDiagnosticsSink();
            Assert.Throws<PowerSharpException>(() => EotCodec.Decode(data, sink), "cut at " + cut);
            Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"), "cut at " + cut);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-354")]
    [Requirement("TR-LYT-002")]
    public void Decode_RandomlyDamagedHeaders_NeverFailOtherwiseThanWithAPowerSharpException()
    {
        byte[] font = TestFontFiles.Get(Thai).ReadAllBytes();
        byte[] valid = (EotSample.Default with { Version = 0x00020002, RootString = "https://a.example/", Eudc = [1, 2, 3, 4] }).Build(font);
        int headerLength = valid.Length - font.Length;
        var random = new Random(0x0E07);
        int succeeded = 0;
        int failed = 0;

        for (int round = 0; round < 3000; round++)
        {
            byte[] data = (byte[])valid.Clone();
            int flips = 1 + random.Next(4);
            for (int i = 0; i < flips; i++)
            {
                data[random.Next(headerLength)] = (byte)random.Next(256);
            }

            try
            {
                EotFont decoded = EotCodec.Decode(data);
                Assert.IsLessThanOrEqualTo(data.Length, decoded.FontData.Length);
                succeeded++;
            }
            catch (PowerSharpException)
            {
                failed++;
            }
        }

        Assert.IsGreaterThan(0, succeeded, "Some damage hits only text or reserved fields.");
        Assert.IsGreaterThan(0, failed);
    }

    [TestMethod]
    [Requirement("FR-LYT-354")]
    public void Decode_DataAfterEotSize_IsIgnoredWithPs1202()
    {
        byte[] font = TestFontFiles.Get(Thai).ReadAllBytes();
        byte[] valid = (EotSample.Default with { Version = 0x00020001 }).Build(font);
        var sink = new CollectingDiagnosticsSink();

        EotFont decoded = EotCodec.Decode([.. valid, 1, 2, 3, 4], sink);

        CollectionAssert.AreEqual(font, decoded.FontData.ToArray());
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"));
    }

    [TestMethod]
    [Requirement("FR-LYT-354")]
    public void Decode_BytesBetweenTheHeaderAndTheFontData_AreIgnoredWithPs1202()
    {
        byte[] font = TestFontFiles.Get(Thai).ReadAllBytes();
        byte[] valid = (EotSample.Default with { Version = 0x00020001 }).Build(font);
        int headerLength = valid.Length - font.Length;
        byte[] data = [.. valid[..headerLength], 0xAA, 0xBB, 0xCC, .. font];
        BinaryPrimitives.WriteUInt32LittleEndian(data, (uint)data.Length);
        var sink = new CollectingDiagnosticsSink();

        EotFont decoded = EotCodec.Decode(data, sink);

        CollectionAssert.AreEqual(font, decoded.FontData.ToArray(), "The font data is the last FontDataSize bytes of the file.");
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"));
    }

    // ------------------------------------------------------------------ FontFace.Load (FR-LYT-029)

    [TestMethod]
    [Requirement("FR-LYT-029")]
    [Requirement("FR-LYT-354")]
    [DataRow(0x00010000u, 0u)]
    [DataRow(0x00020001u, 0u)]
    [DataRow(0x00020002u, FlagXor | FlagSubset)]
    public void FontFaceLoad_DecodesEot(uint version, uint flags)
    {
        byte[] font = TestFontFiles.Get(NotoSans).ReadAllBytes();
        byte[] eot = (EotSample.Default with { Version = version, Flags = flags }).Build(font);
        var sink = new CollectingDiagnosticsSink();

        IReadOnlyList<FontFace> faces = FontFace.Load(eot, new FontLoadOptions { Diagnostics = sink, SourceName = "font1.fntdata" });
        FontFace expected = FontFace.Load(font)[0];

        Assert.HasCount(1, faces);
        FontFace face = faces[0];
        Assert.AreEqual(expected.FamilyName, face.FamilyName);
        Assert.AreEqual(expected.GlyphCount, face.GlyphCount);
        Assert.AreEqual(expected.UnitsPerEm, face.UnitsPerEm);
        Assert.AreEqual("font1.fntdata", face.Id.Source);
        Assert.IsTrue(face.TryGetGlyph('A', out ushort glyph));
        Assert.AreEqual(expected.GetGlyphMetrics(glyph), face.GetGlyphMetrics(glyph));
        Assert.AreEqual(expected.GetOutline(glyph).Path, face.GetOutline(glyph).Path);
        CollectionAssert.AreEqual(font, face.GetFontProgram().ToArray());
        Assert.AreEqual(0, sink.Diagnostics.Count, string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value)));
    }

    [TestMethod]
    [Requirement("FR-LYT-029")]
    public void FontFaceLoad_EotMadeByTheEncoder_LoadsTheSameFace()
    {
        byte[] font = TestFontFiles.Get(Hebrew).ReadAllBytes();

        IReadOnlyList<FontFace> faces = FontFace.Load(EotCodec.Encode(font));

        Assert.HasCount(1, faces);
        Assert.AreEqual(Hebrew, faces[0].FamilyName);
        Assert.AreEqual(FontFace.Load(font)[0].GlyphCount, faces[0].GlyphCount);
    }

    [TestMethod]
    [Requirement("FR-LYT-029")]
    [Requirement("FR-LYT-430")]
    public void FontFaceLoad_EotThatCannotBeDecoded_IsSkippedWithOnePs1201()
    {
        byte[] font = TestFontFiles.Get(Thai).ReadAllBytes();
        byte[] compressed = (EotSample.Default with { Flags = FlagCompressed }).Build(font);
        byte[] cut = EotCodec.Encode(font)[..100];

        foreach (byte[] data in new[] { compressed, cut })
        {
            var sink = new CollectingDiagnosticsSink();
            Assert.IsEmpty(FontFace.Load(data, new FontLoadOptions { Diagnostics = sink }));
            Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"));
        }
    }

    // ------------------------------------------------------------------ helpers

    private static void AssertCommonFields(EotSample sample, EotFont decoded)
    {
        Assert.AreEqual((EotAttributes)sample.Flags, decoded.Flags);
        CollectionAssert.AreEqual(sample.Panose, decoded.Panose.ToArray());
        Assert.AreEqual(sample.Charset, decoded.Charset);
        Assert.AreEqual(sample.Italic != 0, decoded.IsItalic);
        Assert.AreEqual(sample.Weight, decoded.Weight);
        Assert.AreEqual(sample.FsType, decoded.FsType);
        Assert.AreEqual(sample.UnicodeRanges[0], decoded.UnicodeRange1);
        Assert.AreEqual(sample.UnicodeRanges[1], decoded.UnicodeRange2);
        Assert.AreEqual(sample.UnicodeRanges[2], decoded.UnicodeRange3);
        Assert.AreEqual(sample.UnicodeRanges[3], decoded.UnicodeRange4);
        Assert.AreEqual(sample.CodePageRanges[0], decoded.CodePageRange1);
        Assert.AreEqual(sample.CodePageRanges[1], decoded.CodePageRange2);
        Assert.AreEqual(sample.CheckSumAdjustment, decoded.CheckSumAdjustment);
        Assert.AreEqual(sample.Family, decoded.FamilyName);
        Assert.AreEqual(sample.Style, decoded.StyleName);
        Assert.AreEqual(sample.VersionName, decoded.VersionName);
        Assert.AreEqual(sample.Full, decoded.FullName);
    }

    private static byte[] With(byte[] data, Action<byte[]> change)
    {
        byte[] copy = (byte[])data.Clone();
        change(copy);
        return copy;
    }

    private static byte[] Sized(byte[] data)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(data, (uint)data.Length);
        return data;
    }

    private static uint RootChecksum(string root)
    {
        uint sum = 0;
        foreach (byte value in Encoding.Unicode.GetBytes(root))
        {
            sum += value;
        }

        return sum ^ 0x50475342;
    }

    private static string WindowsName(byte[] name, int nameId)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(name.AsSpan(2));
        int storage = BinaryPrimitives.ReadUInt16BigEndian(name.AsSpan(4));
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> record = name.AsSpan(6 + (12 * i), 12);
            if (BinaryPrimitives.ReadUInt16BigEndian(record) == 3 && BinaryPrimitives.ReadUInt16BigEndian(record[4..]) == 0x409 && BinaryPrimitives.ReadUInt16BigEndian(record[6..]) == nameId)
            {
                int length = BinaryPrimitives.ReadUInt16BigEndian(record[8..]);
                int offset = BinaryPrimitives.ReadUInt16BigEndian(record[10..]);
                return Encoding.BigEndianUnicode.GetString(name, storage + offset, length);
            }
        }

        Assert.Fail("The test font has no Windows English name " + nameId + ".");
        return string.Empty;
    }

    private static List<(string Tag, byte[] Data)> ReadTables(byte[] font)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        var tables = new List<(string Tag, byte[] Data)>(count);
        for (int i = 0; i < count; i++)
        {
            int record = 12 + (16 * i);
            string tag = Encoding.ASCII.GetString(font, record, 4);
            int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
            int length = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 12));
            tables.Add((tag, font.AsSpan(offset, length).ToArray()));
        }

        return tables;
    }

    private static byte[] Table(List<(string Tag, byte[] Data)> tables, string tag)
    {
        return tables.Single(t => t.Tag == tag).Data;
    }

    /// <summary>The fields of an EOT file built straight from the layout of the W3C submission, independently of the codec.</summary>
    private sealed record EotSample
    {
        public static EotSample Default { get; } = new();

        public uint Version { get; init; } = 0x00020001;

        public uint Flags { get; init; }

        public byte[] Panose { get; init; } = [2, 11, 5, 2, 4, 5, 4, 2, 2, 4];

        public byte Charset { get; init; } = 1;

        public byte Italic { get; init; } = 1;

        public uint Weight { get; init; } = 700;

        public ushort FsType { get; init; } = 0x0108;

        public uint[] UnicodeRanges { get; init; } = [0x80000001, 0x00000002, 0x00000003, 0xF0000004];

        public uint[] CodePageRanges { get; init; } = [0x20000001, 0x00010002];

        public uint CheckSumAdjustment { get; init; } = 0xCAFEBABE;

        public string Family { get; init; } = "Test Family";

        public string Style { get; init; } = "Bold Italic";

        public string VersionName { get; init; } = "Version 1.000";

        public string Full { get; init; } = "Test Family Bold Italic";

        public string RootString { get; init; } = string.Empty;

        public uint? RootChecksumOverride { get; init; }

        public uint EudcCodePage { get; init; }

        public uint EudcFlags { get; init; }

        public byte[] Eudc { get; init; } = [];

        /// <summary>Builds the file around font data: when <c>TTEMBED_XORENCRYPTDATA</c> is set the font data and the EUDC data are obfuscated here.</summary>
        public byte[] Build(byte[] fontData)
        {
            bool xor = (Flags & FlagXor) != 0;
            var file = new List<byte>();
            AddU32(file, 0);
            AddU32(file, (uint)fontData.Length);
            AddU32(file, Version);
            AddU32(file, Flags);
            file.AddRange(Panose);
            file.Add(Charset);
            file.Add(Italic);
            AddU32(file, Weight);
            AddU16(file, FsType);
            AddU16(file, 0x504C);
            foreach (uint range in UnicodeRanges)
            {
                AddU32(file, range);
            }

            foreach (uint range in CodePageRanges)
            {
                AddU32(file, range);
            }

            AddU32(file, CheckSumAdjustment);
            for (int i = 0; i < 4; i++)
            {
                AddU32(file, 0);
            }

            AddU16(file, 0);
            AddString(file, Family);
            AddU16(file, 0);
            AddString(file, Style);
            AddU16(file, 0);
            AddString(file, VersionName);
            AddU16(file, 0);
            AddString(file, Full);
            if (Version >= 0x00020001)
            {
                AddU16(file, 0);
                byte[] root = Encoding.Unicode.GetBytes(RootString);
                AddU16(file, root.Length);
                file.AddRange(root);
                if (Version == 0x00020002)
                {
                    AddU32(file, RootChecksumOverride ?? RootChecksum(RootString));
                    AddU32(file, EudcCodePage);
                    AddU16(file, 0);
                    AddU16(file, 0);
                    AddU32(file, EudcFlags);
                    AddU32(file, (uint)Eudc.Length);
                    file.AddRange(Eudc.Select(b => xor ? (byte)(b ^ 0x50) : b));
                }
            }

            file.AddRange(fontData.Select(b => xor ? (byte)(b ^ 0x50) : b));
            byte[] bytes = [.. file];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)bytes.Length);
            return bytes;
        }

        private static void AddString(List<byte> file, string value)
        {
            byte[] bytes = Encoding.Unicode.GetBytes(value);
            AddU16(file, bytes.Length);
            file.AddRange(bytes);
        }

        private static void AddU16(List<byte> file, int value)
        {
            file.Add((byte)value);
            file.Add((byte)(value >> 8));
        }

        private static void AddU32(List<byte> file, uint value)
        {
            for (int shift = 0; shift < 32; shift += 8)
            {
                file.Add((byte)(value >> shift));
            }
        }
    }
}

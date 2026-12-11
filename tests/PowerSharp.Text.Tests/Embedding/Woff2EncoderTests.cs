// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Embedding;

/// <summary>
/// The WOFF 2.0 encoder (T12.06.03, FR-LYT-353): the bytes it writes are read back by the test with a parser written from the W3C WOFF
/// 2.0 specification (header, directory flags, <c>UIntBase128</c>, Brotli stream decoded with <see cref="BrotliDecoder"/>), and the
/// library decoder returns the input fonts of the bundled test font set (spec 36 FR-TST-023, never system fonts).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class Woff2EncoderTests
{
    private const string NotoSans = "Noto Sans";
    private const string Hebrew = "Noto Sans Hebrew";
    private const string Thai = "Noto Sans Thai";
    private const string Cjk = "Noto Sans CJK SC";

    private static readonly string[] s_directoryOrder = ["OS/2", "TEST", "cmap", "zzzz"];
    private static readonly string[] s_locaOrder = ["glyf", "loca", "head", "hmtx"];

    // ------------------------------------------------------------------ round trips of the bundled fonts

    [TestMethod]
    [Requirement("FR-LYT-353")]
    [Requirement("TR-LYT-010")]
    [DataRow(Hebrew, 0x05D0)]
    [DataRow(Thai, 0x0E01)]
    [DataRow(NotoSans, 0x41)]
    [DataRow("Noto Sans Arabic", 0x0627)]
    [DataRow("Noto Sans Devanagari", 0x0905)]
    [DataRow(Cjk, 0x4E00)]
    public void Encode_BundledFont_DecodeReturnsTheInputTables(string family, int codePoint)
    {
        byte[] original = TestFontFiles.Get(family).ReadAllBytes();

        byte[] woff2 = Woff2Codec.Encode(original, new Woff2EncodeOptions { Quality = family == Cjk ? 5 : Woff2EncodeOptions.DefaultQuality });
        byte[] decoded = Woff2Codec.Decode(woff2);

        Assert.AreEqual(BinaryPrimitives.ReadUInt32BigEndian(original), BinaryPrimitives.ReadUInt32BigEndian(decoded));
        List<(string Tag, byte[] Data)> before = Woff2TestEncoder.ReadTables(original);
        List<(string Tag, byte[] Data)> after = Woff2TestEncoder.ReadTables(decoded);
        CollectionAssert.AreEquivalent(before.Select(static t => t.Tag).Where(static t => t != "DSIG").ToArray(), after.Select(static t => t.Tag).ToArray());
        foreach ((string tag, byte[] data) in before.Where(static t => t.Tag != "DSIG"))
        {
            byte[] other = after.Single(t => t.Tag == tag).Data;
            if (tag == "head")
            {
                // checkSumAdjustment (bytes 8 to 11) is computed anew for the rebuilt font.
                CollectionAssert.AreEqual(data[..8], other[..8], tag);
                CollectionAssert.AreEqual(data[12..], other[12..], tag);
            }
            else
            {
                CollectionAssert.AreEqual(data, other, tag);
            }
        }

        Assert.IsLessThan(original.Length, woff2.Length, "The Brotli stream makes the font smaller.");
        FontFace face = FontFace.Load(woff2)[0];
        Assert.IsTrue(face.TryGetGlyph(codePoint, out _), "The font that was encoded and decoded still maps the code point.");
    }

    // ------------------------------------------------------------------ the bytes that are written

    [TestMethod]
    [Requirement("FR-LYT-353")]
    [DataRow(Hebrew)]
    [DataRow(Cjk)]
    public void Encode_BundledFont_WritesNullTransformedTablesInOneBrotliStream(string family)
    {
        byte[] original = TestFontFiles.Get(family).ReadAllBytes();
        List<(string Tag, byte[] Data)> tables = Woff2TestEncoder.ReadTables(original);

        byte[] woff2 = Woff2Codec.Encode(original, new Woff2EncodeOptions { Quality = 3 });
        var parsed = ParsedWoff2.Read(woff2);

        Assert.AreEqual(0x774F4632u, parsed.Signature);
        Assert.AreEqual(BinaryPrimitives.ReadUInt32BigEndian(original), parsed.Flavor);
        Assert.AreEqual((uint)woff2.Length, parsed.Length);
        Assert.AreEqual(0, woff2.Length % 4, "The file is padded to four bytes.");
        Assert.AreEqual(0, parsed.Reserved);
        tables.RemoveAll(static t => t.Tag == "DSIG");
        Assert.AreEqual(tables.Count, parsed.Entries.Count);
        Assert.AreEqual(0u, parsed.MetaOffset | parsed.MetaLength | parsed.MetaOriginalLength | parsed.PrivateOffset | parsed.PrivateLength);
        Assert.IsTrue(parsed.CompressedOffset + parsed.CompressedLength <= woff2.Length);
        Assert.IsLessThan(parsed.CompressedOffset + parsed.CompressedLength + 4, (long)woff2.Length);
        Assert.IsTrue(woff2.AsSpan((int)(parsed.CompressedOffset + parsed.CompressedLength)).ToArray().All(static b => b == 0), "The padding is zero.");

        // Tags ascend, except that loca directly follows glyf (which sorts before head).
        string[] expectedOrder = [.. tables.Select(static t => t.Tag).Where(static t => t != "loca").Order(StringComparer.Ordinal)];
        int glyf = Array.IndexOf(expectedOrder, "glyf");
        string[] withLoca = glyf < 0 ? expectedOrder : [.. expectedOrder.Take(glyf + 1), "loca", .. expectedOrder.Skip(glyf + 1)];
        CollectionAssert.AreEqual(withLoca, parsed.Entries.Select(static e => e.Tag).ToArray());

        var expectedStream = new List<byte>();
        foreach (Woff2DirectoryEntry entry in parsed.Entries)
        {
            byte[] table = tables.Single(t => t.Tag == entry.Tag).Data;
            int knownIndex = Array.IndexOf(Woff2TestEncoder.KnownTags, entry.Tag);
            bool glyfOrLoca = entry.Tag is "glyf" or "loca";
            Assert.AreEqual((glyfOrLoca ? 0xC0 : 0) | (knownIndex < 0 ? 63 : knownIndex), entry.Flags, entry.Tag);
            Assert.AreEqual((uint)table.Length, entry.OriginalLength, entry.Tag);
            Assert.IsNull(entry.TransformLength, entry.Tag + " has no transformLength: the null transform.");
            expectedStream.AddRange(table);
        }

        Assert.AreEqual(expectedStream.Count, parsed.Stream.Length);
        CollectionAssert.AreEqual(expectedStream, parsed.Stream);
        long sfntSize = 12 + (16L * tables.Count) + tables.Sum(static t => (t.Data.Length + 3L) & ~3L);
        Assert.AreEqual((uint)sfntSize, parsed.TotalSfntSize);
        Assert.AreEqual(BinaryPrimitives.ReadUInt32BigEndian(tables.Single(static t => t.Tag == "head").Data.AsSpan(4)), parsed.Version);
    }

    [TestMethod]
    [Requirement("FR-LYT-353")]
    public void Encode_UnknownTagLongLengthAndEmptyTable_UsesTheDirectoryEncodingsOfTheSpecification()
    {
        byte[] big = SfntTestFonts.Pattern(20000, 5);
        byte[] odd = SfntTestFonts.Pattern(13, 9);
        byte[] original = SfntTestFonts.Font(SfntTestFonts.TrueType, [("cmap", odd), ("TEST", big), ("zzzz", []), ("OS/2", odd)]);

        byte[] woff2 = Woff2Codec.Encode(original);

        // The directory: OS/2 (index 6), TEST (arbitrary), cmap (index 0), zzzz (arbitrary), in tag order.
        byte[] expectedDirectory =
        [
            6, 13,
            63, (byte)'T', (byte)'E', (byte)'S', (byte)'T', 0x81, 0x9C, 0x20,
            0, 13,
            63, (byte)'z', (byte)'z', (byte)'z', (byte)'z', 0,
        ];
        Assert.AreEqual(0x00010000u, BinaryPrimitives.ReadUInt32BigEndian(woff2.AsSpan(4)));
        Assert.AreEqual(4, BinaryPrimitives.ReadUInt16BigEndian(woff2.AsSpan(12)));
        CollectionAssert.AreEqual(expectedDirectory, woff2.AsSpan(48, expectedDirectory.Length).ToArray());
        var parsed = ParsedWoff2.Read(woff2);
        CollectionAssert.AreEqual(s_directoryOrder, parsed.Entries.Select(static e => e.Tag).ToArray());
        CollectionAssert.AreEqual((byte[])[.. odd, .. big, .. odd], parsed.Stream);
        List<(string Tag, byte[] Data)> decodedTables = Woff2TestEncoder.ReadTables(Woff2Codec.Decode(woff2));
        CollectionAssert.AreEqual(Woff2TestEncoder.ReadTables(original).Select(static t => t.Tag).ToArray(), decodedTables.Select(static t => t.Tag).ToArray());
        foreach ((string tag, byte[] data) in Woff2TestEncoder.ReadTables(original))
        {
            CollectionAssert.AreEqual(data, decodedTables.Single(t => t.Tag == tag).Data, tag);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-353")]
    public void Encode_GlyfWithoutLocaFollowingIt_ListsLocaDirectlyAfterGlyf()
    {
        byte[] glyf = SfntTestFonts.Pattern(32, 1);
        byte[] loca = SfntTestFonts.Pattern(8, 2);
        byte[] head = SfntTestFonts.Pattern(54, 3);
        byte[] original = SfntTestFonts.Font(SfntTestFonts.TrueType, [("loca", loca), ("head", head), ("glyf", glyf), ("hmtx", SfntTestFonts.Pattern(12, 4))]);

        var parsed = ParsedWoff2.Read(Woff2Codec.Encode(original));

        CollectionAssert.AreEqual(s_locaOrder, parsed.Entries.Select(static e => e.Tag).ToArray());
        Assert.AreEqual(0xCA, parsed.Entries[0].Flags, "glyf is index 10 with transform version 3.");
        Assert.AreEqual(0xCB, parsed.Entries[1].Flags, "loca is index 11 with transform version 3.");
        Assert.AreEqual(0x01, parsed.Entries[2].Flags);
        Assert.AreEqual(0x03, parsed.Entries[3].Flags);
        CollectionAssert.AreEqual((byte[])[.. glyf, .. loca, .. head, .. SfntTestFonts.Pattern(12, 4)], parsed.Stream);
    }

    [TestMethod]
    [Requirement("FR-LYT-353")]
    public void Encode_FontWithDsig_LeavesTheSignatureOut()
    {
        List<(string Tag, byte[] Data)> hebrew = Woff2TestEncoder.ReadTables(TestFontFiles.Get(Hebrew).ReadAllBytes());
        byte[] signed = SfntTestFonts.Font(SfntTestFonts.TrueType, [.. hebrew, ("DSIG", SfntTestFonts.Pattern(24, 1))]);

        byte[] woff2 = Woff2Codec.Encode(signed);

        var parsed = ParsedWoff2.Read(woff2);
        Assert.IsFalse(parsed.Entries.Any(static e => e.Tag == "DSIG"));
        CollectionAssert.AreEqual(Woff2TestEncoder.ReadTables(TestFontFiles.Get(Hebrew).ReadAllBytes()).Select(static t => t.Tag).ToArray(), Woff2TestEncoder.ReadTables(Woff2Codec.Decode(woff2)).Select(static t => t.Tag).ToArray());
    }

    // ------------------------------------------------------------------ quality and determinism

    [TestMethod]
    [Requirement("FR-LYT-353")]
    public void Encode_SameInput_GivesTheSameBytesAndTheDefaultQualityIs11()
    {
        byte[] original = TestFontFiles.Get(Hebrew).ReadAllBytes();

        byte[] first = Woff2Codec.Encode(original);
        byte[] second = Woff2Codec.Encode(original, null);
        byte[] explicitDefault = Woff2Codec.Encode(original, new Woff2EncodeOptions { Quality = 11 });
        byte[] fast = Woff2Codec.Encode(original, new Woff2EncodeOptions { Quality = 0 });

        Assert.AreEqual(11, Woff2EncodeOptions.Default.Quality);
        CollectionAssert.AreEqual(first, second);
        CollectionAssert.AreEqual(first, explicitDefault);
        CollectionAssert.AreEqual(fast, Woff2Codec.Encode(original, new Woff2EncodeOptions { Quality = 0 }));
        Assert.IsLessThan(fast.Length, first.Length, "Quality 11 compresses better than quality 0.");
        CollectionAssert.AreEqual(ParsedWoff2.Read(fast).Stream, ParsedWoff2.Read(first).Stream, "Only the compression differs.");
    }

    [TestMethod]
    [Requirement("FR-LYT-353")]
    [DataRow(-1)]
    [DataRow(12)]
    public void Encode_QualityOutsideZeroToEleven_Throws(int quality)
    {
        byte[] original = SfntTestFonts.Font(SfntTestFonts.TrueType, [("cmap", SfntTestFonts.Pattern(8, 1))]);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Woff2Codec.Encode(original, new Woff2EncodeOptions { Quality = quality }));
    }

    // ------------------------------------------------------------------ collections

    [TestMethod]
    [Requirement("FR-LYT-353")]
    [DataRow(1)]
    [DataRow(2)]
    public void Encode_Collection_StoresSharedTablesOnceAndDecodeReturnsEveryFace(int major)
    {
        byte[] hebrewFont = TestFontFiles.Get(Hebrew).ReadAllBytes();
        byte[] thaiFont = TestFontFiles.Get(Thai).ReadAllBytes();
        List<(string Tag, byte[] Data)> hebrew = Woff2TestEncoder.ReadTables(hebrewFont);
        List<(string Tag, byte[] Data)> thai = Woff2TestEncoder.ReadTables(thaiFont);
        byte[] shared = SfntTestFonts.Pattern(40, 7);
        List<(string Tag, byte[] Data)> hebrewWithShared = [.. hebrew.Where(static t => t.Tag != "name"), ("TEST", shared)];
        List<(string Tag, byte[] Data)> thaiWithShared = [.. thai.Where(static t => t.Tag != "name"), ("TEST", shared)];
        byte[] collection = SfntTestFonts.Collection(major, [hebrewWithShared, thaiWithShared, hebrewWithShared]);

        byte[] woff2 = Woff2Codec.Encode(collection);
        byte[] decoded = Woff2Codec.Decode(woff2);
        var parsed = ParsedWoff2.Read(woff2);

        Assert.AreEqual(0x74746366u, parsed.Flavor);
        Assert.AreEqual(major == 2 ? 0x00020000u : 0x00010000u, parsed.CollectionVersion);
        Assert.HasCount(3, parsed.Faces);
        CollectionAssert.AreEqual(parsed.Faces[0].TableIndices, parsed.Faces[2].TableIndices, "Faces 0 and 2 list the same tables.");
        Assert.AreEqual(0x00010000u, parsed.Faces[0].Flavor);
        int sharedIndex = parsed.Entries.FindIndex(static e => e.Tag == "TEST");
        Assert.Contains(sharedIndex, parsed.Faces[1].TableIndices);
        Assert.AreEqual(1, parsed.Entries.Count(static e => e.Tag == "TEST"), "The shared table is stored once.");
        Assert.AreEqual(hebrewWithShared.Count + thaiWithShared.Count - 1, parsed.Entries.Count);
        Assert.AreEqual((uint)shared.Length, parsed.Entries[sharedIndex].OriginalLength);

        Assert.AreEqual(0x74746366u, BinaryPrimitives.ReadUInt32BigEndian(decoded));
        Assert.AreEqual(3u, BinaryPrimitives.ReadUInt32BigEndian(decoded.AsSpan(8)));
        Assert.AreEqual((uint)decoded.Length, parsed.TotalSfntSize);
        List<(string Tag, byte[] Data)>[] expected = [hebrewWithShared, thaiWithShared, hebrewWithShared];
        for (int f = 0; f < 3; f++)
        {
            int directory = (int)BinaryPrimitives.ReadUInt32BigEndian(decoded.AsSpan(12 + (4 * f)));
            List<(string Tag, byte[] Data)> faceTables = Woff2TestEncoder.ReadTables(decoded, directory);
            CollectionAssert.AreEquivalent(expected[f].Select(static t => t.Tag).ToArray(), faceTables.Select(static t => t.Tag).ToArray());
            foreach ((string tag, byte[] data) in expected[f])
            {
                CollectionAssert.AreEqual(data, faceTables.Single(t => t.Tag == tag).Data, $"face {f} {tag}");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-353")]
    public void Encode_CollectionWithManyTables_UsesEveryWidthOf255UInt16()
    {
        byte[][] tables = new byte[1000][];
        for (int i = 0; i < tables.Length; i++)
        {
            tables[i] = SfntTestFonts.Pattern(4 + (i % 3), (byte)i);
        }

        List<(string Tag, byte[] Data)> first = [.. Enumerable.Range(0, 500).Select(i => ($"T{i:D3}", tables[i]))];
        List<(string Tag, byte[] Data)> second = [.. Enumerable.Range(500, 500).Select(i => ($"U{i:D3}", tables[i]))];
        byte[] collection = SfntTestFonts.Collection(1, [first, second]);

        byte[] woff2 = Woff2Codec.Encode(collection);
        byte[] decoded = Woff2Codec.Decode(woff2);
        var parsed = ParsedWoff2.Read(woff2);

        Assert.AreEqual(1000, parsed.Entries.Count);
        CollectionAssert.AreEqual(Enumerable.Range(0, 500).ToArray(), parsed.Faces[0].TableIndices);
        CollectionAssert.AreEqual(Enumerable.Range(500, 500).ToArray(), parsed.Faces[1].TableIndices);
        int secondDirectory = (int)BinaryPrimitives.ReadUInt32BigEndian(decoded.AsSpan(16));
        List<(string Tag, byte[] Data)> faceTables = Woff2TestEncoder.ReadTables(decoded, secondDirectory);
        Assert.HasCount(500, faceTables);
        for (int i = 0; i < 500; i++)
        {
            CollectionAssert.AreEqual(tables[500 + i], faceTables.Single(t => t.Tag == $"U{500 + i:D3}").Data);
        }
    }

    // ------------------------------------------------------------------ faults

    [TestMethod]
    [Requirement("FR-LYT-353")]
    public void Encode_NotAnSfntFont_ReportsPS1201AndThrows()
    {
        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, [("cmap", SfntTestFonts.Pattern(8, 1))]);
        byte[] woff2 = Woff2Codec.Encode(font);
        byte[] onlySignature = SfntTestFonts.Font(SfntTestFonts.TrueType, [("DSIG", SfntTestFonts.Pattern(8, 1))]);
        var sink = new CollectingDiagnosticsSink();
        var options = new Woff2EncodeOptions { Diagnostics = sink };

        Assert.ThrowsExactly<UnsupportedFormatException>(() => Woff2Codec.Encode(woff2, options));
        Assert.ThrowsExactly<CorruptDocumentException>(() => Woff2Codec.Encode([1, 2, 3], options));
        Assert.ThrowsExactly<CorruptDocumentException>(() => Woff2Codec.Encode([], options));
        Assert.ThrowsExactly<CorruptDocumentException>(() => Woff2Codec.Encode(onlySignature, options));
        Assert.ThrowsExactly<UnsupportedFormatException>(() => Woff2Codec.Encode(new byte[] { 0x77, 0x4F, 0x46, 0x46, 0, 0, 0, 0, 0, 0, 0, 0 }, options));

        Assert.HasCount(5, SfntTestFonts.Of(sink, "PS1201"), string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value)));
    }

    // ------------------------------------------------------------------ an independent reader of WOFF 2.0

    private sealed record Woff2DirectoryEntry(int Flags, string Tag, uint OriginalLength, uint? TransformLength);

    private sealed record Woff2Face(uint Flavor, int[] TableIndices);

    /// <summary>The fields of a WOFF 2.0 file read straight from the W3C specification, and the decompressed Brotli stream.</summary>
    private sealed class ParsedWoff2
    {
        public uint Signature { get; private init; }

        public uint Flavor { get; private init; }

        public uint Length { get; private init; }

        public int Reserved { get; private init; }

        public uint TotalSfntSize { get; private init; }

        public uint CompressedLength { get; private init; }

        public uint Version { get; private init; }

        public uint MetaOffset { get; private init; }

        public uint MetaLength { get; private init; }

        public uint MetaOriginalLength { get; private init; }

        public uint PrivateOffset { get; private init; }

        public uint PrivateLength { get; private init; }

        public long CompressedOffset { get; private init; }

        public List<Woff2DirectoryEntry> Entries { get; private init; } = [];

        public uint CollectionVersion { get; private init; }

        public List<Woff2Face> Faces { get; private init; } = [];

        public byte[] Stream { get; private init; } = [];

        public static ParsedWoff2 Read(byte[] file)
        {
            ReadOnlySpan<byte> data = file;
            int tableCount = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(12));
            uint flavor = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(4));
            int position = 48;
            var entries = new List<Woff2DirectoryEntry>();
            for (int i = 0; i < tableCount; i++)
            {
                int flags = data[position++];
                string tag = (flags & 0x3F) == 63
                    ? System.Text.Encoding.ASCII.GetString(data.Slice(position, 4))
                    : Woff2TestEncoder.KnownTags[flags & 0x3F];
                if ((flags & 0x3F) == 63)
                {
                    position += 4;
                }

                uint original = ReadBase128(data, ref position);
                bool glyfOrLoca = tag is "glyf" or "loca";
                int transform = flags >> 6;
                bool transformed = glyfOrLoca ? transform != 3 : transform != 0;
                uint? transformLength = transformed ? ReadBase128(data, ref position) : null;
                entries.Add(new Woff2DirectoryEntry(flags, tag, original, transformLength));
            }

            uint collectionVersion = 0;
            var faces = new List<Woff2Face>();
            if (flavor == 0x74746366)
            {
                collectionVersion = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(position));
                position += 4;
                int faceCount = Read255(data, ref position);
                for (int f = 0; f < faceCount; f++)
                {
                    int count = Read255(data, ref position);
                    uint faceFlavor = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(position));
                    position += 4;
                    int[] indices = new int[count];
                    for (int t = 0; t < count; t++)
                    {
                        indices[t] = Read255(data, ref position);
                    }

                    faces.Add(new Woff2Face(faceFlavor, indices));
                }
            }

            uint compressedLength = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(20));
            long total = entries.Sum(static e => (long)(e.TransformLength ?? e.OriginalLength));
            byte[] stream = new byte[total];
            Assert.IsTrue(BrotliDecoder.TryDecompress(data.Slice(position, (int)compressedLength), stream, out int written));
            Assert.AreEqual(stream.Length, written);

            return new ParsedWoff2
            {
                Signature = BinaryPrimitives.ReadUInt32BigEndian(data),
                Flavor = flavor,
                Length = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(8)),
                Reserved = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(14)),
                TotalSfntSize = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(16)),
                CompressedLength = compressedLength,
                Version = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(24)),
                MetaOffset = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(28)),
                MetaLength = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(32)),
                MetaOriginalLength = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(36)),
                PrivateOffset = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(40)),
                PrivateLength = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(44)),
                CompressedOffset = position,
                Entries = entries,
                CollectionVersion = collectionVersion,
                Faces = faces,
                Stream = stream,
            };
        }

        private static uint ReadBase128(ReadOnlySpan<byte> data, ref int position)
        {
            uint value = 0;
            for (int i = 0; i < 5; i++)
            {
                byte part = data[position++];
                value = (value << 7) | (uint)(part & 0x7F);
                if ((part & 0x80) == 0)
                {
                    return value;
                }
            }

            throw new AssertFailedException("UIntBase128 is longer than five bytes.");
        }

        private static int Read255(ReadOnlySpan<byte> data, ref int position)
        {
            byte code = data[position++];
            switch (code)
            {
                case 253:
                    position += 2;
                    return BinaryPrimitives.ReadUInt16BigEndian(data.Slice(position - 2));
                case 254:
                    return 506 + data[position++];
                case 255:
                    return 253 + data[position++];
                default:
                    return code;
            }
        }
    }
}

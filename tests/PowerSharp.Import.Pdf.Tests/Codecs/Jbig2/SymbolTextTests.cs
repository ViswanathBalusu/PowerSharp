// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Import.Pdf.Codecs.Jbig2;
using PowerSharp.Import.Pdf.Codecs.Jpx;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Codecs.Jbig2;

/// <summary>
/// Tests of the symbol dictionaries, the text and halftone regions and the Huffman tables of JBIG2 (T31.10.06). The codes of tables B.1 to B.15, the examples
/// of a code table and of the codes of symbol identifiers are data of ITU-T T.88, as are the pages of annex H in <see cref="GenericRegionTests"/>, which cover
/// all these segments. The other data comes from <see cref="Jbig2Encoder"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-069")]
public sealed class SymbolTextTests
{
    private const int DictionarySegment = 0;
    private const int TextSegment = 6;

    // A letter-like shape of each size, different from its mirror images.
    private static readonly Picture[] s_symbols = [.. new[] { (5, 7), (8, 3), (1, 9), (12, 6), (3, 3) }.Select(static (size, i) => Picture.Sample(size.Item1, size.Item2, i + 20))];

    private static readonly TextInstance[] s_places =
    [
        new(0, 2, 1), new(1, 9, 3), new(3, 18, 2), new(2, 33, 1), new(4, 35, 5), new(0, 1, 14), new(0, 7, 14), new(3, 14, 15), new(1, 27, 17), new(4, 6, 26),
        new(2, 30, 21),
    ];

    private static string Expected(IEnumerable<TextInstance> places, Picture[] symbols)
    {
        var page = new Picture(40, 32);
        foreach (TextInstance place in places)
        {
            Picture symbol = place.Refined ?? symbols[place.Id];
            for (int i = 0; i < symbol.Width * symbol.Height; i++)
            {
                page[place.X + (i % symbol.Width), place.Y + (i / symbol.Width)] |= symbol[i % symbol.Width, i / symbol.Width];
            }
        }

        return page.ToString();
    }

    private static byte[] Dictionary(Picture[] symbols, int template = 0)
    {
        var encoder = new MqEncoder();
        var integers = new IntegerEncoder(encoder);
        WriteSymbols(encoder, integers, Jbig2Encoder.Contexts(), symbols, template);
        integers.Encode("IAEX", 0);
        integers.Encode("IAEX", symbols.Length);
        return DictionaryData(template << 10, Jbig2Encoder.Pixels(Jbig2Encoder.Nominal(template)), symbols.Length, symbols.Length, encoder.Finish());
    }

    private static void WriteSymbols(MqEncoder encoder, IntegerEncoder integers, MqContext[] contexts, Picture[] symbols, int template)
    {
        // Every symbol in a height class of its own, so classes go up and down.
        int height = 0;
        foreach (Picture symbol in symbols)
        {
            integers.Encode("IADH", symbol.Height - height);
            height = symbol.Height;
            integers.Encode("IADW", symbol.Width);
            Jbig2Encoder.Generic(encoder, contexts, symbol, template, Jbig2Encoder.Nominal(template), prediction: false);
            integers.Encode("IADW", null);
        }
    }

    private static byte[] DictionaryData(int flags, byte[] pixels, int exported, int added, byte[] data)
    {
        return [.. Jbig2Encoder.Int32(flags)[2..], .. pixels, .. Jbig2Encoder.Int32(exported), .. Jbig2Encoder.Int32(added), .. data];
    }

    private static byte[] TextData(int flags, byte[] options, int instances, byte[] data)
    {
        return [.. Jbig2Encoder.Region(40, 32, 0, 0), .. Jbig2Encoder.Int32(flags)[2..], .. options, .. Jbig2Encoder.Int32(instances), .. data];
    }

    // The codes of the identifiers: every symbol has a code of the same length, so its code is its number.
    private static void WriteIdTable(HuffmanEncoder huffman, int length, int symbols)
    {
        for (int run = 0; run < 35; run++)
        {
            huffman.Bits(run == length || run == 34 ? 1 : 0, 4);
        }

        for (int i = 0; i < symbols; i++)
        {
            huffman.Bits(0, 1);
        }

        huffman.Align();
    }

    [TestMethod]
    public void StandardTables_HaveTheCodesOfTheStandard()
    {
        for (int number = 1; number <= 15; number++)
        {
            var encoder = new HuffmanEncoder();
            List<long?> expected = [];
            foreach (string line in HuffmanEncoder.Tables[number].Split(' '))
            {
                string[] parts = line.Split(':');
                expected.AddRange(parts[0] switch
                {
                    "OOB" => [null],
                    "min" => [long.Parse(parts[1], CultureInfo.InvariantCulture), long.Parse(parts[1], CultureInfo.InvariantCulture) - 1000],
                    _ when parts[1] == "max" => [long.Parse(parts[0], CultureInfo.InvariantCulture), long.Parse(parts[0], CultureInfo.InvariantCulture) + 1000],
                    _ => [long.Parse(parts[0], CultureInfo.InvariantCulture), long.Parse(parts[1], CultureInfo.InvariantCulture)],
                });
            }

            foreach (long? value in expected)
            {
                encoder.Encode(number, value);
            }

            var reader = new Jbig2BitReader(encoder.Finish());
            HuffmanTable table = HuffmanTables.Standard(number);
            foreach (long? value in expected)
            {
                Assert.AreEqual(value, table.Decode(reader), $"B.{number}");
            }

            Assert.IsFalse(reader.HasFailed);
            Assert.AreEqual(expected.Contains(null), table.HasOutOfBand);
        }
    }

    [TestMethod]
    public void CodeTable_OfTheStandard()
    {
        // The example of section B.2, which describes table B.1.
        HuffmanTable? table = HuffmanTables.Read(Convert.FromHexString("42000000000001011049238180"), GenericRegionTests.Work());

        Assert.IsNotNull(table);
        Assert.AreSequenceEqual(HuffmanTables.Standard(1).Lines, [.. table.Lines.Where(static line => line.PrefixLength > 0)]);
    }

    [TestMethod]
    public void SymbolIdTable_OfTheStandard()
    {
        // The example of section 7.4.3.1.7.
        byte[] data = Convert.FromHexString("5003353253" + new string('0', 22) + "350F8B309EB85F1DD28300");
        var reader = new Jbig2BitReader(data);

        HuffmanTable? table = HuffmanTables.ReadSymbolIds(reader, 32);

        Assert.IsNotNull(table);
        int[] lengths = [0, 0, 0, 9, 6, 6, 6, 6, 3, 4, 4, 4, 4, 4, 4, 0, 7, 9, 8, 7, 5, 5, 5, 5, 5, 5, 3, 6, 7, 4, 7, 7];
        Assert.AreSequenceEqual(lengths, [.. table.Lines.Select(static line => line.PrefixLength)]);
    }

    [TestMethod]
    public void IntegerDecoder_EveryRange()
    {
        int?[] values = [0, 3, 4, -19, 20, 83, null, 84, -339, 340, 4435, 4436, -1000000, 1, -1, null, int.MaxValue];
        var encoder = new MqEncoder();
        var integers = new IntegerEncoder(encoder);
        foreach (int? value in values)
        {
            integers.Encode("IADW", value);
            integers.EncodeId((value ?? 0) & 31, 5);
        }

        var decoder = new MqDecoder(encoder.Finish());
        var actual = new IntegerDecoder();
        var ids = new SymbolIdDecoder(5);
        foreach (int? value in values)
        {
            Assert.AreEqual(value, actual.Decode(decoder));
            Assert.AreEqual((value ?? 0) & 31, ids.Decode(decoder));
        }
    }

    [TestMethod]
    [DataRow(false, false, false)]
    [DataRow(false, false, true)]
    [DataRow(false, true, false)]
    [DataRow(false, true, true)]
    [DataRow(true, false, false)]
    [DataRow(true, false, true)]
    [DataRow(true, true, false)]
    [DataRow(true, true, true)]
    public void Text_EveryCornerAndDirection(bool right, bool bottom, bool transposed)
    {
        byte[] dictionary = Jbig2Encoder.Segment(0, DictionarySegment, 0, [], Dictionary(s_symbols, right ? 2 : 0));
        int corner = (right ? 2 : 0) | (bottom ? 0 : 1);
        for (int stripBits = 0; stripBits < 4; stripBits++)
        {
            int offset = stripBits - 2;
            int flags = (stripBits << 2) | (corner << 4) | (transposed ? 0x40 : 0) | ((offset & 31) << 10);

            var encoder = new MqEncoder();
            new Jbig2TextWriter(encoder, new IntegerEncoder(encoder))
            {
                Symbols = s_symbols,
                IdBits = 3,
                StripBits = stripBits,
                Right = right,
                Bottom = bottom,
                Transposed = transposed,
                OffsetS = offset,
            }.Write(s_places);
            byte[] arithmetic = TextData(flags, [], s_places.Length, encoder.Finish());

            var huffman = new HuffmanEncoder();
            WriteIdTable(huffman, 3, s_symbols.Length);
            new Jbig2TextWriter(huffman, ("IAFS", HuffmanEncoder.Tables[7]), ("IADS", HuffmanEncoder.Tables[10]), ("IADT", HuffmanEncoder.Tables[12]))
            {
                Symbols = s_symbols,
                IdBits = 3,
                StripBits = stripBits,
                Right = right,
                Bottom = bottom,
                Transposed = transposed,
                OffsetS = offset,
            }.Write(s_places);
            byte[] coded = TextData(flags | 1, [0, 1 | (2 << 2) | (1 << 4)], s_places.Length, huffman.Finish());

            string expected = Expected(s_places, s_symbols);
            Assert.AreEqual(expected, GenericRegionTests.Decode(dictionary, Jbig2Encoder.Page(1, 40, 32), Jbig2Encoder.Segment(2, TextSegment, 1, [0], arithmetic)));
            Assert.AreEqual(expected, GenericRegionTests.Decode(dictionary, Jbig2Encoder.Page(1, 40, 32), Jbig2Encoder.Segment(2, TextSegment, 1, [0], coded)));
        }
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public void Text_WithRefinements(int template)
    {
        TextInstance[] places =
        [
            new(0, 2, 1, s_symbols[0].Altered(6, 8, 1, 0, 1), 1, 0), new(1, 12, 3), new(3, 23, 2, s_symbols[3].Altered(9, 5, -2, -1, 2), -2, -1),
            new(4, 5, 20, s_symbols[4].Altered(3, 3, 0, 0, 3)),
        ];
        byte[] dictionary = Jbig2Encoder.Segment(0, DictionarySegment, 0, [], Dictionary(s_symbols, 1));
        byte[] pixels = template == 0 ? Jbig2Encoder.Pixels([(-1, -1), (-1, -1)]) : [];
        int flags = 2 | (1 << 4) | (template << 15);

        var encoder = new MqEncoder();
        new Jbig2TextWriter(encoder, new IntegerEncoder(encoder)) { Symbols = s_symbols, IdBits = 3, Refines = true, RefinementTemplate = template }.Write(places);
        byte[] arithmetic = TextData(flags, pixels, places.Length, encoder.Finish());

        var huffman = new HuffmanEncoder();
        WriteIdTable(huffman, 3, s_symbols.Length);
        new Jbig2TextWriter(huffman) { Symbols = s_symbols, IdBits = 3, Refines = true, RefinementTemplate = template }.Write(places);
        byte[] coded = TextData(flags | 1, [0b0001_0101, 0b0100_0000, .. pixels], places.Length, huffman.Finish());

        string expected = Expected(places, s_symbols);
        Assert.AreEqual(expected, GenericRegionTests.Decode(dictionary, Jbig2Encoder.Page(1, 40, 32), Jbig2Encoder.Segment(2, TextSegment, 1, [0], arithmetic)));
        Assert.AreEqual(expected, GenericRegionTests.Decode(dictionary, Jbig2Encoder.Page(1, 40, 32), Jbig2Encoder.Segment(2, TextSegment, 1, [0], coded)));
    }

    [TestMethod]
    public void HuffmanDictionary_WithOwnTablesAndPlainBitmaps()
    {
        // Two symbols of one height and one of another; the widths use an own table with the lines 0..7 and out-of-band, one bit each and two for the rest.
        const string Own = "0:7:3:0 OOB:10";
        byte[] table = [0b0_010_001_1, .. Jbig2Encoder.Int32(0), .. Jbig2Encoder.Int32(8), .. Bits("01 011 00 00 10")];
        Picture[] symbols = [Picture.Sample(5, 4, 1), Picture.Sample(6, 4, 2), Picture.Sample(3, 6, 3)];
        var huffman = new HuffmanEncoder();
        huffman.Encode(4, 4);
        huffman.Encode(Own, 5);
        huffman.Encode(Own, 1);
        huffman.Encode(Own, null);
        huffman.Encode(1, 0);
        huffman.Bytes(Beside(symbols[0], symbols[1]).Packed());
        huffman.Encode(4, 2);
        huffman.Encode(Own, 3);
        huffman.Encode(Own, null);
        huffman.Encode(1, 0);
        huffman.Bytes(symbols[2].Packed());

        // Only the second symbol is exported.
        foreach (int run in new[] { 1, 1, 1 })
        {
            huffman.Encode(1, run);
        }

        byte[] dictionary = DictionaryData(1 | (3 << 4), [], 1, 3, huffman.Finish());
        var encoder = new MqEncoder();
        TextInstance[] places = [new(0, 3, 4), new(0, 20, 4)];
        new Jbig2TextWriter(encoder, new IntegerEncoder(encoder)) { Symbols = [symbols[1]], IdBits = 0 }.Write(places);

        string actual = GenericRegionTests.Decode(
            GenericRegionTests.Join(Jbig2Encoder.Segment(0, 53, 0, [], table), Jbig2Encoder.Segment(1, DictionarySegment, 0, [0], dictionary)),
            Jbig2Encoder.Page(2, 40, 32),
            Jbig2Encoder.Segment(3, TextSegment, 1, [1], TextData(1 << 4, [], 2, encoder.Finish())));

        Assert.AreEqual(Expected(places, [symbols[1]]), actual);

        static byte[] Bits(string digits)
        {
            return Filters.FilterTestContext.Bits(digits);
        }

        static Picture Beside(Picture left, Picture right)
        {
            var both = new Picture(left.Width + right.Width, left.Height);
            for (int i = 0; i < both.Width * both.Height; i++)
            {
                int x = i % both.Width;
                both[x, i / both.Width] = x < left.Width ? left[x, i / both.Width] : right[x - left.Width, i / both.Width];
            }

            return both;
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Dictionary_RefinesAndAggregates(bool coded)
    {
        // The new symbols: one refined from an input symbol, and one put together from an input symbol and the refined one.
        Picture refined = s_symbols[0].Altered(6, 7, 1, 0, 5);
        TextInstance[] parts = [new(0, 0, 0), new(5, 7, 0, refined.Altered(6, 7, 0, 0, 6))];
        var whole = new Picture(13, 7);
        foreach (TextInstance part in parts)
        {
            Picture symbol = part.Refined ?? s_symbols[0];
            for (int i = 0; i < symbol.Width * symbol.Height; i++)
            {
                whole[part.X + (i % symbol.Width), i / symbol.Width] |= symbol[i % symbol.Width, i / symbol.Width];
            }
        }

        // Seven symbols need identifiers of three bits.
        List<Picture> known = [.. s_symbols, refined];
        MqContext[] contexts = Jbig2Encoder.Contexts(1 << 13);
        byte[] data;
        if (coded)
        {
            var huffman = new HuffmanEncoder();
            huffman.Encode(4, 7);
            huffman.Encode(2, 6);
            huffman.Encode(1, 1);
            huffman.Bits(0, 3);
            huffman.Encode(15, 1);
            huffman.Encode(15, 0);
            var encoder = new MqEncoder();
            Jbig2Encoder.Refinement(encoder, contexts, refined, s_symbols[0], 1, 0, 1);
            byte[] bitmap = encoder.Finish();
            huffman.Encode(1, bitmap.Length);
            huffman.Bytes(bitmap);
            huffman.Encode(2, 7);
            huffman.Encode(1, 2);
            new Jbig2TextWriter(huffman) { Symbols = known, IdBits = 3, Refines = true, RefinementTemplate = 1, RefinementContexts = contexts }.Write(parts);
            huffman.Encode(2, null);
            huffman.Encode(1, 5);
            huffman.Encode(1, 2);
            data = DictionaryData(3 | (1 << 12), [], 2, 2, huffman.Finish());
        }
        else
        {
            var encoder = new MqEncoder();
            var integers = new IntegerEncoder(encoder);
            integers.Encode("IADH", 7);
            integers.Encode("IADW", 6);
            integers.Encode("IAAI", 1);
            integers.EncodeId(0, 3);
            integers.Encode("IARDX", 1);
            integers.Encode("IARDY", 0);
            Jbig2Encoder.Refinement(encoder, contexts, refined, s_symbols[0], 1, 0, 1);
            integers.Encode("IADW", 7);
            integers.Encode("IAAI", 2);
            new Jbig2TextWriter(encoder, integers) { Symbols = known, IdBits = 3, Refines = true, RefinementTemplate = 1, RefinementContexts = contexts }.Write(parts);
            integers.Encode("IADW", null);
            integers.Encode("IAEX", 5);
            integers.Encode("IAEX", 2);
            data = DictionaryData(2 | (1 << 12), Jbig2Encoder.Pixels(Jbig2Encoder.Nominal(0)), 2, 2, encoder.Finish());
        }

        TextInstance[] places = [new(0, 2, 3), new(1, 12, 3)];
        var text = new MqEncoder();
        new Jbig2TextWriter(text, new IntegerEncoder(text)) { Symbols = [refined, whole], IdBits = 1 }.Write(places);

        string actual = GenericRegionTests.Decode(
            GenericRegionTests.Join(
                Jbig2Encoder.Segment(0, DictionarySegment, 0, [], Dictionary(s_symbols)),
                Jbig2Encoder.Segment(1, DictionarySegment, 0, [0], data)),
            Jbig2Encoder.Page(2, 40, 32),
            Jbig2Encoder.Segment(3, TextSegment, 1, [1], TextData(1 << 4, [], 2, text.Finish())));

        Assert.AreEqual(Expected(places, [refined, whole]), actual);
    }

    [TestMethod]
    public void Dictionary_GoesOnWithTheContextsOfAnother()
    {
        MqContext[] contexts = Jbig2Encoder.Contexts();
        byte[] pixels = Jbig2Encoder.Pixels(Jbig2Encoder.Nominal(0));
        byte[] first = Part(s_symbols[..2], before: 0, 0x200);
        byte[] second = Part(s_symbols[2..], before: 2, 0x100);

        var text = new MqEncoder();
        new Jbig2TextWriter(text, new IntegerEncoder(text)) { Symbols = s_symbols, IdBits = 3 }.Write(s_places);
        string actual = GenericRegionTests.Decode(
            GenericRegionTests.Join(Jbig2Encoder.Segment(0, DictionarySegment, 0, [], first), Jbig2Encoder.Segment(1, DictionarySegment, 0, [0], second)),
            Jbig2Encoder.Page(2, 40, 32),
            Jbig2Encoder.Segment(3, TextSegment, 1, [0, 1], TextData(1 << 4, [], s_places.Length, text.Finish())));

        Assert.AreEqual(Expected(s_places, s_symbols), actual);

        byte[] Part(Picture[] symbols, int before, int flags)
        {
            var encoder = new MqEncoder();
            var integers = new IntegerEncoder(encoder);
            WriteSymbols(encoder, integers, contexts, symbols, 0);
            integers.Encode("IAEX", before);
            integers.Encode("IAEX", symbols.Length);
            return DictionaryData(flags, pixels, symbols.Length, symbols.Length, encoder.Finish());
        }
    }

    [TestMethod]
    [DataRow(0, false)]
    [DataRow(1, true)]
    [DataRow(2, false)]
    [DataRow(3, true)]
    public void Halftone_RotatedGrid(int template, bool skips)
    {
        // Six patterns of 4 by 3 pixels, so three planes; the grid is rotated and partly outside the page.
        const int Count = 6;
        var patterns = Picture.Sample(Count * 4, 3, 12);
        var encoder = new MqEncoder();
        (int, int)[] pixels = Jbig2Encoder.Nominal(template);
        pixels[0] = (-4, 0);
        Jbig2Encoder.Generic(encoder, Jbig2Encoder.Contexts(), patterns, template, pixels, prediction: false);
        byte[] dictionary = [(byte)(template << 1), 4, 3, .. Jbig2Encoder.Int32(Count - 1), .. encoder.Finish()];

        const int Columns = 11;
        const int Rows = 9;
        (int gridX, int gridY, int stepX, int stepY) = (-900, 1300, 1000, 260);
        var expected = new Picture(40, 32);
        int[] values = new int[Columns * Rows];
        var skip = new Picture(Columns, Rows);
        for (int m = 0; m < Rows; m++)
        {
            for (int n = 0; n < Columns; n++)
            {
                int x = (int)Math.Floor((gridX + (m * stepY) + (n * stepX)) / 256.0);
                int y = (int)Math.Floor((gridY + (m * stepX) - (n * stepY)) / 256.0);
                int value = ((m * 5) + (n * 3)) % Count;
                bool outside = x <= -4 || y <= -3 || x >= 40 || y >= 32;
                skip[n, m] = outside ? 1 : 0;
                values[(m * Columns) + n] = outside && skips ? 0 : value;
                for (int i = 0; i < 12 && !outside; i++)
                {
                    int px = x + (i % 4);
                    int py = y + (i / 4);
                    if (px >= 0 && py >= 0 && px < 40 && py < 32)
                    {
                        expected[px, py] ^= patterns[(value * 4) + (i % 4), i / 4];
                    }
                }
            }
        }

        encoder = new MqEncoder();
        MqContext[] contexts = Jbig2Encoder.Contexts();
        for (int bit = 2; bit >= 0; bit--)
        {
            var plane = new Picture(Columns, Rows);
            for (int i = 0; i < values.Length; i++)
            {
                plane[i % Columns, i / Columns] = ((values[i] ^ (values[i] >> 1)) >> bit) & 1;
            }

            Jbig2Encoder.Generic(encoder, contexts, plane, template, Jbig2Encoder.Nominal(template), prediction: false, skips ? skip : null);
        }

        byte[] region =
        [
            .. Jbig2Encoder.Region(40, 32, 0, 0), (byte)((template << 1) | (skips ? 8 : 0) | (2 << 4)), .. Jbig2Encoder.Int32(Columns), .. Jbig2Encoder.Int32(Rows),
            .. Jbig2Encoder.Int32(gridX), .. Jbig2Encoder.Int32(gridY), .. Jbig2Encoder.Int32((stepX << 16) | stepY), .. encoder.Finish(),
        ];

        string actual = GenericRegionTests.Decode(
            [],
            Jbig2Encoder.Page(0, 40, 32),
            Jbig2Encoder.Segment(1, 16, 1, [], dictionary),
            Jbig2Encoder.Segment(2, 22, 1, [1], region));

        Assert.AreEqual(expected.ToString(), actual);
    }

    [TestMethod]
    [Requirement("TR-IMP-010")]
    public void HostileData_EndsAtTheBudget()
    {
        byte[] page = Jbig2Encoder.Page(100, 40, 32);
        byte[] symbols = Jbig2Encoder.Segment(0, DictionarySegment, 0, [], Dictionary(s_symbols));
        byte[] pixels = Jbig2Encoder.Pixels(Jbig2Encoder.Nominal(0));
        byte[] noise = Picture.Sample(64, 64, 1).Packed();
        byte[][] tooLarge =
        [
            // Four thousand million symbols, patterns and instances, and a grid of 2^62 cells.
            Jbig2Encoder.Segment(1, DictionarySegment, 0, [], DictionaryData(0, pixels, -1, -1, noise)),
            Jbig2Encoder.Segment(1, 16, 0, [], [0, 8, 8, 0xFF, 0xFF, 0xFF, 0xFF, .. noise]),
            GenericRegionTests.Join(
                Jbig2Encoder.Segment(1, 16, 0, [], [0, 1, 1, 0, 0, 0, 1, .. noise]),
                Jbig2Encoder.Segment(
                    101,
                    22,
                    1,
                    [1],
                    [.. Jbig2Encoder.Region(40, 32, 0, 0), 0, .. Jbig2Encoder.Int32(int.MaxValue), .. Jbig2Encoder.Int32(int.MaxValue), .. new byte[12], .. noise])),
        ];
        foreach (byte[] segments in tooLarge)
        {
            Jbig2Work work = GenericRegionTests.Work();
            _ = Jbig2Decoder.Decode(GenericRegionTests.Join(page, segments), default, work, out bool damaged);
            Assert.IsTrue(damaged && work.IsExceeded);
        }

        // Whatever noise is read as, it ends.
        for (int flags = 0; flags < 1 << 16; flags += 257)
        {
            byte[] huffmanOptions = (flags & 1) != 0 ? [(byte)(flags >> 3), (byte)(flags >> 5)] : [];
            _ = Jbig2Decoder.Decode(
                GenericRegionTests.Join(
                    page,
                    Jbig2Encoder.Segment(1, DictionarySegment, 1, [0], DictionaryData(flags & 0x1DFF, (flags & 1) != 0 ? [] : pixels, 9, 9, noise)),
                    Jbig2Encoder.Segment(2, TextSegment, 1, [0, 1], TextData(flags, huffmanOptions, -1, noise))),
                symbols,
                GenericRegionTests.Work(),
                out _);
        }
    }

    [TestMethod]
    public void TruncatedAnnexH_NeverFails()
    {
        for (int number = 1; number <= 3; number++)
        {
            byte[] page = Jbig2AnnexH.Page(number);
            for (int length = 0; length < page.Length; length++)
            {
                _ = Jbig2Decoder.Decode(page.AsMemory(0, length), Jbig2AnnexH.Page(0), GenericRegionTests.Work(), out _);
                byte[] changed = [.. page];
                changed[length] ^= (byte)(1 << (length % 8));
                _ = Jbig2Decoder.Decode(changed, Jbig2AnnexH.Page(0), GenericRegionTests.Work(), out _);
            }
        }
    }
}

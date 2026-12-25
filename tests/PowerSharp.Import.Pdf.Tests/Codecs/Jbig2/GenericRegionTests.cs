// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Codecs.Jbig2;
using PowerSharp.Import.Pdf.Codecs.Jpx;
using PowerSharp.Import.Pdf.Tests.Filters;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Codecs.Jbig2;

/// <summary>
/// Tests of the segments, the generic and the refinement regions of JBIG2 (T31.10.05). The pages of annex H and the header examples of ITU-T T.88 are data of
/// the standard. The other data comes from <see cref="Jbig2Encoder"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-069")]
public sealed class GenericRegionTests
{
    internal static Jbig2Work Work(long maxPixels = 1 << 20)
    {
        var context = new FilterTestContext(PdfImportLimits.Default with { MaxImagePixels = maxPixels });
        return new Jbig2Work(context.Guard, context.Limits);
    }

    internal static string Text(Jbig2Bitmap? bitmap)
    {
        Assert.IsNotNull(bitmap);
        var picture = new Picture(bitmap.Width, bitmap.Height);
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                picture[x, y] = bitmap.Pixel(x, y);
            }
        }

        // The bits past the width must stay zero, because the rows are copied as they are.
        Assert.AreSequenceEqual(picture.Packed(), Enumerable.Range(0, bitmap.Height).SelectMany(y => bitmap.Row(y).ToArray()).ToArray());
        return picture.ToString();
    }

    internal static string Decode(byte[] globals, params byte[][] segments)
    {
        string text = Text(Jbig2Decoder.Decode(Join(segments), globals, Work(), out bool damaged));
        Assert.IsFalse(damaged);
        return text;
    }

    internal static byte[] Join(params byte[][] parts)
    {
        return [.. parts.SelectMany(static part => part)];
    }

    internal static Jbig2Bitmap Bitmap(Picture picture)
    {
        var bitmap = new Jbig2Bitmap(picture.Width, picture.Height);
        for (int y = 0; y < picture.Height; y++)
        {
            bitmap.Pack(y, [.. Enumerable.Range(0, picture.Width).Select(x => (byte)picture[x, y])]);
        }

        return bitmap;
    }

    // Draws pixel by pixel after table 3 and section 7.4.1.5.
    private static void Paint(Picture page, Picture picture, int left, int top, int combination)
    {
        for (int y = 0; y < picture.Height; y++)
        {
            for (int x = 0; x < picture.Width; x++)
            {
                if (left + x < 0 || top + y < 0 || left + x >= page.Width || top + y >= page.Height)
                {
                    continue;
                }

                int below = page[left + x, top + y];
                int above = picture[x, y];
                page[left + x, top + y] = combination switch
                {
                    0 => below | above,
                    1 => below & above,
                    2 => below ^ above,
                    3 => 1 - (below ^ above),
                    _ => above,
                };
            }
        }
    }

    [TestMethod]
    [DataRow(1, Jbig2AnnexH.FigureH1)]
    [DataRow(2, Jbig2AnnexH.FigureH1)]
    [DataRow(3, Jbig2AnnexH.FigureH5)]
    public void Decode_PagesOfTheStandard(int page, string figure)
    {
        Assert.AreEqual(Picture.Parse(figure).ToString(), Decode(Jbig2AnnexH.Page(0), Jbig2AnnexH.Page(page)));
    }

    [TestMethod]
    public void ReadSegments_HeadersOfTheStandard()
    {
        // The examples of section 7.2.8, with empty data behind them.
        bool damaged = false;
        byte[] first = Convert.FromHexString("00000020866B021E050400000000");
        byte[] second = Convert.FromHexString("0000023440E00000090" + "2FD0100000200" + "1E000502000201020202030204000004010000000" + "0");

        List<Jbig2Segment> segments = Jbig2Segments.Read(Join(first, second), Work(), ref damaged);

        Assert.IsFalse(damaged);
        Assert.HasCount(2, segments);
        Assert.AreEqual((32U, Jbig2SegmentType.Text, 4U), (segments[0].Number, segments[0].Type, segments[0].Page));
        Assert.AreSequenceEqual([2U, 30U, 5U], segments[0].References);
        Assert.AreEqual((564U, Jbig2SegmentType.SymbolDictionary, 1025U), (segments[1].Number, segments[1].Type, segments[1].Page));
        Assert.AreSequenceEqual([256U, 2U, 30U, 5U, 512U, 513U, 514U, 515U, 516U], segments[1].References);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void Generic_EveryTemplate(int template)
    {
        (int, int)[] nominal = Jbig2Encoder.Nominal(template);
        (int, int)[] moved = template == 0 ? [(-7, 0), (-3, -1), (12, -5), (-100, -2)] : [(-20, -3)];
        foreach ((int width, int height) in new[] { (1, 1), (7, 5), (8, 9), (33, 20) })
        {
            var picture = Picture.Sample(width, height, template + width);
            foreach ((int, int)[] pixels in new[] { nominal, moved })
            {
                foreach (bool prediction in new[] { false, true })
                {
                    byte[] data = Jbig2Encoder.GenericData(picture, 0, 0, template, pixels, prediction);

                    string actual = Decode([], Jbig2Encoder.Page(0, width, height), Jbig2Encoder.Segment(1, 38, 1, [], data));

                    Assert.AreEqual(picture.ToString(), actual);
                }
            }
        }
    }

    [TestMethod]
    public void Generic_SkippedPixelsAreZero()
    {
        var skip = Picture.Sample(20, 12, 5);
        var picture = Picture.Sample(20, 12, 6);
        for (int i = 0; i < 240; i++)
        {
            picture[i % 20, i / 20] &= 1 - skip[i % 20, i / 20];
        }

        var encoder = new MqEncoder();
        Jbig2Encoder.Generic(encoder, Jbig2Encoder.Contexts(), picture, 1, Jbig2Encoder.Nominal(1), prediction: false, skip);

        Jbig2Bitmap? actual = GenericRegion.Decode(
            new MqDecoder(encoder.Finish()),
            new byte[GenericRegion.ContextCount],
            20,
            12,
            1,
            GenericRegion.NominalPixels(1),
            typicalPrediction: false,
            Bitmap(skip),
            Work());

        Assert.AreEqual(picture.ToString(), Text(actual));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public void Refinement_EveryTemplate(int template)
    {
        var reference = Picture.Sample(27, 19, 3);
        foreach ((int dx, int dy) in new[] { (0, 0), (2, -1), (-3, 4) })
        {
            Picture picture = reference.Altered(30, 21, dx, dy, 9);
            foreach ((int, int)[]? pixels in template == 0 ? new (int, int)[]?[] { null, [(-4, 0), (5, 3)], [(6, -2), (-1, -1)] } : [null])
            {
                foreach (bool prediction in new[] { false, true })
                {
                    var encoder = new MqEncoder();
                    Jbig2Encoder.Refinement(encoder, Jbig2Encoder.Contexts(1 << 13), picture, reference, dx, dy, template, pixels, prediction);

                    Jbig2Bitmap? actual = RefinementRegion.Decode(
                        new MqDecoder(encoder.Finish()),
                        new byte[RefinementRegion.ContextCount],
                        30,
                        21,
                        template,
                        Bitmap(reference),
                        dx,
                        dy,
                        template == 1 ? [] : [.. (pixels ?? [(-1, -1), (-1, -1)]).Select(static p => new AdaptivePixel(p.Item1, p.Item2))],
                        prediction,
                        Work());

                    Assert.AreEqual(picture.ToString(), Text(actual));
                }
            }
        }
    }

    [TestMethod]
    public void RefinementSegments_OfThePageAndOfAnIntermediateRegion()
    {
        var page = Picture.Sample(40, 30, 1);
        Picture reference = Part(page, 5, 7, 20, 11);
        Picture better = reference.Altered(20, 11, 0, 0, 4);
        byte[] first = Refined(better, reference, 5, 7, template: 1);
        var other = Picture.Sample(20, 11, 8);
        Picture best = other.Altered(20, 11, 0, 0, 2);

        Picture expected = Part(page, 0, 0, 40, 30);
        Paint(expected, better, 5, 7, 4);
        string actual = Decode(
            [],
            Jbig2Encoder.Page(0, 40, 30),
            Jbig2Encoder.Segment(1, 39, 1, [], Jbig2Encoder.GenericData(page, 0, 0, 2)),
            Jbig2Encoder.Segment(2, 42, 1, [], first));
        Assert.AreEqual(expected.ToString(), actual);

        Paint(expected, best, 19, 18, 2);
        actual = Decode(
            [],
            Jbig2Encoder.Page(0, 40, 30),
            Jbig2Encoder.Segment(1, 39, 1, [], Jbig2Encoder.GenericData(page, 0, 0, 2)),
            Jbig2Encoder.Segment(2, 42, 1, [], first),
            Jbig2Encoder.Segment(3, 36, 1, [], Jbig2Encoder.GenericData(other, 19, 18, 3)),
            Jbig2Encoder.Segment(4, 43, 1, [3], Refined(best, other, 19, 18, template: 0, combination: 2)));
        Assert.AreEqual(expected.ToString(), actual);

        static byte[] Refined(Picture picture, Picture reference, int x, int y, int template, int combination = 4)
        {
            var encoder = new MqEncoder();
            Jbig2Encoder.Refinement(encoder, Jbig2Encoder.Contexts(1 << 13), picture, reference, 0, 0, template, prediction: true);
            return
            [
                .. Jbig2Encoder.Region(picture.Width, picture.Height, x, y, combination), (byte)(template | 2),
                .. template == 0 ? Jbig2Encoder.Pixels([(-1, -1), (-1, -1)]) : [], .. encoder.Finish(),
            ];
        }

        static Picture Part(Picture source, int left, int top, int width, int height)
        {
            var part = new Picture(width, height);
            for (int i = 0; i < width * height; i++)
            {
                part[i % width, i / width] = source[left + (i % width), top + (i / width)];
            }

            return part;
        }
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public void CombinationOperators_AtEveryPlace(int combination)
    {
        var background = Picture.Sample(29, 13, 2);
        var picture = Picture.Sample(11, 6, 7);
        foreach ((int x, int y) in new[] { (0, 0), (3, 2), (8, 7), (-5, -2), (25, 10), (13, 1), (40, 3), (-11, 0), (3, -6) })
        {
            var expected = Picture.Sample(29, 13, 2);
            Paint(expected, picture, x, y, combination);

            string actual = Decode(
                [],
                Jbig2Encoder.Page(0, 29, 13, flags: 4),
                Jbig2Encoder.Segment(1, 39, 1, [], Jbig2Encoder.GenericData(background, 0, 0, 0, combination: 4)),
                Jbig2Encoder.Segment(2, 39, 1, [], Jbig2Encoder.GenericData(picture, x, y, 0, combination: combination)));

            Assert.AreEqual(expected.ToString(), actual);
        }
    }

    [TestMethod]
    public void PageOfUnknownHeight_GrowsByStripes()
    {
        var first = Picture.Sample(12, 9, 1);
        var second = Picture.Sample(12, 5, 2);
        var expected = new Picture(12, 20);
        Paint(expected, first, 0, 0, 4);
        Paint(expected, second, 0, 10, 4);
        for (int x = 0; x < 12; x++)
        {
            foreach (int y in new[] { 9, 15, 16, 17, 18, 19 })
            {
                expected[x, y] = 1;
            }
        }

        string actual = Decode(
            [],
            Jbig2Encoder.Page(0, 12, -1, flags: 4, striping: 0x8000 | 10),
            Jbig2Encoder.Segment(1, 39, 1, [], Jbig2Encoder.GenericData(first, 0, 0, 0, combination: 4)),
            Jbig2Encoder.Segment(2, 50, 1, [], Jbig2Encoder.Int32(9)),
            Jbig2Encoder.Segment(3, 39, 1, [], Jbig2Encoder.GenericData(second, 0, 10, 0, combination: 4)),
            Jbig2Encoder.Segment(4, 50, 1, [], Jbig2Encoder.Int32(19)),
            Jbig2Encoder.Segment(5, 49, 1, [], []));

        Assert.AreEqual(expected.ToString(), actual);
    }

    [TestMethod]
    public void UnknownLength_EndsAtTheMark()
    {
        var picture = Picture.Sample(24, 10, 4);
        byte[] data = Jbig2Encoder.GenericData(picture, 0, 0, 0);
        Jbig2Encoder.Int32(30).CopyTo(data, 4);
        var expected = new Picture(24, 30);
        Paint(expected, picture, 0, 0, 4);
        var corner = Picture.Sample(8, 4, 3);
        Paint(expected, corner, 16, 26, 0);

        string actual = Decode(
            [],
            Jbig2Encoder.Page(0, 24, 30),
            Jbig2Encoder.Segment(1, 38, 1, [], [.. data, .. Jbig2Encoder.Int32(10)], unknownLength: true),
            Jbig2Encoder.Segment(2, 38, 1, [], Jbig2Encoder.GenericData(corner, 16, 26, 0)));

        Assert.AreEqual(expected.ToString(), actual);
    }

    [TestMethod]
    public void UnknownLength_Mmr()
    {
        // The frame of figure H.1 from the MMR data of annex H, cut after 20 of its 44 rows.
        byte[] data = [.. Convert.FromHexString("000000360000002C000000040000000B000126A071CEA7FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF8F0"), 0, 0, .. Jbig2Encoder.Int32(20)];
        var expected = new Picture(64, 56);
        for (int y = 11; y < 31; y++)
        {
            for (int x = 4; x < 58; x++)
            {
                expected[x, y] = y < 13 || x < 6 || x >= 56 ? 1 : 0;
            }
        }

        Assert.AreEqual(expected.ToString(), Decode([], Jbig2Encoder.Page(0, 64, 56), Jbig2Encoder.Segment(1, 38, 1, [], data, unknownLength: true)));
    }

    [TestMethod]
    public void InvalidSegments_AreLeftOut()
    {
        var picture = Picture.Sample(16, 8, 1);
        byte[] page = Jbig2Encoder.Page(0, 16, 8);
        byte[] good = Jbig2Encoder.Segment(1, 38, 1, [], Jbig2Encoder.GenericData(picture, 0, 0, 0));
        byte[] ahead = Jbig2Encoder.Segment(2, 38, 1, [], Jbig2Encoder.GenericData(picture, 0, 0, 1, [(1, 0)]));
        byte[] extended = Jbig2Encoder.GenericData(picture, 0, 0, 0);
        extended[17] |= 0x10;
        byte[][] invalid =
        [
            ahead,
            Jbig2Encoder.Segment(2, 38, 1, [], extended),
            Jbig2Encoder.Segment(2, 38, 1, [], [1, 2, 3]),
            Jbig2Encoder.Segment(2, 38, 1, [], [.. Jbig2Encoder.Region(4, 4, 0, 0, 5), 0, 0, 0, 0]),
            Jbig2Encoder.Segment(2, 13, 1, [], []),
            Jbig2Encoder.Segment(2, 42, 1, [77], [.. Jbig2Encoder.Region(4, 4, 0, 0), 1, 0]),
            Jbig2Encoder.Segment(2, 62, 1, [], [0x80, 0, 0, 0]),
            Jbig2Encoder.Segment(2, 22, 1, [], [.. Jbig2Encoder.Region(4, 4, 0, 0), .. new byte[21]]),
            page,
            [0, 0, 0, 2, 38, 0xA0, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0],
            [0, 0, 0, 2, 38, 0xE0, 0xFF, 0xFF, 0xFF, 1],
            [0, 0, 0, 2],
        ];
        foreach (byte[] segment in invalid)
        {
            Jbig2Bitmap? actual = Jbig2Decoder.Decode(Join(page, good, segment), default, Work(), out bool damaged);

            Assert.IsTrue(damaged);
            Assert.AreEqual(picture.ToString(), Text(actual));
        }

        Assert.IsNull(Jbig2Decoder.Decode(good, default, Work(), out bool withoutPage));
        Assert.IsTrue(withoutPage);
    }

    [TestMethod]
    [Requirement("TR-IMP-010")]
    public void Limits_BoundThePageAndTheWork()
    {
        // A page above four times the limit keeps its first rows.
        var picture = Picture.Sample(32, 40, 1);
        Jbig2Work work = Work(32 * 10 / Jbig2Work.Oversize);
        Jbig2Bitmap? actual = Jbig2Decoder.Decode(
            Join(Jbig2Encoder.Page(0, 32, 40), Jbig2Encoder.Segment(1, 38, 1, [], Jbig2Encoder.GenericData(picture, 0, 0, 0))),
            default,
            work,
            out _);
        Assert.IsTrue(work.IsExceeded);
        Assert.StartsWith(Text(actual), picture.ToString());
        Assert.AreEqual(10, actual!.Height);

        // Regions of any size cost nothing when they are refused, and drawing over and over ends at the budget.
        work = Work();
        actual = Jbig2Decoder.Decode(
            Join(Jbig2Encoder.Page(0, 32, 40), Jbig2Encoder.Segment(1, 36, 1, [], [.. Jbig2Encoder.Region(int.MaxValue, int.MaxValue, 0, 0), 6, 2, 0xFF])),
            default,
            work,
            out bool damaged);
        Assert.IsTrue(work.IsExceeded && damaged);
        Assert.IsNotNull(actual);

        byte[] large = Jbig2Encoder.Segment(1, 38, 1, [], [.. Jbig2Encoder.Region(1000, 1000, 0, 0), 14, 2, 0xFF]);
        work = Work(1000 * 1000);
        _ = Jbig2Decoder.Decode(Join([Jbig2Encoder.Page(0, 1000, 1000), .. Enumerable.Repeat(large, 50)]), default, work, out damaged);
        Assert.IsTrue(work.IsExceeded && damaged);

        // The unknown height with stripes that never end.
        work = Work(1000 / Jbig2Work.Oversize);
        actual = Jbig2Decoder.Decode(
            Join(Jbig2Encoder.Page(0, 10, -1, striping: 0x8005), Jbig2Encoder.Segment(1, 50, 1, [], Jbig2Encoder.Int32(-2))),
            default,
            work,
            out _);
        Assert.AreEqual(100, actual!.Height);
    }

    // A bitmap with one side of zero has no pixels to pay for, so its other side has a limit and a price of its own.
    [TestMethod]
    [Requirement("TR-IMP-010")]
    [DataRow(0L, (long)int.MaxValue)]
    [DataRow((long)int.MaxValue, 0L)]
    [DataRow(1L, 1L << 20)]
    [DataRow(1L << 20, 1L)]
    public void Work_BitmapThatIsOnlyWideOrHigh_IsRefused(long width, long height)
    {
        Jbig2Work work = Work();

        Assert.IsNull(work.Create(width, height));
        Assert.IsTrue(work.IsExceeded);
    }

    [TestMethod]
    [Requirement("TR-IMP-010")]
    public void Work_EmptyBitmaps_AreMadeAndUseUpTheBudget()
    {
        Jbig2Work work = Work();
        int made = 0;
        while (made < 100_000 && work.Create(0, work.MaxSide) is { Area: 0 })
        {
            made++;
        }

        Assert.IsInRange(1, 1_000, made);
        Assert.IsTrue(work.IsExceeded);
    }

    [TestMethod]
    [Requirement("TR-IMP-010")]
    public void Decode_EmptyBitmap_ReadsNoData()
    {
        byte[] contexts = new byte[GenericRegion.ContextCount];
        var decoder = new MqDecoder(new byte[] { 0x84, 0xC7, 0x3B, 0xFC, 0xE1 });

        Jbig2Bitmap? generic = GenericRegion.Decode(decoder, contexts, 0, 1_000, 0, GenericRegion.NominalPixels(0), typicalPrediction: false, null, Work());
        Jbig2Bitmap? refined = RefinementRegion.Decode(decoder, contexts, 1_000, 0, 1, new Jbig2Bitmap(4, 4), 0, 0, [], typicalPrediction: false, Work());

        Assert.AreEqual((0, 1_000), (generic!.Width, generic.Height));
        Assert.AreEqual((1_000, 0), (refined!.Width, refined.Height));
        Assert.IsTrue(contexts.All(static context => context == 0));
    }
}

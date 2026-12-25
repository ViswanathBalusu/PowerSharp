// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using PowerSharp.Graphics.Text;
using PowerSharp.Imaging.Metafiles;
using PowerSharp.Imaging.Tests.Metafiles;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Pict;

/// <summary>
/// Tests of version 2 pictures (T14.11.05). The expected colors follow from "Inside Macintosh: Imaging With QuickDraw": coordinates lie between
/// the pixels, and the pen hangs to the right of and below its position.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-384")]
public sealed class PictTests
{
    private const string White = "FFFFFF";
    private const string Black = "000000";
    private const string Red = "FF0000";
    private const string Green = "00FF00";
    private const string Blue = "0000FF";

    private static MetafileSampler Draw(PictBuilder picture, bool withFonts = false, ImageLimits? limits = null)
    {
        return new MetafileSampler(picture.ToArray(), limits: limits, withFonts: withFonts);
    }

    private static PictBuilder Start(int width = 100, int height = 100)
    {
        return new PictBuilder(width, height);
    }

    // The color at the middle of a unit of the picture whose frame begins at the origin.
    private static string At(MetafileSampler image, float x, float y)
    {
        return image.At((x + 0.5f) / EmfBuilder.PointsPerPixel, (y + 0.5f) / EmfBuilder.PointsPerPixel);
    }

    private static void AssertColors(MetafileSampler image, params (int X, int Y, string Color)[] expected)
    {
        foreach ((int x, int y, string color) in expected)
        {
            Assert.AreEqual(color, At(image, x, y), $"at {x}, {y}");
        }
    }

    private static void AssertClean(MetafileSampler image)
    {
        Assert.IsEmpty(image.Codes, string.Join(", ", image.Codes));
    }

    private static void AssertOnly(string code, MetafileSampler image)
    {
        Assert.AreEqual(code, string.Join(' ', image.Codes));
    }

    [TestMethod]
    [DataRow(0, true)]
    [DataRow(512, true)]
    [DataRow(504, false)]
    public void Frame_WithAndWithoutFileHeader_IsTheSize(int prefix, bool hasSize)
    {
        var picture = new PictBuilder(60, 40, left: 10, top: 20, prefix: prefix, hasSize: hasSize);
        using MetafileSampler image = Draw(picture.Foreground(0xFF0000).Rect(0x31, 10, 20, 20, 30));

        Assert.AreEqual(ImageFormat.Pict, ImageSniffer.DetectFormat(picture.ToArray(hasEnd: false)));
        Assert.AreEqual(new SizeF(60, 40), image.Image.Size);
        AssertColors(image, (0, 0, Red), (9, 9, Red), (10, 9, White), (9, 10, White));
        AssertClean(image);
    }

    [TestMethod]
    public void Header_WithSourceRectangle_ScalesItToTheFrame()
    {
        var picture = new PictBuilder(50, 50, source: (100, 100, 200, 200));
        using MetafileSampler image = Draw(picture.Rect(0x31, 100, 100, 150, 200));

        Assert.AreEqual(new SizeF(50, 50), image.Image.Size);
        AssertColors(image, (0, 0, Black), (24, 49, Black), (25, 0, White));
    }

    [TestMethod]
    public void EmptyFrame_IsRefused()
    {
        ImageDecodeException exception = Assert.ThrowsExactly<ImageDecodeException>(() => Draw(new PictBuilder(0, 40)));

        Assert.AreEqual("PS1402", exception.Code.ToString());
    }

    [TestMethod]
    public void Rectangle_EveryVerb_UsesItsPattern()
    {
        PictBuilder picture = Start().Foreground(0xFF0000).Background(0x00FF00)
            .Op(0x07, 3, 2)
            .Rect(0x30, 10, 10, 30, 30) // Frame,
            .Rect(0x31, 40, 10, 60, 30) // paint,
            .Rect(0x32, 45, 15, 55, 25) // erase,
            .Op(0x3B) // invert the same one,
            .Op(0x0A, 0, 0, 0, 0)
            .Rect(0x34, 70, 10, 90, 30); // and fill with white bits only.
        using MetafileSampler image = Draw(picture);

        // The pen is two wide and three high, inside the rectangle.
        AssertColors(
            image, (9, 9, White), (10, 10, Red), (11, 20, Red), (12, 20, White), (20, 12, Red), (20, 13, White), (28, 20, Red), (29, 29, Red), (30, 30, White));
        AssertColors(image, (42, 12, Red), (50, 20, "FF00FF"), (80, 20, Green));
        AssertClean(image);
    }

    [TestMethod]
    public void Oval_AndRoundRectangle_HaveCurvedCorners()
    {
        PictBuilder picture = Start().Rect(0x51, 0, 0, 40, 20).Op(0x07, 4, 4).Rect(0x50, 0, 30, 40, 70)
            .Op(0x0B, 20, 10).Rect(0x41, 50, 0, 90, 40).Rect(0x40, 50, 50, 90, 90);
        using MetafileSampler image = Draw(picture);

        AssertColors(image, (0, 0, White), (20, 10, Black), (1, 9, Black), (38, 9, Black), (39, 19, White));
        AssertColors(image, (20, 31, Black), (20, 35, White), (2, 50, Black), (6, 50, White), (2, 32, White));

        // The corner is 10 wide and 20 high.
        AssertColors(image, (50, 0, White), (56, 0, Black), (50, 11, Black), (50, 2, White), (70, 20, Black));
        AssertColors(image, (50, 50, White), (52, 70, Black), (56, 70, White), (70, 52, Black));
        AssertClean(image);
    }

    [TestMethod]
    public void Arc_AnglesAreFromTheTopClockwiseInAStretchedCircle()
    {
        // From 0 to 45 degrees of a rectangle that is twice as wide as high: up to its corner.
        PictBuilder picture = Start().Rect(0x61, 0, 0, 80, 40).Words(0, 45).Rect(0x60, 0, 50, 40, 90).Words(90, 180);
        using MetafileSampler image = Draw(picture);

        AssertColors(image, (45, 5, Black), (41, 18, Black), (60, 9, Black), (62, 11, White), (38, 5, White), (45, 25, White));

        // The pen follows the lower half.
        AssertColors(image, (19, 89, Black), (39, 71, Black), (20, 80, White), (20, 50, White), (0, 71, Black));
        AssertClean(image);
    }

    [TestMethod]
    [DataRow(-90, 90)]
    [DataRow(270, 90)]
    [DataRow(0, -90)]
    public void Arc_NegativeAngles_TurnBack(int start, int sweep)
    {
        using MetafileSampler image = Draw(Start().Rect(0x61, 0, 0, 40, 40).Words(start, sweep));

        AssertColors(image, (12, 12, Black), (28, 12, White), (12, 28, White), (28, 28, White));
    }

    [TestMethod]
    public void Arc_FullTurn_IsAnOval()
    {
        using MetafileSampler image = Draw(Start().Rect(0x61, 0, 0, 40, 40).Words(30, 360).Op(0x6A, 0, 180));

        AssertColors(image, (0, 0, White), (10, 20, Black), (30, 20, White));
    }

    [TestMethod]
    public void Line_FourDirections_CoversWhatThePenSweeps()
    {
        PictBuilder picture = Start().Op(0x07, 2, 4)
            .Op(0x20, 10, 10, 10, 30) // To the right,
            .Op(0x21, 30, 30) // down from there,
            .Op(0x23).Bytes(unchecked((byte)-20), 0) // back to the left,
            .Op(0x22, 60, 10).Bytes(20, unchecked((byte)-20)); // and up at an angle.
        using MetafileSampler image = Draw(picture);

        AssertColors(image, (9, 10, White), (10, 9, White), (10, 10, Black), (33, 11, Black), (34, 10, White), (20, 12, White));
        AssertColors(image, (30, 20, Black), (34, 20, White), (10, 31, Black), (9, 31, White), (20, 30, Black));
        AssertColors(image, (10, 60, Black), (33, 40, Black), (22, 50, Black), (10, 50, White), (33, 60, White));
        AssertClean(image);
    }

    [TestMethod]
    public void PenWithoutSize_DrawsNothing()
    {
        using MetafileSampler image = Draw(Start().Op(0x07, 0, 0).Op(0x20, 10, 10, 10, 30).Rect(0x30, 40, 40, 60, 60));

        AssertColors(image, (10, 10, White), (40, 40, White));
    }

    [TestMethod]
    public void Polygon_CrossedBySelf_IsFilledEvenOdd()
    {
        // Two squares, the second inside the first and with the same direction.
        PictBuilder picture = Start().Op(0x71, 50, 0, 0, 40, 40)
            .Words(0, 0, 0, 40, 40, 40, 40, 0, 0, 0, 10, 10, 10, 30, 30, 30, 30, 10, 10, 10)
            .Foreground(0xFF0000).Op(0x78);
        using MetafileSampler image = Draw(picture);

        AssertColors(image, (5, 20, Black), (20, 20, White), (35, 20, Black), (50, 20, White));
        AssertColors(image, (0, 20, Red), (20, 0, Red), (40, 20, Red), (41, 20, White), (20, 40, Red), (10, 20, Red));
        AssertClean(image);
    }

    [TestMethod]
    public void Region_WithAStep_IsReadByInversionPoints()
    {
        // From 10 to 20 the columns 10 to 30, from 20 to 30 the columns 10 to 20.
        int[] region = [32, 10, 10, 30, 30, 10, 10, 30, 0x7FFF, 20, 20, 30, 0x7FFF, 30, 10, 20, 0x7FFF, 0x7FFF];
        region[0] = region.Length * 2;
        PictBuilder picture = Start().Op(0x81, region).Op(0x07, 2, 2).Foreground(0xFF0000).Op(0x88);
        using MetafileSampler image = Draw(picture);

        AssertColors(image, (15, 15, Black), (25, 14, Black), (15, 25, Black), (25, 25, White), (9, 15, White));
        AssertColors(image, (10, 15, Red), (29, 15, Red), (25, 19, Red), (19, 25, Red), (15, 29, Red), (15, 12, Black));
        AssertClean(image);
    }

    [TestMethod]
    public void Clip_FollowsTheOrigin()
    {
        PictBuilder picture = Start().Op(0x01, 10, 0, 0, 20, 20).Rect(0x31, 0, 0, 100, 100)
            .Op(0x0C, -30, -40).Foreground(0xFF0000).Rect(0x31, 0, 0, 100, 100);
        using MetafileSampler image = Draw(picture);

        AssertColors(image, (19, 19, Black), (20, 19, White), (29, 40, White), (30, 40, Red), (49, 59, Red), (50, 59, White), (49, 60, White));
        AssertClean(image);
    }

    [TestMethod]
    [DataRow(30, White)]
    [DataRow(33, Black)]
    [DataRow(69, "FFFF00")]
    [DataRow(137, "FF00FF")]
    [DataRow(205, Red)]
    [DataRow(273, "00FFFF")]
    [DataRow(341, Green)]
    [DataRow(409, Blue)]
    public void ClassicColors_HaveTheirNames(int value, string expected)
    {
        using MetafileSampler image = Draw(Start().Rect(0x31, 0, 0, 20, 20).Op(0x0E).Longs(value).Rect(0x31, 0, 0, 10, 10));

        AssertColors(image, (5, 5, expected), (15, 15, Black));
    }

    [TestMethod]
    public void Pattern_TakesBothColorsAndBeginsAtTheOrigin()
    {
        PictBuilder picture = Start().Foreground(0xFF0000).Background(0x0000FF).Op(0x09, 0x8040, 0x2010, 0x0804, 0x0201).Rect(0x31, 3, 0, 30, 30);
        using MetafileSampler image = Draw(picture);

        AssertColors(image, (3, 3, Red), (4, 3, Blue), (11, 3, Red), (8, 8, Red), (8, 9, Blue));
        AssertClean(image);
    }

    [TestMethod]
    [DataRow(8, Red, Blue)]
    [DataRow(9, Red, Green)]
    [DataRow(10, "FF00FF", Green)]
    [DataRow(11, Blue, Green)]
    [DataRow(12, Blue, Red)]
    [DataRow(13, Green, Red)]
    [DataRow(14, Green, "FF00FF")]
    [DataRow(15, Green, Blue)]
    public void PenMode_CombinesThePatternWithWhatIsBelow(int mode, string set, string clear)
    {
        // Green is below. The left half of the pattern is set.
        PictBuilder picture = Start().Foreground(0x00FF00).Rect(0x31, 0, 0, 40, 40)
            .Foreground(0xFF0000).Background(0x0000FF).Op(0x09, 0xF0F0, 0xF0F0, 0xF0F0, 0xF0F0).Op(0x08, mode).Rect(0x31, 0, 0, 40, 40);
        using MetafileSampler image = Draw(picture);

        AssertColors(image, (1, 1, set), (6, 1, clear));
        AssertClean(image);
    }

    [TestMethod]
    public void PixelPatterns_AreAColorOrATile()
    {
        PictBuilder picture = Start().Op(0x13, 2, 0, 0, 0, 0, 0x1212, 0x3434, 0x5656).Rect(0x31, 0, 0, 10, 10)
            .Op(0x14, 1, 0, 0, 0, 0).PixelMap(2, 2, 2, 8).ColorTable(isDevice: false, 0xFF0000, 0x0000FF).Bytes(0, 1, 1, 0)
            .Rect(0x34, 20, 0, 30, 10);
        using MetafileSampler image = Draw(picture);

        AssertColors(image, (5, 5, "123456"), (20, 0, Red), (21, 0, Blue), (20, 1, Blue), (21, 1, Red), (28, 4, Red));
        AssertClean(image);
    }

    [TestMethod]
    [DataRow(0, Red, Blue)]
    [DataRow(1, Red, Green)]
    [DataRow(2, "FF00FF", Green)]
    [DataRow(3, Blue, Green)]
    [DataRow(4, Blue, Red)]
    public void Bitmap_OfOneBit_TakesTheColorsAndTheMode(int mode, string set, string clear)
    {
        PictBuilder picture = Start().Foreground(0x00FF00).Rect(0x31, 0, 0, 40, 40).Foreground(0xFF0000).Background(0x0000FF)
            .Op(0x90, 2, 0, 0, 2, 16).Transfer((0, 0, 16, 2), (0, 0, 32, 4), mode).Bytes(0xFF, 0x00, 0x00, 0xFF);
        using MetafileSampler image = Draw(picture);

        AssertColors(image, (1, 1, set), (17, 1, clear), (1, 3, clear), (17, 3, set));
        AssertClean(image);
    }

    [TestMethod]
    public void PackedBitmap_IsUnpackedByRows()
    {
        // 80 pixels: a run of ten bytes, and two bytes and a run of eight.
        PictBuilder picture = Start().Op(0x98, 10, 0, 0, 2, 80).Transfer((0, 0, 80, 2), (10, 10, 90, 12))
            .Bytes(2, 0xF7, 0xFF, 5, 1, 0x0F, 0xF0, 0xF9, 0x00).Rect(0x31, 0, 0, 5, 5);
        using MetafileSampler image = Draw(picture);

        AssertColors(image, (10, 10, Black), (89, 10, Black), (13, 11, White), (14, 11, Black), (21, 11, Black), (22, 11, White), (9, 10, White), (2, 2, Black));
        AssertClean(image);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void PixelMap_OfTwoBits_TakesItsColorTable(bool isDevice)
    {
        PictBuilder picture = Start().Op(0x98).PixelMap(4, 1, 2, 2).ColorTable(isDevice, 0xFFFFFF, 0xFF0000, 0x00FF00, 0x0000FF)
            .Transfer((0, 0, 4, 1), (0, 0, 40, 10)).Bytes(0b00_01_10_11, 0);
        using MetafileSampler image = Draw(picture);

        AssertColors(image, (5, 5, White), (15, 5, Red), (25, 5, Green), (35, 5, Blue));
        AssertClean(image);
    }

    [TestMethod]
    public void PixelMap_PartWithMaskRegion_IsPlacedAndClipped()
    {
        // The right half of the image, below a region that leaves out its last ten columns.
        PictBuilder picture = Start().Op(0x91).PixelMap(2, 1, 2, 8).ColorTable(isDevice: false, 0xFF0000, 0x0000FF)
            .Transfer((1, 0, 2, 1), (20, 20, 60, 60)).Words(10, 0, 0, 100, 50).Bytes(0, 1);
        using MetafileSampler image = Draw(picture);

        AssertColors(image, (19, 30, White), (20, 20, Blue), (49, 59, Blue), (50, 30, White));
        AssertClean(image);
    }

    [TestMethod]
    public void DirectPixels_OfSixteenBits_AreUnpackedByWords()
    {
        PictBuilder picture = Start().Op(0x9A).Longs(0xFF).PixelMap(6, 1, 12, 16, components: 3)
            .Transfer((0, 0, 6, 1), (0, 0, 60, 10)).Bytes(8, 0xFD, 0x7C, 0x00, 1, 0x03, 0xE0, 0x00, 0x1F).Rect(0x31, 0, 20, 5, 25);
        using MetafileSampler image = Draw(picture);

        AssertColors(image, (5, 5, Red), (35, 5, Red), (45, 5, Green), (55, 5, Blue), (2, 22, Black));
        AssertClean(image);
    }

    [TestMethod]
    [DataRow(3)]
    [DataRow(4)]
    public void DirectPixels_OfThirtyTwoBits_AreUnpackedByComponents(int components)
    {
        byte[] planes = [0x12, 0xFF, 0x34, 0x00, 0x56, 0x80];
        byte[] row = components == 4 ? [0, 0, .. planes] : planes;
        PictBuilder picture = Start().Op(0x9A).Longs(0xFF).PixelMap(2, 1, 8, 32, packing: 4, components: components)
            .Transfer((0, 0, 2, 1), (0, 0, 20, 10)).Bytes((byte)(row.Length + 1), (byte)(row.Length - 1)).Bytes(row).Rect(0x31, 0, 20, 5, 25);
        using MetafileSampler image = Draw(picture);

        AssertColors(image, (5, 5, "123456"), (15, 5, "FF0080"), (2, 22, Black));
        AssertClean(image);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void DirectPixels_WithoutPacking_AreReadAsTheyAre(int packing)
    {
        byte[] pixels = packing == 1 ? [0, 0x12, 0x34, 0x56, 0, 0xFF, 0, 0x80] : [0x12, 0x34, 0x56, 0xFF, 0, 0x80];
        PictBuilder picture = Start().Op(0x9A).Longs(0xFF).PixelMap(2, 1, 8, 32, packing, components: 3).Transfer((0, 0, 2, 1), (0, 0, 20, 10)).Bytes(pixels);
        using MetafileSampler image = Draw(picture);

        AssertColors(image, (5, 5, "123456"), (15, 5, "FF0080"));
        AssertClean(image);
    }

    [TestMethod]
    public void TransparentMode_LeavesOutTheBackgroundColor()
    {
        PictBuilder picture = Start().Foreground(0x00FF00).Rect(0x31, 0, 0, 40, 40).Background(0xFF0000)
            .Op(0x98).PixelMap(2, 1, 2, 8).ColorTable(isDevice: false, 0xFF0000, 0x0000FF).Transfer((0, 0, 2, 1), (0, 0, 20, 10), 36).Bytes(0, 1);
        using MetafileSampler image = Draw(picture);

        AssertColors(image, (5, 5, Green), (15, 5, Blue));
        AssertClean(image);
    }

    [TestMethod]
    public void CompressedImage_OfJpeg_IsPlacedByItsMatrix()
    {
        using MetafileSampler image = Draw(Start().Op(0x8200).Compressed(Jpeg(0xFF0000), 2, 1, 20, 30).Rect(0x31, 0, 0, 5, 5));

        // 16 by 8 pixels, twice as wide.
        Assert.AreEqual(White, At(image, 19, 32));
        Assert.StartsWith("F", At(image, 21, 31));
        Assert.StartsWith("F", At(image, 50, 36));
        Assert.AreEqual(White, At(image, 53, 32));
        Assert.AreEqual(White, At(image, 30, 39));
        AssertColors(image, (2, 2, Black));
        AssertClean(image);
    }

    [TestMethod]
    public void CompressedImage_OfAnotherCodec_IsReportedAndSkipped()
    {
        using MetafileSampler image = Draw(Start().Op(0x8200).Compressed([1, 2, 3, 4], 1, 1, 0, 0).Op(0x8200).Compressed([1, 2, 3, 4], 1, 1, 0, 0).Rect(0x31, 0, 0, 5, 5));

        AssertColors(image, (2, 2, Black));
        AssertOnly("PS1404", image);
    }

    [TestMethod]
    public void Text_StandsOnItsBaselineAndMovesFromTheTextBefore()
    {
        PictBuilder picture = Start().Op(0x2C, 8, 300).Bytes(5, (byte)'A', (byte)'r', (byte)'i', (byte)'a', (byte)'l').Op(0x0D, 20)
            .Text(0x28, "Hx", 30, 10)
            .Op(0x29).Bytes(15, 1, (byte)'y')
            .Op(0x2A).Bytes(25, 1, (byte)'z')
            .Op(0x2B).Bytes(5, 6, 1, (byte)'w');
        using MetafileSampler image = Draw(picture, withFonts: true);

        List<(GlyphRun Run, Matrix3x2 Matrix)> runs = image.Runs;
        Assert.AreEqual("Hx y z w", string.Join(' ', runs.Select(static run => run.Run.SourceText)));
        Assert.AreEqual(20f, runs[0].Run.EmSize);
        Vector2[] expected = [new(10, 30), new(25, 30), new(25, 55), new(30, 61)];
        for (int i = 0; i < expected.Length; i++)
        {
            Vector2 origin = Vector2.Transform(new Vector2(runs[i].Run.Origin.X, runs[i].Run.Origin.Y), runs[i].Matrix) * EmfBuilder.PointsPerPixel;
            Assert.AreEqual(expected[i].X, origin.X, 0.01f);
            Assert.AreEqual(expected[i].Y, origin.Y, 0.01f);
        }

        AssertClean(image);
    }

    [TestMethod]
    public void Text_RatioAndUnderline_ChangeTheRun()
    {
        PictBuilder picture = Start().Op(0x03, 21).Op(0x04).Bytes(4).Op(0x0D, 10).Op(0x10, 3, 2, 1, 1).Text(0x28, "H", 50, 10);
        using MetafileSampler image = Draw(picture, withFonts: true);

        (GlyphRun run, Matrix3x2 matrix) = image.Runs.Single();
        Assert.AreEqual(30f, run.EmSize);
        Assert.AreEqual(2f / 3f, matrix.M11 / matrix.M22, 0.001f);
        Assert.IsTrue(Enumerable.Range(50, 12).Any(y => At(image, 12, y) == Black), "The line is under the baseline.");
    }

    [TestMethod]
    [DataRow(0x0000, 0)]
    [DataRow(0x001C, 0)]
    [DataRow(0x001E, 0)]
    [DataRow(0x0015, 2)]
    [DataRow(0x001D, 6)]
    [DataRow(0x001F, 6)]
    [DataRow(0x00A0, 2)]
    [DataRow(0x0C00, 24)]
    public void SilentOpcodes_AreSkippedByTheirLength(int opcode, int bytes)
    {
        using MetafileSampler image = Draw(Start().Op(opcode).Bytes(new byte[bytes]).Rect(0x31, 0, 0, 10, 10));

        AssertColors(image, (5, 5, Black));
        AssertClean(image);
    }

    // The length that the format gives to each reserved opcode; data of a stated length has three bytes here.
    [TestMethod]
    [DataRow(0x0017, 0, 0)]
    [DataRow(0x0024, 2, 3)]
    [DataRow(0x002F, 2, 3)]
    [DataRow(0x0035, 8, 0)]
    [DataRow(0x003D, 0, 0)]
    [DataRow(0x0065, 12, 0)]
    [DataRow(0x006D, 4, 0)]
    [DataRow(0x0092, 2, 3)]
    [DataRow(0x00A2, 2, 3)]
    [DataRow(0x00B0, 0, 0)]
    [DataRow(0x00D0, 4, 3)]
    [DataRow(0x0100, 2, 0)]
    [DataRow(0x0200, 4, 0)]
    [DataRow(0x7F00, 254, 0)]
    [DataRow(0x8000, 0, 0)]
    [DataRow(0x8100, 4, 3)]
    [DataRow(0x8201, 4, 3)]
    public void OtherOpcodes_AreReportedOnceAndSkipped(int opcode, int fixedBytes, int data)
    {
        PictBuilder picture = Start();
        for (int i = 0; i < 2; i++)
        {
            byte[] bytes = new byte[fixedBytes + data];
            if (data != 0)
            {
                bytes[fixedBytes - 1] = (byte)data;
            }

            _ = picture.Op(opcode).Bytes(bytes);
        }

        using MetafileSampler image = Draw(picture.Rect(0x31, 0, 0, 10, 10));

        AssertColors(image, (5, 5, Black));
        AssertOnly("PS1404", image);
    }

    [TestMethod]
    public void Comments_AreSkipped()
    {
        using MetafileSampler image = Draw(Start().Op(0xA1, 100, 3).Bytes(1, 2, 3).Rect(0x31, 0, 0, 10, 10));

        AssertColors(image, (5, 5, Black));
        AssertClean(image);
    }

    [TestMethod]
    public void MissingEnd_KeepsWhatIsDrawn()
    {
        using var image = new MetafileSampler(Start().Rect(0x31, 0, 0, 10, 10).ToArray(hasEnd: false));

        AssertColors(image, (5, 5, Black));
        AssertOnly("PS1408", image);
    }

    [TestMethod]
    [Requirement("FR-IMG-702")]
    public void Truncated_AtEveryLength_NeverFails()
    {
        PictBuilder builder = Everything();
        byte[] picture = builder.ToArray();
        for (int length = builder.VersionOffset + 4; length < picture.Length; length++)
        {
            using var image = new MetafileSampler(picture[..length], withFonts: true);
            Assert.Contains("PS1408", image.Codes, $"{length} bytes");
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-702")]
    public void Damaged_AnyByte_NeverFails()
    {
        PictBuilder builder = Everything();
        byte[] picture = builder.ToArray();
        ImageLimits limits = ImageLimits.Default with { MaxPixels = 1 << 20 };
        for (int at = builder.VersionOffset + 4; at < picture.Length; at++)
        {
            foreach (byte value in (byte[])[0x00, 0x7F, 0x80, 0xFF])
            {
                byte[] damaged = [.. picture];
                damaged[at] = value;
                using var image = new MetafileSampler(damaged, limits: limits, withFonts: true);
                Assert.AreEqual(new SizeF(100, 100), image.Image.Size);
            }
        }
    }

    [TestMethod]
    public void Region_WithoutLines_IsDamaged()
    {
        using MetafileSampler image = Draw(Start().Op(0x81, 4, 0).Rect(0x31, 0, 0, 10, 10));

        AssertOnly("PS1408", image);
        AssertColors(image, (5, 5, White));
    }

    [TestMethod]
    [Requirement("FR-IMG-700")]
    public void RecordLimit_StopsThePlayback()
    {
        PictBuilder picture = Start();
        for (int i = 0; i < 20; i++)
        {
            _ = picture.Rect(0x31, i, 0, i + 1, 10);
        }

        using MetafileSampler image = Draw(picture, limits: ImageLimits.Default with { MaxMetafileRecords = 10 });

        // The header is a record too.
        AssertColors(image, (8, 5, Black), (9, 5, White));
        Assert.HasCount(1, image.Codes);
    }

    [TestMethod]
    [Requirement("FR-IMG-700")]
    public void PixelLimit_LeavesOutTheImageAndGoesOn()
    {
        PictBuilder picture = Start().Op(0x90, 2, 0, 0, 2, 16).Transfer((0, 0, 16, 2), (0, 0, 32, 4)).Bytes(0xFF, 0xFF, 0xFF, 0xFF).Rect(0x31, 50, 50, 60, 60);
        using MetafileSampler image = Draw(picture, limits: ImageLimits.Default with { MaxPixels = 31 });

        AssertColors(image, (1, 1, White), (55, 55, Black));
        Assert.HasCount(1, image.Codes);
    }

    [TestMethod]
    public void Bitmap_LargerThanItsData_IsRefusedBeforeItIsAllocated()
    {
        using MetafileSampler image = Draw(Start().Op(0x98, 1024, 0, 0, 8192, 8192).Transfer((0, 0, 8192, 8192), (0, 0, 100, 100)).Bytes(new byte[64]));

        AssertOnly("PS1408", image);
    }

    [TestMethod]
    [Requirement("FR-IMG-704")]
    public void Cancelled_Throws()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => MetafileInterpreter.Interpret(Start().ToArray(), new MetafileOptions(), source.Token));
    }

    [TestMethod]
    [Requirement("RR-IMG-002")]
    public void SameData_GivesTheSameCommands()
    {
        byte[] picture = Everything().ToArray();
        using var first = new MetafileSampler(picture, withFonts: true);
        using var second = new MetafileSampler(picture, withFonts: true);

        Assert.AreEqual(first.Image.Content.Commands.Length, second.Image.Content.Commands.Length);
        Assert.IsTrue(first.Image.Content.Commands.SequenceEqual(second.Image.Content.Commands));
    }

    // One of each kind of opcode, none of which is reported.
    private static PictBuilder Everything()
    {
        return Start().Op(0x01, 10, 0, 0, 100, 100).Op(0x07, 2, 2).Op(0x0B, 4, 4).Op(0x0C, 1, 1)
            .Op(0x2C, 8, 300).Bytes(5, (byte)'A', (byte)'r', (byte)'i', (byte)'a', (byte)'l').Op(0x0D, 20).Text(0x28, "Hx", 30, 10)
            .Rect(0x30, 0, 0, 10, 10).Rect(0x40, 0, 0, 10, 10).Rect(0x50, 0, 0, 10, 10).Rect(0x60, 0, 0, 10, 10).Words(0, 90)
            .Op(0x70, 18, 0, 0, 9, 9, 0, 0, 9, 9)
            .Op(0x81, 28, 0, 0, 9, 9, 0, 0, 9, 0x7FFF, 9, 0, 9, 0x7FFF, 0x7FFF)
            .Op(0x20, 0, 0, 9, 9)
            .Op(0x13, 1, 0, 0, 0, 0).PixelMap(2, 2, 2, 8).ColorTable(isDevice: false, 0xFF0000, 0x0000FF).Bytes(0, 1, 1, 0)
            .Op(0x98, 10, 0, 0, 1, 80).Transfer((0, 0, 80, 1), (10, 10, 90, 12)).Bytes(2, 0xF7, 0xFF)
            .Op(0x9A).Longs(0xFF).PixelMap(6, 1, 12, 16, components: 3).Transfer((0, 0, 6, 1), (0, 0, 60, 10)).Bytes(8, 0xFD, 0x7C, 0x00, 1, 0x03, 0xE0, 0x00, 0x1F)
            .Op(0x8200).Compressed(Jpeg(0x0000FF), 1, 1, 20, 30);
    }

    private static byte[] Jpeg(int rgb)
    {
        using var image = RasterImage.Create(16, 8, PixelFormat.Rgb24);
        for (int y = 0; y < image.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < image.Width * 3; x += 3)
            {
                row[x] = (byte)(rgb >> 16);
                row[x + 1] = (byte)(rgb >> 8);
                row[x + 2] = (byte)rgb;
            }
        }

        using var stream = new MemoryStream();
        image.Encode(stream, new JpegEncoderOptions { Quality = 95 });
        return stream.ToArray();
    }

    // The form in which the reader of PPT files keeps a PICT: the header of the blip in front of the picture, which is compressed or not.
    [TestMethod]
    [Requirement("FR-PPT-175")]
    [DataRow(true)]
    [DataRow(false)]
    public void PictureOfABinaryFile_IsDrawnFromBehindItsHeader(bool isCompressed)
    {
        byte[] picture = PaintedPicture();
        byte[] blip = WithBlipHeader(picture, isCompressed);

        Assert.AreEqual(ImageFormat.Pict, ImageSniffer.DetectFormat(blip));
        Assert.IsTrue(ImageSniffer.TryIdentify(blip, out ImageInfo? info));
        Assert.AreEqual(new SizeF(72, 36), info.VectorSizePoints);
        using var image = new MetafileSampler(blip);
        AssertColors(image, (15, 15, Black), (50, 50, White));
        AssertClean(image);
    }

    [TestMethod]
    [Requirement("FR-PPT-175")]
    public void PictureOfABinaryFile_ThatIsDamaged_IsRefused()
    {
        byte[] damaged = WithBlipHeader(PaintedPicture(), isCompressed: true);
        damaged.AsSpan(40).Fill(0xFF);
        byte[] smaller = WithBlipHeader(PaintedPicture(), isCompressed: true);
        smaller[0]--;

        foreach (byte[] blip in (byte[][])[damaged, smaller])
        {
            _ = Assert.ThrowsExactly<ImageDecodeException>(() => MetafileInterpreter.Interpret(blip, new MetafileOptions()));
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-170")]
    public void HeaderOfABinaryFile_IsRecognizedAsAWhole()
    {
        byte[] blip = WithBlipHeader(PaintedPicture(), isCompressed: true);
        foreach ((int offset, byte value) in ((int, byte)[])[(33, 0), (32, 1), (12, 0), (34, 0x79), (35, 0x9D)])
        {
            byte[] other = [.. blip];
            other[offset] = value;
            if (offset == 12)
            {
                other.AsSpan(12, 4).Clear();
            }

            Assert.AreEqual(ImageFormat.Unknown, ImageSniffer.DetectFormat(other), $"at {offset}");
        }

        Assert.AreEqual(ImageFormat.Unknown, ImageSniffer.DetectFormat(blip.AsSpan(0, 40)));
    }

    // A black square of 20 units at 10, 10: paintRect.
    private static byte[] PaintedPicture()
    {
        return Start().Rect(0x31, 10, 10, 30, 30).ToArray();
    }

    // OfficeArtMetafileHeader ([MS-ODRAW] 2.2.31): the size, the bounds, the size to draw in, the stored size, the compression and the filter.
    private static byte[] WithBlipHeader(byte[] picture, bool isCompressed)
    {
        byte[] stored = picture;
        if (isCompressed)
        {
            using var output = new MemoryStream();
            using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
            {
                zlib.Write(picture);
            }

            stored = output.ToArray();
        }

        byte[] header = new byte[34];
        foreach ((int offset, int value) in ((int, int)[])[(0, picture.Length), (12, 100), (16, 100), (20, 914_400), (24, 457_200), (28, stored.Length)])
        {
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(offset), value);
        }

        header[32] = (byte)(isCompressed ? 0 : 0xFE);
        header[33] = 0xFE;
        return [.. header, .. stored];
    }
}

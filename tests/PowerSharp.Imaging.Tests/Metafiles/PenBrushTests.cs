// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Paths;
using PowerSharp.Imaging.Metafiles;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Metafiles;

/// <summary>
/// Tests of GDI pens and brushes (T14.05.02, spec 14 section 6.7.3). The lengths of dashes and the hatch tiles were measured with GDI, because
/// [MS-EMF] only names them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-396")]
[Requirement("FR-IMG-397")]
[Requirement("RR-IMG-003")]
[Requirement("RR-IMG-005")]
[Requirement("RR-IMG-006")]
public sealed class PenBrushTests
{
    private const int Red = 0x0000FF;
    private const int Blue = 0xFF0000;
    private const int Geometric = 0x10000;
    private const int FlatCap = 0x200;

    private static StrokeStyle StrokeOf(MetafileSampler image)
    {
        Assert.AreEqual(1, image.Image.Content.Resources.StrokeCount, DisplayListTextWriter.ToText(image.Image.Content));
        foreach (Graphics.Commands.Command command in image.Image.Content.Commands)
        {
            if (command.Opcode == Graphics.Commands.Opcode.StrokePath)
            {
                return image.Image.Content.Resources.Strokes[command.AsStrokePath().Stroke];
            }
        }

        Assert.Fail("No stroke.");
        return StrokeStyle.Hairline;
    }

    private static EmfBuilder ExtendedPen(int style, int width, params int[] pattern)
    {
        return new EmfBuilder().Record(95, 1, 0, 0, 0, 0, style, width, 0, Red, 0, pattern.Length, pattern).Select(1);
    }

    private static EmfBuilder InvertRegion(EmfBuilder builder)
    {
        byte[] region = EmfBuilder.Region(90, 90, 95, 95);
        return builder.Record(73, 0, 0, 0, 0, region.Length, region);
    }

    private static string Numbers(ReadOnlySpan<float> values)
    {
        return string.Join(' ', values.ToArray().Select(v => MathF.Round(v, 2).ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    [TestMethod]
    [DataRow(0, "", "")]
    [DataRow(1, "3 1", "18 6")]
    [DataRow(2, "1 1", "3 3")]
    [DataRow(3, "3 1 1 1", "9 6 3 6")]
    [DataRow(4, "3 1 1 1 1 1", "9 3 3 3 3 3")]
    public void CosmeticPen_IsAHairlineWithDashesInPixels(int style, string dashes, string likeGdi)
    {
        // An inverted region makes PowerPoint draw the file as GDI does.
        using var smooth = new MetafileSampler(new EmfBuilder().Record(18, 1).Pen(1, style, 0, Red).Record(27, 0, 50).Record(54, 100, 50).ToArray());
        using var other = new MetafileSampler(InvertRegion(new EmfBuilder().Record(18, 1).Pen(1, style, 0, Red).Record(27, 0, 50).Record(54, 100, 50)).ToArray());
        Assert.IsTrue(StrokeOf(smooth).IsHairline);
        Assert.AreEqual(dashes, Numbers(StrokeOf(smooth).DashArray));
        Assert.AreEqual(likeGdi, Numbers(StrokeOf(other).DashArray));
    }

    /// <summary>Hatches and thin dashes keep the size that the caller gives; wide lines are part of the picture.</summary>
    [TestMethod]
    public void PixelSize_IsThatOfCellsAndThinDashes()
    {
        byte[] data = new EmfBuilder().Record(18, 1).Pen(1, 1, 0, Red).Record(27, 0, 90).Record(54, 100, 90).NoPen().Brush(2, Red, 2, 0).Rectangle(0, 0, 100, 80).ToArray();
        using var image = new MetafileSampler(data, pixelSize: new SizeF(EmfBuilder.PointsPerPixel * 2, EmfBuilder.PointsPerPixel * 2));
        Assert.AreEqual("6 2", Numbers(StrokeOf(image).DashArray));

        // The line is the first row of the tile, here from 0 to 2, and comes back after 16.
        Assert.AreEqual("FF0000 FF0000 FFFFFF FFFFFF FF0000", $"{image.At(4, 0.5f)} {image.At(4, 1.5f)} {image.At(4, 2.5f)} {image.At(4, 15.5f)} {image.At(4, 16.5f)}");
    }

    [TestMethod]
    [DataRow(0f)]
    [DataRow(-1f)]
    [DataRow(float.NaN)]
    [DataRow(float.PositiveInfinity)]
    public void PixelSize_HasToBeAPositiveNumber(float width)
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MetafileOptions { PixelSize = new SizeF(width, 1) });
    }

    /// <summary>Measured in PowerPoint: these records change how it draws the whole file, the others leave the joins of simple pens mitered.</summary>
    [TestMethod]
    [Requirement("TR-IMG-010")]
    [DataRow("none", StrokeJoin.Miter)]
    [DataRow("copied bitmap", StrokeJoin.Miter)]
    [DataRow("inverted pattern", StrokeJoin.Miter)]
    [DataRow("copy pen", StrokeJoin.Miter)]
    [DataRow("text", StrokeJoin.Round)]
    [DataRow("combined bitmap", StrokeJoin.Round)]
    [DataRow("raster operation", StrokeJoin.Round)]
    [DataRow("inverted region", StrokeJoin.Round)]
    public void JoinsOfSimplePens_FollowTheOtherRecords(string record, StrokeJoin expected)
    {
        int[] place = [0, 0, 2, 2];
        byte[] header = EmfBuilder.Header(2, 2, 32);
        byte[] bits = EmfBuilder.Bytes(EmfBuilder.Pixels(2, 1, 2, 3, 4));
        EmfBuilder builder = new EmfBuilder().Pen(1, 0, 10, Red).Bounded(3, 4, 20, 20, 80, 20, 80, 80, 20, 80);
        builder = record switch
        {
            "copied bitmap" => builder.StretchDibits(place, place, header, bits),
            "combined bitmap" => builder.StretchDibits(place, place, header, bits, 0x008800C6),
            "inverted pattern" => builder.Blt(76, place, 0x005A0049, place, null, null),
            "copy pen" => builder.Record(20, 13),
            "raster operation" => builder.Record(20, 7),
            "text" => builder.Text(5, 5, "a"),
            "inverted region" => InvertRegion(builder),
            _ => builder,
        };
        using var image = new MetafileSampler(builder.ToArray());
        Assert.AreEqual(expected, StrokeOf(image).Join);
    }

    [TestMethod]
    [DataRow(1, "9 3")]
    [DataRow(2, "3 3")]
    [DataRow(3, "9 3 3 3")]
    [DataRow(4, "9 3 3 3 3 3")]
    public void GeometricPen_HasDashesInWidths(int style, string dashes)
    {
        using var image = new MetafileSampler(ExtendedPen(Geometric | FlatCap | style, 3).Record(27, 0, 50).Record(54, 100, 50).ToArray());
        StrokeStyle stroke = StrokeOf(image);
        Assert.AreEqual(3f, stroke.Width);
        Assert.AreEqual(dashes, Numbers(stroke.DashArray));
    }

    [TestMethod]
    public void RoundEndsOfDashes_AreInsideTheirLength()
    {
        // Dash 3, gap 1 widths of 3: the line without its ends is 9 - 3 long, the gap between the lines 3 + 3.
        using var image = new MetafileSampler(ExtendedPen(Geometric | 1, 3).Record(27, 0, 50).Record(54, 100, 50).ToArray());
        Assert.AreEqual("6 6", Numbers(StrokeOf(image).DashArray));
        Assert.AreEqual(StrokeCap.Round, StrokeOf(image).Cap);
    }

    [TestMethod]
    [DataRow(0x000, 0x0000, StrokeCap.Round, StrokeJoin.Round)]
    [DataRow(0x100, 0x1000, StrokeCap.Square, StrokeJoin.Bevel)]
    [DataRow(0x200, 0x2000, StrokeCap.Flat, StrokeJoin.Miter)]
    public void CapsAndJoins(int cap, int join, StrokeCap expectedCap, StrokeJoin expectedJoin)
    {
        using var image = new MetafileSampler(ExtendedPen(Geometric | cap | join, 5).Record(58, 4).Record(27, 0, 50).Record(54, 100, 50).ToArray());
        Assert.AreEqual(expectedCap, StrokeOf(image).Cap);
        Assert.AreEqual(expectedJoin, StrokeOf(image).Join);
    }

    [TestMethod]
    public void UserStyle_TakesTheEntries()
    {
        using var image = new MetafileSampler(ExtendedPen(Geometric | FlatCap | 7, 2, 10, 4, 2, 4).Record(27, 0, 50).Record(54, 100, 50).ToArray());
        Assert.AreEqual("10 4 2 4", Numbers(StrokeOf(image).DashArray));
    }

    [TestMethod]
    public void WidePen_OfTheSimpleKind_IsSolid()
    {
        using var image = new MetafileSampler(new EmfBuilder().Pen(1, 1, 5, Red).Record(27, 0, 50).Record(54, 100, 50).ToArray());
        Assert.IsFalse(StrokeOf(image).IsDashed);
    }

    [TestMethod]
    public void GeometricPen_IsStrokedInPageSpace()
    {
        // The page is 4 times as wide as high, so a vertical line of 10 units is 20 pixels wide and a horizontal one 5 pixels.
        EmfBuilder builder = new EmfBuilder().Record(17, 8).Record(9, 100, 100).Record(11, 200, 50).Pen(1, 0, 10, Red);
        using var image = new MetafileSampler(builder.Record(27, 25, 0).Record(54, 25, 200).ToArray());
        Assert.AreEqual("FF0000", image.At(41, 50));
        Assert.AreEqual("FF0000", image.At(59, 50));
        Assert.AreEqual("FFFFFF", image.At(39, 50));
        Assert.AreEqual("FFFFFF", image.At(61, 50));
    }

    [TestMethod]
    public void InsideFramePen_StaysInTheBoxWhereGdiDraws()
    {
        using var smooth = new MetafileSampler(new EmfBuilder().Pen(1, 6, 10, Red).Rectangle(20, 20, 80, 80).ToArray());
        Assert.AreEqual("FF0000", smooth.At(15.5f, 50));
        Assert.AreEqual("FFFFFF", smooth.At(25.5f, 50));

        using var image = new MetafileSampler(InvertRegion(new EmfBuilder().Pen(1, 6, 10, Red).Rectangle(20, 20, 80, 80)).ToArray());
        Assert.AreEqual("FFFFFF", image.At(19.5f, 50));
        Assert.AreEqual("FF0000", image.At(20.5f, 50));
        Assert.AreEqual("FF0000", image.At(29.5f, 50));
        Assert.AreEqual("FFFFFF", image.At(30.5f, 50));
    }

    [TestMethod]
    [Requirement("TR-IMG-010")]
    public void CornersOfRectangles_AreMitersForSimplePensOnly()
    {
        using var simple = new MetafileSampler(new EmfBuilder().Pen(1, 0, 10, Red).Rectangle(20, 20, 80, 80).ToArray());
        Assert.AreEqual(StrokeJoin.Miter, StrokeOf(simple).Join);
        Assert.AreEqual("FF0000", simple.At(15.5f, 15.5f));

        // Where GDI draws, the other joins of the same pen are round, and so are those of an extended pen.
        using var polygon = new MetafileSampler(
            InvertRegion(new EmfBuilder().Pen(1, 0, 10, Red).Bounded(3, 4, 20, 20, 80, 20, 80, 80, 20, 80)).ToArray());
        Assert.AreEqual(StrokeJoin.Round, StrokeOf(polygon).Join);
        using var extended = new MetafileSampler(ExtendedPen(Geometric, 10).Rectangle(20, 20, 80, 80).ToArray());
        Assert.AreEqual(StrokeJoin.Round, StrokeOf(extended).Join);
    }

    // Rows from the top, a set bit is a pixel of the line; bit 7 is on the left.
    [TestMethod]
    [DataRow(0, 0x000000FF00000000UL)]
    [DataRow(1, 0x0808080808080808UL)]
    [DataRow(2, 0x8040201008040201UL)]
    [DataRow(3, 0x0102040810204080UL)]
    [DataRow(4, 0x080808FF08080808UL)]
    [DataRow(5, 0x8142241818244281UL)]
    public void Hatches_InBothBackgroundModes(int hatch, ulong rows)
    {
        foreach (bool opaque in new[] { true, false })
        {
            byte[] data = InvertRegion(new EmfBuilder().Record(18, opaque ? 2 : 1).Record(25, Blue).NoPen().Brush(1, Red, 2, hatch).Rectangle(0, 0, 100, 100)).ToArray();
            using var image = new MetafileSampler(data);
            for (int i = 0; i < 64; i++)
            {
                bool line = ((rows >> (63 - i)) & 1) != 0;
                Assert.AreEqual(line ? "FF0000" : opaque ? "0000FF" : "FFFFFF", image.At(16 + (i % 8) + 0.5f, 24 + (i / 8) + 0.5f), $"{i % 8}, {i / 8}");
            }
        }
    }

    /// <summary>Measured in PowerPoint: without a record that needs GDI, the line is the first row or column, and diagonals are soft.</summary>
    [TestMethod]
    public void Hatches_OfSmoothFilesAreThoseOfGdiPlus()
    {
        static MetafileSampler Hatch(int hatch)
        {
            return new MetafileSampler(new EmfBuilder().Record(18, 1).NoPen().Brush(1, Red, 2, hatch).Rectangle(0, 0, 100, 100).ToArray());
        }

        using MetafileSampler horizontal = Hatch(0);
        Assert.AreEqual("FF0000 FFFFFF", $"{horizontal.At(20.5f, 16.5f)} {horizontal.At(20.5f, 19.5f)}");
        using MetafileSampler vertical = Hatch(1);
        Assert.AreEqual("FF0000 FFFFFF", $"{vertical.At(16.5f, 20.5f)} {vertical.At(20.5f, 20.5f)}");

        // 234 / 255 of red over white on the line, 64 / 255 beside it: 255 - 234 = 0x15 and 255 - 64 = 0xBF.
        using MetafileSampler diagonal = Hatch(2);
        Assert.AreEqual("FF1515 FFBFBF FFFFFF", $"{diagonal.At(18.5f, 18.5f)} {diagonal.At(19.5f, 18.5f)} {diagonal.At(20.5f, 18.5f)}");
    }

    [TestMethod]
    public void HatchedBrush_StartsAtTheBrushOrigin()
    {
        // The horizontal line of the tile is its first row, here moved by 2.
        using var image = new MetafileSampler(new EmfBuilder().Record(18, 1).NoPen().Brush(1, Red, 2, 0).Record(13, 0, 2).Rectangle(0, 0, 100, 100).ToArray());
        Assert.AreEqual("FF0000", image.At(4, 2.5f));
        Assert.AreEqual("FFFFFF", image.At(4, 0.5f));
    }

    [TestMethod]
    public void DibPatternBrush_RepeatsTheBitmap()
    {
        byte[] header = EmfBuilder.Header(2, 2, 32);
        byte[] bits = EmfBuilder.Bytes(EmfBuilder.Pixels(2, 0xFF0000, 0x00FF00, 0x0000FF, 0xFFFF00));
        byte[] data = new EmfBuilder().Record(94, 1, 0, 32, header.Length, 32 + header.Length, bits.Length, header, bits).Select(1).NoPen().Rectangle(0, 0, 100, 100).ToArray();
        using var image = new MetafileSampler(data);
        Assert.AreEqual("FF0000 00FF00 FF0000", $"{image.At(4.5f, 4.5f)} {image.At(5.5f, 4.5f)} {image.At(6.5f, 6.5f)}");
        Assert.AreEqual("0000FF FFFF00", $"{image.At(4.5f, 5.5f)} {image.At(5.5f, 5.5f)}");
    }

    [TestMethod]
    public void MonochromeBrush_TakesTheTextAndTheBackgroundColor()
    {
        byte[] header = EmfBuilder.Header(8, 1, 1, 0, 0xFFFFFF);
        byte[] data = new EmfBuilder().Record(24, Red).Record(25, Blue)
            .Record(93, 1, 0, 32, header.Length, 32 + header.Length, 4, header, 0xF0).Select(1).NoPen().Rectangle(0, 0, 100, 100).ToArray();
        using var image = new MetafileSampler(data);

        // [MS-EMF] section 2.3.7.4: set bits are the background, clear ones the text color.
        Assert.AreEqual("0000FF", image.At(1.5f, 5));
        Assert.AreEqual("FF0000", image.At(5.5f, 5));
    }
}

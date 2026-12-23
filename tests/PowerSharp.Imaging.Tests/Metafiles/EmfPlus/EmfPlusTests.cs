// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Imaging.Metafiles;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Metafiles.EmfPlus;

/// <summary>
/// Tests of EMF+ playback (T14.05.07, spec 14 section 6.8), with records written by hand from [MS-EMFPLUS] section 2.3. The unit of the page is
/// the pixel, as a video display has it.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-450")]
[Requirement("FR-IMG-451")]
[Requirement("FR-IMG-452")]
[Requirement("FR-IMG-453")]
[Requirement("FR-IMG-454")]
[Requirement("FR-IMG-455")]
[Requirement("FR-IMG-456")]
[Requirement("FR-IMG-457")]
[Requirement("FR-IMG-459")]
[Requirement("FR-IMG-460")]
[Requirement("FR-IMG-461")]
[Requirement("FR-IMG-462")]
[Requirement("RR-IMG-030")]
[Requirement("RR-IMG-032")]
public sealed class EmfPlusTests
{
    private const uint Version = 0xDBC01002;
    private const uint Red = 0xFFFF0000;
    private const uint Blue = 0xFF0000FF;
    private const int Color = 0x8000;

    private const int BrushType = 0x100;
    private const int PenType = 0x200;
    private const int PathType = 0x300;
    private const int RegionType = 0x400;
    private const int ImageType = 0x500;
    private const int FontType = 0x600;

    /// <summary>Writes EMF+ records, all of them in one comment.</summary>
    internal sealed class Builder(bool dual = false)
    {
        private readonly List<byte> _bytes = [];
        private readonly bool _dual = dual;

        internal EmfBuilder Emf { get; init; } = new();

        internal Builder Start()
        {
            return Record(0x4001, _dual ? 1 : 0, Version, 1, 96, 96);
        }

        internal Builder Record(int type, int flags, params object[] values)
        {
            byte[] data = EmfBuilder.Bytes(values);
            int padded = (data.Length + 3) & ~3;
            _bytes.AddRange(EmfBuilder.Bytes((ushort)type, (ushort)flags, 12 + padded, padded, data, new byte[padded - data.Length]));
            return this;
        }

        internal Builder Object(int kindAndIndex, params object[] values)
        {
            return Record(0x4008, kindAndIndex, [Version, .. values]);
        }

        internal Builder Fill(uint color, params float[] box)
        {
            return Record(0x400A, Color, color, 1, box);
        }

        /// <summary>Ends the comment.</summary>
        internal Builder Flush()
        {
            _ = Emf.Comment([.. EmfBuilder.Bytes(0x2B464D45), .. _bytes]);
            _bytes.Clear();
            return this;
        }

        internal byte[] ToArray()
        {
            return Record(0x4002, 0).Flush().Emf.ToArray();
        }
    }

    private static Builder Start()
    {
        return new Builder().Start();
    }

    private static MetafileSampler Play(Builder builder)
    {
        return new MetafileSampler(builder.ToArray());
    }

    // ---- dual files ----

    [TestMethod]
    public void EmfRecords_AreSkipped_ExceptAfterGetDc()
    {
        Builder builder = new Builder(dual: true).Start().Fill(Blue, 0, 0, 50, 50).Flush();
        _ = builder.Emf.NoPen().Brush(1, 0x0000FF).Rectangle(0, 0, 100, 100);
        _ = builder.Record(0x4004, 0).Flush();
        _ = builder.Emf.Rectangle(60, 60, 80, 80);
        byte[] data = builder.ToArray();

        using var image = new MetafileSampler(data);
        Assert.AreEqual("0000FF FFFFFF FF0000", $"{image.At(20, 20)} {image.At(55, 55)} {image.At(70, 70)}");
        using var emf = new MetafileSampler(data, MetafileRecordPreference.Emf);
        Assert.AreEqual("FF0000", emf.At(20, 20));
    }

    [TestMethod]
    public void DamagedObject_InADualFile_FallsBackToTheEmfRecords()
    {
        // The path has more points than data.
        Builder builder = new Builder(dual: true).Start().Fill(Blue, 0, 0, 50, 50).Object(PathType, 1000, 0, 1f).Flush();
        _ = builder.Emf.NoPen().Brush(1, 0x0000FF).Rectangle(0, 0, 100, 100);
        using var image = new MetafileSampler(builder.ToArray());
        CollectionAssert.Contains(image.Codes, "PS1418");
        Assert.AreEqual("FF0000 FF0000", $"{image.At(20, 20)} {image.At(70, 70)}");
    }

    [TestMethod]
    public void DamagedObject_InAnEmfPlusOnlyFile_IsSkipped()
    {
        using MetafileSampler image = Play(Start().Object(PathType, 1000, 0, 1f).Record(0x4014, Color, Red).Fill(Blue, 0, 0, 50, 50));
        CollectionAssert.Contains(image.Codes, "PS1408");
        CollectionAssert.DoesNotContain(image.Codes, "PS1418");
        Assert.AreEqual("0000FF", image.At(20, 20));
    }

    [TestMethod]
    public void ObjectCutIntoRecords_IsPutTogether()
    {
        // As GDI+ writes them: every part has the flag 0x8000 and starts with the size of the whole object.
        byte[] brush = EmfBuilder.Bytes(Version, 0, Red);
        using MetafileSampler image = Play(
            Start().Record(0x4008, 0x8000 | BrushType | 3, 12, brush[..8]).Record(0x4008, 0x8000 | BrushType | 3, 12, brush[8..])
                .Record(0x400A, 0, 3, 1, 0f, 0f, 50f, 50f));
        Assert.AreEqual("FF0000", image.At(20, 20));
        Assert.IsEmpty(image.Codes);
    }

    // ---- brushes ----

    [TestMethod]
    public void SolidBrush_WithOpacity()
    {
        using MetafileSampler image = Play(Start().Fill(0x80FF0000, 0, 0, 50, 50));
        Assert.AreEqual(128 / 255f, image.AlphaAt(20, 20), 1e-3f);
        Assert.AreEqual("FF7F7F", image.At(20, 20));
    }

    [TestMethod]
    public void HatchBrush_HasBothColors()
    {
        // Style 0 is the horizontal line, which GDI+ has in the first row of the tile of 8 x 8.
        using MetafileSampler image = Play(Start().Object(BrushType, 1, 0, Red, Blue).Record(0x400A, 0, 0, 1, 0f, 0f, 50f, 50f));
        string column = string.Concat(Enumerable.Range(16, 8).Select(y => image.At(20.5f, y + 0.5f) == "FF0000" ? "x" : "."));
        Assert.AreEqual(1, column.Count(c => c == 'x'), column);
        Assert.AreEqual("0000FF", image.At(20.5f, 16.5f + ((column.IndexOf('x', StringComparison.Ordinal) + 1) % 8)));
    }

    [TestMethod]
    [DataRow(0, 0.25f)]
    [DataRow(1, 0.75f)]
    [DataRow(4, 1f)]
    public void LinearGradient_RepeatsMirrorsOrStays(int wrap, float blue)
    {
        // From x = 10 to 30; the point 35 is a quarter into the next tile.
        using MetafileSampler image = Play(Start().Object(BrushType, 4, 0, wrap, 10f, 0f, 20f, 20f, Red, Blue, 0, 0).Record(0x400A, 0, 0, 1, 0f, 0f, 100f, 50f));
        Assert.AreEqual(blue * 255, Convert.ToInt32(image.At(35, 20)[4..], 16), 1);
        Assert.AreEqual(255 / 2f, Convert.ToInt32(image.At(20, 20)[4..], 16), 1);
    }

    [TestMethod]
    public void LinearGradient_WithTransformColorsAndFactors()
    {
        // Turned by 90 degrees: x' = -y, y' = x. The gradient runs down from y = 0 to 40.
        using MetafileSampler colors = Play(
            Start().Object(BrushType, 4, 2 | 4, 0, 0f, 0f, 40f, 40f, Red, Red, 0, 0, 0f, 1f, -1f, 0f, 40f, 0f, 3, 0f, 0.5f, 1f, Red, Blue, 0xFF00FF00)
                .Record(0x400A, 0, 0, 1, 0f, 0f, 40f, 40f));
        Assert.AreEqual("0000FF", colors.At(5, 20));
        Assert.AreEqual("0000FF", colors.At(35, 20));

        // Factor 0 is the start color, 1 the end color: all blue from the middle on.
        using MetafileSampler factors = Play(
            Start().Object(BrushType, 4, 8, 0, 0f, 0f, 40f, 40f, Red, Blue, 0, 0, 3, 0f, 0.5f, 1f, 0f, 1f, 1f).Record(0x400A, 0, 0, 1, 0f, 0f, 40f, 40f));
        Assert.AreEqual("0000FF", factors.At(30, 20));
        Assert.AreEqual(127.5, Convert.ToInt32(factors.At(10, 20)[..2], 16), 1);
    }

    [TestMethod]
    public void PathGradient_GoesFromTheBoundaryToTheCenter()
    {
        // One surround color, a boundary of points with one slanted side, and a focus of half the width and a quarter of the height.
        Builder builder = Start().Object(
            BrushType, 3, 0x40, 4, Red, 50f, 50f, 1, Blue, 4, 20f, 20f, 100f, 20f, 100f, 100f, 20f, 90f, 2, 0.5f, 0.25f)
            .Record(0x400A, 0, 0, 1, 0f, 0f, 100f, 100f);
        using MetafileSampler image = Play(builder);
        string text = DisplayListTextWriter.ToText(image.Image.Content);

        // The box (20, 20)-(100, 100), shrunk towards (50, 50): x from 50 - 15 with a width of 40, y from 50 - 7.5 with a height of 20.
        ShapeGradientPaint paint = FirstPaint<ShapeGradientPaint>(image);
        Assert.AreEqual("35 42.5 40 20", FormattableString.Invariant($"{paint.Focus.X} {paint.Focus.Y} {paint.Focus.Width} {paint.Focus.Height}"), text);
        Assert.AreEqual(1f, paint.Stops[0].Color.R);
        Assert.AreEqual(1f, paint.Stops[1].Color.B);
        StringAssert.Contains(text, "PushClip");
    }

    [TestMethod]
    public void PathGradient_OfARectangle_ReachesEverySideFromTheFocus()
    {
        // The center point is the upper left corner of the square (20, 20)-(100, 100).
        Builder builder = Start().Object(
            BrushType, 3, 0x40, 4, Red, 20f, 20f, 1, Blue, 4, 20f, 20f, 100f, 20f, 100f, 100f, 20f, 100f, 2, 0f, 0f)
            .Record(0x400A, 0, 0, 1, 0f, 0f, 100f, 100f);
        using MetafileSampler image = Play(builder);
        RectGradientPaint paint = FirstPaint<RectGradientPaint>(image);
        Assert.AreEqual(new RectangleF(20f, 20f, 80f, 80f), paint.Bounds);
        Assert.AreEqual(new RectangleF(20f, 20f, 0f, 0f), paint.Focus);
        Assert.AreEqual(1f, paint.Stops[0].Color.R);
        Assert.AreEqual(1f, paint.Stops[1].Color.B);
    }

    private static T FirstPaint<T>(MetafileSampler image)
        where T : Paint
    {
        foreach (Command command in image.Image.Content.Commands)
        {
            if (command.Opcode == Opcode.FillPath)
            {
                return (T)image.Image.Content.Resources.Paints[command.AsFillPath().Paint];
            }
        }

        throw new AssertFailedException("No fill.");
    }

    private static object[] Bitmap(params uint[] pixels)
    {
        // Version, bitmap 1, two pixels wide, 32 bits with opacity, raw pixels.
        return [1, 2, pixels.Length / 2, 8, 0x0026200A, 0, pixels.SelectMany(p => BitConverter.GetBytes(p)).ToArray()];
    }

    [TestMethod]
    [DataRow(0, "FF0000 0000FF FF0000")]
    [DataRow(1, "0000FF FF0000 FF0000")]
    [DataRow(4, "FFFFFF FFFFFF FF0000")]
    public void TextureBrush(int wrap, string expected)
    {
        using MetafileSampler image = Play(
            Start().Object(BrushType, [2, 0, wrap, Version, .. Bitmap(Red, Blue)]).Record(0x400A, 0, 0, 1, 0f, 0f, 50f, 50f));
        Assert.AreEqual(expected, $"{image.At(2.5f, 0.5f)} {image.At(3.5f, 0.5f)} {image.At(0.5f, 0.5f)}");
    }

    [TestMethod]
    [DataRow(0, "0000FF FF0000 FF0000")]
    [DataRow(1, "0000FF 0000FF 0000FF")]
    public void TheTilesOfATexture_StartAtTheOrigin_AndHaveItsExactSize(int wrap, string expected)
    {
        // The shape starts in the middle of a tile. The matrix makes a tile 4.5 pixels wide.
        using MetafileSampler image = Play(
            Start().Object(BrushType, [2, 2, wrap, 2.25f, 0f, 0f, 2.25f, 0f, 0f, Version, .. Bitmap(Red, Blue)]).Record(0x400A, 0, 0, 1, 3f, 1f, 50f, 50f));
        Assert.AreEqual(expected, $"{image.At(4f, 2f)} {image.At(5.5f, 2f)} {image.At(41.5f, 2f)}");
        Assert.AreEqual("FFFFFF", image.At(2.5f, 2f));
    }

    // ---- pens ----

    private static object[] Pen(int flags, float width, params object[] options)
    {
        return [0, flags, 2, width, .. options, Version, 0, Red];
    }

    private static Builder Line(params object[] pen)
    {
        return Start().Object(PenType, pen).Record(0x400D, 0, 2, 30f, 50f, 70f, 50f);
    }

    private static void AssertPainted(Builder builder, float[] inside, float[] outside)
    {
        using MetafileSampler image = Play(builder);
        for (int i = 0; i < inside.Length; i += 2)
        {
            Assert.AreEqual("FF0000", image.At(inside[i], inside[i + 1]), $"({inside[i]}, {inside[i + 1]})");
        }

        for (int i = 0; i < outside.Length; i += 2)
        {
            Assert.AreEqual("FFFFFF", image.At(outside[i], outside[i + 1]), $"({outside[i]}, {outside[i + 1]})");
        }
    }

    [TestMethod]
    [DataRow(0, 30f, 50f)]
    [DataRow(1, 25f, 54.5f)]
    [DataRow(2, 25f, 50f)]
    [DataRow(3, 25f, 50f)]
    [DataRow(0x11, 23f, 50f)]
    [DataRow(0x12, 20f, 50f)]
    [DataRow(0x13, 20f, 50f)]
    [DataRow(0x14, 30f, 50f)]
    public void Caps_ReachThisFar(int cap, float x, float y)
    {
        // A pen of 10 pixels. The sizes of the anchors were measured with GDI+; EmfPlusStrokes has them.
        AssertPainted(Line(Pen(2 | 4, 10, cap, cap)), [x + 0.3f, y, 50, 50, 100 - x - 0.3f, y], [x - 0.5f, y, 100 - x + 0.5f, y]);
    }

    [TestMethod]
    public void ArrowAnchor_IsATriangleBeforeTheEnd()
    {
        // The tip is at the end; 17.3 pixels before it the arrow is 20 pixels wide. The line ends inside.
        AssertPainted(Line(Pen(4, 10, 0x14)), [53.5f, 41, 53.5f, 59, 68, 50], [69, 53, 52, 41, 52, 59]);
    }

    [TestMethod]
    public void AdjustableArrow()
    {
        // 4 widths wide and 5 high, filled, with a pen of 4: half as wide as 8 pixels, 20 long.
        byte[] cap = EmfBuilder.Bytes(Version, 1, 4f, 5f, 0f, 1, 0, 0, 0, 10f, 1f, 0f, 0f, 0f, 0f);
        AssertPainted(Line(Pen(0x1000, 4, cap.Length, cap)), [50.5f, 43, 50.5f, 57, 69, 50], [49.5f, 43, 69, 47]);
    }

    [TestMethod]
    public void DashStyles_AreInWidths()
    {
        // Dash 3-1 with a width of 5 from x = 30: 15 on, 5 off.
        AssertPainted(Line(Pen(0x20, 5, 1)), [31, 50, 44, 50, 51, 50], [46, 50, 49, 50]);

        // Custom dashes 1-2, moved by an offset of 1: 10 off, 5 on.
        AssertPainted(Line(Pen(0x20 | 0x80 | 0x100, 5, 5, 1f, 2, 1f, 2f)), [41, 50, 44, 50], [31, 50, 39, 50, 46, 50]);
    }

    [TestMethod]
    public void InsetAndCompoundPens()
    {
        Builder inset = Start().Object(PenType, Pen(0x200, 10, 1)).Record(0x400B, 0, 1, 20f, 20f, 60f, 60f);
        AssertPainted(inset, [21, 50, 29, 50], [19, 50, 31, 50]);

        // Two lines: the outer quarters of a pen of 16.
        Builder compound = Start().Object(PenType, Pen(0x400, 16, 4, 0f, 0.25f, 0.75f, 1f)).Record(0x400D, 0, 2, 30f, 50f, 70f, 50f);
        AssertPainted(compound, [50, 43, 50, 57], [50, 50, 50, 47, 50, 53, 50, 59]);
    }

    [TestMethod]
    public void PenWidth_InWorldUnits_GrowsWithTheTransform()
    {
        // Scaled by 2 and 1: a vertical line of 10 is 20 wide.
        Builder builder = Start().Object(PenType, 0, 0, 0, 10f, Version, 0, Red).Record(0x402A, 0, 2f, 0f, 0f, 1f, 0f, 0f).Record(0x400D, 0, 2, 25f, 0f, 25f, 100f);
        AssertPainted(builder, [41, 50, 59, 50], [39, 50, 61, 50]);
    }

    // ---- figures ----

    [TestMethod]
    public void Pie_And_Arc_HaveAnglesOfTheRadials()
    {
        // An ellipse of 80 x 40 around (50, 50). The radial of 45 degrees goes through (60, 60).
        AssertPainted(Start().Record(0x4010, Color, Red, 0f, 45f, 10f, 30f, 80f, 40f), [62, 60, 80, 52], [59, 61, 80, 48]);

        // With integer coordinates, and more than half a turn.
        AssertPainted(Start().Record(0x4010, Color | 0x4000, Red, 0f, 270f, (short)10, (short)30, (short)80, (short)40), [50, 60, 20, 45], [60, 45]);
        AssertPainted(Start().Object(PenType, Pen(0, 4)).Record(0x4012, 0, 180f, 90f, 10f, 30f, 80f, 40f), [22, 35.8f], [78, 35.8f, 50, 50]);
    }

    [TestMethod]
    public void Ellipse_And_Polygon()
    {
        AssertPainted(Start().Record(0x400E, Color, Red, 10f, 30f, 80f, 40f), [50, 31, 11, 50], [12, 32]);
        AssertPainted(Start().Record(0x400C, Color, Red, 3, 10f, 10f, 90f, 10f, 10f, 90f), [20, 20], [80, 80]);

        // Differences of 7 bits, and one of 15 bits: 10, 80 = 0x80 0x50.
        AssertPainted(
            Start().Record(0x400C, Color | 0x800, Red, 3, (byte)10, (byte)10, (byte)0x80, (byte)80, (byte)0, (byte)0xFF, (byte)0xB0, (byte)0x80, (byte)80),
            [20, 20, 80, 12], [80, 80]);
    }

    [TestMethod]
    public void ClosedCurve_IsACardinalSpline()
    {
        // The square from 30 to 90 with a tension of 0.5: the upper side bulges to 30 - 0.75 * 0.5 / 3 * 60 = 22.5.
        AssertPainted(
            Start().Record(0x4016, Color | 0x2000, Red, 0.5f, 4, 30f, 30f, 90f, 30f, 90f, 90f, 30f, 90f), [60, 23, 23, 60, 60, 60], [60, 22, 31, 23]);
    }

    [TestMethod]
    public void Curve_HasTheSegmentsAsked()
    {
        // Without tension the curve is made of lines; only the second of three is drawn.
        Builder builder = Start().Object(PenType, Pen(0, 4)).Record(0x4018, 0, 0f, 1, 1, 4, 10f, 10f, 40f, 10f, 40f, 60f, 90f, 60f);
        AssertPainted(builder, [40, 30], [20, 10, 80, 60]);
    }

    [TestMethod]
    public void Path_WithLinesAndCurves()
    {
        // Types: start 0, line 1, Bezier 3, close 0x80. The middle of the curve is at y = 0.25 * 10 + 0.75 * 90 = 70.
        byte[] types = [0, 1, 3, 3, 0x83, 0, 0, 0];
        Builder builder = Start().Object(PathType | 2, 5, 0x4000, new short[] { 10, 10, 90, 10, 90, 90, 10, 90, 10, 10 }, types);
        AssertPainted(builder.Record(0x4014, Color | 2, Red), [50, 11, 50, 69], [50, 71, 5, 11]);
    }

    [TestMethod]
    public void Region_IsATree()
    {
        // The rectangle (10, 10)-(60, 60) without (30, 30)-(90, 90).
        Builder builder = Start().Object(RegionType | 1, 2, 4, 0x10000000, 10f, 10f, 50f, 50f, 0x10000000, 30f, 30f, 60f, 60f);
        AssertPainted(builder.Record(0x4013, Color | 1, Red), [20, 20, 50, 20], [50, 50, 80, 80]);
    }

    [TestMethod]
    public void RegionTree_ThatIsTooDeep_IsDamaged()
    {
        object[] nodes = [.. Enumerable.Repeat((object)1, 5000)];
        using MetafileSampler image = Play(Start().Object(RegionType | 1, [.. nodes]));
        CollectionAssert.Contains(image.Codes, "PS1408");
    }

    // ---- images and text ----

    [TestMethod]
    public void Image_IntoARectangleAndAParallelogram()
    {
        Builder builder = Start().Object(ImageType | 4, Bitmap(Red, Blue, Blue, Red));
        using MetafileSampler image = Play(
            builder.Record(0x401A, 4, 0, 2, 0f, 0f, 2f, 2f, 10f, 10f, 40f, 40f)
                .Record(0x401B, 4, 0, 2, 0f, 0f, 2f, 1f, 3, 60f, 50f, 60f, 90f, 90f, 50f));
        Assert.AreEqual("FF0000 0000FF 0000FF", $"{image.At(20, 20)} {image.At(40, 20)} {image.At(20, 40)}");

        // The first row runs down: red above blue.
        Assert.AreEqual("FF0000 0000FF", $"{image.At(75, 60)} {image.At(75, 80)}");
    }

    [TestMethod]
    [DataRow(0x000E200B, 0x80400000u, "FF7F7F")]
    [DataRow(0x00022009, 0x00FF0000u, "FF0000")]
    [DataRow(0x00021006, 0xF800F800u, "FF0000")]
    [DataRow(0x00021005, 0x7C007C00u, "FF0000")]
    public void PixelFormats(int format, uint pixel, string expected)
    {
        using MetafileSampler image = Play(
            Start().Object(ImageType, 1, 1, 1, 4, format, 0, pixel).Record(0x401A, 0, 0, 2, 0f, 0f, 1f, 1f, 10f, 10f, 40f, 40f));

        // 0x80 of opacity with 0x40 of red already multiplied is half of red 0x80: 0x40 + 0x7F of the white ground.
        Assert.AreEqual(format == 0x000E200B ? "BF7F7F" : expected, image.At(30, 30));
    }

    [TestMethod]
    public void NestedMetafile_IsPlayedInItsPlace_UpToTheLimit()
    {
        byte[] inner = new EmfBuilder().NoPen().Brush(1, 0x0000FF).Rectangle(0, 0, 50, 100).ToArray();
        for (int i = 0; i < 12; i++)
        {
            inner = Start().Object(ImageType, 2, 3, inner.Length, inner).Record(0x401A, 0, 0, 2, 0f, 0f, 100f, 100f, 0f, 0f, 100f, 100f).ToArray();
            using var image = new MetafileSampler(inner);
            Assert.AreEqual(i < 8 ? "FF0000" : "FFFFFF", image.At(25, 50), $"{i}");
            Assert.AreEqual("FFFFFF", image.At(75, 50));
        }
    }

    [TestMethod]
    public void DrawDriverString_PlacesEveryCharacter()
    {
        // Characters and not glyph indexes; the size of the font is 20 pixels.
        Builder builder = Start().Object(FontType, 20f, 2, 0, 0, 5, "Arial")
            .Record(0x4036, Color, Red, 1, 0, 2, (short)'H', (short)'x', 10f, 50f, 40f, 45f);
        using var image = new MetafileSampler(builder.ToArray(), withFonts: true);
        Graphics.Text.GlyphRun run = image.Runs.Single().Run;
        var origin = System.Numerics.Vector2.Transform(new System.Numerics.Vector2(run.Origin.X, run.Origin.Y), image.Runs[0].Matrix);
        Assert.AreEqual(10, origin.X, 0.01f);
        Assert.AreEqual(50, origin.Y, 0.01f);
        Assert.AreEqual(30, run.Positions.Advances[0], 0.01f);
        Assert.AreEqual(-5, run.Positions.Offsets[1].Y, 0.01f);
    }

    [TestMethod]
    public void DrawString_WithoutFonts_IsReported()
    {
        using MetafileSampler image = Play(Start().Object(FontType, 20f, 2, 0, 0, 1, "a").Record(0x401C, Color, Red, 0, 1, 0f, 0f, 50f, 50f, "a").Fill(Blue, 0, 0, 10, 10));
        CollectionAssert.Contains(image.Codes, "PS1409");
        Assert.AreEqual("0000FF", image.At(5, 5));
    }

    // ---- state ----

    [TestMethod]
    public void Transforms_BeforeAndAfter()
    {
        // Scale by 2, then move by (10, 0): before the scale it is 20 pixels, after it 10.
        AssertPainted(Start().Record(0x402A, 0, 2f, 0f, 0f, 2f, 0f, 0f).Record(0x402D, 0, 10f, 0f).Fill(Red, 0, 0, 10, 10), [21, 5, 39, 19], [19, 5, 41, 5]);
        AssertPainted(Start().Record(0x402A, 0, 2f, 0f, 0f, 2f, 0f, 0f).Record(0x402D, 0x2000, 10f, 0f).Fill(Red, 0, 0, 10, 10), [11, 5, 29, 19], [9, 5, 31, 5]);

        // A quarter turn with the clock around the origin, after a move to (50, 0).
        AssertPainted(Start().Record(0x402D, 0, 50f, 0f).Record(0x402F, 0, 90f).Fill(Red, 0, 0, 40, 10), [41, 5, 49, 39], [51, 5]);
    }

    [TestMethod]
    [DataRow(2, 10f)]
    [DataRow(3, 13.333f)]
    [DataRow(4, 960f)]
    [DataRow(5, 3.2f)]
    [DataRow(6, 37.795f)]
    public void PageUnits(int unit, float expected)
    {
        // 10 units, or a tenth of a unit of an inch by the scale of the page.
        float scale = unit == 4 ? 0.01f : 1f;
        Builder builder = new Builder { Emf = new EmfBuilder(200) }.Start().Record(0x4030, unit, scale).Fill(Red, 0, 0, 10, 10);
        float edge = expected * scale;
        AssertPainted(builder, [edge - 0.1f, 1], [edge + 0.1f, 1]);
    }

    [TestMethod]
    public void SaveRestoreAndContainers()
    {
        Builder builder = Start().Record(0x4025, 0, 7).Record(0x402D, 0, 50f, 0f).Record(0x4032, 0, 0f, 0f, 5f, 5f)
            .Record(0x4026, 0, 7).Fill(Red, 0, 0, 10, 10);
        AssertPainted(builder, [8, 8], [55, 3]);

        // The unit square of 100 pixels becomes (60, 60)-(80, 80).
        Builder container = Start().Record(0x4027, 0x200, 60f, 60f, 20f, 20f, 0f, 0f, 100f, 100f, 3).Fill(Red, 0, 0, 50, 100).Record(0x4029, 0, 3).Fill(Red, 0, 0, 5, 5);
        AssertPainted(container, [61, 61, 69, 79, 4, 4], [71, 70, 20, 20]);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    public void ClipModes(int mode)
    {
        // Points in the first rectangle only, in both, in the second only, and in none.
        using MetafileSampler image = Play(
            Start().Record(0x4032, 0, 10f, 10f, 40f, 40f).Record(0x4032, mode << 8, 30f, 30f, 40f, 40f).Fill(Red, 0, 0, 100, 100));
        bool[] expected = mode switch
        {
            0 => [false, true, true, false],
            1 => [false, true, false, false],
            2 => [true, true, true, false],
            3 => [true, false, true, false],
            4 => [true, false, false, false],
            _ => [false, false, true, false],
        };
        float[] points = [20, 40, 60, 80];
        for (int i = 0; i < 4; i++)
        {
            Assert.AreEqual(expected[i] ? 1f : 0f, image.AlphaAt(points[i], points[i]), 1e-4f, $"{points[i]}");
        }
    }

    [TestMethod]
    public void OffsetAndResetClip()
    {
        AssertPainted(Start().Record(0x4032, 0, 10f, 10f, 20f, 20f).Record(0x4035, 0, 40f, 0f).Fill(Red, 0, 0, 100, 100), [55, 15], [15, 15]);
        AssertPainted(Start().Record(0x4032, 0, 10f, 10f, 20f, 20f).Record(0x4031, 0).Fill(Red, 0, 0, 100, 100), [80, 80], []);
    }

    [TestMethod]
    public void Clear_And_SourceCopy()
    {
        using MetafileSampler image = Play(Start().Record(0x4023, 1).Record(0x4009, 0, Blue));
        Assert.AreEqual("0000FF", image.At(99, 99));
        CollectionAssert.Contains(image.Codes, "PS1409");
    }

    // ---- embedded metafiles in comments ----

    [TestMethod]
    [Requirement("FR-IMG-406")]
    public void MultiFormatsComment_DrawsTheEnhancedMetafile()
    {
        // EMR_COMMENT_MULTIFORMATS 0x40000004: the output box, the number of formats, then signature, version, size and offset of each. The
        // offset counts from the identifier of the comment.
        byte[] inner = new EmfBuilder().NoPen().Brush(1, 0x0000FF).Rectangle(0, 0, 100, 100).ToArray();
        byte[] comment = EmfBuilder.Bytes(0x43494447, 0x40000004, 20, 20, 60, 60, 1, 0x464D4520, 0x10000, inner.Length, 44, inner);
        using var image = new MetafileSampler(new EmfBuilder().Comment(comment).ToArray());
        Assert.AreEqual("FF0000 FFFFFF", $"{image.At(40, 40)} {image.At(10, 10)}");
    }

    [TestMethod]
    public void EveryTruncation_EndsWithoutAnException()
    {
        byte[] cap = EmfBuilder.Bytes(Version, 1, 4f, 5f, 0f, 1, 0, 0, 0, 10f, 1f, 0f, 0f, 0f, 0f);
        byte[] data = Line(Pen(0x1000 | 0x400, 4, 4, 0f, 0.25f, 0.75f, 1f, cap.Length, cap)).Object(ImageType | 4, Bitmap(Red, Blue))
            .Record(0x401A, 4, 0, 2, 0f, 0f, 2f, 1f, 10f, 10f, 40f, 40f).ToArray();
        for (int length = 108; length < data.Length; length += 3)
        {
            using var image = new MetafileSampler(data[..length]);
        }
    }
}

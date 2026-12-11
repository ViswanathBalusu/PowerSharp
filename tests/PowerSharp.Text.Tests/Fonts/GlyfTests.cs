// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;
using PowerSharp.Text.Tests.Fonts.OpenType;
using GraphicsPath = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Text.Tests.Fonts;

/// <summary>
/// TrueType outlines (T12.01.04, FR-LYT-012, FR-LYT-023, chapter 12 sections 4.1, 6.1.1 and 8.2): <c>loca</c> in both formats and
/// its repairs, simple glyphs with implied on-curve points and every flag form, composite glyphs with every component flag, the
/// limits, and glyphs of the bundled test fonts. Tables are built byte by byte in <see cref="GlyfTestData"/>; the golden outlines are
/// written as path text of the points the tables hold.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class GlyfTests
{
    private const string SquareText = "M 0 0 L 0 100 L 100 100 L 100 0 Z";

    private sealed record Fixture(GlyfTable Table, CollectingDiagnosticsSink Sink);

    private static Fixture Build(IReadOnlyList<byte[]> glyphs, bool longFormat = true)
    {
        (byte[] glyf, byte[] loca) = GlyfTestData.Tables(glyphs, longFormat);
        return Build(glyf, loca, glyphs.Count, longFormat ? 1 : 0);
    }

    private static Fixture Build(byte[] glyf, byte[] loca, int glyphCount, int indexToLocFormat)
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        var locaDiagnostics = new TableDiagnostics(reporter, "test.ttf", 0, SfntTestFonts.Tag("loca"), 500);
        var glyfDiagnostics = new TableDiagnostics(reporter, "test.ttf", 0, SfntTestFonts.Tag("glyf"), 1000);
        var locaTable = LocaTable.Parse(loca, indexToLocFormat, glyphCount, glyf.Length, locaDiagnostics);
        return new Fixture(GlyfTable.Parse(glyf, locaTable, glyfDiagnostics), sink);
    }

    // The glyphs follow each other exactly, so that a cut glyph is not completed by padding.
    private static Fixture BuildUnpadded(IReadOnlyList<byte[]> glyphs)
    {
        var offsets = new List<int> { 0 };
        foreach (byte[] glyph in glyphs)
        {
            offsets.Add(offsets[^1] + glyph.Length);
        }

        return Build([.. glyphs.SelectMany(static g => g)], GlyfTestData.Loca(offsets, longFormat: true), glyphs.Count, 1);
    }

    private static string Text(Fixture fixture, int glyphId)
    {
        return fixture.Table.GetOutline(glyphId).Path.ToString();
    }

    private static int Faults(Fixture fixture)
    {
        return TableBytes.Faults(fixture.Sink);
    }

    private static byte[] SquareGlyph()
    {
        return GlyfTestData.Simple(GlyfTestData.Square());
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    [Requirement("FR-LYT-023")]
    public void SimpleGlyph_OnCurvePointsGiveLines()
    {
        Fixture fixture = Build([[], SquareGlyph()]);

        GlyphOutline outline = fixture.Table.GetOutline(1);

        Assert.AreEqual(SquareText, outline.Path.ToString());
        Assert.AreEqual(new RectangleF(0, 0, 100, 100), outline.Bounds);
        Assert.IsFalse(outline.IsEmpty);
        Assert.AreEqual(0, Faults(fixture));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void SimpleGlyph_OffCurvePointBetweenOnCurvePointsIsAQuadraticControl()
    {
        Fixture fixture = Build([GlyfTestData.Simple([new GlyfPoint(0, 0), new GlyfPoint(100, 200, false), new GlyfPoint(200, 0)])]);

        Assert.AreEqual("M 0 0 Q 100 200 200 0 Z", Text(fixture, 0));
        Assert.AreEqual(new RectangleF(0, 0, 200, 100), fixture.Table.GetOutline(0).Bounds, "The bounds are tight: the curve peaks at 100, not at the control point.");
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void SimpleGlyph_TwoOffCurvePointsInARowImplyAnOnCurveMidpoint()
    {
        Fixture fixture = Build([GlyfTestData.Simple([new GlyfPoint(0, 0), new GlyfPoint(0, 100, false), new GlyfPoint(100, 100, false), new GlyfPoint(100, 0)])]);

        Assert.AreEqual("M 0 0 Q 0 100 50 100 Q 100 100 100 0 Z", Text(fixture, 0));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void SimpleGlyph_FirstPointOffCurveStartsAtTheLastPointWhenItIsOnCurve()
    {
        Fixture fixture = Build([GlyfTestData.Simple([new GlyfPoint(0, 0, false), new GlyfPoint(100, 0), new GlyfPoint(100, 100), new GlyfPoint(0, 100)])]);

        Assert.AreEqual("M 0 100 Q 0 0 100 0 L 100 100 Z", Text(fixture, 0));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void SimpleGlyph_ContourWithoutOnCurvePointsStartsAtTheMidpointOfFirstAndLast()
    {
        Fixture fixture = Build([GlyfTestData.Simple([new GlyfPoint(0, 50, false), new GlyfPoint(50, 100, false), new GlyfPoint(100, 50, false), new GlyfPoint(50, 0, false)])]);

        Assert.AreEqual("M 25 25 Q 0 50 25 75 Q 50 100 75 75 Q 100 50 75 25 Q 50 0 25 25 Z", Text(fixture, 0));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void SimpleGlyph_EveryContourIsClosedAndContoursKeepTheirOrder()
    {
        GlyfPoint[] inner = GlyfTestData.On((20, 20), (80, 20), (80, 80), (20, 80));
        Fixture fixture = Build([GlyfTestData.Simple([GlyfTestData.Square(), inner])]);

        GraphicsPath path = fixture.Table.GetOutline(0).Path;

        Assert.AreEqual(2, path.SubpathCount);
        Assert.AreEqual(SquareText + " M 20 20 L 80 20 L 80 80 L 20 80 Z", path.ToString());
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void SimpleGlyph_ContourOfOnePointDrawsNothingButItsPointCounts()
    {
        Fixture fixture = Build([GlyfTestData.Simple([GlyfTestData.Square(), [new GlyfPoint(500, 600)]]), GlyfTestData.Simple([[new GlyfPoint(500, 600)]])]);

        Assert.AreEqual(SquareText, Text(fixture, 0));
        Assert.IsTrue(fixture.Table.GetOutline(1).IsEmpty, "A glyph of anchor points only has no outline.");
        Assert.AreEqual(0, Faults(fixture));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void SimpleGlyph_CompactAndWideCoordinateFormsGiveTheSameOutline()
    {
        // Short vectors in both directions, same-as-before in x and y, a delta beyond a byte, and runs of equal flags that use the repeat flag.
        var points = new List<GlyfPoint> { new(0, 0), new(0, 300), new(-5, 300), new(-5, 305, false), new(400, 305), new(400, -250) };
        for (int i = 0; i < 40; i++)
        {
            points.Add(new GlyfPoint(400 - (i * 7), -250 - (i * 3), i % 5 == 0));
        }

        byte[] compact = GlyfTestData.Simple([[.. points]], compact: true);
        byte[] wide = GlyfTestData.Simple([[.. points]], compact: false);
        Fixture fixture = Build([compact, wide]);

        Assert.IsLessThan(wide.Length, compact.Length);
        Assert.AreEqual(Text(fixture, 1), Text(fixture, 0));
        Assert.AreEqual(Text(fixture, 1), Text(Build([GlyfTestData.Simple([[.. points]], compact: true, instructionLength: 17)]), 0), "Instructions are skipped.");
        Assert.IsTrue(fixture.Table.GetOutline(0).Path.PointCount > 40);
        Assert.AreEqual(0, Faults(fixture));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void SimpleGlyph_FlagsOfTheOverlapAndReservedBitsAreIgnored()
    {
        byte[] glyph = SquareGlyph();
        byte[] marked = [.. glyph];
        int flagsOffset = 10 + 2 + 2; // The header, one end point and the instruction length.
        for (int i = flagsOffset; i < flagsOffset + 4; i++)
        {
            marked[i] |= 0xC0;
        }

        Fixture fixture = Build([marked]);

        Assert.AreEqual(SquareText, Text(fixture, 0));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void SimpleGlyph_FlagRepeatPastTheLastPointIsCutAndReported()
    {
        // Two points with one flag byte that repeats 5 more times, then two coordinate pairs.
        byte[] glyph = new FontTableWriter().S16(1).S16(0).S16(0).S16(10).S16(0).U16(1).U16(0)
            .U8(0x01 | 0x02 | 0x04 | 0x10 | 0x20 | 0x08).U8(5)
            .U8(10).U8(10).U8(5).U8(5)
            .ToArray();
        Fixture fixture = Build([glyph]);

        Assert.AreEqual("M 10 5 L 20 10 Z", Text(fixture, 0));
        Assert.AreEqual(1, Faults(fixture));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void EmptyGlyphs_HaveTheEmptyOutlineWithoutAFault()
    {
        byte[] noContours = new FontTableWriter().S16(0).S16(0).S16(0).S16(0).S16(0).ToArray();
        Fixture fixture = Build([[], noContours, SquareGlyph()]);

        Assert.IsTrue(fixture.Table.GetOutline(0).IsEmpty);
        Assert.IsTrue(fixture.Table.GetOutline(1).IsEmpty);
        Assert.AreSame(GlyphOutline.Empty, fixture.Table.GetOutline(0));
        Assert.AreEqual(default(RectangleF), fixture.Table.GetOutline(0).Bounds);
        Assert.IsTrue(fixture.Table.GetOutline(-1).IsEmpty);
        Assert.IsTrue(fixture.Table.GetOutline(3).IsEmpty);
        Assert.IsTrue(fixture.Table.GetOutline(65535).IsEmpty);
        Assert.AreEqual(0, Faults(fixture));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void Header_GivesTheContourCountAndTheBoundingBox()
    {
        Fixture fixture = Build([[], GlyfTestData.Simple([GlyfTestData.Square(), [new GlyfPoint(-30, 250), new GlyfPoint(60, 70)]]), GlyfTestData.Composite(new GlyfComponent(1))]);

        Assert.IsFalse(fixture.Table.TryGetHeader(0, out _));
        Assert.IsFalse(fixture.Table.TryGetHeader(7, out _));
        Assert.IsTrue(fixture.Table.TryGetHeader(1, out GlyfGlyphHeader simple));
        Assert.AreEqual(new GlyfGlyphHeader(2, -30, 0, 100, 250), simple);
        Assert.IsFalse(simple.IsComposite);
        Assert.IsTrue(fixture.Table.TryGetHeader(2, out GlyfGlyphHeader composite));
        Assert.IsTrue(composite.IsComposite);
    }

    // loca

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void Loca_ShortAndLongFormatsGiveTheSameGlyphs()
    {
        byte[][] glyphs = [SquareGlyph(), [], GlyfTestData.Simple(GlyfTestData.On((0, 0), (10, 0), (10, 10)))];

        Fixture shortFormat = Build(glyphs, longFormat: false);
        Fixture longFormat = Build(glyphs, longFormat: true);

        for (int glyph = 0; glyph < glyphs.Length; glyph++)
        {
            Assert.AreEqual(Text(longFormat, glyph), Text(shortFormat, glyph));
        }

        Assert.AreEqual(SquareText, Text(shortFormat, 0));
        Assert.AreEqual("M 0 0 L 10 0 L 10 10 Z", Text(shortFormat, 2));
        Assert.AreEqual(0, Faults(shortFormat) + Faults(longFormat));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void Loca_ShortFormatEntriesAreHalfTheOffsetSoTheyReachBeyond65535()
    {
        // The second glyph starts at byte 100,000, which the entry 50,000 of the short format gives; the first glyph is zeros (no contours).
        byte[] glyf = [.. new byte[100_000], .. SquareGlyph(), 0, 0, 0];
        byte[] loca = GlyfTestData.Loca([0, 100_000, glyf.Length], longFormat: false);

        Fixture fixture = Build(glyf, loca, 2, 0);

        Assert.IsTrue(fixture.Table.GetOutline(0).IsEmpty);
        Assert.AreEqual(SquareText, Text(fixture, 1));
        Assert.AreEqual(0, Faults(fixture));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Loca_InvalidFormatIsReplacedByTheOneThatFitsTheLength()
    {
        byte[][] glyphs = [SquareGlyph(), SquareGlyph()];
        (byte[] glyf, byte[] longLoca) = GlyfTestData.Tables(glyphs, longFormat: true);
        (_, byte[] shortLoca) = GlyfTestData.Tables(glyphs, longFormat: false);

        Fixture asLong = Build(glyf, longLoca, 2, 7);
        Fixture asShort = Build(glyf, shortLoca, 2, -1);

        Assert.AreEqual(SquareText, Text(asLong, 1));
        Assert.AreEqual(1, Faults(asLong));
        Assert.AreEqual(SquareText, Text(asShort, 1));
        Assert.AreEqual(1, Faults(asShort));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Loca_LongFormatDeclaredForAShortTableUsesTheShortFormat()
    {
        byte[][] glyphs = [SquareGlyph(), SquareGlyph(), SquareGlyph()];
        (byte[] glyf, byte[] shortLoca) = GlyfTestData.Tables(glyphs, longFormat: false);

        Fixture fixture = Build(glyf, shortLoca, 3, 1);

        Assert.AreEqual(SquareText, Text(fixture, 2));
        Assert.AreEqual(1, Faults(fixture));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    [Requirement("FR-LYT-031")]
    public void Loca_EntryPastTheEndOfGlyfLeavesTheGlyphEmptyAndIsReported()
    {
        (byte[] glyf, _) = GlyfTestData.Tables([SquareGlyph(), SquareGlyph()]);
        byte[] loca = GlyfTestData.Loca([0, 24, glyf.Length + 1000, glyf.Length + 1000], longFormat: true);

        Fixture fixture = Build(glyf, loca, 3, 1);

        Assert.AreEqual(SquareText, Text(fixture, 0));
        Assert.AreEqual(SquareText, Text(fixture, 1), "The glyph before the bad entry is cut to the end of glyf.");
        Assert.IsTrue(fixture.Table.GetOutline(2).IsEmpty);
        Assert.AreEqual(1, Faults(fixture));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    [Requirement("FR-LYT-031")]
    public void Loca_EntriesOutOfOrderLetTheGlyphExtendToTheEndAndAreReported()
    {
        (byte[] glyf, _) = GlyfTestData.Tables([SquareGlyph(), SquareGlyph()]);
        byte[] loca = GlyfTestData.Loca([0, 24, 12, glyf.Length], longFormat: true);

        Fixture fixture = Build(glyf, loca, 3, 1);

        Assert.AreEqual(SquareText, Text(fixture, 0));
        Assert.AreEqual(SquareText, Text(fixture, 1), "Glyph 1 starts at 24, and its end 12 is before it: it runs to the end of glyf.");
        Assert.AreEqual(1, Faults(fixture));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    [Requirement("FR-LYT-031")]
    public void Loca_MissingEntriesGiveEmptyGlyphsAndTheLastGlyphRunsToTheEnd()
    {
        (byte[] glyf, _) = GlyfTestData.Tables([SquareGlyph(), SquareGlyph()]);
        byte[] loca = GlyfTestData.Loca([0, 24], longFormat: true);

        Fixture fixture = Build(glyf, loca, 5, 1);

        Assert.AreEqual(SquareText, Text(fixture, 0));
        Assert.AreEqual(SquareText, Text(fixture, 1));
        Assert.IsTrue(fixture.Table.GetOutline(2).IsEmpty);
        Assert.IsTrue(fixture.Table.GetOutline(4).IsEmpty);
        Assert.AreEqual(1, Faults(fixture));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void Loca_RangesAreBoundedByTheGlyfLength()
    {
        (byte[] glyf, byte[] loca) = GlyfTestData.Tables([SquareGlyph(), [], SquareGlyph()]);
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        var table = LocaTable.Parse(loca, 1, 3, glyf.Length, new TableDiagnostics(reporter, "test.ttf", 0, SfntTestFonts.Tag("loca"), 0));

        Assert.IsTrue(table.TryGetRange(0, out int offset, out int length));
        Assert.AreEqual((0, 24), (offset, length));
        Assert.IsTrue(table.TryGetRange(1, out offset, out length));
        Assert.AreEqual(0, length, "Equal entries are an empty glyph.");
        Assert.IsTrue(table.TryGetRange(2, out offset, out length));
        Assert.AreEqual(glyf.Length, offset + length);
        Assert.IsFalse(table.TryGetRange(3, out _, out _));
        Assert.IsFalse(table.TryGetRange(-1, out _, out _));
        Assert.AreEqual(3, table.GlyphCount);
        Assert.IsTrue(table.IsLong);
    }

    // Damaged simple glyphs

    [TestMethod]
    [Requirement("FR-LYT-012")]
    [Requirement("FR-LYT-031")]
    public void DamagedSimpleGlyph_TruncatedAnywhereGivesTheEmptyOutlineAndOneFault()
    {
        byte[] whole = GlyfTestData.Simple([GlyfTestData.Square(), GlyfTestData.On((20, 20), (80, 20), (80, 80))], compact: false);

        // Every cut that leaves the glyph incomplete, in a table without padding.
        for (int length = 1; length < whole.Length; length++)
        {
            byte[] cut = whole[..length];
            Fixture fixture = BuildUnpadded([cut, SquareGlyph()]);

            Assert.IsTrue(fixture.Table.GetOutline(0).IsEmpty, "Cut at " + length);
            Assert.AreEqual(1, Faults(fixture), "Cut at " + length);
            Assert.AreEqual(SquareText, Text(fixture, 1), "The next glyph is not affected at " + length);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    [Requirement("FR-LYT-031")]
    public void DamagedSimpleGlyph_ContourEndsThatDoNotIncreaseGiveTheEmptyOutline()
    {
        foreach (int second in new[] { 3, 1, 0 })
        {
            // Two contours with the end points 3 and <second>.
            byte[] glyph = new FontTableWriter().S16(2).S16(0).S16(0).S16(10).S16(10)
                .U16(3).U16(second).U16(0)
                .Bytes(1, 1, 1, 1)
                .Bytes(1, 1, 1, 1, 1, 1, 1, 1)
                .ToArray();
            Fixture fixture = Build([glyph]);

            Assert.IsTrue(fixture.Table.GetOutline(0).IsEmpty, "end " + second);
            Assert.AreEqual(1, Faults(fixture), "end " + second);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    [Requirement("FR-LYT-430")]
    public void DamagedSimpleGlyph_HugeContourCountDoesNotAllocateAndGivesTheEmptyOutline()
    {
        byte[] glyph = new FontTableWriter().S16(32767).S16(0).S16(0).S16(10).S16(10).U16(1).U16(2).Zeros(8).ToArray();
        Fixture fixture = Build([glyph]);

        Assert.IsTrue(fixture.Table.GetOutline(0).IsEmpty);
        Assert.AreEqual(1, Faults(fixture));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    [Requirement("FR-LYT-430")]
    public void DamagedSimpleGlyph_ClaimedPointsWithoutDataGiveTheEmptyOutline()
    {
        // 65,536 points are claimed by the last end point, but the data ends after the flags of the first point.
        byte[] glyph = new FontTableWriter().S16(1).S16(0).S16(0).S16(10).S16(10).U16(65535).U16(0).U8(0x01).ToArray();
        Fixture fixture = Build([glyph]);

        Assert.IsTrue(fixture.Table.GetOutline(0).IsEmpty);
        Assert.AreEqual(1, Faults(fixture));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    [Requirement("FR-LYT-430")]
    public void DamagedSimpleGlyph_InstructionLengthPastTheDataGivesTheEmptyOutline()
    {
        byte[] glyph = new FontTableWriter().S16(1).S16(0).S16(0).S16(10).S16(10).U16(0).U16(60000).Zeros(4).ToArray();
        Fixture fixture = Build([glyph]);

        Assert.IsTrue(fixture.Table.GetOutline(0).IsEmpty);
        Assert.AreEqual(1, Faults(fixture));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void GlyphShorterThanItsHeader_IsEmptyWithAFault()
    {
        Fixture fixture = Build([[1, 2, 3, 4, 5, 6], SquareGlyph()]);

        Assert.IsTrue(fixture.Table.GetOutline(0).IsEmpty);
        Assert.AreEqual(1, Faults(fixture));
        Assert.IsFalse(fixture.Table.TryGetHeader(0, out _));
    }

    // Composites

    private static Fixture Components(params GlyfComponent[] components)
    {
        return Build([[], SquareGlyph(), GlyfTestData.Simple([new GlyfPoint(0, 0), new GlyfPoint(100, 200, false), new GlyfPoint(200, 0)]), GlyfTestData.Composite(components)]);
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void Composite_ByteAndWordOffsetsMoveTheComponent()
    {
        Fixture bytes = Components(new GlyfComponent(1, 10, -20));
        Fixture words = Components(new GlyfComponent(1, 300, -400));
        Fixture forcedWords = Components(new GlyfComponent(1, 5, 6, Words: true));

        Assert.AreEqual("M 10 -20 L 10 80 L 110 80 L 110 -20 Z", Text(bytes, 3));
        Assert.AreEqual("M 300 -400 L 300 -300 L 400 -300 L 400 -400 Z", Text(words, 3));
        Assert.AreEqual("M 5 6 L 5 106 L 105 106 L 105 6 Z", Text(forcedWords, 3));
        Assert.AreEqual(0, Faults(bytes) + Faults(words) + Faults(forcedWords));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void Composite_SeveralComponentsAreFlattenedInOrder()
    {
        Fixture fixture = Components(new GlyfComponent(1), new GlyfComponent(2, 500, 0), new GlyfComponent(1, 1000, 0));

        GraphicsPath path = fixture.Table.GetOutline(3).Path;

        Assert.AreEqual(3, path.SubpathCount);
        Assert.AreEqual(SquareText + " M 500 0 Q 600 200 700 0 Z M 1000 0 L 1000 100 L 1100 100 L 1100 0 Z", path.ToString());
        Assert.AreEqual(new RectangleF(0, 0, 1100, 100), fixture.Table.GetOutline(3).Bounds);
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void Composite_UniformScale()
    {
        Fixture fixture = Components(new GlyfComponent(1, 100, 0, Transform: [GlyfTestData.Raw(0.5)]));

        Assert.AreEqual("M 100 0 L 100 50 L 150 50 L 150 0 Z", Text(fixture, 3), "The scale applies to the points and, by default, not to the offset.");
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void Composite_SeparateXAndYScale()
    {
        Fixture fixture = Components(new GlyfComponent(1, Transform: [GlyfTestData.Raw(0.5), GlyfTestData.Raw(1.5)]));

        Assert.AreEqual("M 0 0 L 0 150 L 50 150 L 50 0 Z", Text(fixture, 3));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void Composite_NegativeScaleMirrors()
    {
        Fixture fixture = Components(new GlyfComponent(1, Transform: [(short)-GlyfTestData.One, GlyfTestData.One]));

        Assert.AreEqual("M 0 0 L 0 100 L -100 100 L -100 0 Z", Text(fixture, 3));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void Composite_TwoByTwoMatrixOrderIsXScaleScale01Scale10YScale()
    {
        // x' = xscale * x + scale10 * y and y' = scale01 * x + yscale * y: a quarter turn counter-clockwise.
        Fixture quarterTurn = Components(new GlyfComponent(1, Transform: [0, GlyfTestData.One, (short)-GlyfTestData.One, 0]));
        // A shear that only scale01 and scale10 can make.
        Fixture shear = Components(new GlyfComponent(1, Transform: [GlyfTestData.One, GlyfTestData.Raw(0.5), 0, GlyfTestData.One]));
        Fixture shearOther = Components(new GlyfComponent(1, Transform: [GlyfTestData.One, 0, GlyfTestData.Raw(0.5), GlyfTestData.One]));

        Assert.AreEqual("M 0 0 L -100 0 L -100 100 L 0 100 Z", Text(quarterTurn, 3));
        Assert.AreEqual("M 0 0 L 0 100 L 100 150 L 100 50 Z", Text(shear, 3), "scale01 adds half of x to y.");
        Assert.AreEqual("M 0 0 L 50 100 L 150 100 L 100 0 Z", Text(shearOther, 3), "scale10 adds half of y to x.");
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void Composite_ScaledComponentOffsetScalesTheOffsetUnscaledDoesNot()
    {
        short half = GlyfTestData.Raw(0.5);
        Fixture unscaledByDefault = Components(new GlyfComponent(1, 100, 40, Transform: [half]));
        Fixture scaled = Components(new GlyfComponent(1, 100, 40, Transform: [half], ExtraFlags: GlyfTestData.ScaledOffset));
        Fixture unscaled = Components(new GlyfComponent(1, 100, 40, Transform: [half], ExtraFlags: GlyfTestData.UnscaledOffset));
        Fixture both = Components(new GlyfComponent(1, 100, 40, Transform: [half], ExtraFlags: GlyfTestData.ScaledOffset | GlyfTestData.UnscaledOffset));
        Fixture withoutTransform = Components(new GlyfComponent(1, 100, 40, ExtraFlags: GlyfTestData.ScaledOffset));

        Assert.AreEqual("M 100 40 L 100 90 L 150 90 L 150 40 Z", Text(unscaledByDefault, 3));
        Assert.AreEqual("M 50 20 L 50 70 L 100 70 L 100 20 Z", Text(scaled, 3));
        Assert.AreEqual(Text(unscaledByDefault, 3), Text(unscaled, 3));
        Assert.AreEqual(Text(unscaledByDefault, 3), Text(both, 3), "UNSCALED_COMPONENT_OFFSET wins when both are set.");
        Assert.AreEqual("M 100 40 L 100 140 L 200 140 L 200 40 Z", Text(withoutTransform, 3));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void Composite_ScaledOffsetOfAMatrixUsesTheLengthsOfItsColumns()
    {
        // Matrix xscale 0.75, scale01 1, scale10 1, yscale 0.75: both column lengths are 1.25, so the offset (40, 80) becomes (50, 100).
        short threeQuarters = GlyfTestData.Raw(0.75);
        Fixture fixture = Components(new GlyfComponent(1, 40, 80, Transform: [threeQuarters, GlyfTestData.One, GlyfTestData.One, threeQuarters], ExtraFlags: GlyfTestData.ScaledOffset));

        Assert.AreEqual("M 50 100 L 150 175 L 225 275 L 125 200 Z", Text(fixture, 3));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void Composite_PointMatchingPlacesComponentPointOnParentPoint()
    {
        // Point 2 of the square (100, 100) is where point 0 of the curve glyph (0, 0) goes; then point 4 of the glyph so far (the curve's
        // first point at 100, 100) takes point 1 of a second square, whose point 1 is (0, 100).
        Fixture fixture = Components(
            new GlyfComponent(1),
            new GlyfComponent(2, 2, 0, PointMatching: true),
            new GlyfComponent(1, 4, 1, PointMatching: true));

        Assert.AreEqual(
            SquareText + " M 100 100 Q 200 300 300 100 Z M 100 0 L 100 100 L 200 100 L 200 0 Z",
            Text(fixture, 3));
        Assert.AreEqual(0, Faults(fixture));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void Composite_PointMatchingUsesThePointsAfterTheComponentIsTransformed()
    {
        // The curve glyph scaled by 0.5 has its last point at (100, 0); that point lands on point 2 of the square, (100, 100).
        Fixture fixture = Components(new GlyfComponent(1), new GlyfComponent(2, 2, 2, PointMatching: true, Transform: [GlyfTestData.Raw(0.5)]));

        Assert.AreEqual(SquareText + " M 0 100 Q 50 200 100 100 Z", Text(fixture, 3));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void Composite_PointMatchingWithWordArguments()
    {
        Fixture fixture = Components(new GlyfComponent(1), new GlyfComponent(1, 2, 0, PointMatching: true, Words: true));

        Assert.AreEqual(SquareText + " M 100 100 L 100 200 L 200 200 L 200 100 Z", Text(fixture, 3));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void Composite_PointMatchingOutOfRangeIsReportedAndPlacesWithoutOffset()
    {
        Fixture parentTooHigh = Components(new GlyfComponent(1), new GlyfComponent(2, 4, 0, PointMatching: true));
        Fixture componentTooHigh = Components(new GlyfComponent(1), new GlyfComponent(2, 0, 3, PointMatching: true));
        Fixture matchesItself = Components(new GlyfComponent(2, 0, 0, PointMatching: true));

        Assert.AreEqual(SquareText + " M 0 0 Q 100 200 200 0 Z", Text(parentTooHigh, 3));
        Assert.AreEqual(1, Faults(parentTooHigh));
        Assert.AreEqual(SquareText + " M 0 0 Q 100 200 200 0 Z", Text(componentTooHigh, 3));
        Assert.AreEqual(1, Faults(componentTooHigh));
        Assert.AreEqual("M 0 0 Q 100 200 200 0 Z", Text(matchesItself, 3), "The first component has no points before it to match.");
        Assert.AreEqual(1, Faults(matchesItself));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void Composite_NestedCompositesCombineTheirTransformsAndOffsets()
    {
        // Glyph 3 doubles nothing: it halves the square and moves it by 40; glyph 4 places glyph 3 at (1000, 0) and scales that by 0.5 again.
        Fixture fixture = Build([
            [],
            SquareGlyph(),
            GlyfTestData.Composite(new GlyfComponent(1, 40, 0, Transform: [GlyfTestData.Raw(0.5)])),
            GlyfTestData.Composite(new GlyfComponent(2, 1000, 0, Transform: [GlyfTestData.Raw(0.5)])),
        ]);

        Assert.AreEqual("M 40 0 L 40 50 L 90 50 L 90 0 Z", Text(fixture, 2));
        Assert.AreEqual("M 1020 0 L 1020 25 L 1045 25 L 1045 0 Z", Text(fixture, 3));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void Composite_PointMatchingInANestedCompositeCountsFromItsOwnFirstPoint()
    {
        // Glyph 3 holds the square and a second square whose point 0 sits on point 2 of the first. Glyph 4 starts with the curve, whose point 2
        // is (200, 0), and then places glyph 3 at (500, 0): the numbers of the match in glyph 3 count from its own first point, not from the curve's.
        Fixture fixture = Build([
            [],
            SquareGlyph(),
            GlyfTestData.Simple([new GlyfPoint(0, 0), new GlyfPoint(100, 200, false), new GlyfPoint(200, 0)]),
            GlyfTestData.Composite(new GlyfComponent(1), new GlyfComponent(1, 2, 0, PointMatching: true)),
            GlyfTestData.Composite(new GlyfComponent(2), new GlyfComponent(3, 500, 0)),
        ]);

        Assert.AreEqual(
            "M 0 0 Q 100 200 200 0 Z M 500 0 L 500 100 L 600 100 L 600 0 Z M 600 100 L 600 200 L 700 200 L 700 100 Z",
            Text(fixture, 4));
        Assert.AreEqual(0, Faults(fixture));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void Composite_InstructionsAfterTheComponentsAreIgnored()
    {
        Fixture fixture = Build([[], SquareGlyph(), GlyfTestData.Composite([new GlyfComponent(1, 7, 8)], withInstructions: true)]);

        Assert.AreEqual("M 7 8 L 7 108 L 107 108 L 107 8 Z", Text(fixture, 2));
        Assert.AreEqual(0, Faults(fixture));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void Composite_ReservedFlagsAndRoundToGridAreIgnored()
    {
        byte[] composite = GlyfTestData.Composite(new GlyfComponent(1, 7, 8, ExtraFlags: 0x0004 | 0x0010 | 0x0400 | 0x2000 | 0x4000 | 0x8000));
        Fixture fixture = Build([[], SquareGlyph(), composite]);

        Assert.AreEqual("M 7 8 L 7 108 L 107 108 L 107 8 Z", Text(fixture, 2));
        Assert.AreEqual(0, Faults(fixture));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    public void Composite_UseMyMetricsNamesTheGlyphWhoseMetricsApply()
    {
        Fixture fixture = Build([
            [],
            SquareGlyph(),
            SquareGlyph(),
            GlyfTestData.Composite(new GlyfComponent(1), new GlyfComponent(2, 10, 0, ExtraFlags: GlyfTestData.UseMyMetrics)),
            GlyfTestData.Composite(new GlyfComponent(3, ExtraFlags: GlyfTestData.UseMyMetrics), new GlyfComponent(1)),
            GlyfTestData.Composite(new GlyfComponent(1), new GlyfComponent(2)),
            GlyfTestData.Composite(new GlyfComponent(1, ExtraFlags: GlyfTestData.UseMyMetrics), new GlyfComponent(2, ExtraFlags: GlyfTestData.UseMyMetrics)),
        ]);

        Assert.AreEqual(2, fixture.Table.GetMetricsGlyphId(3));
        Assert.AreEqual(2, fixture.Table.GetMetricsGlyphId(4), "The flag is followed through a nested composite.");
        Assert.AreEqual(5, fixture.Table.GetMetricsGlyphId(5), "No component has the flag.");
        Assert.AreEqual(1, fixture.Table.GetMetricsGlyphId(6), "The first flagged component wins.");
        Assert.AreEqual(1, fixture.Table.GetMetricsGlyphId(1), "A simple glyph uses its own metrics.");
        Assert.AreEqual(0, fixture.Table.GetMetricsGlyphId(0));
        Assert.AreEqual(99, fixture.Table.GetMetricsGlyphId(99));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    [Requirement("FR-LYT-430")]
    public void Composite_UseMyMetricsCyclesAndOutOfRangeComponentsEndTheSearch()
    {
        Fixture fixture = Build([
            GlyfTestData.Composite(new GlyfComponent(1, ExtraFlags: GlyfTestData.UseMyMetrics)),
            GlyfTestData.Composite(new GlyfComponent(0, ExtraFlags: GlyfTestData.UseMyMetrics)),
            GlyfTestData.Composite(new GlyfComponent(500, ExtraFlags: GlyfTestData.UseMyMetrics)),
        ]);

        Assert.IsTrue(fixture.Table.GetMetricsGlyphId(0) is 0 or 1);
        Assert.AreEqual(2, fixture.Table.GetMetricsGlyphId(2));
    }

    // Damaged and hostile composites

    [TestMethod]
    [Requirement("FR-LYT-012")]
    [Requirement("FR-LYT-031")]
    public void Composite_ComponentBeyondTheGlyphCountIsLeftOutAndTheRestIsKept()
    {
        Fixture fixture = Components(new GlyfComponent(1), new GlyfComponent(900, 5, 5), new GlyfComponent(2, 500, 0));

        Assert.AreEqual(SquareText + " M 500 0 Q 600 200 700 0 Z", Text(fixture, 3));
        Assert.AreEqual(1, Faults(fixture));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    [Requirement("FR-LYT-031")]
    public void Composite_ComponentThatIsABrokenGlyphIsLeftOutAndTheRestIsKept()
    {
        Fixture fixture = Build([[], SquareGlyph(), [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12], GlyfTestData.Composite(new GlyfComponent(2), new GlyfComponent(1, 30, 0))]);

        Assert.AreEqual("M 30 0 L 30 100 L 130 100 L 130 0 Z", Text(fixture, 3));
        Assert.AreEqual(1, Faults(fixture));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    [Requirement("FR-LYT-031")]
    public void Composite_CutOffComponentRecordEndsTheListAndKeepsTheComponentsBefore()
    {
        byte[] whole = GlyfTestData.Composite(new GlyfComponent(1, 1, 2), new GlyfComponent(1, 500, 0, Transform: [GlyfTestData.Raw(0.5)]));

        // The second record starts after the header (10) and the first record (2 + 2 + 2); every cut inside it loses only that record.
        for (int length = 10 + 6; length < whole.Length; length++)
        {
            Fixture fixture = BuildUnpadded([[], SquareGlyph(), whole[..length]]);

            Assert.AreEqual("M 1 2 L 1 102 L 101 102 L 101 2 Z", Text(fixture, 2), "Cut at " + length);
            Assert.AreEqual(1, Faults(fixture), "Cut at " + length);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    [Requirement("FR-LYT-031")]
    public void Composite_WithoutAnyCompleteComponentIsEmptyWithAFault()
    {
        byte[] header = new FontTableWriter().S16(-1).S16(0).S16(0).S16(10).S16(10).U16(0x0001).ToArray();
        Fixture fixture = Build([header]);

        Assert.IsTrue(fixture.Table.GetOutline(0).IsEmpty);
        Assert.AreEqual(1, Faults(fixture));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    [Requirement("FR-LYT-430")]
    public void Composite_ThatContainsItselfIsRejected()
    {
        Fixture self = Build([GlyfTestData.Composite(new GlyfComponent(0))]);
        Fixture viaOther = Build([
            GlyfTestData.Composite(new GlyfComponent(2), new GlyfComponent(1)),
            GlyfTestData.Composite(new GlyfComponent(0)),
            SquareGlyph(),
        ]);

        Assert.IsTrue(self.Table.GetOutline(0).IsEmpty);
        Assert.AreEqual(1, Faults(self));
        Assert.AreEqual(SquareText, Text(viaOther, 0), "The reference back to glyph 0 is left out; the square is kept once.");
        Assert.IsGreaterThanOrEqualTo(1, Faults(viaOther));
    }

    private static Fixture Chain(int composites)
    {
        // Glyphs 0 .. composites-1 are composites, each holding the next one; the glyph after them is the square.
        var glyphs = new List<byte[]>();
        for (int i = 0; i < composites; i++)
        {
            glyphs.Add(GlyfTestData.Composite(new GlyfComponent(i + 1, 1, 0)));
        }

        glyphs.Add(SquareGlyph());
        return Build(glyphs);
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    [Requirement("FR-LYT-430")]
    public void Composite_NestingUpToTheDepthLimitLoads()
    {
        Fixture fixture = Chain(GlyfTable.MaxCompositeDepth);

        Assert.AreEqual(16, GlyfTable.MaxCompositeDepth);
        Assert.AreEqual("M 16 0 L 16 100 L 116 100 L 116 0 Z", Text(fixture, 0), "Sixteen nested composites add 16 to x.");
        Assert.AreEqual(0, Faults(fixture));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    [Requirement("FR-LYT-430")]
    public void Composite_NestingBeyondTheDepthLimitIsRejectedAtTheLimit()
    {
        Fixture fixture = Chain(GlyfTable.MaxCompositeDepth + 1);

        Assert.IsTrue(fixture.Table.GetOutline(0).IsEmpty, "The 17th composite is left out, and nothing else is in the chain.");
        Assert.AreEqual(1, Faults(fixture));
        Assert.AreEqual("M 16 0 L 16 100 L 116 100 L 116 0 Z", Text(fixture, 1), "Started one glyph later, the same chain is only 16 composites deep.");
        Assert.AreEqual("M 2 0 L 2 100 L 102 100 L 102 0 Z", Text(fixture, GlyfTable.MaxCompositeDepth - 1));
        Assert.AreEqual(1, Faults(fixture));
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    [Requirement("FR-LYT-430")]
    public void Composite_ComponentCountOfOneGlyphIsLimited()
    {
        byte[] empty = [];
        Fixture atLimit = Build([empty, GlyfTestData.Composite([.. Enumerable.Repeat(new GlyfComponent(0), GlyfTable.MaxCompositeComponents - 1), new GlyfComponent(2)]), SquareGlyph()]);
        Fixture overLimit = Build([empty, GlyfTestData.Composite([.. Enumerable.Repeat(new GlyfComponent(0), GlyfTable.MaxCompositeComponents), new GlyfComponent(2)]), SquareGlyph()]);

        Assert.AreEqual(1024, GlyfTable.MaxCompositeComponents);
        Assert.AreEqual(SquareText, Text(atLimit, 1));
        Assert.AreEqual(0, Faults(atLimit));
        Assert.IsTrue(overLimit.Table.GetOutline(1).IsEmpty);
        Assert.AreEqual(1, Faults(overLimit));
    }

    [TestMethod]
    [Requirement("FR-LYT-430")]
    public void Composite_TreeOfComponentsCannotMultiplyTheWork()
    {
        // Glyph 1 holds 40 references to the square, glyph 2 holds 40 references to glyph 1: 1,640 components in all.
        Fixture fixture = Build([
            SquareGlyph(),
            GlyfTestData.Composite([.. Enumerable.Repeat(new GlyfComponent(0), 40)]),
            GlyfTestData.Composite([.. Enumerable.Repeat(new GlyfComponent(1), 40)]),
        ]);

        Assert.IsFalse(fixture.Table.GetOutline(1).IsEmpty);
        Assert.IsTrue(fixture.Table.GetOutline(2).IsEmpty);
        Assert.AreEqual(1, Faults(fixture));
    }

    [TestMethod]
    [Requirement("FR-LYT-430")]
    public void Composite_PointsInAllAreLimited()
    {
        GlyfPoint[] zigzag = [.. Enumerable.Range(0, 65536).Select(static i => new GlyfPoint(i % 2 == 0 ? 0 : 10, i / 2))];
        byte[] big = GlyfTestData.Simple([zigzag]);
        Fixture fixture = Build([
            big,
            GlyfTestData.Composite(Enumerable.Repeat(new GlyfComponent(0), 4).ToArray()),
            GlyfTestData.Composite(Enumerable.Repeat(new GlyfComponent(0), 5).ToArray()),
        ]);

        GlyphOutline whole = fixture.Table.GetOutline(0);

        Assert.AreEqual(1, whole.Path.SubpathCount);
        Assert.AreEqual(65536, whole.Path.PointCount, "One simple glyph may have 65,536 points.");
        Assert.AreEqual(4, fixture.Table.GetOutline(1).Path.SubpathCount, "Four times 65,536 points are exactly the limit.");
        Assert.IsTrue(fixture.Table.GetOutline(2).IsEmpty);
        Assert.AreEqual(1, Faults(fixture));
        Assert.AreEqual(262_144, GlyfTable.MaxOutlinePoints);
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    [Requirement("FR-LYT-024")]
    public void Outlines_AreRepeatableAndIdenticalOnAllThreads()
    {
        Fixture fixture = Build([
            [],
            SquareGlyph(),
            GlyfTestData.Simple([new GlyfPoint(0, 0, false), new GlyfPoint(100, 0), new GlyfPoint(100, 100, false), new GlyfPoint(0, 100, false)]),
            GlyfTestData.Composite(new GlyfComponent(1, 3, 4), new GlyfComponent(2, 500, 0, Transform: [GlyfTestData.Raw(0.75), GlyfTestData.One, GlyfTestData.One, GlyfTestData.Raw(0.75)])),
        ]);
        string[] expected = [.. Enumerable.Range(0, 4).Select(glyph => Text(fixture, glyph))];

        Parallel.For(0, 400, i =>
        {
            int glyph = i % 4;
            Assert.AreEqual(expected[glyph], Text(fixture, glyph));
            Assert.AreEqual(fixture.Table.GetOutline(glyph).Path, fixture.Table.GetOutline(glyph).Path);
        });

        Assert.AreEqual(0, Faults(fixture));
    }

    // Real fonts

    private sealed record LoadedFont(GlyfTable Glyf, HeadTable Head, MaxpTable Maxp, HmtxTable? Hmtx, CmapTable? Cmap, CollectingDiagnosticsSink Sink);

    private static LoadedFont? LoadTrueTypeFont(TestFontFile font)
    {
        byte[] bytes = font.ReadAllBytes();
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        var directory = SfntDirectory.Open(TableSource.FromMemory(bytes, reporter, font.FileName), 0, reporter);
        HeadTable head = HeadTable.Load(directory, reporter)!;
        MaxpTable maxp = MaxpTable.Load(directory, reporter)!;
        var glyf = GlyfTable.Load(directory, reporter, head, maxp);
        if (glyf is null)
        {
            return null;
        }

        var hhea = HheaTable.Load(directory, reporter);
        return new LoadedFont(glyf, head, maxp, HmtxTable.Load(directory, reporter, hhea, maxp.GlyphCount), CmapTable.Load(directory, reporter, maxp.GlyphCount), sink);
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    [Requirement("FR-LYT-023")]
    public void BundledTrueTypeFonts_EveryGlyphLoadsWithoutFaultsAndMatchesItsHeader()
    {
        int fonts = 0;
        int composites = 0;
        foreach (TestFontFile font in TestFontFiles.Fonts.Where(static f => f.Outlines == "truetype"))
        {
            LoadedFont? loaded = LoadTrueTypeFont(font);
            if (loaded is null)
            {
                continue;
            }

            fonts++;
            int nonEmpty = 0;
            for (int glyph = 0; glyph < loaded.Maxp.GlyphCount; glyph++)
            {
                GlyphOutline outline = loaded.Glyf.GetOutline(glyph);
                int metricsGlyph = loaded.Glyf.GetMetricsGlyphId(glyph);
                Assert.IsLessThan(loaded.Maxp.GlyphCount, metricsGlyph, font.Family + " glyph " + glyph);
                if (!loaded.Glyf.TryGetHeader(glyph, out GlyfGlyphHeader header))
                {
                    Assert.IsTrue(outline.IsEmpty, font.Family + " glyph " + glyph);
                    continue;
                }

                if (header.IsComposite)
                {
                    composites++;
                }

                if (header.ContourCount == 0)
                {
                    Assert.IsTrue(outline.IsEmpty, font.Family + " glyph " + glyph);
                    continue;
                }

                if (outline.IsEmpty)
                {
                    // Anchor-only glyphs are the one legitimate case.
                    Assert.IsTrue(header.ContourCount > 0, font.Family + " glyph " + glyph + " has components but no outline");
                    continue;
                }

                nonEmpty++;
                RectangleF bounds = outline.Bounds;
                Assert.IsFalse(outline.Path.IsEmpty);
                const float Tolerance = 2f;
                Assert.IsGreaterThanOrEqualTo(header.XMin - Tolerance, bounds.X, font.Family + " glyph " + glyph);
                Assert.IsGreaterThanOrEqualTo(header.YMin - Tolerance, bounds.Y, font.Family + " glyph " + glyph);
                Assert.IsLessThanOrEqualTo(header.XMax + Tolerance, bounds.X + bounds.Width, font.Family + " glyph " + glyph);
                Assert.IsLessThanOrEqualTo(header.YMax + Tolerance, bounds.Y + bounds.Height, font.Family + " glyph " + glyph);
                if (!header.IsComposite)
                {
                    if ((loaded.Head.Flags & 0x0002) != 0 && loaded.Hmtx is not null && loaded.Glyf.GetMetricsGlyphId(glyph) == glyph)
                    {
                        Assert.AreEqual(loaded.Hmtx.GetSideBearing(glyph), header.XMin, font.Family + " glyph " + glyph + ": the left side bearing is the left edge of the glyph box.");
                    }
                }
            }

            Assert.IsGreaterThan(0, nonEmpty, font.Family);
            Assert.AreEqual(0, loaded.Sink.Diagnostics.Count, font.Family + ": " + string.Join("; ", loaded.Sink.Diagnostics.Select(static d => d.Message)));
        }

        Assert.IsGreaterThan(3, fonts);
        Assert.IsGreaterThan(0, composites, "The bundled fonts have composite glyphs, such as accented letters.");
    }

    [TestMethod]
    [Requirement("FR-LYT-012")]
    [Requirement("FR-LYT-023")]
    public void NotoSans_LettersHaveTheirContours()
    {
        LoadedFont loaded = LoadTrueTypeFont(TestFontFiles.Get("Noto Sans"))!;
        Assert.IsNotNull(loaded.Cmap);

        Assert.IsTrue(loaded.Cmap.TryGetGlyph('A', out ushort a));
        Assert.IsTrue(loaded.Cmap.TryGetGlyph('I', out ushort bigI));
        Assert.IsTrue(loaded.Cmap.TryGetGlyph('O', out ushort o));
        Assert.IsTrue(loaded.Cmap.TryGetGlyph(' ', out ushort space));
        Assert.IsTrue(loaded.Cmap.TryGetGlyph('é', out ushort eAcute));
        Assert.IsTrue(loaded.Cmap.TryGetGlyph('e', out ushort e));

        Assert.AreEqual(2, loaded.Glyf.GetOutline(a).Path.SubpathCount, "A has an outer contour and the counter.");
        Assert.AreEqual(1, loaded.Glyf.GetOutline(bigI).Path.SubpathCount);
        Assert.AreEqual(2, loaded.Glyf.GetOutline(o).Path.SubpathCount);
        Assert.IsTrue(loaded.Glyf.GetOutline(space).IsEmpty);
        Assert.IsGreaterThan(loaded.Glyf.GetOutline(e).Path.SubpathCount, loaded.Glyf.GetOutline(eAcute).Path.SubpathCount, "The accent adds a contour.");

        // The upright I is made of straight lines (it has serifs-free corners but may have extra points), and the glyph is as high as a capital.
        GlyphOutline outline = loaded.Glyf.GetOutline(bigI);
        Assert.IsTrue(outline.Path.Verbs.ToArray().All(static v => v is PathVerb.MoveTo or PathVerb.LineTo or PathVerb.Close), outline.Path.ToString());
        Assert.IsGreaterThan(0, outline.Bounds.Width);
        Assert.IsGreaterThan(600, outline.Bounds.Height);
        Assert.AreEqual(0, loaded.Sink.Diagnostics.Count);
    }
}

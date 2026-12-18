// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Imaging.Svg;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Imaging.Svg.Filters;
using PowerSharp.Imaging.Tests.Codecs.Png;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Imaging.Tests.Svg;

/// <summary>
/// Tests of advanced SVG text and filters (T14.19.05, FR-IMG-517, FR-IMG-521): <c>textPath</c>, <c>textLength</c> and
/// <c>lengthAdjust</c>, <c>baseline-shift</c> and vertical writing modes, and the <c>feMorphology</c>, <c>feImage</c> and <c>feTile</c>
/// primitives. The task asks for browser goldens; a browser is not part of this unit suite, so every expected value is worked out by hand
/// from SVG 2 and Filter Effects Module Level 1 over a fake shaper whose every glyph advances half an em (5 at font size 10), with an
/// ascent of 0.8 em and a descent of 0.2 em.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-517")]
[Requirement("FR-IMG-521")]
public sealed class SvgAdvancedTests
{
    private const string Ns = "http://www.w3.org/2000/svg";

    private static readonly CancellationToken s_none = CancellationToken.None;

    private sealed class FakeShaper : ISvgTextShaper
    {
        private readonly StubFace _face = new();

        public bool TryShape(string text, in SvgTextFont font, bool rightToLeft, List<SvgShapedItem> items)
        {
            int count = text.Length;
            uint[] ids = new uint[count];
            float[] advances = new float[count];
            var offsets = new PointF[count];
            var clusters = new GlyphCluster[count];
            for (int g = 0; g < count; g++)
            {
                int logical = rightToLeft ? count - 1 - g : g;
                ids[g] = (uint)(text[logical] % 1000);
                advances[g] = font.Size * 0.5f;
                clusters[g] = new GlyphCluster(logical, 1);
            }

            float size = font.Size;
            items.Add(new SvgShapedItem(0, count, _face, size, SyntheticStyle.None, ids, advances, offsets, clusters, new SvgTextMetrics(0.8f * size, 0.2f * size, -0.1f * size, 0.05f * size, 0.3f * size, 0.05f * size)));
            return true;
        }
    }

    private sealed class StubFace : IFontFaceRef
    {
        public StubFace()
        {
            Program = FontProgram.Create(FontProgramFormat.TrueType, Encoding.ASCII.GetBytes("fake font"));
            Identity = FontFaceIdentity.ForProgram("Fake", 400, FontFaceStretch.Normal, FontFaceStyle.Normal, 0, Program);
        }

        public FontFaceIdentity Identity { get; }

        public int UnitsPerEm => 1000;

        public int GlyphCount => 1000;

        public FontFaceMetrics Metrics { get; } = new(0.8f, -0.2f, 0.1f);

        public FontProgram Program { get; }

        public Path GetOutline(uint glyphId)
        {
            return Path.Empty;
        }

        public float GetHorizontalAdvance(uint glyphId)
        {
            return 0.5f;
        }

        public float GetVerticalAdvance(uint glyphId)
        {
            return 1f;
        }
    }

    private static SvgDocument Load(string body)
    {
        string xml = $"<svg xmlns=\"{Ns}\" width=\"200\" height=\"100\" overflow=\"visible\">{body}</svg>";
        return SvgDocument.Load(Encoding.UTF8.GetBytes(xml), new SvgLoadOptions());
    }

    // The text element with the id t, laid out with the fake shaper in its document.
    private static SvgTextLayoutResult? Layout(string body, CollectingDiagnosticsSink? sink = null)
    {
        SvgDocument document = Load(body);
        var cascade = Cascade.Create(document, null, new CancellationCheckpoint(s_none));
        SvgElement text = document.GetElementById("t")!;
        SvgStyle style = cascade.GetStyle(text);
        var reporter = new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink());
        return SvgTextLayout.Layout(text, style, SvgLengthContext.ForElement(style, 200.0, 100.0), cascade, new FakeShaper(), reporter, new SvgLimits(ImageLimits.Default, reporter), document);
    }

    // "a:10,20" for each glyph in drawing order, with " r30" after a glyph of a run that has a transform, separated by spaces.
    private static string Describe(SvgTextLayoutResult? result)
    {
        Assert.IsNotNull(result);
        var parts = new List<string>();
        foreach (SvgTextDraw draw in result.Draws)
        {
            if (draw.Run is not { } run)
            {
                continue;
            }

            float pen = run.Origin.X;
            for (int i = 0; i < run.GlyphCount; i++)
            {
                GlyphCluster cluster = run.Clusters[i];
                string glyph = run.SourceText.Substring(cluster.Start, cluster.Length);
                float x = pen + run.Positions.Offsets[i].X;
                float y = run.Origin.Y + run.Positions.Offsets[i].Y;
                string text = string.Create(CultureInfo.InvariantCulture, $"{glyph}:{Math.Round(x, 3)},{Math.Round(y, 3)}");
                if (!draw.Transform.IsIdentity)
                {
                    text += string.Create(CultureInfo.InvariantCulture, $" r{Math.Round(Math.Atan2(draw.Transform.M12, draw.Transform.M11) * 180.0 / Math.PI, 3)}");
                }

                parts.Add(text);
                pen += run.Positions.Advances[i];
            }
        }

        return string.Join(' ', parts);
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
    }

    private static void AssertCodes(CollectingDiagnosticsSink sink, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, Codes(sink));
    }

    private static void AssertValues(float[] actual, params float[] expected)
    {
        CollectionAssert.AreEqual(expected, actual);
    }

    // ---- textPath ----

    [TestMethod]
    public void TextPath_OnAStraightLine_PlacesEachGlyphByTheMiddleOfItsAdvance()
    {
        // The path runs from (10, 50) to the right. Glyph a: middle 2.5 along, at (12.5, 50); its origin is half the advance back, (10, 50).
        string actual = Describe(Layout("<path id=\"p\" d=\"M 10 50 L 110 50\"/><text id=\"t\" font-size=\"10\"><textPath href=\"#p\">ab</textPath></text>"));
        Assert.AreEqual("a:10,50 b:15,50", actual);
    }

    [TestMethod]
    public void TextPath_StartOffset_IsALengthOrAPercentageOfThePath()
    {
        // 50% of 100 is 50: the glyphs start 50 along the path, at x 60.
        Assert.AreEqual("a:60,50 b:65,50", Describe(Layout("<path id=\"p\" d=\"M 10 50 L 110 50\"/><text id=\"t\" font-size=\"10\"><textPath href=\"#p\" startOffset=\"50%\">ab</textPath></text>")));
        Assert.AreEqual("a:30,50 b:35,50", Describe(Layout("<path id=\"p\" d=\"M 10 50 L 110 50\"/><text id=\"t\" font-size=\"10\"><textPath href=\"#p\" startOffset=\"20\">ab</textPath></text>")));

        // pathLength="10" on a path 100 long: startOffset 5 is half of it, 50 user units.
        Assert.AreEqual("a:60,50", Describe(Layout("<path id=\"p\" d=\"M 10 50 L 110 50\" pathLength=\"10\"/><text id=\"t\" font-size=\"10\"><textPath href=\"#p\" startOffset=\"5\">a</textPath></text>")));
    }

    [TestMethod]
    public void TextPath_OnAVerticalLine_TurnsTheGlyphs()
    {
        // Down the line x = 20: the direction is 90 degrees; glyph a's middle is at (20, 2.5) and its origin half the advance back up, (20, 0).
        string actual = Describe(Layout("<path id=\"p\" d=\"M 20 0 L 20 100\"/><text id=\"t\" font-size=\"10\"><textPath href=\"#p\">ab</textPath></text>"));
        Assert.AreEqual("a:20,0 r90 b:20,5 r90", actual);
    }

    [TestMethod]
    public void TextPath_AroundACorner_FollowsEachSegment_AndHidesGlyphsPastTheEnd()
    {
        // M 0 0 L 10 0 L 10 15 is 25 long. a and b sit on the first segment; c's middle (12.5) is 2.5 down the second, at (10, 2.5), turned
        // 90 degrees with its origin at (10, 0); d's middle (17.5) at (10, 7.5) puts its origin at (10, 5); e's middle 22.5 at (10, 12.5)
        // puts it at (10, 10); f's middle (27.5) is past the end and f is hidden.
        string actual = Describe(Layout("<path id=\"p\" d=\"M 0 0 L 10 0 L 10 15\"/><text id=\"t\" font-size=\"10\"><textPath href=\"#p\">abcdef</textPath></text>"));
        Assert.AreEqual("a:0,0 b:5,0 c:10,0 r90 d:10,5 r90 e:10,10 r90", actual);

        // A glyph whose middle is before the start (a negative startOffset) is hidden too.
        Assert.AreEqual("b:0,0", Describe(Layout("<path id=\"p\" d=\"M 0 0 L 100 0\"/><text id=\"t\" font-size=\"10\"><textPath href=\"#p\" startOffset=\"-5\">ab</textPath></text>")));
    }

    [TestMethod]
    public void TextPath_DyOffsetsAcrossAndDxAlong_AndTheTextContinuesFromTheEnd()
    {
        // dy 3 moves the baseline 3 below the path (y down); dx 4 moves 4 along it. After the textPath the current position is the end
        // of the path, (110, 50), where c starts.
        string actual = Describe(Layout(
            "<path id=\"p\" d=\"M 10 50 L 110 50\"/><text id=\"t\" font-size=\"10\"><textPath href=\"#p\"><tspan dy=\"3\">a</tspan><tspan dx=\"4\">b</tspan></textPath>c</text>"));
        Assert.AreEqual("a:10,53 b:19,53 c:110,50", actual);
    }

    [TestMethod]
    public void TextPath_PathAttributeAndSideRight()
    {
        // SVG 2's path attribute gives the geometry in place of href.
        Assert.AreEqual("a:0,20 b:5,20", Describe(Layout("<text id=\"t\" font-size=\"10\"><textPath path=\"M 0 20 L 100 20\" href=\"#none\">ab</textPath></text>")));

        // side="right" reverses the path: from (100, 0) to the left, turned 180 degrees, glyph a's origin at (100, 0).
        SvgTextLayoutResult? reversed = Layout("<path id=\"p\" d=\"M 0 0 L 100 0\"/><text id=\"t\" font-size=\"10\"><textPath href=\"#p\" side=\"right\">a</textPath></text>");
        Assert.IsNotNull(reversed);
        GlyphRun run = reversed.Draws[0].Run!;
        Assert.AreEqual(100f, run.Origin.X, 1e-4f);
        Assert.AreEqual(0f, run.Origin.Y, 1e-4f);
        Assert.AreEqual(-1f, reversed.Draws[0].Transform.M11, 1e-5f);
    }

    [TestMethod]
    public void TextPath_ReferencedElementTransform_AppliesToThePath()
    {
        // The rect's transform moves its outline by (0, 30): the top edge, where the path starts, runs along y = 30.
        Assert.AreEqual("a:0,30 b:5,30", Describe(Layout("<rect id=\"p\" width=\"100\" height=\"10\" transform=\"translate(0 30)\"/><text id=\"t\" font-size=\"10\"><textPath href=\"#p\">ab</textPath></text>")));
    }

    [TestMethod]
    public void TextPath_TextAnchorMiddle_CentresOnTheStartOffset()
    {
        // Two glyphs advance 10; middle shifts them back by 5 from startOffset 50: a's middle at 47.5, origin 45.
        Assert.AreEqual("a:45,0 b:50,0", Describe(Layout("<path id=\"p\" d=\"M 0 0 L 100 0\"/><text id=\"t\" font-size=\"10\" text-anchor=\"middle\"><textPath href=\"#p\" startOffset=\"50\">ab</textPath></text>")));
    }

    [TestMethod]
    public void TextPath_ThatCannotBeFound_IsNotRendered()
    {
        var sink = new CollectingDiagnosticsSink();
        Assert.AreEqual("c:0,0", Describe(Layout("<text id=\"t\" x=\"0\" y=\"0\" font-size=\"10\"><textPath href=\"#missing\">ab</textPath>c</text>", sink)));
        AssertCodes(sink, "PS1410");
    }

    // ---- textLength and lengthAdjust ----

    [TestMethod]
    public void TextLength_Spacing_SpreadsTheCharacters()
    {
        // Natural length 15, asked 30: 15 more over two gaps, 7.5 each: a 0, b 5 + 7.5, c 10 + 15.
        Assert.AreEqual("a:0,0 b:12.5,0 c:25,0", Describe(Layout("<text id=\"t\" x=\"0\" y=\"0\" font-size=\"10\" textLength=\"30\">abc</text>")));
    }

    [TestMethod]
    public void TextLength_OnATspan_MovesWhatFollows()
    {
        // The tspan's "ab" is 10 long and asked 20: b moves 10, and c after it moves the whole 10.
        Assert.AreEqual("a:0,0 b:15,0 c:20,0", Describe(Layout("<text id=\"t\" x=\"0\" y=\"0\" font-size=\"10\"><tspan textLength=\"20\">ab</tspan>c</text>")));

        // text-anchor end puts the end of the adjusted chunk (25 long) at x 100.
        Assert.AreEqual("a:75,0 b:90,0 c:95,0", Describe(Layout("<text id=\"t\" x=\"100\" y=\"0\" font-size=\"10\" text-anchor=\"end\"><tspan textLength=\"20\">ab</tspan>c</text>")));
    }

    [TestMethod]
    public void TextLength_SpacingAndGlyphs_StretchesTheGlyphs()
    {
        // 15 stretched to 30 is a factor 2: the glyph origins double from x 0 and each glyph is scaled by 2 along the line.
        SvgTextLayoutResult? result = Layout("<text id=\"t\" x=\"0\" y=\"0\" font-size=\"10\" textLength=\"30\" lengthAdjust=\"spacingAndGlyphs\">abc</text>");
        Assert.AreEqual("a:0,0 r0 b:10,0 r0 c:20,0 r0", Describe(result));
        Assert.IsTrue(result!.Draws.All(static draw => draw.Transform.M11 == 2f && draw.Transform.M22 == 1f));

        // The cells are stretched too: 0 to 30 wide.
        Assert.AreEqual(0f, result.Bounds.X, 1e-4f);
        Assert.AreEqual(30f, result.Bounds.Width, 1e-4f);
    }

    [TestMethod]
    public void TextLength_AcrossChunks_IsReportedAndIgnored()
    {
        var sink = new CollectingDiagnosticsSink();
        Assert.AreEqual("a:0,0 b:50,0", Describe(Layout("<text id=\"t\" x=\"0 50\" y=\"0\" font-size=\"10\" textLength=\"30\">ab</text>", sink)));
        AssertCodes(sink, "PS1410");
    }

    // ---- baseline-shift ----

    [TestMethod]
    public void BaselineShift_RaisesAndLowersWithoutMovingThePen()
    {
        // super raises by a third of 10, sub lowers by a fifth, 5 raises by 5, 50% raises by half the font size; the pen goes on at 5 per glyph.
        string actual = Describe(Layout(
            "<text id=\"t\" x=\"0\" y=\"20\" font-size=\"10\">a<tspan baseline-shift=\"super\">b</tspan><tspan baseline-shift=\"sub\">c</tspan>"
            + "<tspan baseline-shift=\"5\">d</tspan><tspan baseline-shift=\"50%\">e</tspan>f</text>"));
        Assert.AreEqual("a:0,20 b:5,16.667 c:10,22 d:15,15 e:20,15 f:25,20", actual);
    }

    [TestMethod]
    public void BaselineShift_OfNestedTspans_AddsUp()
    {
        Assert.AreEqual("a:0,15 b:5,10", Describe(Layout("<text id=\"t\" x=\"0\" y=\"20\" font-size=\"10\"><tspan baseline-shift=\"5\">a<tspan baseline-shift=\"5\">b</tspan></tspan></text>")));
    }

    // ---- vertical writing modes ----

    [TestMethod]
    public void Vertical_LatinGlyphs_TurnClockwiseAndCentreOnTheColumn()
    {
        // tb-rl, column x 50: a Latin letter is R in UAX #50 and turns 90 degrees. Its ascent 8 and descent 2 centre on the column with the
        // baseline at 50 - (8 - 2) / 2 = 47; it advances 5 down the column from y 10.
        Assert.AreEqual("a:47,10 r90 b:47,15 r90", Describe(Layout("<text id=\"t\" x=\"50\" y=\"10\" font-size=\"10\" writing-mode=\"tb-rl\">ab</text>")));
    }

    [TestMethod]
    public void Vertical_Ideographs_StandUpright()
    {
        // U in UAX #50: upright, centred on x 50 (half the advance 5 to the left), with the em box of 10 (ascent plus descent) from the pen
        // down: the baseline is at the pen plus the ascent 8.
        SvgTextLayoutResult? result = Layout("<text id=\"t\" x=\"50\" y=\"10\" font-size=\"10\" writing-mode=\"vertical-rl\">\u6C34\u706B</text>");
        Assert.AreEqual("\u6C34:47.5,18 \u706B:47.5,28", Describe(result));

        // The cells: 47.5 to 52.5 across, 10 to 30 down.
        Assert.AreEqual(new RectangleF(47.5f, 10f, 5f, 20f), result!.Bounds);
    }

    [TestMethod]
    public void Vertical_TurnedGlyphCells_AreRotated()
    {
        // The cell of a (x 47 to 52, y 2 to 12) turned about its origin (47, 10) spans x 45 to 55 and y 10 to 15; b's continues to 20.
        SvgTextLayoutResult? result = Layout("<text id=\"t\" x=\"50\" y=\"10\" font-size=\"10\" writing-mode=\"tb\">ab</text>");
        Assert.IsNotNull(result);
        Assert.AreEqual(45f, result.Bounds.X, 1e-4f);
        Assert.AreEqual(10f, result.Bounds.Y, 1e-4f);
        Assert.AreEqual(10f, result.Bounds.Width, 1e-4f);
        Assert.AreEqual(10f, result.Bounds.Height, 1e-4f);
    }

    [TestMethod]
    public void Vertical_GlyphOrientationAndSideways_OverrideUax50()
    {
        // glyph-orientation-vertical 0 stands Latin upright; sideways-rl turns ideographs.
        Assert.AreEqual("a:47.5,18 b:47.5,28", Describe(Layout("<text id=\"t\" x=\"50\" y=\"10\" font-size=\"10\" writing-mode=\"tb-rl\" glyph-orientation-vertical=\"0\">ab</text>")));
        Assert.AreEqual("\u6C34:47,10 r90", Describe(Layout("<text id=\"t\" x=\"50\" y=\"10\" font-size=\"10\" writing-mode=\"sideways-rl\">\u6C34</text>")));
    }

    [TestMethod]
    public void Vertical_AnchorAndOffsetsRunDownTheColumn()
    {
        // text-anchor middle centres the 20 of two upright glyphs on y 10: the first box starts at 0; dy 5 moves down, dx 3 across.
        Assert.AreEqual("\u6C34:47.5,8 \u706B:47.5,18", Describe(Layout("<text id=\"t\" x=\"50\" y=\"10\" font-size=\"10\" writing-mode=\"tb\" text-anchor=\"middle\">\u6C34\u706B</text>")));
        Assert.AreEqual("\u6C34:50.5,23", Describe(Layout("<text id=\"t\" x=\"50\" y=\"10\" dx=\"3\" dy=\"5\" font-size=\"10\" writing-mode=\"tb\">\u6C34</text>")));
    }

    [TestMethod]
    public void Vertical_Decorations_AreReportedAndNotDrawn()
    {
        var sink = new CollectingDiagnosticsSink();
        SvgTextLayoutResult? result = Layout("<text id=\"t\" x=\"50\" y=\"10\" font-size=\"10\" writing-mode=\"tb\" text-decoration=\"underline\">\u6C34</text>", sink);
        Assert.IsNotNull(result);
        Assert.IsTrue(result.Draws.All(static draw => draw.Rectangle is null));
        AssertCodes(sink, "PS1410");
    }

    [TestMethod]
    public void WritingMode_Rl_IsHorizontalWithoutADiagnostic()
    {
        // SVG 2: rl and rl-tb compute to horizontal-tb.
        var sink = new CollectingDiagnosticsSink();
        Assert.AreEqual("a:0,0 b:5,0", Describe(Layout("<text id=\"t\" x=\"0\" y=\"0\" font-size=\"10\" writing-mode=\"rl-tb\">ab</text>", sink)));
        Assert.IsEmpty(sink.Diagnostics);
    }

    // ---- feMorphology, feTile and feImage in the graph ----

    private static SvgFilterGraph Graph(string primitives)
    {
        SvgDocument document = Load($"<defs><filter id=\"f\" color-interpolation-filters=\"sRGB\">{primitives}</filter></defs>");
        var cascade = Cascade.Create(document, new DiagnosticsReporter(new CollectingDiagnosticsSink()), new CancellationCheckpoint(s_none));
        return SvgFilterGraph.Create(document.GetElementById("f")!, cascade);
    }

    // A region of width × height user units on a grid of one pixel per unit.
    private static FilterFrame Frame(int width, int height)
    {
        return new FilterFrame(0.0, 0.0, width, height, width, height, null, false, 100.0, 100.0);
    }

    private static FilterImage Row(params float[] alphas)
    {
        // Grey premultiplied pixels whose colour equals their alpha.
        var image = new FilterImage(alphas.Length, 1);
        for (int i = 0; i < alphas.Length; i++)
        {
            image.Pixels[(i * 4) + 0] = alphas[i];
            image.Pixels[(i * 4) + 1] = alphas[i];
            image.Pixels[(i * 4) + 2] = alphas[i];
            image.Pixels[(i * 4) + 3] = alphas[i];
        }

        return image;
    }

    private static float[] Alphas(FilterImage image)
    {
        float[] alphas = new float[image.Width * image.Height];
        for (int i = 0; i < alphas.Length; i++)
        {
            alphas[i] = image.Pixels[(i * 4) + 3];
        }

        return alphas;
    }

    [TestMethod]
    public void Morphology_Dilate_TakesTheMaximumOverTheWindow()
    {
        // Radius 1: a window of 3. The lone pixel at 3 spreads to 2 and 4; the 0.5 at 0 spreads to 1.
        FilterImage result = Graph("<feMorphology operator=\"dilate\" radius=\"1\"/>").Evaluate(Row(0.5f, 0f, 0f, 1f, 0f, 0f, 0f), Frame(7, 1), s_none);
        AssertValues(Alphas(result), 0.5f, 0.5f, 1f, 1f, 1f, 0f, 0f);
    }

    [TestMethod]
    public void Morphology_Erode_TakesTheMinimumPerComponent_AndTheEdgesAreTransparent()
    {
        // Three equal rows of 0.2 0.8 0.5 0.9 0.9, radius 1: each pixel is the least over its 3 × 3 window; past the edges is transparent,
        // so the first and last columns, and the top and bottom rows, become 0. The middle row: 0, 0.2, 0.5, 0.5, 0.
        float[] values = [0.2f, 0.8f, 0.5f, 0.9f, 0.9f];
        var source = new FilterImage(5, 3);
        for (int y = 0; y < 3; y++)
        {
            for (int x = 0; x < 5; x++)
            {
                Array.Fill(source.Pixels, values[x], ((y * 5) + x) * 4, 4);
            }
        }

        float[] alphas = Alphas(Graph("<feMorphology radius=\"1\"/>").Evaluate(source, Frame(5, 3), s_none));
        AssertValues(alphas[0..5], 0f, 0f, 0f, 0f, 0f);
        AssertValues(alphas[5..10], 0f, 0.2f, 0.5f, 0.5f, 0f);
        AssertValues(alphas[10..15], 0f, 0f, 0f, 0f, 0f);
    }

    [TestMethod]
    public void Morphology_TwoRadii_AndZeroRadius()
    {
        // radius "1 0": a zero radius on either axis disables the primitive, which passes its input through.
        FilterImage source = Row(0f, 1f, 0f);
        AssertValues(Alphas(Graph("<feMorphology operator=\"dilate\" radius=\"1 0\"/>").Evaluate(source, Frame(3, 1), s_none)), 0f, 1f, 0f);
        AssertValues(Alphas(Graph("<feMorphology operator=\"dilate\" radius=\"0\"/>").Evaluate(source, Frame(3, 1), s_none)), 0f, 1f, 0f);

        // Along y on a 1 × 3 column with radius "0 1" disables it too; radius "1" dilates the column.
        var column = new FilterImage(1, 3);
        column.Pixels[(1 * 4) + 3] = 1f;
        AssertValues(Alphas(Graph("<feMorphology operator=\"dilate\" radius=\"1\"/>").Evaluate(column, Frame(1, 3), s_none)), 1f, 1f, 1f);
    }

    [TestMethod]
    public void Tile_RepeatsTheSubregionOfItsInputOverItsOwn()
    {
        // The input is the 2 × 2 top-left corner of a 4 × 4 source (red at (0, 0), blue at (1, 1)); feTile repeats it every 2 pixels.
        var source = new FilterImage(4, 4);
        source.Pixels[0] = 1f;
        source.Pixels[3] = 1f;
        int blue = ((1 * 4) + 1) * 4;
        source.Pixels[blue + 2] = 1f;
        source.Pixels[blue + 3] = 1f;
        FilterImage result = Graph("<feOffset x=\"0\" y=\"0\" width=\"2\" height=\"2\" result=\"t\"/><feTile in=\"t\"/>").Evaluate(source, Frame(4, 4), s_none);
        for (int y = 0; y < 4; y++)
        {
            for (int x = 0; x < 4; x++)
            {
                int at = ((y * 4) + x) * 4;
                bool red = x % 2 == 0 && y % 2 == 0;
                bool isBlue = x % 2 == 1 && y % 2 == 1;
                string where = string.Create(CultureInfo.InvariantCulture, $"({x}, {y})");
                Assert.AreEqual(red ? 1f : 0f, result.Pixels[at], where);
                Assert.AreEqual(isBlue ? 1f : 0f, result.Pixels[at + 2], where);
                Assert.AreEqual(red || isBlue ? 1f : 0f, result.Pixels[at + 3], where);
            }
        }
    }

    [TestMethod]
    public void Image_TakesThePixelsThatTheCallerPrepared()
    {
        SvgFilterGraph graph = Graph("<feImage href=\"#x\"/>");
        FilterImage prepared = Row(0.25f, 0.75f);
        FilterImage result = graph.Evaluate(new FilterImage(2, 1), Frame(2, 1), node => node.Kind == FilterPrimitiveKind.Image ? prepared : null, s_none);
        AssertValues(Alphas(result), 0.25f, 0.75f);

        // Without prepared pixels, or with pixels of another size, the image is transparent black.
        AssertValues(Alphas(graph.Evaluate(Row(1f, 1f), Frame(2, 1), s_none)), 0f, 0f);
        AssertValues(Alphas(graph.Evaluate(Row(1f, 1f), Frame(2, 1), _ => Row(1f), s_none)), 0f, 0f);
    }

    // ---- feImage in the render tree ----

    private sealed class RecordingRasterizer : IDisplayListRasterizer
    {
        internal List<string> Lists { get; } = [];

        public RasterImage Rasterize(DisplayList list, PixelSize size, CancellationToken ct)
        {
            Lists.Add(DisplayListTextWriter.ToText(list));
            return RasterImage.Create(size.Width, size.Height, PixelFormat.Rgba32Premultiplied);
        }
    }

    private sealed class RecordingSink : ISvgFilterImageSink
    {
        internal List<(int Width, int Height, byte[] Pixels)> Images { get; } = [];

        public ImageId AddImage(DisplayListBuilder builder, RasterImage image, CancellationToken ct)
        {
            byte[] pixels = new byte[image.Width * image.Height * 4];
            for (int y = 0; y < image.Height; y++)
            {
                image.GetRowSpan(y).CopyTo(pixels.AsSpan(y * image.Width * 4));
            }

            Images.Add((image.Width, image.Height, pixels));
            return builder.AddImage(ImageResource.CreateRaster(BlobId.Compute(pixels), PowerSharp.Graphics.Images.ImageFormat.Png, new Size2I(image.Width, image.Height)));
        }
    }

    private static string Render(string body, SvgFilterSettings settings, CollectingDiagnosticsSink? sink = null)
    {
        SvgDocument document = Load(body);
        var builder = new DisplayListBuilder(new SizeF(200f, 100f));
        new SvgRenderTree(document, new SvgRenderOptions { Filters = settings }, new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink())).Render(builder);
        return DisplayListTextWriter.ToText(builder.Build());
    }

    [TestMethod]
    public void Tree_ImageOfAnElement_RendersItOnTheGridOfTheFilter()
    {
        // The rectangle (10, 10, 40 × 20) has the region 6, 8, 48 × 24, two pixels per unit: the grid map is scale 2, translate (-12, -16).
        // The referenced circle is rendered under that map into a list of its own, which the rasterizer receives after the content.
        var rasterizer = new RecordingRasterizer();
        var sink = new CollectingDiagnosticsSink();
        Render(
            "<defs><rect id=\"r\" x=\"20\" y=\"12\" width=\"4\" height=\"4\" fill=\"red\"/></defs><filter id=\"f\"><feImage href=\"#r\"/></filter>"
            + "<rect x=\"10\" y=\"10\" width=\"40\" height=\"20\" filter=\"url(#f)\"/>",
            new SvgFilterSettings { Rasterizer = rasterizer, Images = new RecordingSink() },
            sink);
        Assert.HasCount(2, rasterizer.Lists);
        Assert.Contains("M 10 10 L 50 10 L 50 30 L 10 30 Z", rasterizer.Lists[0]);
        Assert.Contains("[2 0 0 2 -12 -16]", rasterizer.Lists[1]);
        Assert.Contains("M 20 12 L 24 12 L 24 16 L 20 16 Z", rasterizer.Lists[1]);
        Assert.DoesNotContain("M 10 10", rasterizer.Lists[1]);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void Tree_ImageOfAnElementThatUsesTheSameFilter_StopsTheCycle()
    {
        // The group's filter renders the group again through feImage; inside, the filter is not applied again (PS1410).
        var rasterizer = new RecordingRasterizer();
        var sink = new CollectingDiagnosticsSink();
        Render(
            "<filter id=\"f\"><feImage href=\"#g\"/></filter><g id=\"g\" filter=\"url(#f)\"><rect x=\"10\" y=\"10\" width=\"40\" height=\"20\"/></g>",
            new SvgFilterSettings { Rasterizer = rasterizer, Images = new RecordingSink() },
            sink);
        Assert.HasCount(2, rasterizer.Lists);
        Assert.Contains("M 10 10 L 50 10 L 50 30 L 10 30 Z", rasterizer.Lists[1]);
        CollectionAssert.Contains(Codes(sink), "PS1410");
    }

    [TestMethod]
    public void Tree_ImageOfAMissingElement_IsTransparentWithoutADiagnostic()
    {
        var rasterizer = new RecordingRasterizer();
        var images = new RecordingSink();
        var sink = new CollectingDiagnosticsSink();
        Render(
            "<filter id=\"f\"><feImage href=\"#missing\"/></filter><rect x=\"10\" y=\"10\" width=\"40\" height=\"20\" filter=\"url(#f)\"/>",
            new SvgFilterSettings { Rasterizer = rasterizer, Images = images },
            sink);
        Assert.HasCount(1, rasterizer.Lists);
        Assert.IsTrue(images.Images[0].Pixels.All(static b => b == 0));
        Assert.IsEmpty(sink.Diagnostics);
    }

    // A PNG of 2 × 1 RGB pixels, red then blue.
    private static string RedBluePng()
    {
        byte[] raw = [0, 255, 0, 0, 0, 0, 255];
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            zlib.Write(raw);
        }

        byte[] png = PngBytes.File(PngBytes.Ihdr(2u, 1u, 8, 2), PngBytes.Chunk("IDAT", compressed.ToArray()), PngBytes.Iend());
        return "data:image/png;base64," + Convert.ToBase64String(png);
    }

    [TestMethod]
    public void Tree_ImageOfAPicture_IsPlacedInTheSubregion()
    {
        // The region is 4 × 2 user units at one pixel per unit; preserveAspectRatio none stretches the 2 × 1 picture over it, and
        // pixelated takes the nearest pixel: the pixel centres 0.5 and 1.5 fall on red (u 0.25, 0.75), 2.5 and 3.5 on blue.
        var images = new RecordingSink();
        var sink = new CollectingDiagnosticsSink();
        using var source = new SvgImageSource(new SvgImageOptions());
        Render(
            "<filter id=\"f\" filterUnits=\"userSpaceOnUse\" x=\"0\" y=\"0\" width=\"4\" height=\"2\" color-interpolation-filters=\"sRGB\">"
            + $"<feImage href=\"{RedBluePng()}\" preserveAspectRatio=\"none\" image-rendering=\"pixelated\"/></filter>"
            + "<rect width=\"4\" height=\"2\" filter=\"url(#f)\"/>",
            new SvgFilterSettings { Rasterizer = new RecordingRasterizer(), Images = images, Resolution = 1.0, ImageSource = source },
            sink);
        Assert.IsEmpty(sink.Diagnostics);
        (int width, int height, byte[] pixels) = images.Images[0];
        Assert.AreEqual(4, width);
        Assert.AreEqual(2, height);
        for (int y = 0; y < 2; y++)
        {
            for (int x = 0; x < 4; x++)
            {
                int at = ((y * 4) + x) * 4;
                bool red = x < 2;
                string where = string.Create(CultureInfo.InvariantCulture, $"({x}, {y})");
                Assert.AreEqual(red ? (byte)255 : (byte)0, pixels[at], where);
                Assert.AreEqual(red ? (byte)0 : (byte)255, pixels[at + 2], where);
                Assert.AreEqual((byte)255, pixels[at + 3], where);
            }
        }
    }

    [TestMethod]
    public void Tree_ImageOfAPicture_WithoutASource_IsTransparentWithPs1410()
    {
        var images = new RecordingSink();
        var sink = new CollectingDiagnosticsSink();
        Render(
            $"<filter id=\"f\"><feImage href=\"{RedBluePng()}\"/></filter><rect x=\"10\" y=\"10\" width=\"40\" height=\"20\" filter=\"url(#f)\"/>",
            new SvgFilterSettings { Rasterizer = new RecordingRasterizer(), Images = images },
            sink);
        Assert.IsTrue(images.Images[0].Pixels.All(static b => b == 0));
        AssertCodes(sink, "PS1410");
    }
}

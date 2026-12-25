// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Imaging.Svg;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Imaging.Tests.Svg;

/// <summary>
/// Tests of SVG text (T14.19.01, FR-IMG-516; spec 14 section 6.9.9, SVG 1.1 section 10, SVG 2 section 11): the white space rules, the
/// per-character <c>x</c>, <c>y</c>, <c>dx</c>, <c>dy</c> and <c>rotate</c> lists, <c>text-anchor</c> per chunk, letter and word
/// spacing, decorations and bidirectional text. The layout runs over a fake shaper whose every glyph advances half an em, so that each
/// expected position is worked out by hand from the SVG numbers (font size 10: every glyph advances 5); the real font system is covered
/// by the tests at the end, which need the test fonts of the corpus.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-516")]
public sealed class SvgTextTests
{
    private const string Ns = "http://www.w3.org/2000/svg";

    // Every glyph of the fake font is half an em wide, with the line metrics 0.8 above and 0.2 below the baseline, an underline
    // centred 0.1 em below it and a line-through 0.3 em above it, both 0.05 em thick.
    private sealed class FakeShaper : ISvgTextShaper
    {
        private readonly StubFace _face = new();

        public List<(string Text, bool RightToLeft, SvgTextFont Font)> Calls { get; } = [];

        public bool TryShape(string text, in SvgTextFont font, bool rightToLeft, List<SvgShapedItem> items)
        {
            Calls.Add((text, rightToLeft, font));
            int count = text.Length;
            uint[] ids = new uint[count];
            float[] advances = new float[count];
            var offsets = new PointF[count];
            var clusters = new GlyphCluster[count];
            for (int g = 0; g < count; g++)
            {
                // Right-to-left glyphs come in visual order: the last character first.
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

    private static (SvgDocument Document, Cascade Cascade) Load(string body, string rootAttributes = "")
    {
        string xml = $"<svg xmlns=\"{Ns}\" width=\"200\" height=\"100\" {rootAttributes}>{body}</svg>";
        var document = SvgDocument.Load(Encoding.UTF8.GetBytes(xml), new SvgLoadOptions());
        return (document, Cascade.Create(document, null, new CancellationCheckpoint(CancellationToken.None)));
    }

    // The text element with the id t, laid out with the fake shaper.
    private static SvgTextLayoutResult? Layout(string body, ISvgTextShaper? shaper = null, CollectingDiagnosticsSink? sink = null, ImageLimits? limits = null, string rootAttributes = "")
    {
        (SvgDocument document, Cascade cascade) = Load(body, rootAttributes);
        SvgElement text = document.GetElementById("t")!;
        SvgStyle style = cascade.GetStyle(text);
        var reporter = new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink());
        return SvgTextLayout.Layout(text, style, SvgLengthContext.ForElement(style, 200.0, 100.0), cascade, shaper ?? new FakeShaper(), reporter, new SvgLimits(limits ?? ImageLimits.Default, reporter));
    }

    // "a:10,20" for each glyph in drawing order (a space is "_"), with " r30" after a rotated one, separated by spaces.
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
                string glyph = run.SourceText.Substring(cluster.Start, cluster.Length).Replace(" ", "_", StringComparison.Ordinal);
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

    // ---- white space ----

    [TestMethod]
    public void Whitespace_Default_RemovesNewlinesCollapsesAndTrims()
    {
        string[] result = SvgWhitespace.Process(["  a \n  b\t c  "], [false]);
        // Newlines go, the tab is a space, runs of spaces become one, and the ends are trimmed: "a b c".
        Assert.AreEqual("a b c", string.Join("|", result));
    }

    [TestMethod]
    public void Whitespace_Preserve_TurnsNewlinesAndTabsIntoSpaces()
    {
        string[] result = SvgWhitespace.Process([" a \n b\t "], [true]);
        Assert.AreEqual(" a   b  ", string.Join("|", result));
    }

    [TestMethod]
    public void Whitespace_Default_CollapsesAcrossPiecesAndTrimsTheEnd()
    {
        string[] result = SvgWhitespace.Process(["a ", " b ", " "], [false, false, false]);
        Assert.AreEqual("a |b|", string.Join("|", result));
    }

    [TestMethod]
    public void Whitespace_MixedModes_KeepsTheSpacesOfPreservedPieces()
    {
        // The preserved piece keeps its spaces; the default piece after it drops a leading space that follows a space.
        string[] result = SvgWhitespace.Process(["a", "  b  ", " c "], [false, true, false]);
        Assert.AreEqual("a|  b  |c", string.Join("|", result));
    }

    [TestMethod]
    public void Whitespace_IsPreserve_ReadsTheNearestXmlSpace()
    {
        (SvgDocument document, _) = Load("<g xml:space=\"preserve\"><text id=\"p\"><tspan id=\"q\" xml:space=\"default\"/></text></g><text id=\"d\"/>");
        Assert.IsTrue(SvgWhitespace.IsPreserve(document.GetElementById("p")!));
        Assert.IsFalse(SvgWhitespace.IsPreserve(document.GetElementById("q")!));
        Assert.IsFalse(SvgWhitespace.IsPreserve(document.GetElementById("d")!));
    }

    [TestMethod]
    public void Text_WithDefaultSpace_LaysOutTheCollapsedCharacters()
    {
        // "a b c" at x=10: five characters, 5 wide each.
        string actual = Describe(Layout("<text id=\"t\" x=\"10\" y=\"20\" font-size=\"10\">  a \n  b\t c  </text>"));
        Assert.AreEqual("a:10,20 _:15,20 b:20,20 _:25,20 c:30,20", actual);
    }

    [TestMethod]
    public void Text_WithPreservedSpace_KeepsEverySpace()
    {
        // "a \n b" becomes "a" and three spaces and "b" (the newline is a space): five characters.
        string actual = Describe(Layout("<text id=\"t\" x=\"0\" y=\"10\" font-size=\"10\" xml:space=\"preserve\">a \n b</text>"));
        Assert.AreEqual("a:0,10 _:5,10 _:10,10 _:15,10 b:20,10", actual);
    }

    // ---- positions ----

    [TestMethod]
    public void Text_WithoutPositions_StartsAtTheOriginAndAdvancesGlyphByGlyph()
    {
        Assert.AreEqual("a:10,20 b:15,20 c:20,20", Describe(Layout("<text id=\"t\" x=\"10\" y=\"20\" font-size=\"10\">abc</text>")));
    }

    [TestMethod]
    public void Text_WithXList_StartsAChunkAtEachListedCharacter()
    {
        Assert.AreEqual("a:10,0 b:30,0 c:50,0", Describe(Layout("<text id=\"t\" x=\"10 30 50\" y=\"0\" font-size=\"10\">abc</text>")));
    }

    [TestMethod]
    public void Text_WithXListShorterThanTheText_ContinuesFromThePenAfterTheLast()
    {
        // x="10 30": a at 10, b at 30; c continues after b at 35.
        Assert.AreEqual("a:10,0 b:30,0 c:35,0", Describe(Layout("<text id=\"t\" x=\"10 30\" y=\"0\" font-size=\"10\">abc</text>")));
    }

    [TestMethod]
    public void Text_WithDxAndDy_MovesThePenBeforeTheCharacter()
    {
        // a: pen 0 + dx 1 = 1, y 0 + 3. The pen is 6 after a. b: + dx 2 = 8, dy list has one entry. c: pen 13.
        string actual = Describe(Layout("<text id=\"t\" x=\"0\" y=\"0\" dx=\"1 2\" dy=\"3\" font-size=\"10\">abc</text>"));
        Assert.AreEqual("a:1,3 b:8,3 c:13,3", actual);
    }

    [TestMethod]
    public void Text_WithRotate_RotatesEachGlyphAndRepeatsTheLastValue()
    {
        // rotate="10 20": a by 10, b and c by 20. Each rotated glyph is its own run, rotated about its origin.
        string actual = Describe(Layout("<text id=\"t\" x=\"0\" y=\"0\" rotate=\"10 20\" font-size=\"10\">abc</text>"));
        Assert.AreEqual("a:0,0 r10 b:5,0 r20 c:10,0 r20", actual);
    }

    [TestMethod]
    public void Text_WithTspanPositions_OverridesTheParentAtItsOwnCharacters()
    {
        // a at 0. The tspan starts a chunk at x=50 and moves down by 2; b at 50, c at 55; d goes on in the same chunk at 60, still 2 down.
        string actual = Describe(Layout("<text id=\"t\" x=\"0\" y=\"0\" font-size=\"10\">a<tspan x=\"50\" dy=\"2\">bc</tspan>d</text>"));
        Assert.AreEqual("a:0,0 b:50,2 c:55,2 d:60,2", actual);
    }

    [TestMethod]
    public void Text_WithAParentListAndATspan_AppliesTheParentListByGlobalIndex()
    {
        // x="0 20 40 60": the second and third characters are inside the tspan; the tspan has no list of its own.
        string actual = Describe(Layout("<text id=\"t\" x=\"0 20 40 60\" y=\"0\" font-size=\"10\">a<tspan>bc</tspan>d</text>"));
        Assert.AreEqual("a:0,0 b:20,0 c:40,0 d:60,0", actual);
    }

    [TestMethod]
    public void Text_WithRelativeUnits_ResolvesThemAgainstTheFont()
    {
        // dx="1em" at font size 10 is 10.
        Assert.AreEqual("a:10,0", Describe(Layout("<text id=\"t\" x=\"0\" y=\"0\" dx=\"1em\" font-size=\"10\">a</text>")));
    }

    // ---- text-anchor ----

    [TestMethod]
    [DataRow("start", 50.0)]
    [DataRow("middle", 40.0)]
    [DataRow("end", 30.0)]
    public void TextAnchor_ShiftsTheChunkByItsAdvance(string anchor, double expectedX)
    {
        // "abcd" is 20 wide: middle shifts by -10, end by -20.
        string actual = Describe(Layout($"<text id=\"t\" x=\"50\" y=\"10\" font-size=\"10\" text-anchor=\"{anchor}\">abcd</text>"));
        Assert.StartsWith(string.Create(CultureInfo.InvariantCulture, $"a:{expectedX},10"), actual);
    }

    [TestMethod]
    public void TextAnchor_AppliesToEachChunkSeparately()
    {
        // The list x="20 100" starts a chunk "a" at 20 and a chunk "b cd" at 100. End anchoring: "a" is 5 wide, so it starts at 15;
        // "b cd" is 20 wide, so it starts at 80.
        string actual = Describe(Layout("<text id=\"t\" x=\"20 100\" y=\"0\" font-size=\"10\" text-anchor=\"end\">ab cd</text>"));
        Assert.AreEqual("a:15,0 b:80,0 _:85,0 c:90,0 d:95,0", actual);
    }

    [TestMethod]
    public void TextAnchor_TakesTheValueOfTheFirstCharacterOfTheChunk()
    {
        // The chunk starts in the text element (start); the tspan's end anchor is not the anchor of the chunk.
        string actual = Describe(Layout("<text id=\"t\" x=\"10\" y=\"0\" font-size=\"10\">a<tspan text-anchor=\"end\">b</tspan></text>"));
        Assert.AreEqual("a:10,0 b:15,0", actual);
    }

    [TestMethod]
    public void TextAnchor_InRightToLeftText_CountsFromTheRightEdge()
    {
        // direction rtl: start means the right edge. "abc" is 15 wide with the start anchor, so it ends at x=50 and starts at 35.
        string actual = Describe(Layout("<text id=\"t\" x=\"50\" y=\"0\" font-size=\"10\" direction=\"rtl\">abc</text>"));
        Assert.StartsWith("a:35,0", actual);
    }

    // ---- spacing ----

    [TestMethod]
    public void Spacing_LetterSpacingFollowsEveryCharacterAndWordSpacingEverySpace()
    {
        // a at 0; the pen is 5 + 2 = 7. The space at 7; after it 7 + 5 + 2 + 3 = 17. b at 17.
        string actual = Describe(Layout("<text id=\"t\" x=\"0\" y=\"0\" font-size=\"10\" letter-spacing=\"2\" word-spacing=\"3\">a b</text>"));
        Assert.AreEqual("a:0,0 _:7,0 b:17,0", actual);
    }

    [TestMethod]
    public void Spacing_InEm_IsRelativeToTheFontSize()
    {
        Assert.AreEqual("a:0,0 b:7.5,0", Describe(Layout("<text id=\"t\" x=\"0\" y=\"0\" font-size=\"10\" letter-spacing=\"0.25em\">ab</text>")));
    }

    // ---- decorations ----

    private static RectangleF[] Lines(SvgTextLayoutResult? result)
    {
        Assert.IsNotNull(result);
        return [.. result.Draws.Where(static draw => draw.Rectangle is not null).Select(static draw => draw.Rectangle!.Bounds)];
    }

    [TestMethod]
    public void Decoration_Underline_DrawsARectangleAtTheUnderlinePosition()
    {
        // Baseline 20; the underline is centred 1 below it (0.1 em) and 0.5 thick: from 20.75 to 21.25, across the two glyphs 0 to 10.
        RectangleF[] lines = Lines(Layout("<text id=\"t\" x=\"0\" y=\"20\" font-size=\"10\" text-decoration=\"underline\">ab</text>"));
        Assert.HasCount(1, lines);
        Assert.AreEqual(new RectangleF(0f, 20.75f, 10f, 0.5f), lines[0]);
    }

    [TestMethod]
    public void Decoration_LineThroughAndOverline_UseTheirPositions()
    {
        // Line-through: centred 3 above the baseline (0.3 em), 0.5 thick: 16.75 to 17.25. Overline: at the ascent 8 above the baseline, from 12 to 12.5.
        RectangleF[] lines = Lines(Layout("<text id=\"t\" x=\"0\" y=\"20\" font-size=\"10\" text-decoration=\"overline line-through\">ab</text>"));
        Assert.HasCount(2, lines);
        Assert.AreEqual(new RectangleF(0f, 12f, 10f, 0.5f), lines[0]);
        Assert.AreEqual(new RectangleF(0f, 16.75f, 10f, 0.5f), lines[1]);
    }

    [TestMethod]
    public void Decoration_OfTheTextElement_ReachesTheTextOfItsTspans()
    {
        // Two parts of the text with different owners: each gets its line, 0 to 5 and 5 to 10.
        RectangleF[] lines = Lines(Layout("<text id=\"t\" x=\"0\" y=\"20\" font-size=\"10\" text-decoration=\"underline\">a<tspan fill=\"red\">b</tspan></text>"));
        Assert.HasCount(2, lines);
        Assert.AreEqual(new RectangleF(0f, 20.75f, 5f, 0.5f), lines[0]);
        Assert.AreEqual(new RectangleF(5f, 20.75f, 5f, 0.5f), lines[1]);
    }

    [TestMethod]
    public void Decoration_None_DrawsNoLine()
    {
        Assert.IsEmpty(Lines(Layout("<text id=\"t\" x=\"0\" y=\"20\" font-size=\"10\">ab</text>")));
    }

    // ---- fonts ----

    [TestMethod]
    public void Font_PropertiesReachTheShaper()
    {
        var shaper = new FakeShaper();
        _ = Layout("<text id=\"t\" x=\"0\" y=\"0\" font-size=\"12\" font-family=\"'Times New Roman', serif\" font-weight=\"bold\" font-style=\"italic\">a<tspan font-size=\"20\" font-weight=\"400\">b</tspan></text>", shaper);
        Assert.HasCount(2, shaper.Calls);
        SvgTextFont first = shaper.Calls[0].Font;
        Assert.AreEqual(12f, first.Size);
        Assert.IsTrue(first.Bold);
        Assert.IsTrue(first.Italic);
        Assert.AreEqual("Times New Roman|serif", string.Join("|", first.Families));
        SvgTextFont second = shaper.Calls[1].Font;
        Assert.AreEqual(20f, second.Size);
        Assert.IsFalse(second.Bold);
    }

    [TestMethod]
    public void Font_SameFontAcrossTspans_IsShapedAsOneRun()
    {
        // The same font in both: the string "ab" goes to the shaper once, so that letters join across the element boundary.
        var shaper = new FakeShaper();
        _ = Layout("<text id=\"t\" x=\"0\" y=\"0\" font-size=\"10\">a<tspan fill=\"red\">b</tspan></text>", shaper);
        Assert.HasCount(1, shaper.Calls);
        Assert.AreEqual("ab", shaper.Calls[0].Text);
    }

    [TestMethod]
    [DataRow("'Times New Roman', Georgia, serif", "Times New Roman|Georgia|serif")]
    [DataRow("Arial,sans-serif", "Arial|sans-serif")]
    [DataRow("  \"Noto Sans\"  ", "Noto Sans")]
    [DataRow("", "")]
    public void ParseFamilies_SplitsOnCommasAndRemovesQuotes(string value, string expected)
    {
        Assert.AreEqual(expected, string.Join('|', SvgTextLayout.ParseFamilies(value)));
    }

    [TestMethod]
    public void GenericFamilies_MapToLists_AndOtherNamesToNone()
    {
        foreach (string generic in new[] { "serif", "sans-serif", "monospace", "cursive", "fantasy", "SERIF" })
        {
            Assert.IsNotEmpty(SvgFontTextShaper.GetGenericFamilies(generic), generic);
        }

        Assert.IsEmpty(SvgFontTextShaper.GetGenericFamilies("Arial"));
    }

    [TestMethod]
    public void Shaper_WithoutAFont_ReportsAndDrawsNothing()
    {
        var sink = new CollectingDiagnosticsSink();
        SvgTextLayoutResult? result = Layout("<text id=\"t\" x=\"0\" y=\"0\" font-size=\"10\">ab</text>", new NoFontShaper(), sink);
        Assert.IsNull(result);
        Assert.AreEqual("PS1410", string.Join(",", sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)));
    }

    private sealed class NoFontShaper : FakeShaperBase
    {
        public override bool TryShape(string text, in SvgTextFont font, bool rightToLeft, List<SvgShapedItem> items)
        {
            return false;
        }
    }

    private abstract class FakeShaperBase : ISvgTextShaper
    {
        public abstract bool TryShape(string text, in SvgTextFont font, bool rightToLeft, List<SvgShapedItem> items);
    }

    // ---- bidirectional text ----

    [TestMethod]
    public void Bidi_HebrewInsideLatin_IsReorderedVisually()
    {
        // "ab " then three Hebrew letters (alef, bet, gimel) then " cd": logical order a b space alef bet gimel space c d. The Hebrew run
        // is right to left, so on screen it reads gimel bet alef; 5 per glyph from x=0.
        var shaper = new FakeShaper();
        string actual = Describe(Layout("<text id=\"t\" x=\"0\" y=\"0\" font-size=\"10\">ab \u05D0\u05D1\u05D2 cd</text>", shaper));
        Assert.AreEqual("a:0,0 b:5,0 _:10,0 \u05D2:15,0 \u05D1:20,0 \u05D0:25,0 _:30,0 c:35,0 d:40,0", actual);
        Assert.IsTrue(shaper.Calls.Any(static call => call.RightToLeft && call.Text == "\u05D0\u05D1\u05D2"));
    }

    [TestMethod]
    public void Bidi_ArabicWithRightToLeftDirection_FlowsFromTheRightEdge()
    {
        // direction rtl: the chunk is anchored with its right edge at x=100 (start = right edge). Four Arabic letters are 20 wide, so the
        // visual first glyph, the last letter in logical order, is at 80.
        string actual = Describe(Layout("<text id=\"t\" x=\"100\" y=\"0\" font-size=\"10\" direction=\"rtl\">\u0633\u0644\u0627\u0645</text>"));
        Assert.AreEqual("\u0645:80,0 \u0627:85,0 \u0644:90,0 \u0633:95,0", actual);
    }

    // ---- limits and unsupported content ----

    [TestMethod]
    public void TextPath_IsReportedAndContributesNothing()
    {
        var sink = new CollectingDiagnosticsSink();
        SvgTextLayoutResult? result = Layout("<text id=\"t\" x=\"0\" y=\"0\" font-size=\"10\"><textPath href=\"#p\">abc</textPath></text>", null, sink);
        Assert.IsNull(result);
        Assert.AreEqual("PS1410", string.Join(",", sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)));
    }

    [TestMethod]
    public void Characters_AreBoundedByTheElementLimit()
    {
        var sink = new CollectingDiagnosticsSink();
        SvgTextLayoutResult? result = Layout("<text id=\"t\" x=\"0\" y=\"0\" font-size=\"10\">abcdefghijklmnopqrstuvwxyz</text>", null, sink, new ImageLimits { MaxSvgElements = 10 });
        Assert.IsNull(result);
        CollectionAssert.Contains(sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value).ToList(), "PS1416");
    }

    [TestMethod]
    public void Tspan_WithDisplayNone_IsLeftOut()
    {
        Assert.AreEqual("a:0,0 c:5,0", Describe(Layout("<text id=\"t\" x=\"0\" y=\"0\" font-size=\"10\">a<tspan display=\"none\">b</tspan>c</text>")));
    }

    // ---- through the render tree ----

    private static string Render(string body, SvgTextSource? source = null, CollectingDiagnosticsSink? sink = null)
    {
        string xml = $"<svg xmlns=\"{Ns}\" width=\"100\" height=\"100\" overflow=\"visible\">{body}</svg>";
        var document = SvgDocument.Load(Encoding.UTF8.GetBytes(xml), new SvgLoadOptions());
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        var options = new SvgRenderOptions { Text = source ?? new SvgTextSource(new FakeShaper()) };
        new SvgRenderTree(document, options, new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink())).Render(builder);
        string[] lines = DisplayListTextWriter.ToText(builder.Build()).Split('\n');
        return string.Join('\n', lines[4..]);
    }

    [TestMethod]
    public void Render_Text_DrawsAGlyphRunWithTheFill()
    {
        string actual = Render("<text x=\"10\" y=\"20\" font-size=\"10\" fill=\"red\">ab</text>");
        // The first line declares the face; then the run with its origin at the start of the text, the two glyphs (id, advance, offset, cluster) and the fill.
        Assert.StartsWith("face1 = Face \"Fake\" weight 400", actual);
        string run = actual[(actual.IndexOf('\n', StringComparison.Ordinal) + 1)..];
        Assert.AreEqual(
            "run1 = GlyphRun {\n  face face1\n  em 10\n  origin (10 20)\n  text \"ab\"\n  glyph 97 5 (0 0) 0 1\n  glyph 98 5 (0 0) 1 1\n}\npaint1 = Solid rgba(1 0 0 1)\nDrawGlyphRun run1 fill paint1\n",
            run);
    }

    [TestMethod]
    public void Render_TextWithoutASource_IsNotRendered()
    {
        string xml = $"<svg xmlns=\"{Ns}\" width=\"100\" height=\"100\"><text x=\"0\" y=\"10\">ab</text></svg>";
        var document = SvgDocument.Load(Encoding.UTF8.GetBytes(xml), new SvgLoadOptions());
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        new SvgRenderTree(document, new SvgRenderOptions(), new DiagnosticsReporter(new CollectingDiagnosticsSink())).Render(builder);
        Assert.IsFalse(DisplayListTextWriter.ToText(builder.Build()).Contains("DrawGlyphRun", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Render_TextWithNoPaint_DrawsNothing()
    {
        string actual = Render("<text x=\"10\" y=\"20\" font-size=\"10\" fill=\"none\">ab</text>");
        Assert.IsFalse(actual.Contains("DrawGlyphRun", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Render_HiddenTspan_IsNotDrawn()
    {
        string visible = Render("<text x=\"10\" y=\"20\" font-size=\"10\"><tspan visibility=\"hidden\">ab</tspan></text>");
        Assert.IsFalse(visible.Contains("DrawGlyphRun", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Render_TextInAClipPath_ClipsToTheGlyphs()
    {
        string actual = Render("<clipPath id=\"c\"><text x=\"10\" y=\"20\" font-size=\"10\">ab</text></clipPath><rect width=\"50\" height=\"50\" clip-path=\"url(#c)\"/>");
        Assert.Contains("PushClipGlyphs", actual);
    }

    [TestMethod]
    public void BoundingBox_IsTheUnionOfTheGlyphCells()
    {
        // Two glyphs at x=10 and 15 on baseline 20 at size 10: cells 5 wide and 10 high (ascent 8 above, descent 2 below): 10, 12, 10 by 10.
        SvgTextLayoutResult? result = Layout("<text id=\"t\" x=\"10\" y=\"20\" font-size=\"10\">ab</text>");
        Assert.IsNotNull(result);
        Assert.AreEqual(new RectangleF(10f, 12f, 10f, 10f), result.Bounds);
    }

    // ---- the real font system ----

    [TestMethod]
    public void MissingFamily_IsStoodInForAsInTheTextOfASlide()
    {
        // Linux has Liberation Sans for Arial. The first family of the provider is not what a slide shows for Arial.
        FontFace other = FontFace.Load(MathTestFont.Create(null))[0];
        FontFace liberation = FontFace.Load(MathTestFont.Create(null))[0];
        var shaper = new SvgFontTextShaper(new TwoFamilies(("Another Family", other), ("Liberation Sans", liberation)));

        Assert.AreSame(liberation, Shape("Arial"), "a stand-in of the family");
        Assert.AreSame(liberation, Shape("No Such Family", "arial"), "the next family of the list has one");
        Assert.AreSame(other, Shape("Arial", "Another Family", first: "Another Family"), "the order of the list");
        Assert.AreSame(other, Shape("No Such Family"), "the last resort");

        IFontFaceRef Shape(string family, string? second = null, string? first = null)
        {
            string[] families = [.. new[] { first, family, second }.OfType<string>()];
            var items = new List<SvgShapedItem>();
            Assert.IsTrue(shaper.TryShape("A", new SvgTextFont(families, 16f, false, false), false, items));
            return items[0].Face;
        }
    }

    [TestMethod]
    public void RealFonts_LatinText_ShapesWithTheProvider()
    {
        var shaper = new SvgFontTextShaper(TestFonts.Provider);
        var items = new List<SvgShapedItem>();
        Assert.IsTrue(shaper.TryShape("Hello", new SvgTextFont(["Noto Sans", "sans-serif"], 16f, false, false), false, items));
        Assert.IsNotEmpty(items);
        int glyphs = items.Sum(static item => item.GlyphIds.Length);
        Assert.AreEqual(5, glyphs);
        Assert.IsTrue(items.SelectMany(static item => item.Advances).All(static advance => advance > 0f));
        Assert.IsTrue(items[0].Metrics.Ascent > 0f);
    }

    [TestMethod]
    public void RealFonts_ArabicText_IsShapedRightToLeftWithJoiningForms()
    {
        var shaper = new SvgFontTextShaper(TestFonts.Provider);
        IReadOnlyList<TestFontFile> fonts = TestFontFiles.ForScript("Arabic");
        if (fonts.Count == 0)
        {
            Assert.Inconclusive("The test font set has no Arabic font yet.");
        }
        var items = new List<SvgShapedItem>();
        Assert.IsTrue(shaper.TryShape("\u0633\u0644\u0627\u0645", new SvgTextFont([fonts[0].Family], 16f, false, false), true, items));
        int glyphs = items.Sum(static item => item.GlyphIds.Length);

        // The lam-alef pair joins into one glyph or the letters stay four: either way the glyphs are in visual order, so that the
        // cluster of the first glyph is the last letter of the text (meem).
        Assert.IsTrue(glyphs is >= 3 and <= 4);
        GlyphCluster first = items[0].Clusters[0];
        Assert.AreEqual(3, first.Start);
    }

    private sealed class TwoFamilies(params (string Name, FontFace Face)[] families) : IFontProvider
    {
        public long Version => 1;

        public FontResolution Resolve(in FontRequest request)
        {
            string name = request.Family;
            return new FontResolution(families.FirstOrDefault(family => family.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Face, request);
        }

        public FontFace? FindFallback(in FallbackRequest request)
        {
            return null;
        }

        public IReadOnlyList<FontFamilyInfo> GetFamilies()
        {
            return [.. families.Select(static family => new FontFamilyInfo(family.Name, 1, ["Regular"]))];
        }
    }
}

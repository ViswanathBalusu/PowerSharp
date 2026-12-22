// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Scene.Tables;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Tables;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Text;

/// <summary>The markers of paragraphs and runs (FR-SCN-501, FR-SCN-503).</summary>
[TestClass]
public sealed class TextElementMarkerTests
{
    private const string Arabic = "\u0633\u0644\u0627\u0645";

    [TestMethod]
    [DataRow(ElementMarkerLevel.Shape, "")]
    [DataRow(ElementMarkerLevel.Paragraph, "para:0[One ][Two][ three] para:1[Four]")]
    [DataRow(ElementMarkerLevel.Run, "para:0 para:0/run:0[One ] para:0/run:1[Two] para:0/run:2[ three] para:1 para:1/run:0[Four]")]
    [DataRow(
        ElementMarkerLevel.Word,
        "para:0 para:0/run:0 para:0@0..3[One][ ] para:0/run:1 para:0@4..7[Two] para:0/run:2[ ] para:0@8..13[three] para:1 para:1/run:0 para:1@0..4[Four]")]
    [DataRow(
        ElementMarkerLevel.Letter,
        "para:0 para:0/run:0 para:0@0..3 para:0@0..1[O] para:0@1..2[n] para:0@2..3[e] para:0@3..4[ ] para:0/run:1 para:0@4..7 para:0@4..5[T] para:0@5..6[w] para:0@6..7[o] "
        + "para:0/run:2 para:0@7..8[ ] para:0@8..13 para:0@8..9[t] para:0@9..10[h] para:0@10..11[r] para:0@11..12[e] para:0@12..13[e] "
        + "para:1 para:1/run:0 para:1@0..4 para:1@0..1[F] para:1@1..2[o] para:1@2..3[u] para:1@3..4[r]")]
    public void Levels_MarkParagraphsRunsWordsAndLetters(ElementMarkerLevel level, string expected)
    {
        using TestSceneEnvironment scene = NewScene(out TextBody body);
        _ = body.Paragraphs[0].AppendRun("One ", Format());
        _ = body.Paragraphs[0].AppendRun("Two", Format(bold: true));
        _ = body.Paragraphs[0].AppendRun(" three", Format());
        _ = body.AddParagraph().AppendRun("Four", Format());

        Assert.AreEqual(expected, GetMarkers(scene.BuildSlide(0, new RenderOptions { ElementMarkers = level })));
    }

    /// <summary>Layout joins runs that look the same; the markers cut them again, also inside a word.</summary>
    [TestMethod]
    [DataRow("One ", "two", "[One ]", "[two]")]
    [DataRow("of", "fice", "[of]", "[fice]")]
    public void RunsThatLookTheSame_HaveMarkersOfTheirOwnAndKeepTheirPlaces(string first, string second, string firstPiece, string secondPiece)
    {
        using TestSceneEnvironment scene = NewScene(out TextBody body);
        _ = body.Paragraphs[0].AppendRun(first, Format());
        _ = body.Paragraphs[0].AppendRun(second, Format());

        ScenePage plain = scene.BuildSlide(0);
        ScenePage marked = scene.BuildSlide(0, new RenderOptions { ElementMarkers = ElementMarkerLevel.Run });

        Assert.HasCount(1, plain.Commands(Opcode.DrawGlyphRun).ToArray());
        Assert.AreEqual($"para:0 para:0/run:0{firstPiece} para:0/run:1{secondPiece}", GetMarkers(marked));
        AssertSameGlyphs(plain, marked);
    }

    /// <summary>A word of two runs is two words, and a ligature belongs to its first letter.</summary>
    [TestMethod]
    [Requirement("FR-SCN-502")]
    public void WordsAreCutAtRuns_AndLigaturesStayWhole()
    {
        using TestSceneEnvironment scene = NewScene(out TextBody body);
        _ = body.Paragraphs[0].AppendRun("o", Format());
        _ = body.Paragraphs[0].AppendRun("ffice", Format(bold: true));

        ScenePage words = scene.BuildSlide(0, new RenderOptions { ElementMarkers = ElementMarkerLevel.Word });
        ScenePage letters = scene.BuildSlide(0, new RenderOptions { ElementMarkers = ElementMarkerLevel.Letter });

        Assert.AreEqual("para:0 para:0/run:0 para:0@0..1[o] para:0/run:1 para:0@1..6[ffice]", GetMarkers(words));
        int glyphs = GetGlyphs(scene.BuildSlide(0)).Length;
        string marked = GetMarkers(letters);
        Assert.AreEqual(glyphs, marked.Count(static c => c == '['), marked);
        if (glyphs < 6)
        {
            Assert.Contains("[ff", marked);
        }

        AssertSameGlyphs(scene.BuildSlide(0), words);
        AssertSameGlyphs(scene.BuildSlide(0), letters);
    }

    /// <summary>A letter with an accent of its own is one letter of two code units.</summary>
    [TestMethod]
    public void Letters_AreGraphemeClusters()
    {
        using TestSceneEnvironment scene = NewScene(out TextBody body);
        _ = body.Paragraphs[0].AppendRun("e\u0301x", Format());

        string[] refs = GetRefs(scene.BuildSlide(0, new RenderOptions { ElementMarkers = ElementMarkerLevel.Letter }));

        Assert.AreEqual("0..3 0..2 2..3", string.Join(' ', refs.Where(static reference => reference.Contains('@')).Select(static reference => reference.Split('@')[1])));
        Assert.IsTrue(refs.All(static reference => ElementRef.TryParse(reference, out _)));
    }

    /// <summary>The marker of a word holds its highlight, glyphs, underline and link, whose parts make up the whole again.</summary>
    [TestMethod]
    [Requirement("FR-SCN-502")]
    [DataRow(TextUnderline.Single)]
    [DataRow(TextUnderline.Dash)]
    [DataRow(TextUnderline.Wavy)]
    [DataRow(TextUnderline.WavyHeavy)]
    public void Words_HaveTheirPartsOfDecorationsAndLinks(TextUnderline underline)
    {
        using TestSceneEnvironment scene = NewScene(out TextBody body);
        RunProperties format = Format();
        format.Underline = underline;
        format.Highlight = ColorSpec.FromSrgb(255, 255, 0);
        format.ClickHyperlink = Hyperlink.NextSlide;
        _ = body.Paragraphs[0].AppendRun("one two", format);

        ScenePage plain = scene.BuildSlide(0);
        ScenePage words = scene.BuildSlide(0, new RenderOptions { ElementMarkers = ElementMarkerLevel.Word });

        Assert.AreEqual("para:0 para:0/run:0 para:0@0..3 path glyphs path link /para:0@0..3 path glyphs path link para:0@4..7 path glyphs path link /para:0@4..7", GetParts(words));
        Assert.AreEqual("para:0 path glyphs path link", GetParts(scene.BuildSlide(0, new RenderOptions { ElementMarkers = ElementMarkerLevel.Paragraph })));
        RectangleF[] whole = GetPaths(plain);
        RectangleF[] parts = GetPaths(words);
        for (int i = 0; i < 2; i++)
        {
            RectangleF[] own = [.. parts.Where((_, index) => index % 2 == i)];
            Assert.HasCount(3, own);
            Assert.AreEqual(whole[i].Left, own[0].Left, 0.01f);
            Assert.AreEqual(whole[i].Right, own[^1].Right, 0.01f);
            Assert.IsTrue(own[0].Right <= own[1].Left + 0.01f && own[1].Right <= own[2].Left + 0.01f);
        }
    }

    [TestMethod]
    [Requirement("FR-SCN-502")]
    public void BentText_HasItsOutlinesAndInvisibleGlyphsInTheMarkers()
    {
        using TestSceneEnvironment scene = NewScene(out TextBody body);
        _ = body.Paragraphs[0].AppendRun("one two", Format());
        body.Properties.Warp = new TextWarp(TextWarpPreset.Wave1);

        ScenePage words = scene.BuildSlide(0, new RenderOptions { ElementMarkers = ElementMarkerLevel.Word });

        Assert.AreEqual("para:0 para:0/run:0 para:0@0..3 path glyphs /para:0@0..3 glyphs para:0@4..7 path glyphs /para:0@4..7", GetParts(words));
        CollectionAssert.AreEqual(GetGlyphs(scene.BuildSlide(0)).Select(static glyph => glyph.Glyph).ToArray(), GetGlyphs(words).Select(static glyph => glyph.Glyph).ToArray());
        Assert.AreEqual("para:0 path para:0 glyphs", GetParts(scene.BuildSlide(0, new RenderOptions { ElementMarkers = ElementMarkerLevel.Paragraph })));
    }

    [TestMethod]
    [Requirement("FR-SCN-503")]
    [DataRow(false)]
    [DataRow(true)]
    public void Paragraphs_ChangeNothingButTheMarkers(bool isBent)
    {
        using TestSceneEnvironment scene = NewScene(out TextBody body);
        RunProperties format = Format();
        format.Underline = TextUnderline.Single;
        _ = body.Paragraphs[0].AppendRun("one ", format);
        _ = body.AddParagraph().AppendRun("two", Format(bold: true));
        body.Properties.Warp = isBent ? new TextWarp(TextWarpPreset.Wave1) : null;

        Opcode[] Commands(ElementMarkerLevel level)
        {
            return [.. scene.BuildSlide(0, new RenderOptions { ElementMarkers = level }).DisplayList.Commands.ToArray().Select(static command => command.Opcode).Where(static opcode => opcode is not (Opcode.BeginElement or Opcode.EndElement))];
        }

        CollectionAssert.AreEqual(Commands(ElementMarkerLevel.Shape), Commands(ElementMarkerLevel.Paragraph));
    }

    [TestMethod]
    public void RightToLeftRuns_AreCutInVisualOrder()
    {
        using TestSceneEnvironment scene = NewScene(out TextBody body);
        RunProperties format = Format();
        format.Language = "ar-SA";
        _ = body.Paragraphs[0].AppendRun(Arabic + " ", format);
        _ = body.Paragraphs[0].AppendRun(Arabic, format);

        ScenePage marked = scene.BuildSlide(0, new RenderOptions { ElementMarkers = ElementMarkerLevel.Run });

        string markers = GetMarkers(marked);
        Assert.IsLessThan(markers.IndexOf("run:0", StringComparison.Ordinal), markers.IndexOf("run:1", StringComparison.Ordinal), markers);
        AssertSameGlyphs(scene.BuildSlide(0), marked);
    }

    /// <summary>Of two Arabic words after a Latin one the second stands left of the first.</summary>
    [TestMethod]
    [Requirement("FR-SCN-503")]
    public void MixedDirections_AreMarkedInVisualOrder()
    {
        using TestSceneEnvironment scene = NewScene(out TextBody body);
        _ = body.Paragraphs[0].AppendRun("ab " + Arabic + " " + Arabic, Format());

        ScenePage page = scene.BuildSlide(0, new RenderOptions { ElementMarkers = ElementMarkerLevel.Word });

        Assert.AreEqual("0..2 8..12 3..7", string.Join(' ', GetRefs(page).Where(static reference => reference.Contains('@')).Select(static reference => reference.Split('@')[1])));
        AssertSameGlyphs(scene.BuildSlide(0), page);
    }

    /// <summary>The words "ab" and "cd" of a line have the bounds of their letters.</summary>
    [TestMethod]
    public void TheBoundsOfAWord_AreThoseOfItsLetters()
    {
        using TestSceneEnvironment scene = NewScene(out TextBody body);
        _ = body.Paragraphs[0].AppendRun("ab cd", Format());

        ElementIndex index = scene.BuildSlide(0, new RenderOptions { ElementMarkers = ElementMarkerLevel.Letter }).DisplayList.Elements;

        string text = GetRefs(scene.BuildSlide(0, new RenderOptions { ElementMarkers = ElementMarkerLevel.Paragraph })).Last();
        RectangleF word = index.FindAll(text + "@3..5").Single().Bounds;
        RectangleF first = index.FindAll(text + "@3..4").Single().Bounds;
        RectangleF second = index.FindAll(text + "@4..5").Single().Bounds;
        Assert.AreEqual(first.Left, word.Left, 0.001f);
        Assert.AreEqual(second.Right, word.Right, 0.001f);
        Assert.IsGreaterThan(index.FindAll(text + "@0..2").Single().Bounds.Right, word.Left);
    }

    [TestMethod]
    public void Cells_AreMarkedWithTheirRefs()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100, 100], [50]);
        TableTestDeck.Write(table[0, 1], "cell");

        ScenePage page = TableDrawing.Build(deck, options: new RenderOptions { ElementMarkers = ElementMarkerLevel.Run });

        Assert.AreEqual($"slide:{deck.Presentation.Slides[0].Id}/shape:{table.Id}/cell:r0c1/text/para:0/run:0", GetRefs(page).Last());
    }

    /// <summary>Lists the markers inside texts, the ends of words, and what is drawn in them.</summary>
    private static string GetParts(ScenePage page)
    {
        DisplayList list = page.DisplayList;
        var parts = new List<string>();
        var open = new Stack<string>();
        foreach (Command command in list.Commands.ToArray())
        {
            switch (command.Opcode)
            {
                case Opcode.BeginElement:
                    open.Push(command.AsBeginElement(list.Payloads).ElementRef.Split("/text/") is [_, var marker] ? marker : string.Empty);
                    if (open.Peek().Length > 0)
                    {
                        parts.Add(open.Peek());
                    }

                    break;
                case Opcode.EndElement:
                    if (open.Pop() is { } closed && closed.Contains('@'))
                    {
                        parts.Add("/" + closed);
                    }

                    break;
                case Opcode.FillPath or Opcode.StrokePath when parts.Count > 0:
                    parts.Add("path");
                    break;
                case Opcode.DrawGlyphRun:
                    parts.Add("glyphs");
                    break;
                case Opcode.Link:
                    parts.Add("link");
                    break;
                default:
                    break;
            }
        }

        return string.Join(' ', parts);
    }

    /// <summary>Gets the bounds of the outlines behind and below text, without that of the shape.</summary>
    private static RectangleF[] GetPaths(ScenePage page)
    {
        return
        [
            .. page.DisplayList.Commands.ToArray().SkipWhile(static command => command.Opcode != Opcode.PushTransform).Where(static command => command.Opcode is Opcode.FillPath or Opcode.StrokePath)
                .Select(command => ((Graphics.Paths.Path)page.DisplayList.Resources[command.Opcode == Opcode.FillPath ? command.AsFillPath().Path : command.AsStrokePath().Path]).Bounds)
                .Where(static bounds => bounds.Height < 60),
        ];
    }

    private static TestSceneEnvironment NewScene(out TextBody body)
    {
        var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(100, 50, 400, 200), "x");
        body = shape.TextBody!;
        body.Paragraphs[0].RemoveItemAt(0);
        return scene;
    }

    private static RunProperties Format(bool bold = false)
    {
        return new RunProperties
        {
            Language = "en-US",
            Bold = bold,
            Latin = new TextFont(TestFonts.DefaultRegularFamily),
            ComplexScript = new TextFont("Noto Sans Arabic"),
        };
    }

    private static string[] GetRefs(ScenePage page)
    {
        return [.. page.Commands(Opcode.BeginElement).Select(command => command.AsBeginElement(page.DisplayList.Payloads).ElementRef)];
    }

    /// <summary>Lists the markers inside texts with the text of the glyph runs after them.</summary>
    private static string GetMarkers(ScenePage page)
    {
        DisplayList list = page.DisplayList;
        string text = string.Empty;
        foreach (Command command in list.Commands.ToArray())
        {
            if (command.Opcode == Opcode.BeginElement && command.AsBeginElement(list.Payloads).ElementRef.Split("/text/") is [_, var marker])
            {
                text += " " + marker;
            }
            else if (command.Opcode == Opcode.DrawGlyphRun && text.Length > 0)
            {
                text += "[" + ((GlyphRun)list.Resources.GlyphRuns[command.AsDrawGlyphRun(list.Payloads).GlyphRun]).SourceText + "]";
            }
        }

        return text.Trim();
    }

    private static void AssertSameGlyphs(ScenePage expected, ScenePage actual)
    {
        (int, uint Glyph, Vector2 Place)[] first = GetGlyphs(expected);
        (int, uint Glyph, Vector2 Place)[] second = GetGlyphs(actual);
        Assert.HasCount(first.Length, second);
        for (int i = 0; i < first.Length; i++)
        {
            Assert.AreEqual(first[i].Glyph, second[i].Glyph);
            Assert.IsLessThan(0.001f, Vector2.Distance(first[i].Place, second[i].Place));
        }
    }

    private static (int Run, uint Glyph, Vector2 Place)[] GetGlyphs(ScenePage page)
    {
        var glyphs = new List<(int, uint, Vector2)>();
        int index = 0;
        foreach (Command command in page.Commands(Opcode.DrawGlyphRun))
        {
            var run = (GlyphRun)page.DisplayList.Resources.GlyphRuns[command.AsDrawGlyphRun(page.DisplayList.Payloads).GlyphRun];
            float pen = run.Origin.X;
            for (int i = 0; i < run.GlyphCount; i++)
            {
                glyphs.Add((index, run.GetGlyphId(i), new Vector2(pen + run.Positions.GetOffset(i).X, run.Origin.Y + run.Positions.GetOffset(i).Y)));
                pen += run.Positions.Advances[i];
            }

            index++;
        }

        return [.. glyphs];
    }
}

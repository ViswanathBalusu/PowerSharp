// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Text;
using PowerSharp.Rendering.Tests.Scene.Tables;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Tables;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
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
    public void Levels_MarkParagraphsAndRuns(ElementMarkerLevel level, string expected)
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

    [TestMethod]
    public void Cells_AreMarkedWithTheirRefs()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100, 100], [50]);
        TableTestDeck.Write(table[0, 1], "cell");

        ScenePage page = TableDrawing.Build(deck, options: new RenderOptions { ElementMarkers = ElementMarkerLevel.Run });

        Assert.AreEqual($"slide:{deck.Presentation.Slides[0].Id}/shape:{table.Id}/cell:r0c1/text/para:0/run:0", GetRefs(page).Last());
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

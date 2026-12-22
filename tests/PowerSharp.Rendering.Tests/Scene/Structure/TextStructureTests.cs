// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Rendering.Tests.Scene.Tables;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Tables;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Tagging;

/// <summary>The elements of titles, paragraphs, lists and tables (T24.15.04, FR-SCN-404, FR-SCN-406). The trees are written out from spec 24 section 6.17.</summary>
[TestClass]
public sealed class TextStructureTests
{
    private static readonly RenderOptions s_tagged = new() { Structure = StructureMode.Tagged };

    [TestMethod]
    [DataRow(1, "H1")]
    [DataRow(2, "H2")]
    [DataRow(6, "H6")]
    public void Title_IsAHeadingOfTheLevelOfTheOptions(int level, string role)
    {
        using TestSceneEnvironment scene = NewScene();
        AutoShape title = AddText(scene, "Plan");
        title.Placeholder = new Placeholder(PlaceholderType.Title);
        AddParagraph(title, "of two lines");

        Assert.AreEqual($"Sect title=\"Plan of two lines\"\n  {role} lang=\"en-US\" [Plan] [of two lines]\n", Dump(scene, s_tagged with { TitleHeadingLevel = level }));
    }

    [TestMethod]
    public void OneParagraph_IsOneElementAroundTheShape_AndSeveralHaveTheirOwn()
    {
        using TestSceneEnvironment scene = NewScene();
        _ = AddText(scene, "One");
        AddParagraph(AddText(scene, "Two"), "Three");

        Assert.AreEqual(
            "Sect title=\"Slide 1\"\n  P lang=\"en-US\" [One]\n  Artifact Layout\n  Artifact Layout\n  P lang=\"en-US\" [Two]\n  P lang=\"en-US\" [Three]\n",
            Dump(scene, s_tagged));
    }

    [TestMethod]
    public void Bullets_AreListsNestedByTheirLevels()
    {
        using TestSceneEnvironment scene = NewScene();
        AutoShape shape = AddText(scene, "a", 0);
        AddParagraph(shape, "b", 1);
        AddParagraph(shape, "c", 2);
        AddParagraph(shape, "d", 1);
        AddParagraph(shape, "e", 0);
        AddParagraph(shape, "f");
        AddParagraph(shape, "g", 0);
        shape.Format.Fill = new NoFill();
        shape.Format.Line = new LineProperties { Fill = new NoFill() };

        Assert.AreEqual(
            """
            Sect title="Slide 1"
              L
                LI
                  Lbl [-]
                  LBody lang="en-US" [a]
                    L
                      LI
                        Lbl [-]
                        LBody lang="en-US" [b]
                          L
                            LI
                              Lbl [-]
                              LBody lang="en-US" [c]
                      LI
                        Lbl [-]
                        LBody lang="en-US" [d]
                LI
                  Lbl [-]
                  LBody lang="en-US" [e]
              P lang="en-US" [f]
              L
                LI
                  Lbl [-]
                  LBody lang="en-US" [g]

            """.ReplaceLineEndings("\n"),
            Dump(scene, s_tagged));
    }

    [TestMethod]
    public void NumbersAfterBullets_AreAListOfTheirOwn_AndBlankParagraphsEndNone()
    {
        using TestSceneEnvironment scene = NewScene();
        AutoShape shape = AddText(scene, "a", 0);
        AddParagraph(shape, " ");
        AddParagraph(shape, "b", 0);
        AddParagraph(shape, "c", 0);
        shape.TextBody!.Paragraphs[3].Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod);

        string[] roles = [.. Dump(scene, s_tagged).Split('\n').Select(static line => line.TrimStart().Split(' ')[0]).Where(static role => role is "L" or "LI")];

        Assert.AreEqual("L LI LI L LI", string.Join(' ', roles));
    }

    /// <summary>The element has the language of its first text; the glyph runs carry their own.</summary>
    [TestMethod]
    public void AnotherLanguage_IsThatOfItsGlyphRun()
    {
        using TestSceneEnvironment scene = NewScene();
        AutoShape shape = AddText(scene, "The word ");
        _ = shape.TextBody!.Paragraphs[0].AppendRun("bonjour", Format("fr-FR"));

        ScenePage page = scene.BuildSlide(0, s_tagged);

        Assert.AreEqual("Sect title=\"Slide 1\"\n  P lang=\"en-US\" [The word ] [bonjour]\n", StructureDump.Of(page.DisplayList, text: true));
        Assert.AreEqual("fr-FR", ((Graphics.Text.GlyphRun)page.DisplayList.Resources.GlyphRuns[page.Commands(Opcode.DrawGlyphRun).Last().AsDrawGlyphRun(page.DisplayList.Payloads).GlyphRun]).Language);
    }

    [TestMethod]
    public void Table_HasRowsWithHeadingsAndEmptyCells()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100, 100], [40, 40, 40]);
        table.Options = table.Options with { FirstRow = true, FirstColumn = true };
        table.AltTextTitle = "Numbers";
        TableTestDeck.Write(table[0, 1], "2025");
        TableTestDeck.Write(table[1, 0], "Sales");
        TableTestDeck.Write(table[1, 1], "7");
        _ = table.MergeCells(new TableRange(1, 0, 2, 1));

        string[] roles = [.. StructureDump.Of(TableDrawing.Build(deck, options: s_tagged).DisplayList).Split('\n').SkipWhile(static line => !line.Contains("Table", StringComparison.Ordinal)).Select(static line => line.Trim().Split(' ')[0])];

        Assert.AreEqual("Table Artifact TR TH TH P TR TH P TD P TR TD", string.Join(' ', roles).Trim());
    }

    [TestMethod]
    public void TableCells_HaveScopesAndSpans()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100, 100, 100], [40, 40, 40]);
        table.Options = table.Options with { FirstRow = true, FirstColumn = true };
        _ = table.MergeCells(new TableRange(0, 1, 1, 2));
        _ = table.MergeCells(new TableRange(1, 0, 2, 1));

        string[] cells = [.. StructureDump.Of(TableDrawing.Build(deck, options: s_tagged).DisplayList, attributes: true).Split('\n').Select(static line => line.Trim()).Where(static line => line.StartsWith('T') && line[1] is 'H' or 'D')];

        string[] expected = ["TH scope=\"Both\"", "TH scope=\"Column\" columns=\"2\"", "TH scope=\"Row\" rows=\"2\"", "TD", "TD", "TD", "TD"];
        CollectionAssert.AreEqual(expected, cells);
    }

    /// <summary>The numbering is that which the items of one level share.</summary>
    [TestMethod]
    [DataRow("\u2022|\u2022", "Disc")]
    [DataRow("\u25CB", "Circle")]
    [DataRow("\u25AA", "Square")]
    [DataRow("\u2022|\u25AA", "None")]
    [DataRow("-", "None")]
    [DataRow("\u2022||\u25AA", "None")]
    [DataRow("#ArabicPeriod|#ArabicParenR", "Decimal")]
    [DataRow("#RomanUcPeriod", "UpperRoman")]
    [DataRow("#RomanLcParenBoth", "LowerRoman")]
    [DataRow("#AlphaUcPeriod", "UpperAlpha")]
    [DataRow("#AlphaLcParenR", "LowerAlpha")]
    [DataRow("#ThaiNumPeriod", "None")]
    public void Lists_HaveTheNumberingOfTheirItems(string marks, string expected)
    {
        using TestSceneEnvironment scene = NewScene();
        AutoShape? shape = null;
        foreach (string mark in marks.Split('|'))
        {
            string text = mark.Length == 0 ? " " : "a";
            if (shape is null)
            {
                shape = AddText(scene, text, 0);
            }
            else
            {
                AddParagraph(shape, text, 0);
            }

            shape.TextBody!.Paragraphs[^1].Properties.Bullet = mark is ['#', .. var scheme] ? new Bullet.AutoNumber(Enum.Parse<AutoNumberScheme>(scheme)) : mark.Length == 0 ? new Bullet.None() : new Bullet.Character(mark);
        }

        Assert.Contains($"L numbering=\"{expected}\"", StructureDump.Of(scene.BuildSlide(0, s_tagged).DisplayList, attributes: true));
    }

    [TestMethod]
    public void TaggingAndMarkers_ChangeNothingThatIsDrawn()
    {
        using TestSceneEnvironment scene = NewScene();
        AutoShape shape = AddText(scene, "a", 0);
        AddParagraph(shape, "b", 1);
        AddParagraph(shape, "c");

        string Commands(RenderOptions? options)
        {
            return string.Join(' ', scene.BuildSlide(0, options).DisplayList.Commands.ToArray().Select(static command => command.Opcode)
                .Where(static opcode => opcode is not (Opcode.BeginTag or Opcode.EndTag or Opcode.BeginArtifact or Opcode.EndArtifact or Opcode.BeginElement or Opcode.EndElement)));
        }

        Assert.AreEqual(Commands(null), Commands(s_tagged with { ElementMarkers = ElementMarkerLevel.Run }));
    }

    private static TestSceneEnvironment NewScene()
    {
        return new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
    }

    private static string Dump(TestSceneEnvironment scene, RenderOptions options)
    {
        return StructureDump.Of(scene.BuildSlide(0, options).DisplayList, text: true);
    }

    private static AutoShape AddText(TestSceneEnvironment scene, string text, int? bulletLevel = null)
    {
        AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(100, 50, 400, 300), "x");
        shape.TextBody!.Paragraphs[0].RemoveItemAt(0);
        Write(shape.TextBody.Paragraphs[0], text, bulletLevel);
        return shape;
    }

    private static void AddParagraph(AutoShape shape, string text, int? bulletLevel = null)
    {
        Write(shape.TextBody!.AddParagraph(), text, bulletLevel);
    }

    private static void Write(Paragraph paragraph, string text, int? bulletLevel)
    {
        _ = paragraph.AppendRun(text, Format("en-US"));
        paragraph.Properties.Bullet = bulletLevel is null ? new Bullet.None() : new Bullet.Character("-");
        paragraph.Properties.Level = bulletLevel ?? 0;
    }

    private static RunProperties Format(string language)
    {
        return new RunProperties { Language = language, Latin = new TextFont(TestFonts.DefaultRegularFamily) };
    }
}

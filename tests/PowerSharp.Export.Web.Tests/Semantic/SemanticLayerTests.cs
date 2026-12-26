// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Web.Html;
using PowerSharp.Export.Web.Semantic;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Semantic;

/// <summary>Nested lists (T30.03.01, spec 30 section 6.3).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-WEB-002")]
public sealed class ListNesterTests
{
    private static string Nest(params (int Level, AutoNumberScheme? Scheme, int Number)[] items)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using (var writer = new HtmlWriter(output))
        {
            var lists = new ListNester(writer);
            foreach ((int level, AutoNumberScheme? scheme, int number) in items)
            {
                lists.BeginItem(level, scheme, number);
                _ = writer.Text("x");
            }

            lists.Close();
        }

        return output.ToString().Replace("\n", string.Empty, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Levels_AreListsInsideItems()
    {
        Assert.AreEqual("<ul><li>x<ul><li>x</li><li>x</li></ul></li><li>x</li></ul>", Nest((0, null, 1), (1, null, 1), (1, null, 1), (0, null, 1)));
    }

    [TestMethod]
    public void SkippedLevels_OpenOneList()
    {
        Assert.AreEqual("<ul><li>x<ul><li>x</li></ul></li></ul>", Nest((0, null, 1), (3, null, 1)));
        Assert.AreEqual("<ul><li>x</li></ul><ul><li>x</li></ul>", Nest((2, null, 1), (1, null, 1)));
    }

    [TestMethod]
    public void AnotherKindOrScheme_IsAnotherList()
    {
        Assert.AreEqual(
            "<ul><li>x</li></ul><ol><li>x</li></ol><ol type=\"a\"><li>x</li></ol>",
            Nest((0, null, 1), (0, AutoNumberScheme.ArabicPeriod, 1), (0, AutoNumberScheme.AlphaLcPeriod, 1)));
    }

    [TestMethod]
    public void Numbers_StartAndJump()
    {
        Assert.AreEqual(
            "<ol start=\"4\" type=\"I\"><li>x</li><li>x</li><li value=\"9\">x</li><li>x</li></ol>",
            Nest((0, AutoNumberScheme.RomanUcPeriod, 4), (0, AutoNumberScheme.RomanUcPeriod, 5), (0, AutoNumberScheme.RomanUcPeriod, 9), (0, AutoNumberScheme.RomanUcPeriod, 10)));
    }
}

/// <summary>Tables (T30.03.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-WEB-003")]
public sealed class SemanticTableWriterTests
{
    private static string Write(Action<Table> edit, params string[][] cells)
    {
        using Presentation deck = HtmlDeck.Create([[]]);
        Table table = HtmlDeck.AddTable(deck.Slides[0], cells);
        table.AltText = "Costs";
        edit(table);
        string text = HtmlDeck.Text(HtmlDeck.Export(deck, new HtmlExportOptions { Language = "en-US" }));
        return System.Text.RegularExpressions.Regex.Replace(text, " (data-ref|lang)=\"[^\"]*\"", string.Empty);
    }

    [TestMethod]
    public void HeaderRowAndColumn_HaveScopes_AndAnEmptyCornerIsNoHeader()
    {
        string text = Write(static table => table.Options = table.Options with { FirstRow = true, FirstColumn = true }, ["", "B"], ["C", "D"]);

        Assert.Contains("<caption>Costs</caption>\n<thead>\n<tr><td></td><th scope=\"col\">B</th></tr>\n</thead>\n<tbody>\n<tr><th scope=\"row\">C</th><td>D</td></tr>\n</tbody>\n</table>", text);
    }

    // T30.27.01: an empty caption and an empty name of a region are errors of the page.
    [TestMethod]
    [Requirement("FR-WEB-026")]
    public void ATableWithoutAName_HasNoCaption_AndItsBoxIsCalledTable()
    {
        using Presentation deck = HtmlDeck.Create([[]]);
        HtmlDeck.AddTable(deck.Slides[0], [["A"], ["B"]]).Name = string.Empty;

        string text = HtmlDeck.Text(HtmlDeck.Export(deck, new HtmlExportOptions { SemanticLayer = HtmlSemanticLayer.Visible }));

        Assert.Contains("<div class=\"ps-table\" aria-label=\"Table\" role=\"region\" tabindex=\"0\">", text);
        Assert.DoesNotContain("<caption>", text);
    }

    [TestMethod]
    public void MergedCells_AreWrittenOnce_AndAHeaderTakesTheRowsThatItSpans()
    {
        string text = Write(
            static table =>
            {
                table.Options = table.Options with { FirstRow = true, FirstColumn = false };
                _ = table.MergeCells(new TableRange(0, 0, 2, 1));
                _ = table.MergeCells(new TableRange(2, 0, 1, 2));
            },
            ["A", "B"],
            ["", "C"],
            ["D", ""]);

        Assert.Contains("<thead>\n<tr><th rowspan=\"2\" scope=\"col\">A</th><th scope=\"col\">B</th></tr>\n<tr><th scope=\"col\">C</th></tr>\n</thead>\n<tbody>\n<tr><td colspan=\"2\">D</td></tr>\n</tbody>", text);
    }

    [TestMethod]
    public void WithoutHeaderRow_ThereIsNoHead()
    {
        string text = Write(static table => table.Options = table.Options with { FirstRow = false, FirstColumn = false, RightToLeft = true }, ["A"]);

        Assert.DoesNotContain("<thead>", text);
        Assert.DoesNotContain("<th", text);
        Assert.Contains("<table dir=\"rtl\">", text);
    }
}

/// <summary>Figures (T30.03.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-WEB-004")]
public sealed class SemanticFigureWriterTests
{
    [TestMethod]
    public void DescribedShapes_AreImages_AndPlainOnesAreNot()
    {
        using Presentation deck = HtmlDeck.Create([[]]);
        ShapeCollection shapes = deck.Slides[0].Shapes.Shapes;
        AutoShape described = shapes.AddAutoShape(PresetShape.Star5, HtmlDeck.Box(10, 10, 50, 50));
        described.AltText = "A \"gold\" star";
        described.AltTextTitle = "Award";
        AutoShape decorative = shapes.AddAutoShape(PresetShape.Star5, HtmlDeck.Box(110, 10, 50, 50));
        decorative.IsDecorative = true;
        _ = shapes.AddAutoShape(PresetShape.Star5, HtmlDeck.Box(210, 10, 50, 50));

        string text = HtmlDeck.Text(HtmlDeck.Export(deck));

        Assert.AreEqual("<figure data-ref=\"slide:256/shape:" + described.Id + "\"><span aria-label=\"A &quot;gold&quot; star\" role=\"img\"></span><figcaption>Award</figcaption></figure>\n", text);
    }

    [TestMethod]
    public void ALinkedShapeWithoutText_IsALinkedImage()
    {
        using Presentation deck = HtmlDeck.Create([[]]);
        AutoShape shape = deck.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Star5, HtmlDeck.Box(10, 10, 50, 50));
        shape.Name = "Star";
        shape.ClickAction = Hyperlink.ToUrl("https://example.org/");

        string text = HtmlDeck.Text(HtmlDeck.Export(deck));

        Assert.Contains("<a href=\"https://example.org/\"><span ", text);
        Assert.Contains("aria-label=\"Star\"", text);
    }
}

/// <summary>The layer as a whole (T30.03.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SemanticLayerBuilderTests
{
    [TestMethod]
    [Requirement("FR-WEB-025")]
    public void Paragraphs_CarryRefsFormattingAndLists()
    {
        using Presentation deck = HtmlDeck.Create(["A", "B"]);
        TextBody body = HtmlDeck.Shape(deck, 0, 0).TextBody!;
        string shape = "slide:256/shape:" + HtmlDeck.Shape(deck, 0, 0).Id;
        string second = "slide:256/shape:" + HtmlDeck.Shape(deck, 0, 1).Id;
        Paragraph first = body.Paragraphs[0];
        first.Runs.Single().Properties.Bold = true;
        Run link = first.AppendRun(" & C");
        link.Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.org/?a=1&b=2");
        _ = first.AppendLineBreak();
        _ = first.AppendRun("D");
        body.AddParagraph("F").Properties.Bullet = new Bullet.Character("-");
        _ = body.AddParagraph("  ");

        string text = HtmlDeck.Text(HtmlDeck.Export(deck, new HtmlExportOptions { Language = "en-US" }));

        Assert.AreEqual(
            "<p data-ref=\"" + shape + "/text/para:0\"><strong>A</strong><a href=\"https://example.org/?a=1&amp;b=2\"> &amp; C</a><br>D</p>\n"
            + "<ul>\n<li data-ref=\"" + shape + "/text/para:1\">F</li>\n</ul>\n"
            + "<p data-ref=\"" + second + "/text/para:0\">B</p>\n",
            text);
    }

    [TestMethod]
    [Requirement("FR-WEB-028")]
    public void Layer_IsHiddenVisibleOrAbsent()
    {
        using Presentation deck = HtmlDeck.Create(["A"]);

        string hidden = HtmlDeck.Export(deck);
        string visible = HtmlDeck.Export(deck, new HtmlExportOptions { SemanticLayer = HtmlSemanticLayer.Visible });
        string none = HtmlDeck.Export(deck, new HtmlExportOptions { SemanticLayer = HtmlSemanticLayer.None });

        Assert.Contains("<div class=\"ps-text ps-hidden\">", hidden);
        Assert.Contains("<div class=\"ps-visual\" aria-hidden=\"true\"><svg aria-hidden=\"true\" focusable=\"false\"", hidden);
        Assert.Contains("<div class=\"ps-text\">", visible);
        Assert.DoesNotContain("<div class=\"ps-text", none);
        Assert.DoesNotContain("aria-hidden", HtmlDeck.Markup(none));
    }

    [TestMethod]
    [Requirement("SR-WEB-008")]
    public void LanguageAndDirection_AreOnTheParagraphThatDiffers()
    {
        using Presentation deck = HtmlDeck.Create(["A", "B"]);
        Paragraph paragraph = HtmlDeck.Shape(deck, 0, 1).TextBody!.Paragraphs[0];
        paragraph.Properties.RightToLeft = true;
        paragraph.Runs.Single().Properties.Language = "ar-SA";

        string text = HtmlDeck.Text(HtmlDeck.Export(deck, new HtmlExportOptions { Language = "en-US" }));

        Assert.Contains("para:0\">A</p>", text);
        Assert.Contains("para:0\" dir=\"rtl\" lang=\"ar-SA\">B</p>", text);
    }

    [TestMethod]
    [Requirement("FR-WEB-024")]
    public void TheTitle_IsTheHeadingAndNotRepeated()
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[0]);
        AutoShape title = slide.Shapes.Shapes.OfType<AutoShape>().First();
        title.TextBody!.SetText("Sales & costs");

        string page = HtmlDeck.Markup(HtmlDeck.Export(deck, new HtmlExportOptions { Language = "en-US" }));

        Assert.Contains(">Sales &amp; costs</h2>", page);
        Assert.Contains("<li><a href=\"#slide-1\">Sales &amp; costs</a></li>", page);
        Assert.AreEqual(2, page.Split("Sales &amp; costs").Length - 1);
    }

    [TestMethod]
    [Requirement("FR-WEB-027")]
    public void SmartArt_IsAFigureWithTheTreeOfItsTexts()
    {
        using Presentation deck = HtmlDeck.Create(["A"]);
        SmartArt.SmartArtFrame frame = SmartArt.SmartArtShapeCollectionExtensions.AddSmartArt(deck.Slides[0].Shapes.Shapes, HtmlDeck.Box(0, 100, 400, 300), SmartArt.SmartArtLayout.OrganizationChart);
        foreach (SmartArt.SmartArtNode node in frame.Diagram.Nodes.ToArray())
        {
            frame.Diagram.RemoveNode(node);
        }

        SmartArt.SmartArtNode boss = frame.Diagram.AddNode("Boss <1>");
        _ = boss.AddChild("Lead").AddChild("Dev");
        _ = boss.AddChild("Ops");
        frame.AltText = "The team";

        string text = HtmlDeck.Text(HtmlDeck.Export(deck));
        string figure = text[text.IndexOf("<figure", StringComparison.Ordinal)..(text.IndexOf("</figure>", StringComparison.Ordinal) + 9)];
        string tree = System.Text.RegularExpressions.Regex.Replace(figure, " data-ref=\"[^\"]*\"", string.Empty).Replace("\n", string.Empty, StringComparison.Ordinal);

        Assert.Contains("aria-label=\"The team\"", tree);
        Assert.Contains("<ul><li>Boss &lt;1&gt;<ul><li>Lead<ul><li>Dev</li></ul></li><li>Ops</li></ul></li></ul></figure>", tree);
    }

    [TestMethod]
    [Requirement("FR-WEB-026")]
    public void Formulas_AreMathML_InTheirParagraph_AndOnTheirOwn()
    {
        using Presentation deck = HtmlDeck.Create(["A"]);
        TextBody body = HtmlDeck.Shape(deck, 0, 0).TextBody!;
        body.Paragraphs[0].InsertMath(1, Equations.MathItem.FromLatex("x^2"));
        _ = body.InsertMathParagraph(1, Equations.MathItem.FromLatex("\\frac{1}{2}", display: true));

        string page = HtmlDeck.Export(deck);
        string text = HtmlDeck.Text(page);

        Assert.HasCount(2, System.Text.RegularExpressions.Regex.Matches(text, "<math[ >]"));
        Assert.Contains("<msup><mi>x</mi><mn>2</mn></msup>", text);
        Assert.Contains("<mfrac><mn>1</mn><mn>2</mn></mfrac>", text);
        Assert.Contains("http://www.w3.org/1998/Math/MathML", text);
    }
}

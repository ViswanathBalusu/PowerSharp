// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Export.Web.Html;
using PowerSharp.Export.Web.Semantic;
using PowerSharp.Pictures;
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
    [Requirement("FR-WEB-026")]
    public void APictureAndAnObject_AreFiguresWithTheirCaptions()
    {
        using Presentation deck = HtmlDeck.Create([[]]);
        ShapeCollection shapes = deck.Slides[0].Shapes.Shapes;
        PictureFrame picture = shapes.AddPicture(HtmlDeck.AddImage(deck, HtmlDeck.Png(4, 4)), HtmlDeck.Box(10, 10, 50, 50), PictureFit.Stretch);
        picture.AltText = "The harbor";
        picture.AltTextTitle = "View";
        ChartFrame chart = shapes.AddChart(ChartType.Pie, HtmlDeck.Box(100, 10, 200, 200), new NewChartData(["Q1"], [new NewChartSeries("S", [1])]));
        chart.AltText = "Shares";
        chart.AltTextTitle = "By quarter";

        string text = HtmlDeck.Text(HtmlDeck.Export(deck, new HtmlExportOptions { SemanticLayer = HtmlSemanticLayer.Visible }));

        Assert.Contains("<img alt=\"The harbor\"", text);
        Assert.Contains("<figcaption>View</figcaption></figure>", text);
        Assert.Contains("aria-label=\"Shares\"", text);
        Assert.Contains("</table></div><figcaption>By quarter</figcaption></figure>", text);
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

/// <summary>The data tables of charts (T30.03.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-027")]
[Requirement("SR-WEB-004")]
public sealed partial class SemanticChartTableWriterTests
{
    private static Chart AddChart(Presentation deck, ChartType type, NewChartData data)
    {
        ChartFrame frame = deck.Slides[0].Shapes.Shapes.AddChart(type, HtmlDeck.Box(20, 20, 400, 300), data);
        frame.AltText = "Sales";
        return frame.Chart;
    }

    private static string Figure(Presentation deck, HtmlSemanticLayer layer = HtmlSemanticLayer.VisuallyHidden)
    {
        string text = HtmlDeck.Text(HtmlDeck.Export(deck, new HtmlExportOptions { SemanticLayer = layer }));
        string figure = text[text.IndexOf("<figure", StringComparison.Ordinal)..(text.IndexOf("</figure>", StringComparison.Ordinal) + 9)];
        return RefPattern().Replace(figure, string.Empty).Replace("\n", string.Empty, StringComparison.Ordinal);
    }

    private static NewChartSeries Values(string name, int count)
    {
        return new NewChartSeries(name, [.. Enumerable.Range(1, count).Select(static value => (double?)value)]);
    }

    [TestMethod]
    public void CategoriesAreRows_SeriesAreColumns_AndNumbersHaveTheirFormats()
    {
        using Presentation deck = HtmlDeck.Create([[]]);
        Chart chart = AddChart(deck, ChartType.ClusteredColumn, new NewChartData(["Q1", "Q<2>"], [new NewChartSeries("North", [1234.5, null]), new NewChartSeries("Share", [0.256, 0.5])]));
        chart.Series[0].Values.SetLiterals([ChartValue.FromNumber(1234.5), ChartValue.Blank], "#,##0.00");
        chart.Series[1].Values.SetLiterals([ChartValue.FromNumber(0.256), ChartValue.FromNumber(0.5, "0.0")], "0%");
        _ = chart.SetTitle("Sales & more");

        Assert.AreEqual(
            "<figure><span aria-label=\"Sales\" role=\"img\"></span><div class=\"ps-table\"><table><caption>Sales &amp; more</caption>"
            + "<thead><tr><td></td><th scope=\"col\">North</th><th scope=\"col\">Share</th></tr></thead>"
            + "<tbody><tr><th scope=\"row\">Q1</th><td>1,234.50</td><td>26%</td></tr><tr><th scope=\"row\">Q&lt;2&gt;</th><td></td><td>0.5</td></tr></tbody></table></div></figure>",
            Figure(deck));
    }

    [TestMethod]
    public void TheTableAndItsSeries_CarryRefs()
    {
        using Presentation deck = HtmlDeck.Create([[]]);
        Chart chart = AddChart(deck, ChartType.Line, new NewChartData(["A"], [Values("S", 1)]));

        string text = HtmlDeck.Text(HtmlDeck.Export(deck));

        Assert.Contains("<table data-ref=\"" + ElementRef.Of(chart) + "\">", text);
        Assert.Contains("<th data-ref=\"" + ElementRef.Of(chart.Series[0]) + "\" scope=\"col\">S</th>", text);
    }

    [TestMethod]
    public void DatesAndLevelsOfCategories_AreWrittenAsTheChartShowsThem()
    {
        using Presentation deck = HtmlDeck.Create([[]]);
        Chart dates = AddChart(deck, ChartType.Line, new NewChartData([Values("S", 1)]) { Dates = [new DateOnly(2026, 2, 3)] });
        Assert.Contains("<th scope=\"row\">2/3/2026</th>", Figure(deck));

        dates.Data.Categories.Set([["Jan", "Feb", "Mar"], ["Winter", null, "Spring"]]);
        string figure = Figure(deck);

        Assert.Contains("<th scope=\"row\">Winter / Jan</th>", figure);
        Assert.Contains("<th scope=\"row\">Winter / Feb</th>", figure);
        Assert.Contains("<th scope=\"row\">Spring / Mar</th>", figure);
    }

    [TestMethod]
    public void PointsWithXValues_AreRowsOfTheirSeries()
    {
        using Presentation deck = HtmlDeck.Create([[]]);
        _ = AddChart(deck, ChartType.Bubble, new NewChartData([new NewChartSeries("S", [3, 4], [5, 6])]) { XValues = [1.5, 2] });

        Assert.Contains(
            "<thead><tr><th scope=\"col\">Series</th><th scope=\"col\">X</th><th scope=\"col\">Y</th><th scope=\"col\">Size</th></tr></thead>"
            + "<tbody><tr><th scope=\"row\">S</th><td>1.5</td><td>3</td><td>5</td></tr><tr><th scope=\"row\">S</th><td>2</td><td>4</td><td>6</td></tr></tbody>",
            Figure(deck));
    }

    [TestMethod]
    public void ALargeChart_IsCut_AndTheCaptionSaysSo()
    {
        using Presentation deck = HtmlDeck.Create([[]]);
        string[] categories = [.. Enumerable.Range(1, 150).Select(static index => "C" + index)];
        categories[0] = new string('x', 5000);
        Chart chart = AddChart(deck, ChartType.Line, new NewChartData(categories, [.. Enumerable.Range(1, 25).Select(static index => Values("S" + index, 150))]));
        _ = chart.SetTitle("Large");

        string figure = Figure(deck);

        Assert.Contains("<caption>Large (first 100 of 150 categories, first 20 of 25 series)</caption>", figure);
        Assert.HasCount(SemanticChartTableWriter.MaxRows + 1, System.Text.RegularExpressions.Regex.Matches(figure, "<tr>"));
        Assert.HasCount(SemanticChartTableWriter.MaxSeries * SemanticChartTableWriter.MaxRows, System.Text.RegularExpressions.Regex.Matches(figure, "<td>[^<]"));
        Assert.Contains("<th scope=\"row\">" + new string('x', SemanticChartTableWriter.MaxCellLength - 1) + "\u2026</th>", figure);
        Assert.Contains("<th scope=\"row\">C100</th>", figure);
        Assert.DoesNotContain("C101<", figure);
    }

    [TestMethod]
    public void ASeriesWithoutCategories_HasNumberedRows()
    {
        using Presentation deck = HtmlDeck.Create([[]]);
        _ = AddChart(deck, ChartType.Histogram, new NewChartData([Values("S", 2)]));

        Assert.Contains("<tbody><tr><th scope=\"row\">1</th><td>1</td></tr><tr><th scope=\"row\">2</th><td>2</td></tr></tbody>", Figure(deck));
    }

    [TestMethod]
    public void ManyPoints_AreSharedOutAmongTheSeries()
    {
        using Presentation deck = HtmlDeck.Create([[]]);
        _ = AddChart(deck, ChartType.ScatterWithMarkers, new NewChartData([Values("A", 120), Values("B", 120)]) { XValues = [.. Enumerable.Range(1, 120).Select(static value => (double)value)] });

        string figure = Figure(deck);

        Assert.Contains("(first 100 of 240 points)</caption>", figure);
        Assert.HasCount(50, System.Text.RegularExpressions.Regex.Matches(figure, "<th scope=\"row\">A</th>"));
        Assert.HasCount(50, System.Text.RegularExpressions.Regex.Matches(figure, "<th scope=\"row\">B</th>"));
    }

    [TestMethod]
    public void HiddenSeriesAreLeftOut_AndAChartWithoutSeriesHasNoTable()
    {
        using Presentation deck = HtmlDeck.Create([[]]);
        Chart chart = AddChart(deck, ChartType.ClusteredBar, new NewChartData(["Q1"], [Values("Shown", 1), Values("Hidden", 1)]));
        ChartSeries[] series = [.. chart.Series];
        series[1].SetFiltered(true);
        Assert.DoesNotContain("Hidden", Figure(deck));

        series[0].SetFiltered(true);
        Assert.AreEqual("<figure><span aria-label=\"Sales\" role=\"img\"></span></figure>", Figure(deck));
    }

    [TestMethod]
    public void AVisibleTable_ScrollsInABoxThatAKeyboardReaches()
    {
        using Presentation deck = HtmlDeck.Create([[]]);
        Chart chart = AddChart(deck, ChartType.Pie, new NewChartData(["Q1", "Q2"], [Values("S", 2)]));
        chart.RemoveTitle();

        Assert.Contains("<div class=\"ps-table\" aria-label=\"Chart data\" role=\"region\" tabindex=\"0\"><table><caption>Chart data</caption>", Figure(deck, HtmlSemanticLayer.Visible));
    }

    [System.Text.RegularExpressions.GeneratedRegex(" data-ref=\"[^\"]*\"")]
    private static partial System.Text.RegularExpressions.Regex RefPattern();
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

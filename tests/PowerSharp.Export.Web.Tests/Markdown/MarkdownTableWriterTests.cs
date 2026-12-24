// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Markdown;

/// <summary>Tables, the data of charts and SmartArt (T30.20.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-239")]
[Requirement("FR-WEB-251")]
[Requirement("SR-WEB-022")]
public sealed class MarkdownTableWriterTests
{
    private const string Start = "# Presentation\n\n## Slide 1\n\n";

    private static string Write(Presentation deck, MarkdownFlavor flavor = MarkdownFlavor.Default)
    {
        string markdown = deck.ToMarkdown(new MarkdownExportOptions { Flavor = flavor });
        Assert.StartsWith(Start, markdown);
        return markdown[Start.Length..];
    }

    private static Presentation TableDeck(out Table table, params string[][] cells)
    {
        Presentation deck = HtmlDeck.Create([[]]);
        table = HtmlDeck.AddTable(deck.Slides[0], cells);
        return deck;
    }

    [TestMethod]
    public void ATable_HasTheAlignmentOfItsHeader_AndItsBreaks()
    {
        using Presentation deck = TableDeck(out Table table, ["L", "C", "R"], ["a|b", "c", ""]);
        table.Rows[0].Cells[1].TextBody!.Paragraphs[0].Properties.Alignment = TextAlignment.Center;
        table.Rows[0].Cells[2].TextBody!.Paragraphs[0].Properties.Alignment = TextAlignment.Right;
        _ = table.Rows[1].Cells[1].TextBody!.AddParagraph("d");

        Assert.AreEqual("| L | C | R |\n| :--- | :---: | ---: |\n| a\\|b | c<br>d |  |\n", Write(deck));
        Assert.AreEqual("L | C | R\n\na\\|b | c d |\n", Write(deck, MarkdownFlavor.Trello));
        Assert.AreEqual(
            "<table>\n<tr><th>L</th><th>C</th><th>R</th></tr>\n<tr><td>a|b</td><td>c<br>d</td><td></td></tr>\n</table>\n",
            Write(deck, MarkdownFlavor.CommonMark));
    }

    [TestMethod]
    public void MergedCells_KeepTheirTextInTheFirst_AndAreReportedOnce()
    {
        using Presentation deck = TableDeck(out Table table, ["a", "b"], ["c", "d"]);
        _ = table.MergeCells(new TableRange(0, 0, 1, 2));
        Table second = HtmlDeck.AddTable(deck.Slides[0], [["a"], ["b"]]);
        _ = second.MergeCells(new TableRange(0, 0, 2, 1));

        MarkdownExportResult result = deck.SaveAsMarkdown(new Rendering.Export.MemoryExportOutput());

        Assert.HasCount(1, result.Summary.Diagnostics.Where(static item => item.Code.ToString() == "PS3017"));
        string text = Write(deck);
        Assert.MatchesRegex(@"^\| a(<br>b)? \|  \|\n\| :--- \| :--- \|\n\| c \| d \|\n\n\| a(<br>b)? \|\n\| :--- \|\n\|  \|\n$", text);
    }

    [TestMethod]
    public void HostileCells_StayInTheirCell()
    {
        string[][] cells = [["<script>x</script>", "| --- |"], ["</td></table><img src=x onerror=alert(1)>", "\\|"]];
        using Presentation deck = TableDeck(out Table table, cells);

        Assert.AreEqual(
            "| &lt;script>x&lt;/script> | \\| --- \\| |\n| :--- | :--- |\n| &lt;/td>&lt;/table>&lt;img src=x onerror=alert(1)> | \\\\\\| |\n", Write(deck));
        foreach (MarkdownFlavor flavor in new[] { MarkdownFlavor.CommonMark, MarkdownFlavor.Gruber, MarkdownFlavor.Redcarpet, MarkdownFlavor.Showdown, MarkdownFlavor.Markdown2 })
        {
            Assert.AreEqual(
                "<table>\n<tr><th>&lt;script&gt;x&lt;/script&gt;</th><th>| --- |</th></tr>\n<tr><td>&lt;/td&gt;&lt;/table&gt;&lt;img src=x onerror=alert(1)&gt;</td><td>\\|</td></tr>\n</table>\n",
                Write(deck, flavor),
                flavor.ToString());
        }

        Assert.StartsWith("<script>x</script> | \\| --- \\|\n\n", Write(deck, MarkdownFlavor.Trello));
    }

    [TestMethod]
    public void AChart_IsItsTitleAndItsData()
    {
        using Presentation deck = HtmlDeck.Create([[]]);
        ChartFrame frame = deck.Slides[0].Shapes.Shapes.AddChart(
            ChartType.ClusteredColumn, HtmlDeck.Box(0, 0, 300, 200), new NewChartData(["Q1|", "<b>"], [new NewChartSeries("S*", [1.5, null]), new NewChartSeries("T", [2, 1e21])]));
        _ = frame.Chart.SetTitle("Sales *2026*");

        Assert.AreEqual("**Sales \\*2026\\***\n\n|  | S\\* | T |\n| :--- | ---: | ---: |\n| Q1\\| | 1.5 | 2 |\n| &lt;b> |  | 1E+21 |\n", Write(deck));
        Assert.Contains("<tr><td>Q1|</td><td>1.5</td><td>2</td></tr>\n<tr><td>&lt;b&gt;</td><td></td><td>1E+21</td></tr>", Write(deck, MarkdownFlavor.CommonMark));
    }

    [TestMethod]
    public void SmartArt_IsANestedList()
    {
        using Presentation deck = HtmlDeck.Create([[]]);
        SmartArtDiagram diagram = deck.Slides[0].Shapes.Shapes.AddSmartArt(HtmlDeck.Box(0, 0, 300, 200)).Diagram;
        diagram.SetNodes([new SmartArtNodeSpec("# Plan") { Children = [new SmartArtNodeSpec("- Scope")] }, new SmartArtNodeSpec("Build")]);

        Assert.AreEqual("- \\# Plan\n    - \\- Scope\n- Build\n", Write(deck));
    }

    [TestMethod]
    public void AGroup_WritesItsShapesInOrder()
    {
        using Presentation deck = HtmlDeck.Create(["a", "b", "c"]);
        _ = deck.Slides[0].Shapes.Group([.. deck.Slides[0].Shapes.Shapes.Take(2)]);

        Assert.AreEqual("a\n\nb\n\nc\n", Write(deck));
    }

    [TestMethod]
    public void FormulasOfGitLab_AreFencedOnlyWhereABlockCanStand()
    {
        using Presentation deck = HtmlDeck.Create(["a", "b", "c"]);
        foreach (int index in new[] { 0, 1, 2 })
        {
            Paragraph paragraph = HtmlDeck.Shape(deck, 0, index).TextBody!.Paragraphs[0];
            paragraph.InsertItem(0, MathItem.FromLatex("x", display: true));
            if (index != 2)
            {
                paragraph.RemoveItemAt(1);
            }
        }

        HtmlDeck.Shape(deck, 0, 1).TextBody!.Paragraphs[0].Properties.Bullet = new Bullet.Character("-");

        Assert.AreEqual("```math\nx\n```\n\n- $`x`$\n\n$`x`$c\n", Write(deck, MarkdownFlavor.GitLab));
    }
}

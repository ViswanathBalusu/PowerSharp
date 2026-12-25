// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Import.Markdown.Parsing;
using PowerSharp.Import.Markdown.Syntax;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Import.Markdown.Tests.Mapping;

/// <summary>Formulas of Markdown as equations of the deck (T40.11.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-063")]
public sealed class MathMapperTests
{
    private const string Mark = "\u2063";

    [TestMethod]
    [DataRow("## T\n\n$$a_b * c * d$$\n")]
    [DataRow("## T\n\n$$\na_b\n* c * d\n$$\n")]
    [DataRow("## T\n\nText\n$$ a_b\n* c * d $$\n")]
    [DataRow("## T\n\n```math\na_b * c * d\n```\n")]
    public void ABlock_IsADisplayEquation(string markdown)
    {
        using Presentation deck = Import(markdown, out MarkdownBuildReport report);

        MathItem math = Formulas(deck).Single();

        Assert.IsTrue(math.IsDisplay);
        Assert.AreEqual(MathItem.FromLatex("a_b * c * d", display: true).ToLatex(), math.ToLatex());
        Assert.HasCount(1, ParagraphOf(deck, math).Items);
        Assert.IsEmpty(report.Notes);
        Assert.IsFalse(AllText(deck).Contains('$', StringComparison.Ordinal));
    }

    [TestMethod]
    public void InlineFormulas_NeedTheOption()
    {
        const string Markdown = "## T\n\nThe area $\\pi r^2$ of *it* and $$ or `$x$`.\n\n- Item $a+b$ ends\n";
        using Presentation plain = Import(Markdown, out _);
        Assert.IsEmpty(Formulas(plain));
        Assert.Contains("$a+b$", AllText(plain));

        using Presentation deck = Import(Markdown, out MarkdownBuildReport report, inline: true);

        MathItem[] formulas = [.. Formulas(deck)];
        Assert.HasCount(2, formulas);
        Assert.IsFalse(formulas[0].IsDisplay);
        Assert.AreEqual(MathItem.FromLatex("\\pi r^2").ToLatex(), formulas[0].ToLatex());
        Paragraph paragraph = ParagraphOf(deck, formulas[0]);
        Assert.AreEqual("The area ", ((Run)paragraph.Items[0]).Text);
        Assert.Contains("$x$", AllText(deck));
        Assert.IsEmpty(report.Notes);
    }

    [TestMethod]
    [DataRow("It costs $5 and $6.")]
    [DataRow("It costs $5-$6.")]
    [DataRow("Escaped \\$a\\$ and $ b $.")]
    [DataRow("A $$ b $$ c.")]
    [DataRow("One $ alone")]
    public void DollarSignsOfPrices_StayText(string text)
    {
        using Presentation deck = Import("## T\n\n" + text + "\n", out MarkdownBuildReport report, inline: true);

        Assert.IsEmpty(Formulas(deck));
        Assert.Contains(text.Replace("\\", string.Empty, StringComparison.Ordinal), AllText(deck));
        Assert.IsEmpty(report.Notes);
    }

    [TestMethod]
    public void WrongLatex_StaysAsMonospaceText_WithItsLine()
    {
        using Presentation deck = Import("---\ntitle: X\n---\n## T\n\n$$\n\\frac{a}{\n$$\n\nThen $x^{$ ends.\n", out MarkdownBuildReport report, inline: true);

        Assert.IsEmpty(Formulas(deck));
        Run source = Runs(deck).Single(static run => run.Text == "\\frac{a}{");
        Assert.IsNotNull(source.Properties.Latin);
        Assert.IsNotNull(Runs(deck).Single(static run => run.Text == "x^{").Properties.Latin);
        Assert.AreSequenceEqual([6, 10], [.. report.Notes.Select(static note => note.Line)]);
        Assert.IsTrue(report.Notes.All(static note => note.Message.StartsWith("The formula stays text.", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void FormulasWherePlainTextIsNeeded_StayText_WithANote()
    {
        using Presentation deck = Import("# About $x^2$\n\n## Cells\n\n| A |\n|---|\n| $y$ |\n", out MarkdownBuildReport report, inline: true);

        Assert.IsEmpty(Formulas(deck));
        Assert.Contains("About $x^2$", AllText(deck));
        Assert.AreSequenceEqual([1, 7], [.. report.Notes.Select(static note => note.Line)]);
    }

    // The same source as code and as a formula: only the formula is replaced, and no separator stays.
    [TestMethod]
    public void CodeWithTheSameText_StaysCode()
    {
        using Presentation deck = Import("## T\n\n`a+b` is $a+b$ and `a+b`.\n", out _, inline: true);

        MathItem math = Formulas(deck).Single();
        Paragraph paragraph = ParagraphOf(deck, math);
        Assert.AreSequenceEqual(["a+b", " is ", "", " and ", "a+b", "."], [.. paragraph.Items.Select(static item => item is Run run ? run.Text : string.Empty)]);
        Assert.IsFalse(AllText(deck).Contains(Mark, StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow("$$\nnever closed\n\nText", 0)]
    [DataRow("$$ is money\n\n$$x$$", 1)]
    [DataRow("> $$\n> x\n> $$\n\nText", 1)]
    [DataRow("- $$\n  x\n  $$\n- b", 1)]
    [DataRow("$$x$$ is text", 0)]
    [DataRow("    $$x$$", 0)]
    [DataRow("$$$$", 0)]
    public void Blocks_AreRecognizedAtTheStartOfALine(string markdown, int count)
    {
        DocumentNode document = MarkdownParser.Parse(markdown, extensions: InlineExtensions.All | InlineExtensions.MathBlocks).Document;

        MathBlockNode[] blocks = [.. document.Descendants().OfType<MathBlockNode>()];
        Assert.HasCount(count, blocks);
        Assert.IsTrue(blocks.All(static block => block.Literal.Trim() == "x"));
        Assert.IsEmpty(MarkdownParser.Parse(markdown).Document.Descendants().OfType<MathBlockNode>().ToArray());
    }

    // Lines that begin a formula which nothing ends must not make the parser read the rest again and again.
    [TestMethod]
    public void ManyOpenFormulas_AreReadInLinearTime()
    {
        string open = string.Concat(Enumerable.Repeat("- $$ a\n", 100_000));
        string single = string.Concat(Enumerable.Repeat("$a ", 100_000));

        MarkdownParser.Parse(open, extensions: InlineExtensions.All | InlineExtensions.MathBlocks);
        MarkdownParser.Parse(open + "$$\n", extensions: InlineExtensions.All | InlineExtensions.MathBlocks);
        MarkdownParser.Parse(single, extensions: InlineExtensions.All | InlineExtensions.InlineMath);
    }

    private static Presentation Import(string markdown, out MarkdownBuildReport report, bool inline = false)
    {
        MarkdownImportResult result = MarkdownImporter.Import(markdown, null, new MarkdownImportOptions { EnableInlineMath = inline });
        report = result.Report;
        return result.Presentation!;
    }

    private static IEnumerable<Paragraph> Paragraphs(Presentation deck)
    {
        return deck.Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<AutoShape>().SelectMany(static shape => shape.TextBody?.Paragraphs.ToArray() ?? []);
    }

    private static IEnumerable<MathItem> Formulas(Presentation deck)
    {
        return Paragraphs(deck).SelectMany(static paragraph => paragraph.Items.OfType<MathItem>());
    }

    private static IEnumerable<Run> Runs(Presentation deck)
    {
        return Paragraphs(deck).SelectMany(static paragraph => paragraph.Items.OfType<Run>());
    }

    private static Paragraph ParagraphOf(Presentation deck, MathItem math)
    {
        return Paragraphs(deck).Single(paragraph => paragraph.Items.Contains(math));
    }

    private static string AllText(Presentation deck)
    {
        return string.Join('\n', Paragraphs(deck).Select(static paragraph => string.Concat(paragraph.Items.OfType<Run>().Select(static run => run.Text))));
    }
}

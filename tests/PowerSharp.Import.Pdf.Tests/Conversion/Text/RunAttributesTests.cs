// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Annotations;
using PowerSharp.Import.Pdf.Conversion.Tables;
using PowerSharp.Import.Pdf.Conversion.Text;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion.Text;

/// <summary>Formats of characters (spec 31 section 6.5 step 6). The text has 10 points and its baseline at 100.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-316")]
public sealed class RunAttributesTests
{
    [TestMethod]
    [DataRow(99.6, 0.5, "_one_ two", DisplayName = "just above the baseline")]
    [DataRow(102.4, 0.5, "_one_ two", DisplayName = "a quarter below it")]
    [DataRow(103.0, 0.5, "one two", DisplayName = "too low")]
    [DataRow(97.0, 0.5, "~one~ two", DisplayName = "through the text")]
    [DataRow(94.0, 0.5, "one two", DisplayName = "too high")]
    [DataRow(101.0, 1.5, "one two", DisplayName = "too thick")]
    public void ARule_IsPartOfTheText(double middle, double thickness, string expected)
    {
        using TextPage page = new TextPage().Text(50, 100, 10, "one two").Fill(50, middle - (thickness / 2), 15, thickness);

        (string text, int consumed) = Read(page);

        Assert.AreEqual(expected, text);
        Assert.AreEqual(expected == "one two" ? 0 : 1, consumed);
    }

    [TestMethod]
    public void AStrokedLine_Underlines()
    {
        using TextPage page = new TextPage().Text(50, 100, 10, "one two").Line(50, 101.5, 82.5, 101.5, 0.5);

        Assert.AreEqual(("_one two_", 1), Read(page));
    }

    [TestMethod]
    public void OneRuleForEachWord_IsOneUnderline()
    {
        using TextPage page = new TextPage().Text(50, 100, 10, "one two").Line(50, 101.5, 67.5, 101.5, 0.5).Line(67.5, 101.5, 82.5, 101.5, 0.5);

        Assert.AreEqual(("_one two_", 2), Read(page));
    }

    [TestMethod]
    public void ALineThatGoesOnBeyondTheText_IsNoUnderline()
    {
        using TextPage page = new TextPage().Text(50, 100, 10, "one two").Line(50, 101.5, 200, 101.5, 0.5);

        Assert.AreEqual(("one two", 0), Read(page));
    }

    [TestMethod]
    public void APathWithMoreThanTheUnderline_StaysAShape()
    {
        using TextPage page = new TextPage().Text(50, 100, 10, "one two").Raw("0.5 w 50 698.5 m 82.5 698.5 l 300 300 m 400 400 l S");

        Assert.AreEqual(("one two", 0), Read(page));
    }

    [TestMethod]
    public void AnUnderlineOfTurnedText_IsFound()
    {
        using TextPage page = new TextPage().Text(300, 300, 10, "one two", angle: 90).Line(298.5, 300, 298.5, 332.5, 0.5);

        Assert.AreEqual(("_one two_", 1), Read(page));
    }

    [TestMethod]
    [Requirement("SR-IMP-014")]
    [DataRow(-3.5, 6.5, 0.35, 10.0, DisplayName = "superscript with the size of its line")]
    [DataRow(2.0, 6.5, -0.2, 10.0, DisplayName = "subscript")]
    [DataRow(-3.5, 5.0, 0.35, 7.5, DisplayName = "smaller superscript")]
    [DataRow(-1.0, 6.5, 0.0, 6.5, DisplayName = "not raised enough")]
    public void Scripts_HaveARiseAndTheSizeOfTheirLine(double shift, double size, double rise, double expected)
    {
        using TextPage page = new TextPage().Text(50, 100, 10, "mc").Text(60, 100 + shift, size, "2").Text(68, 100, 10, "is");

        ReconstructedRun run = Runs(page).Single(static run => run.Text.Contains('2'));

        Assert.AreEqual(rise, run.Style.Rise, 0.001);
        Assert.AreEqual(expected, run.Style.Size, 0.001);
        Assert.AreEqual("mc2 is", string.Concat(Runs(page).Select(static run => run.Text)));
    }

    [TestMethod]
    [Requirement("SR-IMP-014")]
    [DataRow("a[-50]b[-50]c", 0.5)]
    [DataRow("a[30]b[30]c", -0.3)]
    [DataRow("a[-10]b[10]c", 0.0)]
    public void Spacing_IsMeasured(string text, double expected)
    {
        using TextPage page = new TextPage().Adjusted(50, 100, 10, text);

        Assert.AreEqual(expected, Runs(page).Single().Style.Spacing, 0.001);
    }

    [TestMethod]
    public void OneSpacedWord_IsARunOfItsOwn()
    {
        using TextPage page = new TextPage().Adjusted(50, 100, 10, "very w[-90]i[-90]d[-90]e text");

        ReconstructedRun[] runs = [.. Runs(page)];

        Assert.AreEqual("very wide text", string.Concat(runs.Select(static run => run.Text)));
        Assert.AreEqual(0.9, runs.Single(static run => run.Text.Contains("wide", System.StringComparison.Ordinal)).Style.Spacing, 0.001);
        Assert.AreEqual(0, runs[0].Style.Spacing);
    }

    [TestMethod]
    [DataRow("0 g", "F", 10.0, "one two")]
    [DataRow("1 0 0 rg", "F", 10.0, "one |two")]
    [DataRow("0 g", "F", 10.2, "one two", DisplayName = "less than a quarter of a point")]
    [DataRow("0 g", "F", 10.3, "one |two")]
    [DataRow("0 g", "B", 10.0, "one |two")]
    public void Runs_AreSeparatedWhereTheFormatChanges(string color, string font, double size, string expected)
    {
        using TextPage page = new TextPage().Font("B", "Other-Bold").Text(50, 100, 10, "one").Raw(color).Text(67.5, 100, size, "two", font);

        Assert.AreEqual(expected, string.Join('|', Runs(page).Select(static run => run.Text)));
    }

    [TestMethod]
    public void PartsOfOneFont_AreOneRun()
    {
        using TextPage page = new TextPage().Font("A", "ABCDEF+Other").Font("B", "GHIJKL+Other").Text(50, 100, 10, "on", "A").Text(60, 100, 10, "ly", "B");

        Assert.AreEqual("only", Runs(page).Single().Text);
    }

    [TestMethod]
    public void ALink_IsOnItsGlyphs()
    {
        using TextPage page = new TextPage().Text(50, 100, 10, "see this page");
        TextMark mark = page.Marks.OfType<TextMark>().Single();
        var link = new PdfLink(new PdfRectangle(0, 0, 1, 1), [], PdfLinkKind.External, "https://example.com/");

        IReadOnlyList<ReconstructedRun> runs = Runs(page, new RunAttributes([new PlacedLink(link, [new LinkedGlyphs(mark, 4, 9)])]));

        Assert.AreEqual("see |this page", string.Join('|', runs.Select(static run => run.Text)));
        Assert.AreSame(link, runs[1].Style.Link);
    }

    [TestMethod]
    public void TheLanguage_IsThatOfTheContent()
    {
        using TextPage page = new TextPage().Raw("/Span << /Lang (de-DE) >> BDC").Text(50, 100, 10, "wort").Raw("EMC");

        Assert.AreEqual("de-DE", Runs(page).Single().Style.Language);
    }

    // The text with bars around what is underlined and waves around what is struck through.
    private static (string Text, int Consumed) Read(TextPage page)
    {
        var attributes = new RunAttributes(null);
        TextBlock[] blocks = [.. page.Blocks()];
        int consumed = attributes.FindRules(blocks.SelectMany(static block => block.Lines), RuleCollector.FindPaths(page.Marks, TextPage.ToSlide)).Count;
        return (string.Concat(blocks.SelectMany(static block => block.Paragraphs).SelectMany(attributes.CreateRuns).Select(static run =>
        {
            string edge = run.Style.IsUnderlined ? "_" : run.Style.IsStruck ? "~" : string.Empty;
            return edge + run.Text + edge;
        })), consumed);
    }

    private static IReadOnlyList<ReconstructedRun> Runs(TextPage page, RunAttributes? attributes = null)
    {
        return (attributes ?? new RunAttributes(null)).CreateRuns(page.Blocks().Single().Paragraphs.Single());
    }
}

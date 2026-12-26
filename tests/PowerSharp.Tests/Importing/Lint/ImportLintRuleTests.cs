// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Formats;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Builder;
using PowerSharp.Tests.Lint.Shapes;
using PowerSharp.Tests.Spreadsheets;

namespace PowerSharp.Tests.Importing.Lint;

/// <summary>PSL3101 to PSL3106 (T31.28.07): what is a finding, what is none, and that the suggested operations leave nothing to find.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ImportLintRuleTests
{
    private static readonly string s_hash = new('a', 64);

    // A slide of the size and with the tags of an imported page.
    private static ShapeLintDeck Page(ImportSourceKind kind = ImportSourceKind.Pdf)
    {
        var deck = new ShapeLintDeck();
        _ = ProvenanceTags.Write(deck.Slide.CustomData, new ImportProvenance(kind, s_hash, "1.0.0", 3), true);
        return deck;
    }

    private static AutoShape Line(ShapeLintDeck deck, string text, double left, double top, double size = 12, double width = 200, double height = 18)
    {
        AutoShape box = deck.Shapes.AddTextBox(ShapeLintDeck.Box(left, top, width, height));
        TextBody body = box.EnsureTextBody();
        body.SetText(text);
        foreach (Run run in body.Paragraphs.SelectMany(static paragraph => paragraph.Runs))
        {
            run.Properties.Size = Length.FromPoints(size);
        }

        return box;
    }

    private static void SetFont(AutoShape box, string family)
    {
        foreach (Run run in box.TextBody!.Paragraphs.SelectMany(static paragraph => paragraph.Runs))
        {
            run.Properties.Latin = new TextFont(family);
        }
    }

    private static PictureFrame Picture(ShapeLintDeck deck, double width, double height)
    {
        PictureFrame picture = deck.Shapes.AddPicture(new ImageReference(deck.Presentation.Images.Add(TestPng.Create(4, 2)).Id), ShapeLintDeck.Box(0, 0, width, height), PictureFit.Stretch);
        _ = ProvenanceTags.Write(picture.CustomData, new ImportProvenance(ImportSourceKind.Pdf, s_hash, "1.0.0", 3), true);
        return picture;
    }

    [TestMethod]
    public void ACheck_ChangesNothing()
    {
        using var deck = new ShapeLintDeck();
        AutoShape box = Line(deck, "text \uFFFD", 10, 10);
        PictureFrame picture = deck.Shapes.AddPicture(new ImageReference(deck.Presentation.Images.Add(TestPng.Create(4, 2)).Id), ShapeLintDeck.Box(0, 0, 900, 500), PictureFit.Stretch);
        foreach (string rule in new[] { "PSL3101", "PSL3102", "PSL3103", "PSL3104", "PSL3105", "PSL3106" })
        {
            Assert.IsEmpty(deck.Findings(rule));
        }

        Assert.IsNull(deck.Slide.ExistingCustomData);
        Assert.IsNull(box.ExistingCustomData);
        Assert.IsNull(picture.ExistingCustomData);
    }

    [TestMethod]
    public void MoreThan500ShapesOfAPage_AreReported()
    {
        using ShapeLintDeck deck = Page();
        for (int i = 0; i < 500; i++)
        {
            _ = deck.Rectangle(i, 0, 5, 5);
        }

        Assert.IsEmpty(deck.Findings("PSL3101"));
        _ = deck.Rectangle(0, 50, 5, 5);
        LintFinding finding = deck.Findings("PSL3101").Single();
        Assert.AreEqual(ElementRef.Of(deck.Slide), finding.Ref);
        Assert.Contains("501", finding.Message);
        Assert.Contains("page 3", finding.Message);
        _ = ProvenanceTags.Remove(deck.Slide.CustomData);
        Assert.IsEmpty(deck.Findings("PSL3101"), "A slide that no import made is not looked at.");
    }

    [TestMethod]
    [DataRow("a\uFFFDb", true)]
    [DataRow("\uE001", true)]
    [DataRow("\U000F0001", true)]
    [DataRow("a\U0001F600b", false)]
    [DataRow("plain", false)]
    public void UnknownCharacters_AreReported(string text, bool isFinding)
    {
        using ShapeLintDeck deck = Page();
        _ = Line(deck, text, 10, 10);
        Assert.HasCount(isFinding ? 1 : 0, deck.Findings("PSL3102"));
        _ = ProvenanceTags.Remove(deck.Slide.CustomData);
        Assert.IsEmpty(deck.Findings("PSL3102"));
    }

    [TestMethod]
    public void ThreeLinesBelowEachOther_BecomeOneTextBox()
    {
        using ShapeLintDeck deck = Page();
        _ = Line(deck, "one", 10, 10);
        _ = Line(deck, "three", 10, 40);
        _ = Line(deck, "two", 11, 25);
        _ = Line(deck, "elsewhere", 400, 10);

        _ = deck.FixAndRecheck("PSL3103");
        AutoShape merged = deck.Shapes.OfType<AutoShape>().First();
        Assert.AreEqual("one|two|three", merged.TextBody!.GetPlainText(new PlainTextOptions { ParagraphSeparator = "|" }));
        Assert.HasCount(2, deck.Shapes);
    }

    [TestMethod]
    [DataRow("two lines")]
    [DataRow("another size")]
    [DataRow("another edge")]
    [DataRow("too far apart")]
    [DataRow("side by side")]
    [DataRow("high boxes")]
    [DataRow("no import")]
    public void OtherTextBoxes_AreNoFragments(string what)
    {
        using ShapeLintDeck deck = Page();
        (double Left, double Top, double Size, double Width, double Height)[] boxes = what switch
        {
            "two lines" => [(10, 10, 12, 200, 18), (10, 25, 12, 200, 18)],
            "another size" => [(10, 10, 12, 200, 18), (10, 25, 14, 200, 18), (10, 40, 12, 200, 18)],
            "another edge" => [(10, 10, 12, 200, 18), (30, 25, 12, 100, 18), (90, 40, 12, 130, 18)],
            "too far apart" => [(10, 10, 12, 200, 18), (10, 60, 12, 200, 18), (10, 110, 12, 200, 18)],
            "side by side" => [(10, 10, 12, 50, 18), (70, 10, 12, 50, 18), (130, 10, 12, 50, 18)],
            "high boxes" => [(10, 10, 12, 200, 60), (10, 25, 12, 200, 60), (10, 40, 12, 200, 60)],
            _ => [(10, 10, 12, 200, 18), (10, 25, 12, 200, 18), (10, 40, 12, 200, 18)],
        };
        foreach ((double left, double top, double size, double width, double height) in boxes)
        {
            _ = Line(deck, "text", left, top, size, width, height);
        }

        if (what == "no import")
        {
            Assert.HasCount(1, deck.Findings("PSL3103"));
            _ = ProvenanceTags.Remove(deck.Slide.CustomData);
        }

        Assert.IsEmpty(deck.Findings("PSL3103"));
    }

    [TestMethod]
    public void APageThatIsOnlyAPicture_IsReported()
    {
        using ShapeLintDeck deck = Page();
        double width = deck.Presentation.SlideSize.Width.ToPoints();
        double height = deck.Presentation.SlideSize.Height.ToPoints();
        PictureFrame small = Picture(deck, width / 2, height / 2);
        Assert.IsEmpty(deck.Findings("PSL3104"));
        _ = deck.Shapes.Remove(small);

        PictureFrame page = Picture(deck, width, height);
        Assert.AreEqual(ElementRef.Of(page), deck.Findings("PSL3104").Single().Ref);
        _ = Line(deck, "The text of the page", 10, 10);
        Assert.IsEmpty(deck.Findings("PSL3104"));
    }

    [TestMethod]
    [DataRow(EmbeddedWorkbookPolicy.None, true, 1)]
    [DataRow(EmbeddedWorkbookPolicy.None, false, 0)]
    [DataRow(EmbeddedWorkbookPolicy.Full, true, 0)]
    public void ChartsWithoutAWorkbook_AreReported(EmbeddedWorkbookPolicy policy, bool recordProvenance, int count)
    {
        using var host = new ImportHost();
        using Workbook workbook = SheetPackages.Open(DrawingPackages.OneChart(DrawingPackages.BarChart(), DrawingPackages.Rows(10, 20, 30)));
        _ = ChartImportTests.Import(host, workbook, new WorkbookChartImportOptions { EmbedWorkbook = policy, RecordProvenance = recordProvenance });
        LintReport report = new DeckLinter(LintRuleRegistry.Core).Lint(host.Presentation);
        Assert.HasCount(count, report.Findings.Where(static finding => finding.RuleId == "PSL3105").ToArray());
    }

    [TestMethod]
    public void TextInAFontThatStandsForAnother_GetsAThemeFont()
    {
        using ShapeLintDeck deck = Page();
        SetFont(Line(deck, "text", 10, 10), "Arimo");
        SetFont(Line(deck, "other", 10, 200), "Georgia");
        Assert.IsEmpty(deck.Findings("PSL3106"), "No font was replaced.");

        ProvenanceTags.WriteSubstitutedFonts(deck.Slide.CustomData, ["Arimo", "Tinos"]);
        LintFinding finding = deck.FixAndRecheck("PSL3106");
        Assert.Contains("Arimo", finding.Message);
        Assert.AreEqual("+mn-lt Georgia", string.Join(' ', deck.Shapes.OfType<AutoShape>().Select(static box => box.TextBody!.Paragraphs[0].Runs.First().Properties.Latin!.Typeface)));
    }
}

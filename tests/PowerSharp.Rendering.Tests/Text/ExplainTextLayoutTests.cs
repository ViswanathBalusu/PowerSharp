// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Tests.Text;

/// <summary>Explanations of layouts and the texts of columns (T12.13.04, T12.13.02). At 20 pt a character is 10 pt wide and a line 24 pt high.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ExplainTextLayoutTests
{
    [TestMethod]
    [Requirement("FR-LYT-314")]
    public void OverflowingPlaceholderWithASubstitutedFont()
    {
        using var deck = new FitTestDeck();
        TextBody body = AddPlaceholder(deck, "aaaa aaaa\nbb\ncc", 60, 72);
        body.Paragraphs[1].Items.OfType<Run>().Single().Properties.Latin = new TextFont("No Such Font");
        string font = deck.Fonts.GetFamilies()[0].Name;
        string text = ElementRef.Of(body).ToString();

        string json = body.ExplainTextLayout(new MeasureOptions { Fonts = deck.Fonts }).ToJson();

        string expected = $$"""
            {"ref":"{{text}}","fits":false,"available":{"width":60,"height":72},"needed":{"height":96},"firstOverflowParagraph":2,
            "autofit":{"mode":"none","tried":[]},
            "fonts":[{"requested":"{{font}}","slot":"latin","used":"{{font}}","refs":["{{text}}/para:0/run:0","{{text}}/para:2/run:0"]},
            {"requested":"No Such Font","slot":"latin","used":"{{font}}","reason":"Fallback","refs":["{{text}}/para:1/run:0"]}],
            "lines":[{"para":0,"range":[0,5],"break":"Opportunity","width":40,"baseline":19.2},
            {"para":0,"range":[5,9],"break":"ParagraphEnd","width":40,"baseline":43.2},
            {"para":1,"range":[0,2],"break":"ParagraphEnd","width":20,"baseline":67.2},
            {"para":2,"range":[0,2],"break":"ParagraphEnd","width":20,"baseline":91.2}],
            "warnings":[]}
            """;
        Assert.AreEqual(expected.ReplaceLineEndings(string.Empty), json);
    }

    [TestMethod]
    [Requirement("FR-LYT-314")]
    public void ChangedTextWithNormalAutofit_ListsWhatWasTried()
    {
        using var deck = new FitTestDeck();
        TextBody body = deck.AddTextBox("a\nb", 100, 45, new Autofit.Normal(null));

        LayoutExplanation result = body.ExplainTextLayout(new MeasureOptions { Fonts = deck.Fonts });

        // 48 pt at 100 %; the first step below it fits.
        Assert.AreEqual(("normal", "firstFit"), (result.Autofit.Mode, result.Autofit.Reason));
        CollectionAssert.AreEqual(new double[] { 100, 0 }, result.Autofit.Tried[0].ToArray());
        CollectionAssert.AreEqual(result.Autofit.Chosen!.ToArray(), result.Autofit.Tried[^1].ToArray());
        Assert.IsTrue(result.Fits);
    }

    [TestMethod]
    [Requirement("FR-LYT-314")]
    public void Warnings_NameThePlace()
    {
        using var deck = new FitTestDeck();
        TextBody body = deck.AddTextBox("aaaaaaaaaa\n\u4E2D\nb\nc\nd\ne\nf", 50, 20, new Autofit.Normal(null));
        body.Paragraphs[2].Items.OfType<Run>().Single().Properties.Bold = true;
        string text = ElementRef.Of(body).ToString();

        LayoutExplanation result = body.ExplainTextLayout(new MeasureOptions { Fonts = deck.Fonts });

        Assert.AreEqual("minimumReached", result.Autofit.Reason);
        Assert.HasCount(31, result.Autofit.Tried);
        CollectionAssert.Contains(result.Warnings.ToArray(), new ExplainedWarning("PS1204", $"{text}/para:1/run:0", "no available font has the character U+4E2D"));
        Assert.IsTrue(result.Warnings.Any(w => w.Code == "PS1207" && w.Ref == $"{text}/para:2/run:0"));
        Assert.AreEqual("PS1214", result.Warnings[0].Code);
        Assert.AreEqual("bold", result.Fonts.Single(static f => f.Synthetic is not null).Synthetic);

        TextBody narrow = deck.AddTextBox("aaaaaaaaaa", 50, 100);
        Assert.AreEqual(("PS1213", $"{ElementRef.Of(narrow)}/para:0"), narrow.ExplainTextLayout(new MeasureOptions { Fonts = deck.Fonts }).Warnings.Select(static w => (w.Code, w.Ref!)).Single());
    }

    [TestMethod]
    [Requirement("FR-LYT-314")]
    public void Budget_TakesTheLinesFirst()
    {
        using var deck = new FitTestDeck();
        TextBody body = deck.AddTextBox(string.Join('\n', Enumerable.Repeat("aaaa aaaa", 20)), 60, 72);
        var options = new MeasureOptions { Fonts = deck.Fonts };
        LayoutExplanation whole = body.ExplainTextLayout(options);
        int size = HeuristicTokenEstimator.Default.Count(whole.ToJson());

        LayoutExplanation shorter = body.ExplainTextLayout(options, size / 2);
        LayoutExplanation shortest = body.ExplainTextLayout(options, 1);

        Assert.IsNull(whole.Omitted);
        Assert.HasCount(40, whole.Lines);
        Assert.IsLessThanOrEqualTo(size / 2, HeuristicTokenEstimator.Default.Count(shorter.ToJson()));
        Assert.HasCount(1, shorter.Fonts);
        Assert.AreEqual(40, shorter.Lines.Count + shorter.Omitted!.Lines);
        Assert.AreEqual(new ExplainedOmissions(40, 0, 1), shortest.Omitted);
        Assert.AreEqual((whole.Fits, whole.Needed, whole.FirstOverflowParagraph), (shortest.Fits, shortest.Needed, shortest.FirstOverflowParagraph));
        using var parsed = JsonDocument.Parse(shortest.ToJson());
        Assert.AreEqual(40, parsed.RootElement.GetProperty("omitted").GetProperty("lines").GetInt32());
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => body.ExplainTextLayout(options, 0));
    }

    [TestMethod]
    [Requirement("FR-LYT-311")]
    public void SplitByColumns_GivesTheTextOfEachColumn()
    {
        using var deck = new FitTestDeck();
        TextBody body = deck.AddTextBox("aaaa aaaa\nbb\ncc", 160, 48);
        body.Properties.ColumnCount = 3;
        body.Properties.ColumnSpacing = Length.FromPoints(5);
        var options = new MeasureOptions { Fonts = deck.Fonts };

        Assert.AreEqual("aaaa aaaa|bb\ncc|", string.Join('|', body.SplitByColumns(options)));

        // One line in each column: the first paragraph goes on in the second one.
        body.RemoveParagraphAt(2);
        SetBounds((AutoShape)body.Owner!, 160, 24);
        Assert.AreEqual("aaaa |aaaa|bb", string.Join('|', body.SplitByColumns(options)));
    }

    private static void SetBounds(AutoShape shape, double width, double height)
    {
        shape.Transform = new DeclaredTransform(new Point2D(Length.FromPoints(100), Length.FromPoints(100)), new Size2D(Length.FromPoints(width), Length.FromPoints(height)), null, null, null);
    }

    private static TextBody AddPlaceholder(FitTestDeck deck, string text, double width, double height)
    {
        Slide slide = deck.Presentation.Slides.Add(deck.Presentation.Layouts[0]);
        AutoShape shape = slide.Shapes.Shapes.OfType<AutoShape>().First(static s => s.Placeholder is not null);
        SetBounds(shape, width, height);
        TextBody body = shape.TextBody!;
        body.SetText(text);
        body.Properties.InsetLeft = body.Properties.InsetTop = body.Properties.InsetRight = body.Properties.InsetBottom = Length.Zero;
        body.Properties.Anchor = TextAnchor.Top;
        body.Properties.Autofit = new Autofit.None();
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            paragraph.Properties.Alignment = TextAlignment.Left;
            paragraph.Properties.LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(100));
            paragraph.Properties.SpaceBefore = TextSpacing.FromPercent(Ratio.FromPercent(0));
        }

        FitTestDeck.SetSize(body, 20);
        return body;
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Queries;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ReplaceEverywhereTests
{
    [TestMethod]
    [Requirement("FR-LOW-105")]
    public void ReplaceTextEverywhere_TakesSlides_AndLayoutsAndMastersOnRequest()
    {
        (Presentation presentation, Slide slide) = QueryDeck.Blank();
        AutoShape onSlide = QueryDeck.Text(slide, "Acme and acme", 0, 0);
        AutoShape onLayout = QueryDeck.Text(slide.Layout!, "Acme layout", 0, 0);
        AutoShape onMaster = QueryDeck.Text(presentation.Masters[0], "Acme master", 0, 0);

        ReplaceResult slides = presentation.ReplaceTextEverywhere("acme", "Contoso");

        Assert.AreEqual(2, slides.Replaced);
        Assert.HasCount(2, slides.Matches);
        Assert.AreEqual("Contoso and Contoso", onSlide.TextBody!.GetPlainText());
        Assert.AreEqual("Acme layout", onLayout.TextBody!.GetPlainText());

        ReplaceResult all = presentation.ReplaceTextEverywhere("acme", "Contoso", new ReplaceEverywhereOptions { IncludeMasters = true });

        Assert.AreEqual(2, all.Replaced);
        Assert.AreEqual("Contoso layout", onLayout.TextBody!.GetPlainText());
        Assert.AreEqual("Contoso master", onMaster.TextBody!.GetPlainText());
        Assert.AreEqual(0, presentation.ReplaceTextEverywhere("acme", "x", new ReplaceEverywhereOptions { IncludeMasters = true }).Replaced);
    }

    [TestMethod]
    [Requirement("FR-LOW-105")]
    public void ReplaceTextEverywhere_FormatsTheReplacedTextAlone()
    {
        (Presentation presentation, Slide slide) = QueryDeck.Blank();
        AutoShape shape = QueryDeck.Text(slide, "old text, old", 0, 0);

        ReplaceResult result = presentation.ReplaceTextEverywhere("old", "new\nline", new ReplaceEverywhereOptions { Format = new RunFormatPatch { Bold = true } });

        Assert.AreEqual(2, result.Replaced);
        Assert.AreEqual("new\nline text, new\nline", shape.TextBody!.GetPlainText());
        string bold = string.Join('|', shape.TextBody.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<Run>()
            .Where(static run => run.Properties.Bold == true).Select(static run => run.Text));
        Assert.AreEqual("new|line|new|line", bold);
    }

    [TestMethod]
    [Requirement("FR-LOW-105")]
    public void ReplaceTextEverywhere_IsOneChange_AndPassesTheSearchOptions()
    {
        (Presentation presentation, Slide slide) = QueryDeck.Blank();
        AutoShape shape = QueryDeck.Text(slide, "ab AB", 0, 0);
        long version = presentation.Version;

        ReplaceResult result = presentation.ReplaceTextEverywhere("AB", "c", new ReplaceEverywhereOptions { Search = TextSearchOptions.Default with { MatchCase = true } });

        Assert.AreEqual(1, result.Replaced);
        Assert.AreEqual("ab c", shape.TextBody!.GetPlainText());
        Assert.AreEqual(version + 1, presentation.Version);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => presentation.ReplaceTextEverywhere("a", null!));
    }
}

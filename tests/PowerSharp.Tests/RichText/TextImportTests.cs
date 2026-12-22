// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.RichText.EditFixture;

namespace PowerSharp.Tests.RichText;

/// <summary>T11.08.04: hyperlinks across parts and presentations (spec 11 FR-TXT-195).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-195")]
public sealed class TextImportTests
{
    [TestMethod]
    public void ALinkedParagraph_CopiedToAnotherDeck_KeepsItsTargetAfterSaving()
    {
        using Presentation source = LoadDeck(P(R("see")));
        using Presentation destination = LoadDeck(P(R("x")));
        BodyOf(source).GetRange(0, 3).SetHyperlink(Link("l"), Link("h"));

        BodyOf(destination).AddParagraph(BodyOf(source).Paragraphs[0].Clone());

        using Presentation saved = SaveAndLoad(destination);
        var run = (Run)BodyOf(saved).Paragraphs[1].Items[0];
        Assert.AreEqual(Link("l"), run.Properties.ClickHyperlink);
        Assert.AreEqual(Link("h"), run.Properties.HoverHyperlink);
    }

    [TestMethod]
    public void AJumpToASlideOfAnotherDeck_DoesNothingThere_UnlessThereIsACounterpart()
    {
        using Presentation source = LoadDeck(P(R("see")));
        using Presentation destination = LoadDeck(P(R("x")));
        Slide target = source.Slides[0];
        ((Run)BodyOf(source).Paragraphs[0].Items[0]).Properties.ClickHyperlink = Hyperlink.ToSlide(target) with { Tooltip = "t" };
        Paragraph original = BodyOf(source).Paragraphs[0];

        BodyOf(destination).AddParagraph(original.Clone());
        BodyOf(destination).Paragraphs[0].InsertItem(0, new Run("y", ((Run)original.Items[0]).Properties));
        Paragraph mapped = original.Clone(TextImport.CreateMap(destination, node => ReferenceEquals(node, target) ? destination.Slides[0] : null));
        BodyOf(destination).AddParagraph(mapped);

        Assert.AreEqual(Hyperlink.None, ((Run)BodyOf(destination).Paragraphs[1].Items[0]).Properties.ClickHyperlink);
        Assert.AreEqual(Hyperlink.None, ((Run)BodyOf(destination).Paragraphs[0].Items[0]).Properties.ClickHyperlink);
        Hyperlink link = ((Run)mapped.Items[0]).Properties.ClickHyperlink!;
        Assert.AreSame(destination.Slides[0], link.TargetSlide);
        Assert.AreEqual("t", link.Tooltip);
        using Presentation saved = SaveAndLoad(destination);
        Assert.AreSame(saved.Slides[0], ((Run)BodyOf(saved).Paragraphs[2].Items[0]).Properties.ClickHyperlink!.TargetSlide);
    }

    [TestMethod]
    public void AWholeBody_OfAnotherDeck_LosesItsJumps_WhenAShapeTakesIt()
    {
        using Presentation source = LoadDeck(P(R("see")));
        using Presentation destination = LoadDeck(P(R("x")));
        TextBody original = BodyOf(source);
        original.Paragraphs[0].Runs.Single().Properties.ClickHyperlink = Hyperlink.ToSlide(source.Slides[0]);
        original.Paragraphs[0].EndProperties.HoverHyperlink = Hyperlink.ToSlide(source.Slides[0]);
        original.ListStyle.GetOrCreateLevel(2).DefaultRunProperties.ClickHyperlink = Hyperlink.ToSlide(source.Slides[0]);

        ((ITextBodyOwner)destination.Slides[0].Shapes.Shapes[0]).SetTextBody(original.Clone());
        ((ITextBodyOwner)source.Slides[0].Shapes.Shapes[0]).SetTextBody(original.Clone());

        TextBody imported = BodyOf(destination);
        Assert.AreEqual(Hyperlink.None, imported.Paragraphs[0].Runs.Single().Properties.ClickHyperlink);
        Assert.AreEqual(Hyperlink.None, imported.Paragraphs[0].EndProperties.HoverHyperlink);
        Assert.AreEqual(Hyperlink.None, imported.ListStyle.GetLevel(2)!.DefaultRunProperties.ClickHyperlink);
        Assert.AreSame(source.Slides[0], BodyOf(source).Paragraphs[0].Runs.Single().Properties.ClickHyperlink!.TargetSlide, "In its own deck nothing changes.");
    }

    [TestMethod]
    public void AnEmptyNoActionLinkOfAFile_SurvivesARewriteOfTheSlide()
    {
        using Presentation deck = LoadDeck(P("<a:r><a:rPr><a:hlinkClick r:id=\"\" action=\"ppaction://noaction\"/></a:rPr><a:t>a</a:t></a:r>", R("b")));

        BodyOf(deck).GetRange(1, 1).ApplyRunFormat(new RunFormatPatch { Bold = true });

        using Presentation saved = SaveAndLoad(deck);
        Assert.AreEqual(Hyperlink.None, ((Run)BodyOf(saved).Paragraphs[0].Items[0]).Properties.ClickHyperlink);
    }

    [TestMethod]
    public void TheNoneThatACallerAssigns_IsNotWritten()
    {
        using Presentation deck = LoadDeck(P(R("a")));
        ((Run)BodyOf(deck).Paragraphs[0].Items[0]).Properties.ClickHyperlink = Hyperlink.None;

        using Presentation saved = SaveAndLoad(deck);

        Assert.IsNull(((Run)BodyOf(saved).Paragraphs[0].Items[0]).Properties.ClickHyperlink);
    }
}

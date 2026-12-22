// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Tests.RichText.Effective;
using static PowerSharp.Tests.RichText.EditFixture;

namespace PowerSharp.Tests.RichText;

/// <summary>Materializing and the paste modes (T11.11.04, spec 11 FR-TXT-246, FR-TXT-247).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-246")]
[Requirement("FR-TXT-247")]
public sealed class PasteModeTests
{
    [TestMethod]
    [DataRow(PasteMode.KeepSourceFormatting)]
    [DataRow(PasteMode.UseDestinationStyles)]
    public void APlaceholderParagraph_PastedUnderAnotherMaster(PasteMode mode)
    {
        TextDeck source = Deck(32, "FF0000", TextAlignment.Center, "Source Face", bold: true);
        TextDeck destination = Deck(14, "0000FF", TextAlignment.Right, "Other Face", bold: false);
        TextBody from = source.AddPlaceholders().Slide.TextBody!;
        TextBody to = destination.AddPlaceholders().Slide.TextBody!;

        Paragraph pasted = to.PasteParagraphs(1, [from.Paragraphs[0]], mode)[0];

        bool kept = mode == PasteMode.KeepSourceFormatting;
        EffectiveRunProperties run = ((Run)pasted.Items[0]).GetEffective();
        Assert.AreEqual(Length.FromPoints(kept ? 32 : 14), run.Size);
        Assert.AreEqual(kept, run.Bold);
        Assert.AreEqual(kept ? "Source Face" : "Other Face", run.Latin.Typeface);
        Assert.AreEqual(ColorSpec.FromHex(kept ? "FF0000" : "0000FF"), ((PowerSharp.Formatting.SolidFill)run.Fill).Color);
        Assert.AreEqual(kept ? TextAlignment.Center : TextAlignment.Right, pasted.GetEffective().Alignment);
        Assert.AreEqual(!kept, pasted.Properties.Alignment is null);
        Assert.AreEqual("abc", pasted.Text);
    }

    [TestMethod]
    public void Materialize_DeclaresTheEffectiveValues_AndTheySurviveASave()
    {
        using Presentation deck = LoadDeck(P("<a:pPr><a:defRPr sz=\"2400\" i=\"1\"><a:solidFill><a:srgbClr val=\"00FF00\"/></a:solidFill></a:defRPr></a:pPr>", R("ab"), "<a:br/>", R("cd")));
        TextBody body = BodyOf(deck);
        EffectiveRunProperties before = ((Run)body.Paragraphs[0].Items[0]).GetEffective();
        long version = deck.Version;

        body.Materialize();

        Assert.AreEqual(version + 1, deck.Version);
        using Presentation saved = SaveAndLoad(deck);
        Paragraph paragraph = BodyOf(saved).Paragraphs[0];
        foreach (InlineItem item in paragraph.Items)
        {
            RunProperties declared = RunSplitter.PropertiesOf(item)!;
            Assert.AreEqual(Length.FromPoints(24), declared.Size);
            Assert.IsTrue(declared.Italic);
            Assert.IsFalse(declared.Bold);
            Assert.AreEqual(before.Fill, DeclaredRunFormat.Of(declared).Fill);
        }

        Assert.AreEqual(Length.FromPoints(24), paragraph.EndProperties.Size);
        Assert.AreEqual(TextAlignment.Left, paragraph.Properties.Alignment);
    }

    [TestMethod]
    public void ARangeOfSeveralParagraphs_ReplacesTheTargetRange()
    {
        using Presentation source = LoadDeck(P(R("one", "b=\"1\"")) + P(R("two")) + P(R("three", "i=\"1\"")));
        using Presentation destination = LoadDeck(P(R("ABCD", "u=\"sng\"")));
        TextBody from = BodyOf(source);
        TextBody to = BodyOf(destination);

        // "one\ntwo\nthree": from "ne" to "thr"; replaces "BC".
        to.GetRange(1, 2).Paste(from.GetRange(1, 10), PasteMode.UseDestinationStyles);

        Assert.AreEqual("Ane\ntwo\nthrD", AgentText.GetText(to));
        Assert.IsTrue(((Run)to.Paragraphs[0].Items[1]).Properties.Bold);
        Assert.IsTrue(((Run)to.Paragraphs[2].Items[0]).Properties.Italic);
        Assert.AreEqual(TextUnderline.Single, ((Run)to.Paragraphs[2].Items[1]).Properties.Underline);
        Assert.AreEqual("one\ntwo\nthree", AgentText.GetText(from));
    }

    [TestMethod]
    public void ARangeInsideAParagraph_InsertsItsItems_AlsoFromTheSameBody()
    {
        using Presentation deck = LoadDeck(P(R("ab", "b=\"1\""), R("cd")));
        TextBody body = BodyOf(deck);

        body.GetRange(4, 0).Paste(body.GetRange(1, 2), PasteMode.UseDestinationStyles);

        Assert.AreEqual("abcdbc", AgentText.GetText(body));
        Assert.IsTrue(((Run)body.Paragraphs[0].Items[2]).Properties.Bold);
    }

    private static TextDeck Deck(double size, string color, TextAlignment alignment, string face, bool bold)
    {
        var deck = new TextDeck();
        ParagraphProperties level = deck.MasterStyles.Body.GetOrCreateLevel(0);
        level.Alignment = alignment;
        RunProperties run = level.DefaultRunProperties;
        run.Size = Length.FromPoints(size);
        run.Bold = bold;
        run.Latin = new TextFont(face);
        TextDeck.SetFill(run, TextDeck.Solid(color));
        return deck;
    }
}

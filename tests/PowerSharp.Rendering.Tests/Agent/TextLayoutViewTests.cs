// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Rendering.Tests.Agent.Lint.Fixtures;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent;

/// <summary>The fields <c>overflow</c> and <c>autofitComputed</c> of DeckView (T12.19.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-450")]
public sealed class TextLayoutViewTests
{
    // Three words of 15 characters, of which 20 fit a line: three lines of 24 pt.
    private const string ThreeLines = "aaaaaaaaaaaaaaa bbbbbbbbbbbbbbb ccccccccccccccc";

    [TestMethod]
    public void Overflow_TellsTheLinesAndTheExcess()
    {
        using var deck = new FitTestDeck();
        _ = deck.AddTextBox(ThreeLines, autofit: new Autofit.None());

        JsonElement overflow = Overflow(deck);

        Assert.AreEqual("""{"fits":false,"overflowPt":48,"lines":3,"visibleLines":3}""", overflow.GetRawText());
    }

    [TestMethod]
    public void HiddenLines_HaveTheirFirstPlace()
    {
        using var deck = new FitTestDeck();
        TextBody body = deck.AddTextBox(ThreeLines, height: 48, autofit: new Autofit.None());
        body.Properties.VerticalOverflow = TextVerticalOverflow.Clip;

        JsonElement overflow = Overflow(deck);

        Assert.AreEqual((3, 2), (overflow.GetProperty("lines").GetInt32(), overflow.GetProperty("visibleLines").GetInt32()));
        Assert.AreEqual("""{"paragraph":0,"offset":32}""", overflow.GetProperty("firstHidden").GetRawText());
    }

    [TestMethod]
    public void TextThatFits_HasNoExcess()
    {
        using var deck = new FitTestDeck();
        _ = deck.AddTextBox("short", autofit: new Autofit.None());

        Assert.AreEqual("""{"fits":true,"overflowPt":0,"lines":1,"visibleLines":1}""", Overflow(deck).GetRawText());
    }

    // Two lines of 15 and 31 characters fit 24 pt from 12.5 pt down, with the lines a fifth closer.
    [TestMethod]
    public void ChangedText_HasTheAutofitThatIsComputedNow()
    {
        using var deck = new FitTestDeck();
        TextBody body = deck.AddTextBox(ThreeLines, autofit: new Autofit.Normal());
        Assert.IsTrue(body.IsLayoutDirty);

        JsonElement autofit = FontLintDeck.Members(Describe(deck, DetailLevel.Layout), "autofitComputed").Single();

        double scale = autofit.GetProperty("fontScale").GetDouble();
        Assert.IsTrue(scale is >= 47.5 and <= 62.5, $"{scale}");
        Assert.IsTrue(autofit.GetProperty("lineSpacingReduction").GetDouble() is >= 0 and <= 20);
    }

    [TestMethod]
    public void Fields_AreAbsentBelowLayoutAndWithoutTheContributors()
    {
        using var deck = new FitTestDeck();
        _ = deck.AddTextBox(ThreeLines, autofit: new Autofit.Normal());

        Assert.IsEmpty(FontLintDeck.Members(Describe(deck, DetailLevel.Outline), "overflow"));
        Assert.IsEmpty(FontLintDeck.Members(deck.Presentation.Describe(new DescribeOptions(DetailLevel.Layout)).ToJson(), "autofitComputed"));
    }

    [TestMethod]
    public void Describing_IsDeterministicAndChangesNothing()
    {
        using var deck = new FitTestDeck();
        _ = deck.AddTextBox(ThreeLines, autofit: new Autofit.Normal());
        long version = deck.Presentation.Version;

        Assert.AreEqual(Describe(deck, DetailLevel.Full), Describe(deck, DetailLevel.Full));
        Assert.AreEqual(version, deck.Presentation.Version);
    }

    private static string Describe(FitTestDeck deck, DetailLevel detail)
    {
        return deck.Presentation.Describe(new DescribeOptions(detail) { Contributors = RenderingDeckView.CreateContributors(deck.Fonts) }).ToJson();
    }

    private static JsonElement Overflow(FitTestDeck deck)
    {
        return FontLintDeck.Members(Describe(deck, DetailLevel.Layout), "overflow").Single();
    }
}

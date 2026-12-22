// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting.Effective;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-201")]
public sealed class FillChainTests
{
    [TestMethod]
    public void Fill_IsOneUnit_AndNoFillStopsTheChain()
    {
        var deck = new FormatDeck();
        deck.Layout.Format.Fill = Fill.Solid(FormatDeck.Green);
        Assert.AreEqual(Fill.Solid(FormatDeck.Green), deck.Slide.GetEffectiveFormat().Fill.Value);

        deck.Slide.Format.Fill = Fill.None;

        EffectiveValue<Fill> fill = deck.Slide.GetEffectiveFormat().Fill;
        Assert.AreEqual(Fill.None, fill.Value);
        Assert.AreEqual(SourceLevel.Declared, fill.Source);
        Assert.AreSame(deck.Slide.Format, fill.SourceNode);
    }

    [TestMethod]
    [Requirement("FR-FMT-075")]
    public void UseBackgroundFill_TakesTheBackground()
    {
        var deck = new FormatDeck();
        deck.Pages.Master.Background.Properties = new BackgroundProperties(Fill.Solid(FormatDeck.Red));
        deck.Slide.Format.Fill = Fill.Solid(FormatDeck.Blue);
        deck.Slide.UseBackgroundFill = true;

        EffectiveValue<Fill> fill = deck.Slide.GetEffectiveFormat().Fill;

        Assert.AreEqual(Fill.Solid(FormatDeck.Red), fill.Value);
        Assert.AreEqual(SourceLevel.Background, fill.Source);
    }
}

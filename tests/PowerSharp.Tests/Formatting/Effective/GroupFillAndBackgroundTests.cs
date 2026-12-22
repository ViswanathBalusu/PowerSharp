// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting.Effective;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-070")]
[Requirement("FR-FMT-071")]
[Requirement("FR-FMT-073")]
[Requirement("FR-FMT-209")]
public sealed class GroupFillAndBackgroundTests
{
    [TestMethod]
    public void GroupFill_TakesTheNearestGroupFill()
    {
        var deck = new FormatDeck();
        var outer = new GroupShape();
        var inner = new GroupShape();
        var shape = new AutoShape();
        deck.Pages.Slide.Shapes.Shapes.Add(outer);
        outer.Shapes.Add(inner);
        inner.Shapes.Add(shape);
        shape.Format.Fill = Fill.Group;
        inner.Format.Fill = Fill.Group;

        Assert.AreEqual(Fill.None, shape.GetEffectiveFormat().Fill.Value);

        outer.Format.Fill = Fill.Solid(FormatDeck.Red);

        EffectiveValue<Fill> fill = shape.GetEffectiveFormat().Fill;
        Assert.AreEqual(Fill.Solid(FormatDeck.Red), fill.Value);
        Assert.AreEqual(SourceLevel.Group, fill.Source);
        Assert.AreEqual(Fill.Solid(FormatDeck.Red), inner.GetEffectiveFormat().Fill.Value);
    }

    [TestMethod]
    public void Nothing_IsInheritedFromAGroupWithoutAGroupFill()
    {
        var deck = new FormatDeck();
        var group = new GroupShape();
        var shape = new AutoShape();
        deck.Pages.Slide.Shapes.Shapes.Add(group);
        group.Shapes.Add(shape);
        group.Format.Fill = Fill.Solid(FormatDeck.Red);

        Assert.AreEqual(Fill.None, shape.GetEffectiveFormat().Fill.Value);
    }

    [TestMethod]
    public void Background_ComesFromTheSlideThenTheLayoutThenTheMaster()
    {
        var deck = new FormatDeck();
        Slide slide = deck.Pages.Slide;

        EffectiveBackground background = slide.GetEffectiveBackground();
        Assert.AreEqual(Fill.Solid(ColorSpec.FromScheme(SchemeColor.Background1)), background.Fill.Value);
        Assert.AreEqual(SourceLevel.BuiltInDefault, background.Fill.Source);

        deck.Pages.Master.Background.Properties = new BackgroundProperties(Fill.Solid(FormatDeck.Red));
        AssertBackground(slide, Fill.Solid(FormatDeck.Red), SourceLevel.Master, deck.Pages.Master);
        deck.Pages.Layout.Background.StyleReference = new BackgroundStyleReference(1002, FormatDeck.Green);
        AssertBackground(slide, Fill.Solid(FormatDeck.Green), SourceLevel.Layout, deck.Pages.Layout);
        slide.Background.Properties = new BackgroundProperties(Fill.Solid(FormatDeck.Blue));
        AssertBackground(slide, Fill.Solid(FormatDeck.Blue), SourceLevel.Declared, slide);
        Assert.AreEqual(Fill.Solid(FormatDeck.Blue), slide.Background.GetEffective().Fill.Value);
    }

    [TestMethod]
    public void NotesAndHandouts_UseTheirMasters()
    {
        var deck = new FormatDeck();
        deck.Pages.NotesMaster.Background.Properties = new BackgroundProperties(Fill.Solid(FormatDeck.Red));
        deck.Pages.HandoutMaster.Background.Properties = new BackgroundProperties(Fill.Solid(FormatDeck.Green));

        AssertBackground(deck.Pages.Notes, Fill.Solid(FormatDeck.Red), SourceLevel.Master, deck.Pages.NotesMaster);
        AssertBackground(deck.Pages.HandoutMaster, Fill.Solid(FormatDeck.Green), SourceLevel.Declared, deck.Pages.HandoutMaster);
    }

    private static void AssertBackground(SlideBase page, Fill fill, SourceLevel level, SlideBase source)
    {
        EffectiveBackground background = page.GetEffectiveBackground();
        Assert.AreEqual(fill, background.Fill.Value);
        Assert.AreEqual(level, background.Fill.Source);
        Assert.AreSame(source, background.Source);
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting.Effective;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-200")]
[Requirement("FR-FMT-207")]
public sealed class FormatResolverTests
{
    [TestMethod]
    public void EachLevel_ReportsItself()
    {
        var deck = new FormatDeck();
        Assert.AreEqual(SourceLevel.BuiltInDefault, deck.Slide.GetEffectiveFormat().Fill.Source);
        Assert.AreEqual(Fill.None, deck.Slide.GetEffectiveFormat().Fill.Value);

        deck.Master.Style = FormatDeck.Style(2, 2, 2);
        AssertFill(deck, FormatSourceLevel.StyleReference);
        deck.Master.Format.Fill = Fill.Solid(FormatDeck.Red);
        AssertFill(deck, FormatSourceLevel.MasterPlaceholder);
        deck.Layout.Format.Fill = Fill.Solid(FormatDeck.Green);
        AssertFill(deck, FormatSourceLevel.LayoutPlaceholder);
        deck.Slide.Format.Fill = Fill.Solid(FormatDeck.Blue);
        AssertFill(deck, FormatSourceLevel.Declared);
        Assert.AreEqual(Fill.Solid(FormatDeck.Blue), deck.Slide.Format.GetEffective().Fill.Value);
    }

    [TestMethod]
    public void Reading_ChangesNothing()
    {
        var deck = new FormatDeck();
        deck.Slide.Style = FormatDeck.Style(2, 2, 2);
        var group = new GroupShape();
        deck.Pages.Slide.Shapes.Shapes.Add(group);
        PresentationVersion version = PresentationVersion.Find(deck.Slide)!;
        long before = version.Current;

        _ = deck.Slide.GetEffectiveFormat();
        _ = group.GetEffectiveFormat();
        _ = deck.Master.GetEffectiveFormat(deck.Pages.Slide);
        _ = deck.Pages.Slide.GetEffectiveBackground();

        Assert.AreEqual(before, version.Current);
        Assert.IsNull(deck.Slide.FormatOrNull);
        Assert.IsNull(deck.Layout.FormatOrNull);
        Assert.IsNull(deck.Master.FormatOrNull);
        Assert.IsNull(group.FormatOrNull);
        Assert.IsNull(deck.Pages.Slide.BackgroundOrNull);
        Assert.IsNull(deck.Pages.Master.BackgroundOrNull);
    }

    [TestMethod]
    [Requirement("IR-FMT-009")]
    public void TheModelPackage_NeedsNoRendering()
    {
        Assert.IsFalse(typeof(Presentation).Assembly.GetReferencedAssemblies().Any(static a => a.Name!.StartsWith("PowerSharp.Rendering", StringComparison.Ordinal)));
    }

    private static void AssertFill(FormatDeck deck, FormatSourceLevel level)
    {
        Assert.AreEqual(level, deck.Slide.GetEffectiveFormat().Fill.Source.ToFormatSourceLevel());
    }
}

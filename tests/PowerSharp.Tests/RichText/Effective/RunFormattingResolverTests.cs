// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Themes;
using static PowerSharp.Tests.RichText.Effective.TextDeck;

namespace PowerSharp.Tests.RichText.Effective;

/// <summary>Fill, outline, effects and underline line and fill resolve as whole groups through the run chain (T11.28.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-086")]
[Requirement("FR-TXT-088")]
public sealed class RunFormattingResolverTests
{
    [TestMethod]
    public void EveryGroup_IsInheritedWhole_AndAStrongerLevelReplacesItWhole()
    {
        var deck = new TextDeck();
        (AutoShape shape, AutoShape layout, AutoShape master) = deck.AddPlaceholders();
        RunProperties far = master.TextBody!.ListStyle.GetOrCreateLevel(0).DefaultRunProperties;
        far.Fill = new SolidFill(Rgb(1));
        far.Outline = new LineProperties { Width = Points(3) };
        far.Effects = new EffectList();
        far.UnderlineLine = new UnderlineLine.Explicit(new LineProperties { Width = Points(2) });
        far.UnderlineFill = new UnderlineFill.Explicit(new SolidFill(Rgb(2)));

        EffectiveRunProperties inherited = RunOf(shape).GetEffective();
        Assert.AreEqual(new SolidFill(Rgb(1)), inherited.Fill);
        Assert.AreEqual(Points(3), inherited.Outline!.Width);
        Assert.IsNotNull(inherited.Effects);
        Assert.AreEqual(Points(2), ((UnderlineLine.Explicit)inherited.UnderlineLine).Line.Width);
        Assert.AreEqual(new SolidFill(Rgb(2)), ((UnderlineFill.Explicit)inherited.UnderlineFill).Fill);
        Assert.AreEqual(SourceLevel.Master, RunOf(shape).GetEffective().Explain(RunProperty.Outline).Source);

        // The layout declares an outline without a width: it replaces the whole group, the width of the master does not show through.
        RunProperties near = layout.TextBody!.ListStyle.GetOrCreateLevel(0).DefaultRunProperties;
        near.Outline = new LineProperties();
        near.UnderlineLine = new UnderlineLine.FollowText();
        near.UnderlineFill = new UnderlineFill.FollowText();

        EffectiveRunProperties replaced = RunOf(shape).GetEffective();
        Assert.IsNull(replaced.Outline!.Width);
        Assert.IsInstanceOfType<UnderlineLine.FollowText>(replaced.UnderlineLine);
        Assert.IsInstanceOfType<UnderlineFill.FollowText>(replaced.UnderlineFill);
        Assert.AreEqual(new SolidFill(Rgb(1)), replaced.Fill);
    }

    [TestMethod]
    public void WithoutADeclaration_TheBuiltInGroupsApply()
    {
        AutoShape shape = Add(new TextDeck().Slide);

        EffectiveRunProperties values = RunOf(shape).GetEffective();

        Assert.IsNull(values.Outline);
        Assert.IsNull(values.Effects);
        Assert.IsInstanceOfType<UnderlineLine.FollowText>(values.UnderlineLine);
        Assert.IsInstanceOfType<UnderlineFill.FollowText>(values.UnderlineFill);
    }

    [TestMethod]
    public void TheShapeStyle_GivesItsColourAsTheFillAtLevel7_BelowTheMasterPlaceholderAndAboveTheMasterStyle()
    {
        var deck = new TextDeck();
        (AutoShape shape, _, AutoShape master) = deck.AddPlaceholders();
        shape.Style = new ShapeStyleReference { Font = new FontReference(ThemeFontCollectionIndex.Minor, Rgb(7)) };
        deck.MasterStyles.Body.GetOrCreateLevel(0).DefaultRunProperties.Fill = new SolidFill(Rgb(3));

        Assert.AreEqual(new SolidFill(Rgb(7)), RunOf(shape).GetEffective().Fill);
        Assert.AreEqual(SourceLevel.ShapeStyle, RunOf(shape).GetEffective().Explain(RunProperty.Fill).Source);

        // The style supplies no outline or effects for text.
        Assert.IsNull(RunOf(shape).GetEffective().Outline);
        Assert.IsNull(RunOf(shape).GetEffective().Effects);

        master.TextBody!.ListStyle.GetOrCreateLevel(0).DefaultRunProperties.Fill = new SolidFill(Rgb(4));
        Assert.AreEqual(new SolidFill(Rgb(4)), RunOf(shape).GetEffective().Fill);
    }

    [TestMethod]
    public void ABulletThatFollowsTheText_TakesTheFirstStopOfAGradientFill()
    {
        AutoShape shape = Add(new TextDeck().Slide);
        Paragraph paragraph = shape.TextBody!.Paragraphs[0];
        paragraph.Properties.Bullet = new Bullet.Character("-");
        RunOf(shape).Properties.Fill = new GradientFill(
            [new GradientStop(Ratio.Zero, Rgb(11)), new GradientStop(Ratio.FromPercent(100), Rgb(22))], null, null, TileFlip.None, null);

        EffectiveBullet bullet = paragraph.GetEffective().Bullet;

        Assert.IsTrue(bullet.ColorFollowsText);
        Assert.AreEqual(Rgb(11), bullet.Color);
    }
}

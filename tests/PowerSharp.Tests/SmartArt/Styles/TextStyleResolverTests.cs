// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Themes;
using static PowerSharp.Tests.SmartArt.Styles.StyledDiagram;

namespace PowerSharp.Tests.SmartArt.Styles;

/// <summary>The text of a node (T18.17.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-115")]
public sealed class TextStyleResolverTests
{
    [TestMethod]
    public void Text_TakesTheColorOfTheLabel_AndTheFontOfTheQuickStyle()
    {
        ColorsDefinition colors = ColorStyle("node1", textFill: Colors(ColorApplicationMethod.Repeat, Scheme(SchemeColor.Accent2)));
        using var styled = new StyledDiagram(
            quickStyle: QuickStyle(new QuickStyleLabel("node1", Style: Reference(font: ThemeFontCollectionIndex.Major))), colors: colors);
        styled.Diagram.Nodes[0].SetText("Plan");

        SmartArtEffectiveText text = styled.Shape().GetEffective().Text;

        Assert.AreEqual(new SolidFill(Scheme(SchemeColor.Accent2)), text.Fill.Value);
        Assert.AreEqual(SourceLevel.ColorsDefinition, text.Fill.Source);
        Assert.AreEqual(styled.Deck.Slides[0].GetEffectiveTheme().Fonts.Major.Latin.Typeface, text.Latin.Value.Typeface);
        Assert.AreEqual(SourceLevel.QuickStyle, text.Latin.Source);

        // The same through the shared text resolver.
        var run = (Run)styled.Diagram.Nodes[0].Text.Paragraphs[0].Items[0];
        Assert.AreEqual(text.Fill.Value, run.GetEffective().Fill);
        Assert.AreEqual(text.Latin.Value.Typeface, run.GetEffective().Latin.Typeface);
    }

    [TestMethod]
    public void Text_WithoutLabels_IsThatOfTheTheme()
    {
        using var styled = new StyledDiagram();
        styled.Diagram.Nodes[0].SetText("Plan");

        SmartArtEffectiveText text = styled.Shape().GetEffective().Text;

        Assert.AreEqual(styled.Deck.Slides[0].GetEffectiveTheme().Fonts.Minor.Latin.Typeface, text.Latin.Value.Typeface);
        Assert.AreEqual(SourceLevel.Theme, text.Latin.Source);
        Assert.AreEqual(Length.FromPoints(18), text.Size.Value);
    }

    [TestMethod]
    public void DeclaredRunProperties_Win()
    {
        ColorsDefinition colors = ColorStyle("node1", textFill: Colors(ColorApplicationMethod.Repeat, Scheme(SchemeColor.Accent2)));
        using var styled = new StyledDiagram(colors: colors);
        styled.Diagram.Nodes[0].SetText("Plan");
        var run = (Run)styled.Diagram.Nodes[0].Text.Paragraphs[0].Items[0];
        run.Properties.Size = Length.FromPoints(31);
        run.Properties.Fill = new SolidFill(Scheme(SchemeColor.Accent5));
        run.Properties.Bold = true;

        SmartArtEffectiveText text = styled.Shape().GetEffective().Text;

        Assert.AreEqual(Length.FromPoints(31), text.Size.Value);
        Assert.AreEqual(SourceLevel.Declared, text.Size.Source);
        Assert.AreEqual(new SolidFill(Scheme(SchemeColor.Accent5)), text.Fill.Value);
        Assert.AreEqual(SourceLevel.Declared, text.Fill.Source);
        Assert.IsTrue(text.Bold.Value);
    }
}

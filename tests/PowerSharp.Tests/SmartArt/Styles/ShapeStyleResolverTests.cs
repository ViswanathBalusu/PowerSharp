// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Themes;
using static PowerSharp.Tests.SmartArt.Styles.StyledDiagram;

namespace PowerSharp.Tests.SmartArt.Styles;

/// <summary>The levels of fill, line and effects (T18.17.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-110")]
[Requirement("FR-SMA-113")]
[Requirement("FR-SMA-116")]
[Requirement("FR-SMA-117")]
public sealed class ShapeStyleResolverTests
{
    [TestMethod]
    public void Each_Level_WinsInTurn()
    {
        ColorsDefinition colors = ColorStyle("node1", Colors(ColorApplicationMethod.Repeat, Scheme(SchemeColor.Accent2), Scheme(SchemeColor.Accent3)));
        using var styled = new StyledDiagram(quickStyle: QuickStyle(new QuickStyleLabel("node1", Style: Reference())), colors: colors);

        // The first fill style of the theme of a new presentation is the reference color itself.
        EffectiveShapeFormat format = styled.Shape(1).GetEffective().Shape;
        Assert.AreEqual(new SolidFill(Scheme(SchemeColor.Accent3)), format.Fill.Value);
        Assert.AreEqual(SourceLevel.ColorsDefinition, format.Fill.Source);
        Assert.AreEqual(styled.Deck.Slides[0].GetEffectiveTheme().Formats.LineStyles[1].Width, format.Line.Width.Value);
        Assert.AreEqual(SourceLevel.QuickStyle, format.Line.Width.Source);

        styled.Diagram.Nodes[1].Point.ShapeProperties = new SmartArtShapeProperties();
        styled.Diagram.Nodes[1].Point.ShapeProperties!.Format.Fill = new SolidFill(Scheme(SchemeColor.Accent4));
        format = styled.Shape(1).GetEffective().Shape;
        Assert.AreEqual(new SolidFill(Scheme(SchemeColor.Accent4)), format.Fill.Value);
        Assert.AreEqual(SourceLevel.Declared, format.Fill.Source);

        styled.Shape(1).Fill = new SolidFill(Scheme(SchemeColor.Accent5));
        format = styled.Shape(1).GetEffective().Shape;
        Assert.AreEqual(new SolidFill(Scheme(SchemeColor.Accent5)), format.Fill.Value);
        Assert.AreEqual(SourceLevel.PresentationPoint, format.Fill.Source);
    }

    [TestMethod]
    public void WithoutDefinitions_NothingIsPainted()
    {
        using var styled = new StyledDiagram();

        EffectiveShapeFormat format = styled.Shape().GetEffective().Shape;

        Assert.AreEqual(Fill.None, format.Fill.Value);
        Assert.AreEqual(SourceLevel.BuiltInDefault, format.Fill.Source);
        Assert.IsFalse(format.Line.IsVisible);
    }

    [TestMethod]
    public void MissingLabel_FallsBackToTheFirstOfTheFamily()
    {
        ColorsDefinition colors = ColorStyle("node0", Colors(ColorApplicationMethod.Repeat, Scheme(SchemeColor.Accent2)));
        using var styled = new StyledDiagram(quickStyle: QuickStyle(new QuickStyleLabel("node0", Style: Reference())), colors: colors);

        Assert.AreEqual(new SolidFill(Scheme(SchemeColor.Accent2)), styled.Shape().GetEffective().Shape.Fill.Value);
    }

    [TestMethod]
    public void LabelThatNeitherDefinitionHas_IsPaintedBlack_AsPowerPointDoes()
    {
        ColorsDefinition colors = ColorStyle("asst0", Colors(ColorApplicationMethod.Repeat, Scheme(SchemeColor.Accent2)));
        using var styled = new StyledDiagram(quickStyle: QuickStyle(), colors: colors);

        SmartArtEffectiveFormat values = styled.Shape().GetEffective();

        // The values are those of the drawing that PowerPoint saves: black inside, the second line style of the theme in black, and text in lt1.
        var black = new SolidFill(ColorSpec.FromSrgb(0, 0, 0));
        Assert.AreEqual(black, values.Shape.Fill.Value);
        Assert.AreEqual(black, values.Shape.Line.Fill.Value);
        Assert.AreEqual(styled.Deck.Slides[0].GetEffectiveTheme().Formats.LineStyles[1].Width, values.Shape.Line.Width.Value);
        Assert.AreEqual(new SolidFill(Scheme(SchemeColor.Light1)), values.Text.Fill.Value);
    }

    [TestMethod]
    public void LabelThatOnlyOneDefinitionLacks_AddsNothingOfThatDefinition()
    {
        ColorsDefinition colors = ColorStyle("asst0", Colors(ColorApplicationMethod.Repeat, Scheme(SchemeColor.Accent2)));
        using var styled = new StyledDiagram(quickStyle: QuickStyle(new QuickStyleLabel("node1", Style: Reference())), colors: colors);

        Assert.AreNotEqual(new SolidFill(ColorSpec.FromSrgb(0, 0, 0)), styled.Shape(1).GetEffective().Shape.Fill.Value);
    }

    /// <summary>The offsets of a span are those of the colors that the color map of the slide gives: tx1 to bg1 goes up in lightness, and down when the map is inverted.</summary>
    [TestMethod]
    public void ColorMap_OfThePage_ResolvesTheSchemeColors()
    {
        ColorsDefinition colors = ColorStyle("node1", Colors(ColorApplicationMethod.Span, Scheme(SchemeColor.Text1), Scheme(SchemeColor.Background1)));
        using var styled = new StyledDiagram(quickStyle: QuickStyle(new QuickStyleLabel("node1", Style: Reference())), colors: colors);

        ColorSpec light = ((SolidFill)styled.Shape(1).GetEffective().Shape.Fill.Value).Color;
        styled.Deck.Slides[0].ColorMapOverride = ColorMap.Inverted;
        ColorSpec dark = ((SolidFill)styled.Shape(1).GetEffective().Shape.Fill.Value).Color;

        // Half way between dk1 and lt1 of the theme, from either end.
        int up = light.Transforms.Single(static transform => transform.Kind == ColorTransformKind.LuminanceOffset).Value;
        Assert.IsGreaterThan(0, up);
        Assert.AreEqual(-up, dark.Transforms.Single(static transform => transform.Kind == ColorTransformKind.LuminanceOffset).Value);
        Assert.AreEqual(SchemeColor.Text1, light.Scheme);
    }
}

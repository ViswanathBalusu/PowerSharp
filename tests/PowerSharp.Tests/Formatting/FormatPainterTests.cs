// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formatting.Effective;

namespace PowerSharp.Tests.Formatting;

/// <summary><see cref="ShapeFormat.CopyTo"/> and <see cref="ShapeFormat.Materialize"/> (T10.06.06). The effective values of source and target are compared; display lists are compared by the rendering tests.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-224")]
[Requirement("FR-FMT-225")]
[Requirement("FR-FMT-226")]
public sealed class FormatPainterTests
{
    [TestMethod]
    public void CopyTo_GivesTheTargetTheDeclaredPartsAndTheStyle()
    {
        var deck = new FormatDeck();
        var target = new AutoShape();
        deck.Pages.Slide.Shapes.Shapes.Add(target);
        deck.Slide.Style = FormatDeck.Style(1, 1, 1);
        deck.Slide.Format.Line = LineProperties.Solid(FormatDeck.Red, Length.FromPoints(4));
        target.Format.Fill = Fill.Solid(FormatDeck.Green);

        deck.Slide.Format.CopyTo(target.Format);

        Assert.IsNull(target.Format.Fill);
        Assert.AreEqual(deck.Slide.Format.Line, target.Format.Line);
        EffectiveShapeFormat from = deck.Slide.GetEffectiveFormat();
        EffectiveShapeFormat to = target.GetEffectiveFormat();
        Assert.AreEqual(from.Fill.Value, to.Fill.Value);
        Assert.AreEqual(from.Effects.Value, to.Effects.Value);
        Assert.AreNotSame(deck.Slide.Style, target.Style);
    }

    [TestMethod]
    public void CopyTo_CopiesOnlyTheSelectedParts()
    {
        var deck = new FormatDeck();
        var target = new AutoShape();
        deck.Pages.Slide.Shapes.Shapes.Add(target);
        deck.Slide.Format.Fill = Fill.Solid(FormatDeck.Red);
        deck.Slide.Format.Line = LineProperties.Solid(FormatDeck.Red, Length.FromPoints(4));

        deck.Slide.Format.CopyTo(target.Format, FormatParts.Fill);

        Assert.AreEqual(Fill.Solid(FormatDeck.Red), target.Format.Fill);
        Assert.IsNull(target.Format.Line);
    }

    [TestMethod]
    public void Materialize_WritesInheritedValuesWithLiteralColors_AndKeepsDeclaredThemeColors()
    {
        var deck = new FormatDeck();
        deck.Slide.Style = FormatDeck.Style(1, 1, 1);
        var declared = ColorSpec.FromScheme(SchemeColor.Accent3);
        deck.Slide.Format.Line = new LineProperties(fill: Fill.Solid(declared));
        EffectiveShapeFormat before = deck.Slide.GetEffectiveFormat();
        long version = deck.Pages.Slide.HomePresentation.Version;

        deck.Slide.Format.Materialize();

        Assert.AreEqual(version + 1, deck.Pages.Slide.HomePresentation.Version);
        var fill = (SolidFill)deck.Slide.Format.Fill!;
        Assert.AreEqual(ColorKind.Srgb, fill.Color.Kind);
        Assert.AreEqual(Fill.Solid(declared), deck.Slide.Format.Line!.Fill);
        Assert.AreEqual(before.Line.Width.Value, deck.Slide.Format.Line.Width);
        Assert.AreEqual(before.Line.Dash.Value, deck.Slide.Format.Line.Dash);
        Assert.IsNotNull(deck.Slide.Format.Effects);
    }
}

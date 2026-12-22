// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Shapes;
using PowerSharp.Themes;
using static PowerSharp.Tests.RichText.Effective.TextDeck;

namespace PowerSharp.Tests.RichText.Effective;

/// <summary>The body properties after inheritance (T11.03.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-139")]
public sealed class BodyPropertiesResolverTests
{
    [TestMethod]
    public void EachAttribute_IsInheritedOnItsOwn()
    {
        var deck = new TextDeck();
        (AutoShape shape, AutoShape layout, AutoShape master) = deck.AddPlaceholders();
        shape.TextBody!.Properties.InsetLeft = new Length(1);
        layout.TextBody!.Properties.InsetLeft = new Length(2);
        layout.TextBody.Properties.Anchor = TextAnchor.Bottom;
        master.TextBody!.Properties.Anchor = TextAnchor.Center;
        master.TextBody.Properties.ColumnCount = 3;

        EffectiveTextBodyProperties body = shape.TextBody.GetEffective();

        Assert.AreEqual(new Length(1), body.InsetLeft);
        Assert.AreEqual(TextAnchor.Bottom, body.Anchor);
        Assert.AreEqual(3, body.ColumnCount);
        Assert.AreEqual(SourceLevel.Declared, body.Explain(TextBodyProperty.InsetLeft).Source);
        Assert.AreEqual(SourceLevel.Layout, body.Explain(TextBodyProperty.Anchor).Source);
        Assert.AreEqual(SourceLevel.Master, body.Explain(TextBodyProperty.ColumnCount).Source);
        Assert.AreEqual(SourceLevel.BuiltInDefault, body.Explain(TextBodyProperty.Wrap).Source);
    }

    [TestMethod]
    public void Autofit_IsInheritedAsAUnit()
    {
        var deck = new TextDeck();
        (AutoShape shape, AutoShape layout, _) = deck.AddPlaceholders();
        var shrink = new Autofit.Normal(Ratio.FromPercent(62.5), Ratio.FromPercent(20));
        layout.TextBody!.Properties.Autofit = shrink;
        Assert.AreEqual(shrink, shape.TextBody!.GetEffective().Autofit);

        shape.TextBody.Properties.Autofit = new Autofit.Normal();
        Assert.AreEqual(new Autofit.Normal(), shape.TextBody.GetEffective().Autofit, "The scale of the layout does not mix in.");

        shape.TextBody.Properties.Autofit = new Autofit.None();
        Assert.IsInstanceOfType<Autofit.None>(shape.TextBody.GetEffective().Autofit);
    }

    [TestMethod]
    public void AShapeThatIsNoPlaceholder_HasTheDefaults()
    {
        var deck = new TextDeck();
        EffectiveTextBodyProperties body = Add(deck.Slide).TextBody!.GetEffective();

        Assert.AreEqual((new Length(91_440), new Length(45_720)), (body.InsetLeft, body.InsetTop));
        Assert.AreEqual((new Length(91_440), new Length(45_720)), (body.InsetRight, body.InsetBottom));
        Assert.AreEqual((Angle.Zero, 1, Length.Zero), (body.Rotation, body.ColumnCount, body.ColumnSpacing));
        Assert.AreEqual((TextWrapping.Square, TextAnchor.Top, VerticalTextKind.Horizontal), (body.Wrap, body.Anchor, body.VerticalType));
        Assert.AreEqual((TextVerticalOverflow.Overflow, TextHorizontalOverflow.Overflow), (body.VerticalOverflow, body.HorizontalOverflow));
        Assert.IsFalse(
            body.SpaceFirstLastParagraph || body.RightToLeftColumns || body.FromWordArt || body.AnchorCenter || body.ForceAntialias || body.Upright || body.CompatibleLineSpacing);
        Assert.IsNull(body.Warp);
        Assert.IsInstanceOfType<Autofit.None>(body.Autofit);
        foreach (TextBodyProperty property in Enum.GetValues<TextBodyProperty>())
        {
            Assert.AreEqual(SourceLevel.BuiltInDefault, body.Explain(property).Source, property.ToString());
        }
    }

    [TestMethod]
    public void ATableCell_TakesOnlyWarpAndVerticalType()
    {
        var deck = new TextDeck();
        var table = new PowerSharp.Tables.Table([new Length(1000)], [new Length(500)]);
        deck.Slide.Shapes.Shapes.Add(table);
        TextBody cell = table[0, 0].EnsureTextBody();
        cell.Properties.VerticalType = VerticalTextKind.Vertical270;
        cell.Properties.Warp = new TextWarp(TextWarpPreset.Plain);
        cell.Properties.Anchor = TextAnchor.Bottom;
        cell.Properties.InsetLeft = new Length(7);

        EffectiveTextBodyProperties body = cell.GetEffective();

        Assert.AreEqual(VerticalTextKind.Vertical270, body.VerticalType);
        Assert.AreEqual(TextWarpPreset.Plain, body.Warp!.Preset);
        Assert.AreEqual(TextAnchor.Top, body.Anchor);
        Assert.AreEqual(new Length(91_440), body.InsetLeft);
    }
}

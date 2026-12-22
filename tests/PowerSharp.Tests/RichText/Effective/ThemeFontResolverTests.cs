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

/// <summary>The shape style level and theme fonts (T11.03.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-136")]
[Requirement("FR-TXT-138")]
public sealed class ThemeFontResolverTests
{
    [TestMethod]
    [DataRow("+mj-lt", ThemeFontRef.MajorLatin, "Major L")]
    [DataRow("+mn-lt", ThemeFontRef.MinorLatin, "Minor L")]
    [DataRow("+mj-ea", ThemeFontRef.MajorEastAsian, "Major E")]
    [DataRow("+mn-ea", ThemeFontRef.MinorEastAsian, "")]
    [DataRow("+mj-cs", ThemeFontRef.MajorComplexScript, "Major C")]
    [DataRow("+mn-cs", ThemeFontRef.MinorComplexScript, "Minor C")]
    [DataRow("Tahoma", null, "Tahoma")]
    public void AReference_ResolvesAgainstTheMastersTheme(string typeface, ThemeFontRef? reference, string expected)
    {
        TextDeck deck = NewDeck();
        Run run = RunOf(Add(deck.Slide));
        run.Properties.Latin = new TextFont(typeface);

        Assert.AreEqual(new ResolvedTextFont(expected, new TextFont(typeface), reference, SourceLevel.Declared), run.GetEffective().Latin);
    }

    [TestMethod]
    public void AShapeStyle_OverridesTheTextStyle_AndAListStyleOverridesTheShapeStyle()
    {
        TextDeck deck = NewDeck();
        RunProperties defaults = deck.DefaultStyle.GetOrCreateLevel(0).DefaultRunProperties;
        defaults.Latin = new TextFont("Default");
        defaults.Size = Points(22);
        SetFill(defaults, Solid("0000FF"));
        AutoShape shape = Add(deck.Slide);
        shape.Style = new ShapeStyleReference { Font = new FontReference(ThemeFontCollectionIndex.Major, Rgb(9)) };

        EffectiveRunProperties styled = RunOf(shape).GetEffective();

        Assert.AreEqual("Major L", styled.Latin.Typeface);
        Assert.AreEqual(SourceLevel.ShapeStyle, styled.Latin.Source);
        Assert.AreEqual("Major E", styled.EastAsian.Typeface);
        Assert.AreEqual("Major C", styled.ComplexScript.Typeface);
        Assert.AreEqual(Rgb(9), ((SolidFill)styled.Fill).Color);
        Assert.AreSame(shape.Style, styled.Explain(RunProperty.Fill).SourceNode);
        Assert.AreEqual(Points(22), styled.Size, "A font reference has no size.");

        RunProperties own = shape.TextBody!.ListStyle.GetOrCreateLevel(0).DefaultRunProperties;
        own.Latin = new TextFont("Own");
        SetFill(own, Solid("010203"));
        Assert.AreEqual("Own", RunOf(shape).GetEffective().Latin.Typeface);
        Assert.AreEqual(ColorSpec.FromSrgb(1, 2, 3), ((SolidFill)RunOf(shape).GetEffective().Fill).Color);
    }

    [TestMethod]
    public void AShapeStyle_StandsBelowThePlaceholdersAndAboveTheMasterStyle()
    {
        TextDeck deck = NewDeck();
        (AutoShape shape, _, AutoShape master) = deck.AddPlaceholders();
        shape.Style = new ShapeStyleReference { Font = new FontReference(ThemeFontCollectionIndex.Major, null) };
        deck.MasterStyles.Body.GetOrCreateLevel(0).DefaultRunProperties.Latin = new TextFont("Body");
        Assert.AreEqual("Major L", RunOf(shape).GetEffective().Latin.Typeface);

        master.TextBody!.ListStyle.GetOrCreateLevel(0).DefaultRunProperties.Latin = new TextFont("Master");

        Assert.AreEqual("Master", RunOf(shape).GetEffective().Latin.Typeface);
    }

    [TestMethod]
    public void AFontReferenceWithoutACollection_GivesOnlyItsColor()
    {
        TextDeck deck = NewDeck();
        AutoShape shape = Add(deck.Slide);
        shape.Style = new ShapeStyleReference { Font = new FontReference(ThemeFontCollectionIndex.None, Rgb(9)) };

        EffectiveRunProperties run = RunOf(shape).GetEffective();

        Assert.AreEqual(SourceLevel.BuiltInDefault, run.Latin.Source);
        Assert.AreEqual(Rgb(9), ((SolidFill)run.Fill).Color);
    }

    private static TextDeck NewDeck()
    {
        var deck = new TextDeck();
        FontScheme fonts = deck.Master.Theme.Fonts;
        fonts.Major.Latin = new ThemeFont("Major L");
        fonts.Major.EastAsian = new ThemeFont("Major E");
        fonts.Major.ComplexScript = new ThemeFont("Major C");
        fonts.Minor.Latin = new ThemeFont("Minor L");
        fonts.Minor.EastAsian = ThemeFont.Empty;
        fonts.Minor.ComplexScript = new ThemeFont("Minor C");
        return deck;
    }
}

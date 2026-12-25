// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Formatting;

/// <summary>The background helpers (T10.06.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-076")]
[Requirement("FR-FMT-077")]
public sealed class BackgroundEditingTests
{
    private static Presentation Deck()
    {
        return ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
    }

    [TestMethod]
    public void SetFill_ChangesThatPageOnly_AndClearRestoresInheritance()
    {
        Presentation deck = Deck();
        Slide slide = deck.Slides[0];
        Fill inherited = slide.GetEffectiveBackground().Fill.Value;
        var red = ColorSpec.FromSrgb(0xC0, 0, 0);

        slide.Background.SetFill(Fill.Solid(red));
        Assert.AreEqual(Fill.Solid(red), slide.GetEffectiveBackground().Fill.Value);
        Assert.AreEqual(inherited, deck.Slides[1].GetEffectiveBackground().Fill.Value);
        Assert.IsNull(slide.Layout!.Background.Properties);

        slide.Background.Clear();
        Assert.AreEqual(inherited, slide.GetEffectiveBackground().Fill.Value);
        Assert.DoesNotContain("<p:bg>", ObjectDecks.Text(ObjectDecks.Save(deck), ObjectDecks.Slide1));
        Assert.IsNull(slide.Background.Properties);
    }

    [TestMethod]
    public void SetThemeStyle_WritesTheBackgroundStyleIndex()
    {
        Presentation deck = Deck();
        deck.Slides[0].Background.SetThemeStyle(2, ColorSpec.FromScheme(SchemeColor.Accent1));

        Presentation read = ObjectDecks.Load(ObjectDecks.Save(deck));
        Assert.AreEqual(1002, read.Slides[0].Background.StyleReference!.Index);
    }

    [TestMethod]
    public void SetPicture_CoversTheSlide()
    {
        Presentation deck = Deck();
        PresentationImage image = deck.Images.Add(PictureFillFittingTests.Png(100, 100));
        deck.Slides[0].Background.SetPicture(image);

        var fill = (PictureFill)deck.Slides[0].Background.Properties!.Fill;

        // A square image in a wider slide loses the same share at the top and at the bottom.
        double expected = (1 - ((double)deck.SlideSize.Height.Emu / deck.SlideSize.Width.Emu)) / 2;
        Assert.AreEqual((int)System.Math.Round(expected * 100_000), fill.SourceRect!.Value.Top.Units);
        Assert.AreEqual(0, fill.SourceRect.Value.Left.Units);
    }
}

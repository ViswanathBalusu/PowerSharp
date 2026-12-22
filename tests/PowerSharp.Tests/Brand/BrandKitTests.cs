// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Brand;

/// <summary>The brand kit model (T40.15.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-100")]
public sealed class BrandKitTests
{
    private static readonly string s_hash = new('A', 64);

    private static BrandKit NewKit()
    {
        return new BrandKit(["Contoso Sans"], [ColorSpec.FromScheme(SchemeColor.Accent1), ColorSpec.FromSrgb(1, 2, 3)], Length.FromPoints(12), Length.FromPoints(6), [], []);
    }

    private static Rect2D Box(long width, long height)
    {
        return new Rect2D(new Length(0), new Length(0), new Length(width), new Length(height));
    }

    [TestMethod]
    public void TheDefaults_AreThoseOfTheRequirement()
    {
        BrandKit kit = NewKit();

        Assert.AreEqual(3.0, kit.ColorTolerance);
        Assert.AreEqual(25_400, kit.SnapTolerance.Emu);
        Assert.AreEqual(25_400, new TitleRule("Title", Box(1, 1)).Tolerance.Emu);
    }

    [TestMethod]
    public void TheLists_AreCopied()
    {
        string[] fonts = ["Contoso Sans"];
        BrandKit kit = NewKit() with { AllowedFonts = fonts };
        fonts[0] = "Other";

        Assert.AreEqual("Contoso Sans", kit.AllowedFonts[0]);
    }

    [TestMethod]
    public void BadValues_AreRefused_AlsoByWith()
    {
        BrandKit kit = NewKit();

        Assert.ThrowsExactly<ArgumentException>(() => kit with { AllowedFonts = ["Arial", "ARIAL"] });
        Assert.ThrowsExactly<ArgumentException>(() => kit with { AllowedFonts = [" "] });
        Assert.ThrowsExactly<ArgumentNullException>(() => kit with { Palette = [null!] });
        Assert.ThrowsExactly<ArgumentException>(() => kit with { Palette = [ColorSpec.FromScheme(SchemeColor.PlaceholderColor)] });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => kit with { MinFontSize = new Length(-1) });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => kit with { ColorTolerance = double.NaN });
        Assert.ThrowsExactly<ArgumentException>(() => kit with { Titles = [new TitleRule("Title", Box(1, 1)), new TitleRule("title", Box(2, 2))] });
        Assert.ThrowsExactly<ArgumentException>(() => new TitleRule("Title", Box(0, 1)));
    }

    [TestMethod]
    public void ALogo_KeepsItsHashInLowerCase_AndChecksItsSizes()
    {
        var size = new Size2D(new Length(10), new Length(10));
        var larger = new Size2D(new Length(20), new Length(20));
        var logo = new LogoRule(s_hash, [new LogoPlacement(null, Box(100, 100), size, larger)]);

        Assert.AreEqual(new string('a', 64), logo.ImageSha256);
        Assert.IsTrue(logo.IsRequired);
        Assert.ThrowsExactly<ArgumentException>(() => new LogoRule("abc", []));
        Assert.ThrowsExactly<ArgumentException>(() => new LogoRule(new string('g', 64), []));
        Assert.ThrowsExactly<ArgumentException>(() => new LogoPlacement(null, Box(100, 100), larger, size));
        Assert.ThrowsExactly<ArgumentException>(() => NewKit() with { Logos = [logo, new LogoRule(logo.ImageSha256.ToUpperInvariant(), [])] });
    }
}

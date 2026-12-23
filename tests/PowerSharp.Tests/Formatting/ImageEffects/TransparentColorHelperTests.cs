// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting.ImageEffects;

/// <summary>The transparent color of a picture (T10.12.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-171")]
[Requirement("FR-FMT-160")]
public sealed class TransparentColorHelperTests
{
    /// <summary>
    /// An effect matches the levels at most 1 away on every channel. Measured in PowerPoint: with the 8 effects of the default, colors that differ by 2 become transparent and
    /// those that differ by 3 do not.
    /// </summary>
    [TestMethod]
    [DataRow(200, 0, 1, 1)]
    [DataRow(200, 1, 1, 1)]
    [DataRow(200, 2, 2, 8)]
    [DataRow(200, 3, 3, 27)]
    [DataRow(200, 4, 4, 27)]
    [DataRow(0, 2, 2, 1)]
    [DataRow(255, 2, 2, 1)]
    [DataRow(1, 2, 2, 8)]
    public void Effects_MatchWithinTheTolerance(int level, int tolerance, int matched, int count)
    {
        byte center = (byte)level;
        ColorChangeEffect[] effects = [.. new Blip().WithTransparentColor(ColorSpec.FromSrgb(center, center, center), tolerance).Effects.Cast<ColorChangeEffect>()];

        Assert.HasCount(count, effects);
        for (int red = Math.Max(level - 6, 0); red <= Math.Min(level + 6, 255); red++)
        {
            bool isMatched = effects.Any(effect => Math.Abs(effect.From.Srgb.R - red) <= 1);
            Assert.AreEqual(Math.Abs(red - level) <= matched, isMatched, $"{red}");
        }

        foreach (ColorChangeEffect effect in effects)
        {
            Assert.IsTrue(effect.UseAlpha);
            Assert.AreEqual(effect.From.WithAlpha(default), effect.To);
        }
    }

    [TestMethod]
    public void Effect_ComesBeforeTheOthers_AndAThemeColorHasOne()
    {
        var gray = new GrayscaleEffect();
        var accent = ColorSpec.FromScheme(SchemeColor.Accent2);

        Blip blip = new Blip(effects: [gray]).WithTransparentColor(accent);

        CollectionAssert.AreEqual(new ImageEffect[] { new ColorChangeEffect(accent, accent.WithAlpha(default)), gray }, blip.Effects.ToArray());
    }

    [TestMethod]
    public void WrongArguments_Throw()
    {
        var color = ColorSpec.FromSrgb(1, 2, 3);
        Assert.ThrowsExactly<ArgumentNullException>(() => TransparentColorHelper.WithTransparentColor(null!, color));
        Assert.ThrowsExactly<ArgumentNullException>(static () => new Blip().WithTransparentColor(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Blip().WithTransparentColor(color, -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Blip().WithTransparentColor(color, 5));
    }
}

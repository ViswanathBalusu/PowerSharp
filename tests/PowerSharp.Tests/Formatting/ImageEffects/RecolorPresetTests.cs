// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting.ImageEffects;

/// <summary>The recolor presets (T10.12.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-171")]
public sealed class RecolorPresetTests
{
    [TestMethod]
    public void Names_AreThoseOfTheGallery()
    {
        var expected = new List<string> { "grayscale", "sepia", "washout", "blackAndWhite25", "blackAndWhite50", "blackAndWhite75" };
        for (int accent = 1; accent <= 6; accent++)
        {
            expected.AddRange([$"accent{accent}Dark", $"accent{accent}Light"]);
        }

        CollectionAssert.AreEqual(expected, new List<string>(RecolorPresets.Names));
        Assert.IsFalse(RecolorPresets.TryGet("Sepia", out _));
        Assert.ThrowsExactly<ArgumentNullException>(static () => RecolorPresets.TryGet(null!, out _));
    }

    /// <summary>What PowerPoint saved for the settings that it has a command for.</summary>
    [TestMethod]
    public void Recipes_AreThoseOfPowerPoint()
    {
        Assert.AreEqual(new GrayscaleEffect(), Get("grayscale"));
        Assert.AreEqual(new BiLevelEffect(new Ratio(50_000)), Get("blackAndWhite50"));
        Assert.AreEqual(new LuminanceEffect(new Ratio(70_000), new Ratio(-70_000)), Get("washout"));
    }

    [TestMethod]
    public void Accents_TakeTheColorOfTheTheme()
    {
        for (int i = 0; i < 6; i++)
        {
            var dark = (DuotoneEffect)Get($"accent{i + 1}Dark");
            var light = (DuotoneEffect)Get($"accent{i + 1}Light");

            Assert.AreEqual(SchemeColor.Accent1 + i, dark.Color2.Scheme);
            Assert.AreEqual(SchemeColor.Accent1 + i, light.Color1.Scheme);
            Assert.AreEqual(ColorSpec.FromSrgb(0, 0, 0), dark.Color1);
            Assert.AreEqual(ColorSpec.FromSrgb(255, 255, 255), light.Color2);
        }
    }

    [TestMethod]
    public void EveryRecipe_FitsABlip()
    {
        foreach (string name in RecolorPresets.Names)
        {
            Assert.IsTrue(RecolorPresets.TryGet(name, out IReadOnlyList<ImageEffect>? effects));
            Assert.HasCount(1, new Blip().WithEffects(effects).Effects, name);
        }
    }

    private static ImageEffect Get(string name)
    {
        Assert.IsTrue(RecolorPresets.TryGet(name, out IReadOnlyList<ImageEffect>? effects), name);
        return effects[0];
    }
}

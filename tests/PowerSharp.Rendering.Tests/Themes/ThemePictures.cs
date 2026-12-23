// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging;
using static PowerSharp.Rendering.Tests.DocumentModel.PowerPointReference;

namespace PowerSharp.Rendering.Tests.ThemeVisuals;

/// <summary>Compares the slides of a theme deck with the pictures that PowerPoint exported of it.</summary>
internal static class ThemePictures
{
    public static void AssertAsInPowerPoint(TestContext context, Presentation deck, string name, double minimum)
    {
        RasterImage[] actual = Render(deck, name);
        RasterImage[] expected = Load(name, actual.Length, "fixture-themes-visual");
        var low = new List<string>();
        for (int i = 0; i < actual.Length; i++)
        {
            double ssim = Ssim(expected[i], actual[i]);
            context.WriteLine(FormattableString.Invariant($"{name} slide {i + 1}: SSIM {ssim:0.0000}"));
            if (ssim < minimum)
            {
                low.Add(FormattableString.Invariant($"slide {i + 1}: {ssim:0.0000}"));
            }
        }

        Assert.AreEqual(string.Empty, string.Join(", ", low));
    }
}

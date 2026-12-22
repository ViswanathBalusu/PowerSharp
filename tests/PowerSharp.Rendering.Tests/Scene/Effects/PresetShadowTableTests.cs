// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Paints;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.Scene.Effects;

/// <summary>Preset shadows as outer shadows of the display list (T24.04.02, FR-SCN-182).</summary>
[TestClass]
public sealed class PresetShadowTableTests
{
    private static readonly ColorSpec s_color = ColorSpec.FromSrgb(128, 64, 32);

    [TestMethod]
    public void EveryPreset_GivesOneOrTwoOuterShadows()
    {
        PresetShadowKind[] presets = [.. Enum.GetValues<PresetShadowKind>().Where(static preset => preset != PresetShadowKind.Unknown)];
        Assert.HasCount(20, presets);
        foreach (PresetShadowKind preset in presets)
        {
            OuterShadowEffect[] shadows = Map(new PresetShadow(preset, s_color, Length.FromPoints(10), Angle.FromDegrees(45)));

            Assert.HasCount(preset is PresetShadowKind.Shadow13 or PresetShadowKind.Shadow17 or PresetShadowKind.Shadow18 ? 2 : 1, shadows, preset.ToString());
            Assert.IsTrue(shadows.All(static shadow => shadow is { BlurRadius: 0, RotateWithShape: false }), preset.ToString());
        }
    }

    /// <summary>Measured with the color 804020: the shadow at twice the distance is E6A686, and the other one covers it.</summary>
    [TestMethod]
    public void DistanceDirectionAndColor_AreThoseOfTheElement()
    {
        OuterShadowEffect[] shadows = Map(new PresetShadow(PresetShadowKind.Shadow13, s_color, Length.FromPoints(10), Angle.FromDegrees(45)));

        CollectionAssert.AreEqual(new List<float> { 20, 10 }, shadows.Select(static shadow => shadow.Distance).ToList());
        Assert.IsTrue(shadows.All(static shadow => Math.Abs(shadow.Direction - (MathF.PI / 4)) < 1e-6f));
        AssertColor(230, 166, 134, shadows[0].Color);
        AssertColor(128, 64, 32, shadows[1].Color);
    }

    [TestMethod]
    public void WithoutADistance_OnlyAChangedShadowIsVisible()
    {
        Assert.IsEmpty(Map(new PresetShadow(PresetShadowKind.Shadow1, s_color)));
        Assert.AreEqual(-1f, Map(new PresetShadow(PresetShadowKind.Shadow20, s_color)).Single().ScaleY);
    }

    [TestMethod]
    public void Table_EqualsTheDocument()
    {
        ILookup<string, string[]> rows = File.ReadLines(RepositoryFiles.Path("docs/rendering/preset-shadows.md"))
            .Select(static line => line.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(static cells => cells.Length == 7 && cells[0].StartsWith("shdw", StringComparison.Ordinal))
            .ToLookup(static cells => cells[0]);

        Assert.HasCount(20, rows);
        for (int i = 0; i < 20; i++)
        {
            string name = string.Create(CultureInfo.InvariantCulture, $"shdw{i + 1}");
            PresetShadowLayer[] expected = [.. rows[name].Select(static cells => new PresetShadowLayer(
                (int)Number(cells[1]),
                (int)(Number(cells[2]) * 1000),
                (int)(Number(cells[3]) * 1000),
                (int)Math.Round(Number(cells[4]) * 60_000),
                cells[5] switch { "tl" => RectAlignment.TopLeft, "br" => RectAlignment.BottomRight, "b" => RectAlignment.Bottom, _ => throw new FormatException(cells[5]) },
                cells[6] == "lightened"))];
            CollectionAssert.AreEqual(expected, PresetShadowTable.GetLayers((PresetShadowKind)i).ToArray(), name);
        }
    }

    private static OuterShadowEffect[] Map(PresetShadow shadow)
    {
        EffectStack stack = EffectStackMapper.Map(new EffectList(PresetShadow: shadow), GradientScene.NewTheme(), new EffectPlacement(GradientScene.Place(0, 0, 100, 50).BoxToPage, new SizeF(100, 50), 0), static _ => new PaintId(0));
        return [.. stack.Cast<OuterShadowEffect>()];
    }

    private static double Number(string text)
    {
        return double.Parse(text, CultureInfo.InvariantCulture);
    }

    private static void AssertColor(int red, int green, int blue, ColorF color)
    {
        Assert.AreEqual(red, color.R * 255, 0.51);
        Assert.AreEqual(green, color.G * 255, 0.51);
        Assert.AreEqual(blue, color.B * 255, 0.51);
    }
}

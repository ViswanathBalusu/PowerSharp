// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.SmartArt.Styles;

/// <summary>
/// The colors of a list over the shapes of a label (T18.17.01), as PowerPoint spreads them (engine notes): <c>repeat</c> in turn, <c>cycle</c> to the last color and
/// back, <c>span</c> to the last color by signed differences in HSL, without regard to <c>hueDir</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-111")]
[Requirement("FR-SMA-112")]
[Requirement("TR-SMA-010")]
public sealed class ColorApplicationTests
{
    // Pure hues 72 degrees apart, saturation 100 percent, lightness 50 percent.
    private static readonly string[] s_hues = ["FF0000", "CCFF00", "00FF66", "0066FF", "CC00FF"];
    private static readonly Primaries s_theme = new();

    [TestMethod]
    [DataRow(HueDirection.Clockwise)]
    [DataRow(HueDirection.CounterClockwise)]
    public void Span_GoesToTheLastColor_ByTheSignedDifference(HueDirection direction)
    {
        for (int k = 1; k <= 5; k++)
        {
            var list = new ColorList(ColorApplicationMethod.Span, direction, [.. s_hues.Take(k).Select(ColorSpec.FromHex)]);
            for (int n = 1; n <= 12; n++)
            {
                for (int i = 0; i < n; i++)
                {
                    ColorSpec color = ColorListApplier.Pick(list, i, n, s_theme)!;
                    double hue = k == 1 || n == 1 ? 0 : 72.0 * (k - 1) * i / (n - 1);
                    Assert.AreEqual(hue, Hue(color), 0.01, FormattableString.Invariant($"K {k}, N {n}, i {i}"));
                }
            }
        }
    }

    [TestMethod]
    public void Span_DownTheHueCircle_GivesNegativeOffsets()
    {
        var list = new ColorList(ColorApplicationMethod.Span, HueDirection.Clockwise, [ColorSpec.FromHex("0000FF"), ColorSpec.FromHex("FF0000")]);

        ColorSpec color = ColorListApplier.Pick(list, 1, 3, s_theme)!;

        Assert.AreEqual(new Rgb24(0, 0, 255), color.Srgb);
        Assert.AreEqual(new ColorTransform(ColorTransformKind.HueOffset, -120 * 60000), color.Transforms.Single());
    }

    [TestMethod]
    public void Span_WritesOneOffsetPerDifference_AndTheTransformsGiveTheColor()
    {
        // HSL(0, 100 %, 50 %) with alpha 1 to HSL(120, 100 %, 25 %) with alpha 0.5.
        var list = new ColorList(
            ColorApplicationMethod.Span, HueDirection.Clockwise, [ColorSpec.FromHex("FF0000"), ColorSpec.FromHex("008000").WithAlpha(Ratio.FromPercent(50))]);

        ColorSpec color = ColorListApplier.Pick(list, 1, 3, s_theme)!;

        CollectionAssert.AreEqual(
            new[] { ColorTransformKind.HueOffset, ColorTransformKind.LuminanceOffset, ColorTransformKind.AlphaOffset },
            color.Transforms.Select(static transform => transform.Kind).ToArray());
        ColorF resolved = ColorResolver.Resolve(color, s_theme);

        // HSL(60, 100 %, 37.55 %) is BFBF00 within one step, at three quarters of opacity.
        Assert.AreEqual(0.751, resolved.R, 0.005);
        Assert.AreEqual(0.751, resolved.G, 0.005);
        Assert.AreEqual(0, resolved.B, 0.005);
        Assert.AreEqual(0.75, resolved.A, 0.005);
    }

    [TestMethod]
    public void Span_FromAGray_EndsInTheColorThatPowerPointDraws()
    {
        var list = new ColorList(ColorApplicationMethod.Span, HueDirection.Clockwise, [ColorSpec.FromHex("A5A5A5"), ColorSpec.FromHex("FFC000")]);

        // PowerPoint 16.0 build 20625, both when it lays the diagram out and when it opens the saved drawing.
        Rgb24[] expected = [new(0xA5, 0xA5, 0xA5), new(0xAD, 0x63, 0x00), new(0xB4, 0x35, 0x00)];
        for (int i = 0; i < expected.Length; i++)
        {
            var drawn = Quantization.ToRgb24(ColorResolver.Resolve(ColorListApplier.Pick(list, i, expected.Length, s_theme)!, s_theme));
            Assert.AreEqual(expected[i].R, drawn.R, 1);
            Assert.AreEqual(expected[i].G, drawn.G, 1);
            Assert.AreEqual(expected[i].B, drawn.B, 1);
        }
    }

    [TestMethod]
    public void Repeat_TakesTheColorsInTurn()
    {
        var list = new ColorList(ColorApplicationMethod.Repeat, HueDirection.Clockwise, [.. s_hues.Take(3).Select(ColorSpec.FromHex)]);

        string taken = string.Join(' ', Enumerable.Range(0, 7).Select(i => ColorListApplier.Pick(list, i, 7, s_theme)!.Srgb.ToHex()));

        Assert.AreEqual("FF0000 CCFF00 00FF66 FF0000 CCFF00 00FF66 FF0000", taken);
    }

    [TestMethod]
    public void Cycle_GoesToTheLastColorAndBack()
    {
        var list = new ColorList(ColorApplicationMethod.Cycle, HueDirection.Clockwise, [.. s_hues.Take(3).Select(ColorSpec.FromHex)]);

        // Places 0, 2/3, 4/3, 2, 4/3 and 2/3 between the three colors, 72 degrees apart.
        double[] hues = [.. Enumerable.Range(0, 6).Select(i => Hue(ColorListApplier.Pick(list, i, 6, s_theme)!))];

        double[] expected = [0, 48, 96, 144, 96, 48];
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], hues[i], 0.01, FormattableString.Invariant($"shape {i}"));
        }
    }

    [TestMethod]
    [DataRow(ColorApplicationMethod.Span)]
    [DataRow(ColorApplicationMethod.Cycle)]
    [DataRow(ColorApplicationMethod.Repeat)]
    public void MissingStyleIndexes_GiveTheFirstColor_AndAnEmptyListNone(ColorApplicationMethod method)
    {
        var list = new ColorList(method, HueDirection.Clockwise, [.. s_hues.Select(ColorSpec.FromHex)]);

        Assert.AreEqual(ColorSpec.FromHex("FF0000"), ColorListApplier.Pick(list, -1, -1, s_theme));
        Assert.AreEqual(ColorSpec.FromHex("FF0000"), ColorListApplier.Pick(list, 3, -1, s_theme));
        Assert.IsNull(ColorListApplier.Pick(new ColorList(method, HueDirection.Clockwise, []), 0, 1, s_theme));
    }

    /// <summary>Every list of the library against what PowerPoint draws for it (corpus/smartart/observations): the same color within a ΔE2000 of 1.</summary>
    [TestMethod]
    public void LibraryLists_GiveTheColorsThatPowerPointDraws()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(RepositoryFiles.Path("corpus/smartart/observations/colors.json")));
        var theme = new Office(document.RootElement.GetProperty("theme"));
        int compared = 0;
        foreach (SmartArtColorStyle style in Enum.GetValues<SmartArtColorStyle>())
        {
            Assert.IsTrue(SmartArtLibrary.BuiltIn.TryGetColors(style, out ColorsDefinition? definition));
            foreach (JsonProperty label in document.RootElement.GetProperty("styles").GetProperty(definition.UniqueId.Split('/')[^1]).EnumerateObject())
            {
                ColorStyleLabel ours = definition.GetLabel(label.Name)!;
                foreach (int count in document.RootElement.GetProperty("counts").EnumerateArray().Select(static value => value.GetInt32()))
                {
                    for (int i = 0; i < count; i++)
                    {
                        foreach ((string member, ColorList list) in new[] { ("fill", ours.Fill), ("line", ours.Line) })
                        {
                            JsonElement value = label.Value.GetProperty(member);
                            string observed = value.ValueKind == JsonValueKind.Object
                                ? value.GetProperty(count.ToString(CultureInfo.InvariantCulture))[i].GetString()!
                                : value.GetString()!;

                            // The color of the quick style of the probe: the color style gives none.
                            if (observed == "scrgb 0 0 0")
                            {
                                Assert.IsNull(ColorListApplier.Pick(list, i, count, theme));
                                continue;
                            }

                            ColorF expected = ColorResolver.Resolve(Parse(observed), theme);
                            ColorF actual = ColorResolver.Resolve(ColorListApplier.Pick(list, i, count, theme)!, theme);
                            double difference = ColorMetrics.DeltaE2000(Quantization.ToRgb24(expected), Quantization.ToRgb24(actual));
                            string where = FormattableString.Invariant($"{style} {label.Name} {member} {i} of {count}: {observed}");
                            Assert.IsLessThanOrEqualTo(1, difference, where);
                            Assert.AreEqual(expected.A, actual.A, 0.001, where);
                            compared++;
                        }
                    }
                }
            }
        }

        Assert.IsGreaterThan(50_000, compared);
    }

    private static ColorSpec Parse(string text)
    {
        string[] words = text.Split(' ');
        return ColorSpec.FromScheme(ColorTokens.GetSchemeColor(words[0])).WithTransforms(words.Skip(1).Select(static word =>
        {
            string[] pair = word.Split('=');
            Assert.IsTrue(ColorTransform.TryGetKind(pair[0], out ColorTransformKind kind), word);
            return new ColorTransform(kind, int.Parse(pair[1], CultureInfo.InvariantCulture));
        }));
    }

    private static double Hue(ColorSpec color)
    {
        double start = color.Srgb.ToHex() switch { "FF0000" => 0, "CCFF00" => 72, "00FF66" => 144, "0066FF" => 216, _ => 288 };
        return start + (color.Transforms.Where(static transform => transform.Kind == ColorTransformKind.HueOffset).Sum(static transform => transform.Value) / 60000.0);
    }

    private sealed class Office(JsonElement theme) : IColorContext
    {
        private readonly Dictionary<SchemeColor, ColorSpec> _colors =
            theme.EnumerateObject().ToDictionary(static slot => ColorTokens.GetSchemeColor(slot.Name), static slot => ColorSpec.FromHex(slot.Value.GetString()!));

        public SystemColorPolicy SystemColors => SystemColorPolicy.Default;

        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            return _colors.GetValueOrDefault(slot);
        }
    }

    private sealed class Primaries : IColorContext
    {
        public SystemColorPolicy SystemColors => SystemColorPolicy.Default;

        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            return null;
        }
    }
}

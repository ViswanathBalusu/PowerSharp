// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Primitives.Colors;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.SmartArt.Library;

/// <summary>
/// Every color style against what PowerPoint draws for it (T18.11.04, corpus/smartart/observations/README.md): the same slot and transforms, and a color within
/// a ΔE2000 of 1 where PowerPoint writes offsets between two colors.
/// </summary>
[TestClass]
[Requirement("FR-SMA-098")]
public sealed class ColorStyleTests
{
    private static readonly JsonElement s_observations = Read();
    private static readonly ThemeColors s_theme = new(s_observations.GetProperty("theme").EnumerateObject().ToDictionary(static slot => ColorTokens.GetSchemeColor(slot.Name), static slot => ColorSpec.FromHex(slot.Value.GetString()!)));

    public static IEnumerable<object[]> Styles => Enum.GetValues<SmartArtColorStyle>().Select(static style => new object[] { style });

    [TestMethod]
    [DynamicData(nameof(Styles))]
    public void Labels_GiveTheColorsThatPowerPointDraws(SmartArtColorStyle style)
    {
        Assert.IsTrue(SmartArtLibrary.BuiltIn.TryGetColors(style, out ColorsDefinition? definition));
        JsonElement observed = s_observations.GetProperty("styles").GetProperty(definition.UniqueId.Split('/')[^1]);
        Assert.HasCount(49, definition.Labels);
        Assert.AreEqual(49, observed.EnumerateObject().Count());
        int compared = 0;
        foreach (JsonProperty label in observed.EnumerateObject())
        {
            ColorStyleLabel ours = definition.GetLabel(label.Name) ?? throw new AssertFailedException(style + " has no label " + label.Name);
            foreach (int count in s_observations.GetProperty("counts").EnumerateArray().Select(static value => value.GetInt32()))
            {
                for (int i = 0; i < count; i++)
                {
                    string where = FormattableString.Invariant($"{style} {label.Name} {i} of {count}");
                    AssertColor(Value(label.Value.GetProperty("fill"), count, i), ours.Fill, i, count, where + " fill");
                    AssertColor(Value(label.Value.GetProperty("line"), count, i), ours.Line, i, count, where + " line");
                    compared++;
                }
            }
        }

        Assert.AreEqual(49 * 17, compared);
    }

    /// <summary>PowerPoint does not write the color of the text into the drawing; these were read from pictures with two color maps.</summary>
    [TestMethod]
    [DynamicData(nameof(Styles))]
    public void Labels_GiveTheTextColorsThatPowerPointShows(SmartArtColorStyle style)
    {
        Assert.IsTrue(SmartArtLibrary.BuiltIn.TryGetColors(style, out ColorsDefinition? definition));
        int labels = 0;
        foreach (JsonProperty group in s_observations.GetProperty("text").GetProperty(definition.UniqueId.Split('/')[^1]).EnumerateObject())
        {
            // The second color is that of the swapped color map: a slot of the theme keeps its color, a mapped one does not. 70AD47 is the font color of the quick style.
            string? slot = group.Name switch
            {
                "000000 000000" => "dk1",
                "FFFFFF FFFFFF" => "lt1",
                "44546A 44546A" => "dk2",
                "E7E6E6 E7E6E6" => "lt2",
                "000000 FFFFFF" => "tx1",
                _ when group.Name.EndsWith(" 70AD47", StringComparison.Ordinal) => null,
                _ => throw new AssertFailedException("Unknown text color " + group.Name),
            };
            foreach (string name in group.Value.EnumerateArray().Select(static label => label.GetString()!))
            {
                ColorList text = definition.GetLabel(name)!.TextFill;
                Assert.AreEqual(slot, text.IsDeclared ? Write(text.Colors.Single()) : null, style + " " + name);
                labels++;
            }
        }

        Assert.AreEqual(49, labels);
    }

    private static void AssertColor(string? observed, ColorList list, int index, int count, string where)
    {
        // The color of the quick style of the probe: the color style gives none.
        if (observed == "scrgb 0 0 0")
        {
            Assert.IsEmpty(list.Colors, where);
            return;
        }

        Assert.IsNotNull(observed, where);
        Assert.IsNotEmpty(list.Colors, where);
        (ColorSpec from, ColorSpec to, double fraction) = Pick(list, index, count);
        string[] offsets = [.. observed.Split(' ').Where(static word => word.Contains("Off=", StringComparison.Ordinal))];
        Assert.AreEqual(string.Join(' ', observed.Split(' ').Except(offsets)), Write(from), where);
        if (offsets.Length == 0)
        {
            Assert.AreEqual(0, fraction, where);
            return;
        }

        ColorF expected = ColorResolver.Resolve(Parse(observed), s_theme);
        (double R, double G, double B, double Alpha) actual = Mix(ColorResolver.Resolve(from, s_theme), ColorResolver.Resolve(to, s_theme), fraction);
        double difference = ColorMetrics.DeltaE2000(Quantization.ToRgb24(expected), new Rgb24(Quantize(actual.R), Quantize(actual.G), Quantize(actual.B)));
        Assert.IsLessThanOrEqualTo(1, difference, FormattableString.Invariant($"{where}: {observed} differs by {difference:0.00}"));
        Assert.AreEqual(expected.A, actual.Alpha, 0.0001, where);
    }

    // How PowerPoint spreads the colors of a list: "repeat" takes them in turn, "cycle" goes to the last and back to the first, "span" goes to the last.
    private static (ColorSpec From, ColorSpec To, double Fraction) Pick(ColorList list, int index, int count)
    {
        int last = list.Colors.Count - 1;
        if (list.Method == ColorApplicationMethod.Repeat || last == 0 || count == 1)
        {
            ColorSpec color = list.Colors[list.Method == ColorApplicationMethod.Repeat ? index % list.Colors.Count : 0];
            return (color, color, 0);
        }

        double place = list.Method == ColorApplicationMethod.Cycle ? last * Math.Min(2.0 * index, 2.0 * (count - index)) / count : (double)last * index / (count - 1);
        int start = Math.Min((int)place, last - 1);
        return (list.Colors[start], list.Colors[start + 1], place - start);
    }

    // Straight between two colors in HSL of the sRGB values, without the short way around the hue circle.
    private static (double R, double G, double B, double Alpha) Mix(ColorF from, ColorF to, double fraction)
    {
        (double h, double s, double l) = Hsl(from);
        (double toHue, double toSaturation, double toLuminance) = Hsl(to);
        h += (toHue - h) * fraction;
        s += (toSaturation - s) * fraction;
        l += (toLuminance - l) * fraction;
        double chroma = (1 - Math.Abs((2 * l) - 1)) * s;
        return (Channel(0), Channel(8), Channel(4), from.A + ((to.A - from.A) * fraction));

        double Channel(int offset)
        {
            double k = (offset + (h / 30)) % 12;
            return l - (chroma / 2 * Math.Clamp(Math.Min(k - 3, 9 - k), -1, 1));
        }
    }

    private static (double Hue, double Saturation, double Luminance) Hsl(ColorF color)
    {
        var rgb = Quantization.ToRgb24(color);
        double r = rgb.R / 255.0;
        double g = rgb.G / 255.0;
        double b = rgb.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double chroma = max - min;
        double luminance = (max + min) / 2;
        if (chroma == 0)
        {
            return (0, 0, luminance);
        }

        double hue = max == r ? ((g - b) / chroma) + (g < b ? 6 : 0) : max == g ? ((b - r) / chroma) + 2 : ((r - g) / chroma) + 4;
        return (hue * 60, chroma / (1 - Math.Abs((2 * luminance) - 1)), luminance);
    }

    private static byte Quantize(double value)
    {
        return (byte)Math.Round(Math.Clamp(value, 0, 1) * 255);
    }

    private static string? Value(JsonElement value, int count, int index)
    {
        return value.ValueKind == JsonValueKind.Object ? value.GetProperty(count.ToString(CultureInfo.InvariantCulture))[index].GetString() : value.GetString();
    }

    private static string Write(ColorSpec color)
    {
        return ColorTokens.GetSchemeToken(color.Scheme) + string.Concat(color.Transforms.Select(static transform => FormattableString.Invariant($" {transform.ElementName}={transform.Value}")));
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

    private static JsonElement Read()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(RepositoryFiles.Path("corpus/smartart/observations/colors.json")));
        return document.RootElement.Clone();
    }

    private sealed class ThemeColors(Dictionary<SchemeColor, ColorSpec> colors) : IColorContext
    {
        public SystemColorPolicy SystemColors => SystemColorPolicy.Default;

        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            return colors.GetValueOrDefault(slot);
        }
    }
}

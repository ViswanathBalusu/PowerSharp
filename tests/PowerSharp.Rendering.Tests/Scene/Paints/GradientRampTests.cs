// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using DeclaredStop = PowerSharp.Formatting.GradientStop;

namespace PowerSharp.Rendering.Tests.Scene.Paints;

/// <summary>
/// The ramps between stops against levels read from slides that PowerPoint exported at 3840 × 2160 (FR-SCN-094). A bar is sampled at 33 even
/// positions, or 17 with opacity; the last sample lies one pixel before the end.
/// </summary>
[TestClass]
public sealed class GradientRampTests
{
    private const int BarPixels = 3584;

    /// <summary>One gray level or R/G/B per sample.</summary>
    [TestMethod]
    [DataRow("0,000000 100,FFFFFF", "0 28 42 52 63 73 84 94 105 116 127 137 147 158 168 177 186 195 203 210 217 223 229 234 238 242 245 247 250 251 253 254 255")]
    [DataRow("0,FF0000 100,0000FF", "255/0/0 254/0/28 253/0/42 251/0/52 250/0/63 247/0/73 245/0/84 242/0/94 238/0/105 234/0/116 229/0/127 223/0/137 217/0/147 210/0/158 203/0/168 195/0/177 186/0/186 177/0/195 168/0/203 158/0/210 147/0/217 137/0/223 127/0/229 116/0/234 105/0/238 94/0/242 84/0/245 73/0/247 63/0/250 52/0/251 42/0/253 28/0/254 1/0/255")]
    [DataRow("0,404040 100,808080", "64 65 66 67 69 70 72 75 77 80 83 86 89 93 96 99 102 105 108 111 113 116 118 120 121 123 124 125 126 127 127 128 128")]
    [DataRow("0,4472C4 100,FFFFFF", "68/114/196 72/116/197 77/118/197 83/121/198 89/125/199 96/129/201 103/134/202 111/139/204 120/145/206 128/151/208 137/158/210 146/165/213 156/172/216 165/179/219 174/186/222 182/193/225 191/200/228 199/206/231 206/213/234 213/219/237 219/224/239 225/229/242 230/233/244 235/237/246 239/241/248 242/244/249 245/246/251 248/249/252 250/251/253 252/252/253 253/253/254 254/254/255 255")]
    [DataRow("0,000000 30,FFFFFF 100,000000", "1 56 91 127 161 192 217 235 247 253 255 253 251 248 244 239 233 226 217 207 196 183 170 156 142 127 111 96 81 66 50 34 1")]
    [DataRow("0,000000 50,808080 100,FFFFFF", "0 8 16 24 32 40 48 56 64 72 80 88 96 104 112 120 128 136 144 152 160 168 176 184 192 200 207 215 223 231 239 247 255")]
    [DataRow("0,000000 90,FFFFFF", "0 9 18 27 35 44 53 62 71 80 89 98 106 115 124 133 142 151 159 168 177 186 195 204 213 222 230 239 248 252 255 255 255", 3)]
    [DataRow("0,000000 0,000000 100,FFFFFF 100,FFFFFF", "0 8 16 24 32 40 48 56 64 72 80 88 96 104 112 120 128 136 143 151 159 167 175 183 191 199 207 215 223 231 239 247 255")]
    [DataRow("0,000000 25,FFFFFF 50,000000 75,FFFFFF 100,000000", "0 32 64 96 128 159 191 223 255 223 191 159 128 96 64 32 0 32 64 96 128 159 191 223 255 223 191 159 128 96 64 32 0")]
    public void Opaque_FollowsTheMeasuredLevels(string stops, string levels, int tolerance = 2)
    {
        AssertLevels(stops, levels, 0, tolerance);
    }

    [TestMethod]
    [DataRow("0,FF0000,100 100,0000FF,0", "255/0/0 228/0/11 201/0/21 175/0/32 148/0/42 121/0/53 101/0/56 86/0/56 70/0/56 54/0/56 38/0/56 26/0/53 21/0/42 16/0/32 10/0/21 5/0/11 0", 0)]
    [DataRow("0,FF0000,100 100,0000FF,0", "255/0/0 244/16/27 233/32/53 223/48/80 212/64/106 202/81/134 198/97/153 199/113/169 198/128/184 198/144/200 198/160/216 202/176/229 213/192/234 224/208/240 233/223/244 244/239/250 255", 255)]
    [DataRow("0,000000,100 50,FFFFFF,100 100,000000,0", "0 32 64 96 128 159 191 223 255 201 148 101 70 38 21 10 0", 0)]
    [DataRow("0,000000,100 100,000000,0", "0 16 32 48 64 81 97 113 128 144 160 176 192 208 223 239 255", 255)]
    public void Transparent_FollowsTheMeasuredLevels(string stops, string levels, int background)
    {
        AssertLevels(stops, levels, background, 2);
    }

    /// <summary>The curve is Φ over ±2 σ in light of gamma 2.2; the stops stay within one level of it, and there are few of them.</summary>
    [TestMethod]
    [DataRow("000000", "FFFFFF", 14)]
    [DataRow("4472C4", "FFFFFF", 12)]
    [DataRow("404040", "808080", 8)]
    public void Curve_StaysWithinOneLevelWithFewStops(string from, string to, int most)
    {
        GradientStops stops = Map(FormattableString.Invariant($"0,{from} 100,{to}"), GradientRamp.PowerPoint);
        ColorF first = stops[0].Color;
        ColorF last = stops[^1].Color;

        Assert.IsLessThanOrEqualTo(most, stops.Count);
        for (int step = 0; step <= 128; step++)
        {
            double share = (NormalDistribution((step / 32d) - 2) - NormalDistribution(-2)) / (NormalDistribution(2) - NormalDistribution(-2));
            double expected = Math.Pow((Math.Pow(first.G, 2.2) * (1 - share)) + (Math.Pow(last.G, 2.2) * share), 1 / 2.2);
            Assert.AreEqual(expected * 255, Evaluate(stops, step / 128d)[1] * 255, 1.001, FormattableString.Invariant($"step {step}"));
        }
    }

    [TestMethod]
    public void SameColorsAndTheSwitch_KeepTheDeclaredStops()
    {
        Assert.AreEqual(2, Map("0,4472C4 100,4472C4", GradientRamp.PowerPoint).Count);
        Assert.AreEqual(2, Map("0,000000 100,FFFFFF", GradientRamp.Srgb).Count);
        Assert.AreEqual(2, Map("0,FF0000,100 100,0000FF,0", GradientRamp.Srgb).Count);
    }

    private static void AssertLevels(string stops, string levels, int background, int tolerance)
    {
        GradientStops ramp = Map(stops, GradientRamp.PowerPoint);
        string[] samples = levels.Split(' ');
        for (int i = 0; i < samples.Length; i++)
        {
            string[] expected = samples[i].Split('/');
            double pixel = Math.Min((double)i / (samples.Length - 1) * BarPixels, BarPixels - 1) + 0.5;
            double[] color = Evaluate(ramp, pixel / BarPixels);
            for (int channel = 0; channel < 3; channel++)
            {
                double level = int.Parse(expected[expected.Length == 1 ? 0 : channel], CultureInfo.InvariantCulture);
                Assert.AreEqual(level, (color[channel] * 255) + (background * (1 - color[3])), tolerance, FormattableString.Invariant($"sample {i}, channel {channel}"));
            }
        }
    }

    private static GradientStops Map(string stops, GradientRamp ramp)
    {
        DeclaredStop[] declared = [.. stops.Split(' ').Select(static stop =>
        {
            string[] parts = stop.Split(',');
            var color = ColorSpec.FromSrgb(Convert.ToByte(parts[1][..2], 16), Convert.ToByte(parts[1][2..4], 16), Convert.ToByte(parts[1][4..], 16));
            color = parts.Length > 2 ? color.WithAlpha(new Ratio(int.Parse(parts[2], CultureInfo.InvariantCulture) * 1000)) : color;
            return new DeclaredStop(new Ratio(int.Parse(parts[0], CultureInfo.InvariantCulture) * 1000), color);
        })];
        return GradientStopMapper.Map(new GradientFill(declared, null, null, TileFlip.None, null), GradientScene.NewTheme(), ramp: ramp)!;
    }

    /// <summary>Interpolates premultiplied sRGB, the default of the display list; returns premultiplied R, G, B and A.</summary>
    private static double[] Evaluate(GradientStops stops, double position)
    {
        int next = 1;
        while (next < stops.Count - 1 && stops[next].Offset <= position)
        {
            next++;
        }

        double[] from = Premultiply(stops[next - 1].Color);
        double[] to = Premultiply(stops[next].Color);
        double share = Math.Clamp((position - stops[next - 1].Offset) / (stops[next].Offset - stops[next - 1].Offset), 0, 1);
        return [.. from.Zip(to, (a, b) => a + ((b - a) * share))];
    }

    private static double[] Premultiply(ColorF color)
    {
        return [color.R * color.A, color.G * color.A, color.B * color.A, color.A];
    }

    /// <summary>The series of Φ(x) − ½ = φ(x) · (x + x³/3 + x⁵/15 + …).</summary>
    private static double NormalDistribution(double x)
    {
        double term = x;
        double sum = x;
        for (int n = 3; n < 60; n += 2)
        {
            term *= x * x / n;
            sum += term;
        }

        return 0.5 + (sum * Math.Exp(-x * x / 2) / Math.Sqrt(2 * Math.PI));
    }
}

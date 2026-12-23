// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Lint.Color;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Lint.Color;

/// <summary>The color difference against the published test data, and the simulations of color vision (T17.25.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-175")]
public sealed class Ciede2000Tests
{
    // Table 1 of Sharma, Wu and Dalal (2005): L, a and b of both colors and the difference.
    private static readonly double[][] s_pairs =
    [
        [50.0000, 2.6772, -79.7751, 50.0000, 0.0000, -82.7485, 2.0425],
        [50.0000, 3.1571, -77.2803, 50.0000, 0.0000, -82.7485, 2.8615],
        [50.0000, 2.8361, -74.0200, 50.0000, 0.0000, -82.7485, 3.4412],
        [50.0000, -1.3802, -84.2814, 50.0000, 0.0000, -82.7485, 1.0000],
        [50.0000, -1.1848, -84.8006, 50.0000, 0.0000, -82.7485, 1.0000],
        [50.0000, -0.9009, -85.5211, 50.0000, 0.0000, -82.7485, 1.0000],
        [50.0000, 0.0000, 0.0000, 50.0000, -1.0000, 2.0000, 2.3669],
        [50.0000, -1.0000, 2.0000, 50.0000, 0.0000, 0.0000, 2.3669],
        [50.0000, 2.4900, -0.0010, 50.0000, -2.4900, 0.0009, 7.1792],
        [50.0000, 2.4900, -0.0010, 50.0000, -2.4900, 0.0010, 7.1792],
        [50.0000, 2.4900, -0.0010, 50.0000, -2.4900, 0.0011, 7.2195],
        [50.0000, 2.4900, -0.0010, 50.0000, -2.4900, 0.0012, 7.2195],
        [50.0000, -0.0010, 2.4900, 50.0000, 0.0009, -2.4900, 4.8045],
        [50.0000, -0.0010, 2.4900, 50.0000, 0.0010, -2.4900, 4.8045],
        [50.0000, -0.0010, 2.4900, 50.0000, 0.0011, -2.4900, 4.7461],
        [50.0000, 2.5000, 0.0000, 50.0000, 0.0000, -2.5000, 4.3065],
        [50.0000, 2.5000, 0.0000, 73.0000, 25.0000, -18.0000, 27.1492],
        [50.0000, 2.5000, 0.0000, 61.0000, -5.0000, 29.0000, 22.8977],
        [50.0000, 2.5000, 0.0000, 56.0000, -27.0000, -3.0000, 31.9030],
        [50.0000, 2.5000, 0.0000, 58.0000, 24.0000, 15.0000, 19.4535],
        [50.0000, 2.5000, 0.0000, 50.0000, 3.1736, 0.5854, 1.0000],
        [50.0000, 2.5000, 0.0000, 50.0000, 3.2972, 0.0000, 1.0000],
        [50.0000, 2.5000, 0.0000, 50.0000, 1.8634, 0.5757, 1.0000],
        [50.0000, 2.5000, 0.0000, 50.0000, 3.2592, 0.3350, 1.0000],
        [60.2574, -34.0099, 36.2677, 60.4626, -34.1751, 39.4387, 1.2644],
        [63.0109, -31.0961, -5.8663, 62.8187, -29.7946, -4.0864, 1.2630],
        [61.2901, 3.7196, -5.3901, 61.4292, 2.2480, -4.9620, 1.8731],
        [35.0831, -44.1164, 3.7933, 35.0232, -40.0716, 1.5901, 1.8645],
        [22.7233, 20.0904, -46.6940, 23.0331, 14.9730, -42.5619, 2.0373],
        [36.4612, 47.8580, 18.3852, 36.2715, 50.5065, 21.2231, 1.4146],
        [90.8027, -2.0831, 1.4410, 91.1528, -1.6435, 0.0447, 1.4441],
        [90.9257, -0.5406, -0.9208, 88.6381, -0.8985, -0.7239, 1.5381],
        [6.7747, -0.2908, -2.4247, 5.8714, -0.0985, -2.2286, 0.6377],
        [2.0776, 0.0795, -1.1350, 0.9033, -0.0636, -0.5514, 0.9082],
    ];

    [TestMethod]
    public void Difference_IsThatOfThePublishedPairs()
    {
        foreach (double[] pair in s_pairs)
        {
            var first = new LabColor(pair[0], pair[1], pair[2]);
            var second = new LabColor(pair[3], pair[4], pair[5]);
            string name = string.Join(' ', pair);

            Assert.AreEqual(pair[6], Ciede2000.GetDifference(first, second), 0.00005, name);
            Assert.AreEqual(pair[6], Ciede2000.GetDifference(second, first), 0.00005, name);
            Assert.AreEqual(0, Ciede2000.GetDifference(first, first), 1e-12, name);
        }
    }

    // The published values of the primaries of sRGB with the white of D65.
    [TestMethod]
    [DataRow(1f, 1f, 1f, 100.0, 0.0, 0.0)]
    [DataRow(1f, 0f, 0f, 53.24, 80.09, 67.20)]
    [DataRow(0f, 1f, 0f, 87.73, -86.18, 83.18)]
    [DataRow(0f, 0f, 1f, 32.30, 79.19, -107.86)]
    [DataRow(0f, 0f, 0f, 0.0, 0.0, 0.0)]
    public void Lab_OfPrimaries(float red, float green, float blue, double l, double a, double b)
    {
        var color = LabColor.From(new ColorF(red, green, blue, 1));

        Assert.AreEqual(l, color.L, 0.02);
        Assert.AreEqual(a, color.A, 0.05);
        Assert.AreEqual(b, color.B, 0.05);
    }

    [TestMethod]
    public void Deficiencies_KeepGrays_AndBringRedAndGreenTogether()
    {
        var gray = new ColorF(0.5f, 0.5f, 0.5f, 1);
        var red = new ColorF(0.8f, 0.25f, 0.2f, 1);
        var green = new ColorF(0.45f, 0.5f, 0.1f, 1);
        double plain = Ciede2000.GetDifference(LabColor.From(red), LabColor.From(green));

        foreach (ColorVisionDeficiency deficiency in ColorVisionDeficiency.All)
        {
            Assert.AreEqual(0, Ciede2000.GetDifference(LabColor.From(gray), deficiency.Simulate(gray)), 0.1, deficiency.Name);
            Assert.IsLessThan(plain / 2, Ciede2000.GetDifference(deficiency.Simulate(red), deficiency.Simulate(green)), deficiency.Name);
        }
    }
}

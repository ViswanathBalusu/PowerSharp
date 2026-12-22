// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Color;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-611")]
[Requirement("FR-IMG-612")]
[Requirement("TR-IMG-009")]
public sealed class MatrixTrcTests
{
    // The inputs of the reference colours below.
    private static readonly byte[] s_rgb = Convert.FromHexString("000000FFFFFF808080FF000000FF000000FF402010C896641E78C8F0DC280A0A0A5AC85A");
    private static readonly byte[] s_gray = Convert.FromHexString("00010A20406480A0C8E6FEFF");

    // The reference colours are those of Little CMS 2.19 (media-relative colorimetric to its sRGB profile, not optimized) for the
    // profiles of IccTestProfile.Corpus.
    [TestMethod]
    [DataRow("v2-gamma", "000000FFFFFF818181FF000000FF000000FF471A06D997610079CCF8DD0003030300C950")]
    [DataRow("v2-table", "000000FFFFFF898989FF000000FF000000FF4D1F06D69D650084D4F6DF0006060620D153")]
    [DataRow("v4-para0", "000000FFFFFF818181FF000000FF000000FF471A06D997610079CCF8DD0003030300C950")]
    [DataRow("v4-para1", "000000FFFFFF747474FF000000FF000000FF310200D58D50006BC7F7DA0000000000C43B")]
    [DataRow("v4-para2", "272727FBFBFB818181FF000500FF002727FF462826D0945C007BCDF1D90027272700CA4A")]
    [DataRow("v4-para3", "000000FFFFFF808080FF000000FF000000FF451E0CD1935B007ACEF4DB000A0A0A00CB48")]
    [DataRow("v4-para4", "101010FDFDFD969696FF101000FD001010FF674429DFA87B008FD3F7E13823232300D16F")]
    [DataRow("gray-v2", "0000000000000A0A0A2B2B2B515151777777929292B0B0B0D2D2D2EBEBEBFEFEFEFFFFFF")]
    [DataRow("gray-v4", "0000000101010A0A0A202020404040646464808080A0A0A0C8C8C8E6E6E6FEFEFEFFFFFF")]
    public void ConvertedColours_AreWithinDeltaE1OfTheReference(string name, string expectedHex)
    {
        byte[] data = [];
        foreach ((string candidate, byte[] bytes) in IccTestProfile.Corpus())
        {
            data = candidate == name ? bytes : data;
        }

        MatrixTrcTransform transform = MatrixTrcTransform.TryCreate(IccProfile.Parse(data))!;
        byte[] input = transform.ComponentCount == 1 ? s_gray : s_rgb;
        byte[] expected = Convert.FromHexString(expectedHex);
        byte[] actual = new byte[36];
        transform.Convert(input, actual, 12);

        for (int i = 0; i < 12; i++)
        {
            var reference = new Rgb24(expected[i * 3], expected[(i * 3) + 1], expected[(i * 3) + 2]);
            var converted = new Rgb24(actual[i * 3], actual[(i * 3) + 1], actual[(i * 3) + 2]);
            Assert.IsLessThanOrEqualTo(1.0, ColorMetrics.DeltaE2000(reference, converted), $"{name} colour {i}: {reference} and {converted}");

            float[] components = new float[transform.ComponentCount];
            for (int c = 0; c < components.Length; c++)
            {
                components[c] = input[(i * components.Length) + c] / 255f;
            }

            (float r, float g, float b) = transform.Convert(components);
            Assert.AreEqual(actual[i * 3] / 255f, r, 1f / 255);
            Assert.AreEqual(actual[(i * 3) + 1] / 255f, g, 1f / 255);
            Assert.AreEqual(actual[(i * 3) + 2] / 255f, b, 1f / 255);
        }
    }

    [TestMethod]
    public void Curves_FollowTheirDefinitions()
    {
        Assert.AreEqual(0.3f, IccCurve.FromTable([]).Evaluate(0.3f), 1e-6f);
        Assert.AreEqual(0.25f, IccCurve.FromGamma(2).Evaluate(0.5f), 1e-6f);
        Assert.AreEqual((float)((100 + 65535) / 2.0 / 65535), IccCurve.FromTable([0, 100, 65535]).Evaluate(0.75f), 1e-6f);

        // Types 0 to 4 at a point above and below their breaks, by the formulas of table 68.
        Assert.AreEqual((float)Math.Pow(0.5, 2.2), IccCurve.FromParameters(0, [2.2]).Evaluate(0.5f), 1e-6f);
        Assert.AreEqual((float)Math.Pow((2 * 0.7) - 0.5, 2), IccCurve.FromParameters(1, [2, 2, -0.5]).Evaluate(0.7f), 1e-6f);
        Assert.AreEqual(0f, IccCurve.FromParameters(1, [2, 2, -0.5]).Evaluate(0.2f), 1e-6f);
        Assert.AreEqual((float)Math.Pow((2 * 0.7) - 0.5, 2) + 0.125f, IccCurve.FromParameters(2, [2, 2, -0.5, 0.125]).Evaluate(0.7f), 1e-6f);
        Assert.AreEqual(0.125f, IccCurve.FromParameters(2, [2, 2, -0.5, 0.125]).Evaluate(0.2f), 1e-6f);
        Assert.AreEqual(0.05f, IccCurve.FromParameters(3, [2, 1, 0, 0.5, 0.2]).Evaluate(0.1f), 1e-6f);
        Assert.AreEqual(0.25f, IccCurve.FromParameters(3, [2, 1, 0, 0.5, 0.2]).Evaluate(0.5f), 1e-6f);
        Assert.AreEqual(0.35f, IccCurve.FromParameters(4, [2, 1, 0, 0.5, 0.2, 0.1, 0.3]).Evaluate(0.1f), 1e-6f);
        Assert.AreEqual(1f, IccCurve.FromParameters(4, [1, 1, 0, 0, 0, 0.9, 0]).Evaluate(0.5f), 1e-6f);

        float[] table = IccCurve.FromGamma(2).Tabulate();
        Assert.HasCount(4096, table);
        Assert.AreEqual((float)Math.Pow(1000 / 4095.0, 2), table[1000], 1e-6f);
    }

    [TestMethod]
    public void Bradford_D65ToD50_IsTheMatrixOfCssColor4()
    {
        // CSS Color 4 takes D50 from the chromaticity (0.3457, 0.3585).
        double[] matrix = Bradford.Adaptation(
            new IccXyz(0.3127 / 0.3290, 1, (1 - 0.3127 - 0.3290) / 0.3290),
            new IccXyz(0.3457 / 0.3585, 1, (1 - 0.3457 - 0.3585) / 0.3585));
        double[] expected = [1.0479297925, 0.0229468706, -0.0501922663, 0.0296278088, 0.9904344268, -0.0170737991, -0.0092430406, 0.0150551915, 0.7518742814];

        for (int i = 0; i < 9; i++)
        {
            Assert.AreEqual(expected[i], matrix[i], 1e-4, $"element {i}");
        }
    }

    [TestMethod]
    public void AGrayProfileOverCielab_ReadsTheCurveAsLightness()
    {
        // L* = 50 is Y = (66 / 116)^3 = 0.184187, which sRGB encodes as 0.4663.
        byte[] data = IccTestProfile.Gray(IccTestProfile.Curve(), "Lab ");

        (float r, _, _) = MatrixTrcTransform.TryCreate(IccProfile.Parse(data))!.Convert([0.5f]);

        Assert.AreEqual(0.4663f, r, 0.001f);
    }

    [TestMethod]
    public void OtherProfiles_HaveNoMatrixTransform()
    {
        Assert.IsNull(MatrixTrcTransform.TryCreate(IccProfile.Parse(IccTestProfile.Build("CMYK", "Lab ", 4))));
    }
}

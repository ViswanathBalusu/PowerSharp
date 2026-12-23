// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Color;

/// <summary>
/// Tests of the device and CIE-based spaces (T31.08.01). The reference colors are computed here, step by step, from the formulas of the standards: the adaptation
/// with matrices that are inverted numerically, and the sRGB matrix from the chromaticities of its primaries.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-140")]
[Requirement("FR-IMP-141")]
public sealed class CieSpacesTests
{
    private const string D50 = "/WhitePoint [0.9642 1 0.8249]";
    private const string D65 = "/WhitePoint [0.9505 1 1.089]";

    private static readonly double[] s_d50 = [0.9642, 1, 0.8249];
    private static readonly double[] s_d65 = [0.9505, 1, 1.089];
    private static readonly double[,] s_bradford = { { 0.8951, 0.2664, -0.1614 }, { -0.7502, 1.7135, 0.0367 }, { 0.0389, -0.0685, 1.0296 } };

    private readonly PdfOpenContext _context = new();

    private PdfColorSpace? Read(PdfColorSpaceKind kind, string entries)
    {
        return CieSpaces.Read(kind, _context.Dictionary($"<< {entries} >>"), value => value ?? PdfNull.Instance);
    }

    // The reference: XYZ under a white point to sRGB.
    private static double[] Reference(double[] xyz, double[] white)
    {
        // The primaries of IEC 61966-2-1 and its white with x = 0.3127, y = 0.3290.
        double[] target = [0.3127 / 0.3290, 1, (1 - 0.3127 - 0.3290) / 0.3290];
        double[,] primaries = { { 0.64 / 0.33, 0.30 / 0.60, 0.15 / 0.06 }, { 1, 1, 1 }, { 0.03 / 0.33, 0.10 / 0.60, 0.79 / 0.06 } };
        double[] scale = Apply(Invert(primaries), target);
        double[,] toXyz = new double[3, 3];
        for (int row = 0; row < 3; row++)
        {
            for (int column = 0; column < 3; column++)
            {
                toXyz[row, column] = primaries[row, column] * scale[column];
            }
        }

        double[] cone = Apply(s_bradford, xyz);
        double[] from = Apply(s_bradford, white);
        double[] to = Apply(s_bradford, target);
        double[] adapted = Apply(Invert(s_bradford), [.. cone.Select((value, i) => value * to[i] / from[i])]);
        return [.. Apply(Invert(toXyz), adapted).Select(static value => Math.Clamp(255 * (value <= 0.0031308 ? 12.92 * value : (1.055 * Math.Pow(value, 1 / 2.4)) - 0.055), 0, 255))];
    }

    private static double[] Apply(double[,] matrix, double[] vector)
    {
        return [.. Enumerable.Range(0, 3).Select(row => (matrix[row, 0] * vector[0]) + (matrix[row, 1] * vector[1]) + (matrix[row, 2] * vector[2]))];
    }

    private static double[,] Invert(double[,] m)
    {
        double[,] result = new double[3, 3];
        double determinant = 0;
        for (int i = 0; i < 3; i++)
        {
            determinant += m[0, i] * ((m[1, (i + 1) % 3] * m[2, (i + 2) % 3]) - (m[1, (i + 2) % 3] * m[2, (i + 1) % 3]));
        }

        for (int i = 0; i < 3; i++)
        {
            for (int j = 0; j < 3; j++)
            {
                result[i, j] = ((m[(j + 1) % 3, (i + 1) % 3] * m[(j + 2) % 3, (i + 2) % 3]) - (m[(j + 1) % 3, (i + 2) % 3] * m[(j + 2) % 3, (i + 1) % 3])) / determinant;
            }
        }

        return result;
    }

    private static void AssertColor(double[] expected, PdfRgb actual)
    {
        Assert.AreEqual(expected[0], actual.R, 1.0);
        Assert.AreEqual(expected[1], actual.G, 1.0);
        Assert.AreEqual(expected[2], actual.B, 1.0);
    }

    [TestMethod]
    public void DeviceColors_UseTheFormulas()
    {
        Assert.AreEqual(new PdfRgb(128, 128, 128), DeviceGraySpace.Instance.ToRgb([0.5]), "127.5 rounds up.");
        Assert.AreEqual(new PdfRgb(255, 0, 51), DeviceRgbSpace.Instance.ToRgb([1, 0, 0.2]));
        Assert.AreEqual(new PdfRgb(255, 0, 0), DeviceRgbSpace.Instance.ToRgb([2, -1, double.NaN]));

        PdfColorSpace cmyk = DeviceCmykSpace.Instance;
        Assert.AreEqual(new PdfRgb(204, 153, 102), cmyk.ToRgb([0.2, 0.4, 0.6, 0]));
        Assert.AreEqual(new PdfRgb(102, 51, 0), cmyk.ToRgb([0.2, 0.4, 0.6, 0.4]));
        Assert.AreEqual(PdfRgb.Black, cmyk.ToRgb([0, 0, 0, 1]));
        Assert.AreEqual("0 0 0 1", string.Join(' ', cmyk.CreateInitial()));
        Assert.AreEqual("0", string.Join(' ', DeviceGraySpace.Instance.CreateInitial()));
    }

    [TestMethod]
    [DataRow(0.0, 2.2)]
    [DataRow(0.25, 2.2)]
    [DataRow(0.5, 1.0)]
    [DataRow(1.0, 1.8)]
    public void CalGray_MatchesTheFormulas(double gray, double gamma)
    {
        PdfColorSpace space = Read(PdfColorSpaceKind.CalGray, D50 + FormattableString.Invariant($" /Gamma {gamma} /BlackPoint [0.1 0.1 0.1]"))!;
        double y = Math.Pow(gray, gamma);
        AssertColor(Reference([.. s_d50.Select(value => value * y)], s_d50), space.ToRgb([gray]));
        Assert.AreEqual(space.ToRgb([gray]).R, space.ToRgb([gray]).G, "The white point becomes white.");
        Assert.AreEqual(space.ToRgb([gray]).R, space.ToRgb([gray]).B);
    }

    [TestMethod]
    [DataRow(1.0, 1.0, 1.0)]
    [DataRow(1.0, 0.0, 0.0)]
    [DataRow(0.2, 0.7, 0.4)]
    [DataRow(0.0, 0.0, 0.9)]
    public void CalRgb_MatchesTheFormulas(double a, double b, double c)
    {
        // The example of section 8.6.5.3.
        PdfColorSpace space = Read(PdfColorSpaceKind.CalRgb, D65 + " /Gamma [1.8 1.8 1.8] /Matrix [0.4497 0.2446 0.0252 0.3163 0.6720 0.1412 0.1845 0.0833 0.9227]")!;
        double x = Math.Pow(a, 1.8);
        double y = Math.Pow(b, 1.8);
        double z = Math.Pow(c, 1.8);
        double[] xyz = [(0.4497 * x) + (0.3163 * y) + (0.1845 * z), (0.2446 * x) + (0.6720 * y) + (0.0833 * z), (0.0252 * x) + (0.1412 * y) + (0.9227 * z)];
        AssertColor(Reference(xyz, s_d65), space.ToRgb([a, b, c]));
    }

    [TestMethod]
    [DataRow(100.0, 0.0, 0.0)]
    [DataRow(50.0, 0.0, 0.0)]
    [DataRow(5.0, 0.0, 0.0)]
    [DataRow(60.0, 40.0, 30.0)]
    [DataRow(40.0, -30.0, -20.0)]
    [DataRow(80.0, 100.0, -100.0)]
    public void Lab_MatchesTheFormulas(double lightness, double a, double b)
    {
        PdfColorSpace space = Read(PdfColorSpaceKind.Lab, D50)!;

        // The CIE inverse with kappa = 24389/27 and epsilon = 216/24389.
        double fy = (lightness + 16) / 116;
        double[] f = [fy + (a / 500), fy, fy - (b / 200)];
        double[] xyz = [.. f.Select((value, i) => s_d50[i] * (value * value * value > 216.0 / 24389 ? value * value * value : ((116 * value) - 16) * 27 / 24389))];
        AssertColor(Reference(xyz, s_d50), space.ToRgb([lightness, a, b]));
    }

    [TestMethod]
    public void Lab_HasARange()
    {
        PdfColorSpace space = Read(PdfColorSpaceKind.Lab, D50 + " /Range [-20 30 10 40]")!;
        double[] color = [120, -50, 0];
        space.Clamp(color);
        Assert.AreEqual("100 -20 10", string.Join(' ', color));
        Assert.AreEqual("0 0 10", string.Join(' ', space.CreateInitial()));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("/WhitePoint [0.9 1]")]
    [DataRow("/WhitePoint [0.9 0.9 0.9]")]
    [DataRow("/WhitePoint [0 1 0.9]")]
    [DataRow("/WhitePoint [0.9 1 -1]")]
    [DataRow("/WhitePoint [9 1 0.1]")]
    [DataRow(D50 + " /Gamma 0 /Range [1 0 0 1]")]
    [DataRow(D50 + " /Gamma [1 0 1] /Range [0 1]")]
    public void InvalidDictionaries_AreNoSpace(string entries)
    {
        if (!entries.Contains("[1 0 1]", StringComparison.Ordinal))
        {
            Assert.IsNull(Read(PdfColorSpaceKind.CalGray, entries));
        }

        Assert.IsNull(Read(PdfColorSpaceKind.CalRgb, entries));
        Assert.IsNull(Read(PdfColorSpaceKind.Lab, entries));
    }
}

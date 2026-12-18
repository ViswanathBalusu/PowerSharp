// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Xps.Tests.Writer;

/// <summary>
/// Tests of the number formatting of the XPS markup (T28.03.01, spec 28 section 6.8, FR-XPS-023): the rounding to 1/10,000 and 1/1,000,000, the
/// shape of the text and the bounds. The expected texts are worked out by hand from the rule (round half away from zero, no trailing zeros).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class XpsNumberFormatTests
{
    [TestMethod]
    [Requirement("FR-XPS-023")]
    public void Coordinate_RoundsToTenThousandths_WithoutTrailingZerosOrExponent()
    {
        Assert.AreEqual("0", XpsNumberFormat.Coordinate(0));
        Assert.AreEqual("1", XpsNumberFormat.Coordinate(1));
        Assert.AreEqual("12.3457", XpsNumberFormat.Coordinate(12.34567));
        Assert.AreEqual("12.3456", XpsNumberFormat.Coordinate(12.34564));
        Assert.AreEqual("0.5", XpsNumberFormat.Coordinate(0.5));
        Assert.AreEqual("0.0001", XpsNumberFormat.Coordinate(0.00005), "a tie goes away from zero");
        Assert.AreEqual("-0.0001", XpsNumberFormat.Coordinate(-0.00005), "a tie goes away from zero");
        Assert.AreEqual("0.0003", XpsNumberFormat.Coordinate(0.0003));
        Assert.AreEqual("100", XpsNumberFormat.Coordinate(100.00001));
        Assert.AreEqual("-3", XpsNumberFormat.Coordinate(-3.00004));
        Assert.AreEqual("1000000000", XpsNumberFormat.Coordinate(1e9));
        Assert.AreEqual("0.0001", XpsNumberFormat.Coordinate(1e-4), "no exponent for a small number");
    }

    [TestMethod]
    [Requirement("FR-XPS-023")]
    public void Coordinate_NeverWritesNegativeZero()
    {
        Assert.AreEqual("0", XpsNumberFormat.Coordinate(-0.0));
        Assert.AreEqual("0", XpsNumberFormat.Coordinate(-0.00001));
        Assert.AreEqual("0", XpsNumberFormat.Matrix(-1e-9));
    }

    [TestMethod]
    [Requirement("FR-XPS-021")]
    public void Matrix_RoundsToMillionths()
    {
        Assert.AreEqual("1.333333", XpsNumberFormat.Matrix(4.0 / 3.0));
        Assert.AreEqual("0", XpsNumberFormat.Matrix(1e-9));
        Assert.AreEqual("0.000001", XpsNumberFormat.Matrix(0.0000005), "a tie goes away from zero");
        Assert.AreEqual("100.123457", XpsNumberFormat.Matrix(100.123456789));
        Assert.AreEqual("-0.5", XpsNumberFormat.Matrix(-0.5));
        Assert.AreEqual("1", XpsNumberFormat.Matrix(1));
    }

    [TestMethod]
    [Requirement("FR-XPS-021")]
    public void MatrixOfSix_IsCommaSeparatedInTheOrderOfTheSchema()
    {
        Assert.AreEqual("1,0,0,1,10,20.5", XpsNumberFormat.Matrix(1, 0, 0, 1, 10, 20.5));
        Assert.AreEqual("0.5,-0.25,0.125,2,-7,0.333333", XpsNumberFormat.Matrix(0.5, -0.25, 0.125, 2, -7, 1.0 / 3.0));
    }

    [TestMethod]
    [Requirement("FR-XPS-031")]
    public void IsIdentity_IsDecidedOnTheWrittenText()
    {
        Assert.IsTrue(XpsNumberFormat.IsIdentity(1, 0, 0, 1, 0, 0));
        Assert.IsTrue(XpsNumberFormat.IsIdentity(1.0000004, 0.0000004, -0.0000004, 0.9999996, 0.0000001, -0.0000001), "differences below 1/1,000,000 vanish in the text");
        Assert.IsFalse(XpsNumberFormat.IsIdentity(1, 0, 0, 1, 0, 0.000001));
        Assert.IsFalse(XpsNumberFormat.IsIdentity(1, 0, 0, -1, 0, 0));
    }

    [TestMethod]
    [Requirement("FR-XPS-020")]
    public void Units_AreFourThirdsOfThePoints_AndPageSizesStayExact()
    {
        Assert.AreEqual("1280", XpsNumberFormat.Units(960));
        Assert.AreEqual("720", XpsNumberFormat.Units(540));
        Assert.AreEqual("793.7067", XpsNumberFormat.Units(595.28));
        Assert.AreEqual(FixedDocumentWriter.FormatXpsUnits(595.28), XpsNumberFormat.Units(595.28), "one conversion for the page and the document");
    }

    [TestMethod]
    [Requirement("FR-XPS-020")]
    public void RootTransform_IsTheLiteralOfTheSpec()
    {
        Assert.AreEqual("1.33333,0,0,1.33333,0,0", XpsNumberFormat.PointsToUnitsTransform);
    }

    [TestMethod]
    [Requirement("FR-XPS-023")]
    public void Values_ThatAreNotFiniteOrTooLarge_AreRefused()
    {
        foreach (double bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, 1.0000001e9, -1.0000001e9, double.MaxValue })
        {
            Assert.ThrowsExactly<ArgumentException>(() => XpsNumberFormat.Coordinate(bad), "coordinate " + bad);
            Assert.ThrowsExactly<ArgumentException>(() => XpsNumberFormat.Matrix(bad), "matrix " + bad);
            Assert.ThrowsExactly<ArgumentException>(() => XpsNumberFormat.Matrix(1, 0, 0, 1, bad, 0), "member " + bad);
        }
    }

    [TestMethod]
    [Requirement("FR-XPS-023")]
    public void Formatting_IgnoresTheCurrentCulture()
    {
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            var odd = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            odd.NumberFormat.NumberDecimalSeparator = ",";
            odd.NumberFormat.NegativeSign = "~";
            CultureInfo.CurrentCulture = odd;

            Assert.AreEqual("-12.3457", XpsNumberFormat.Coordinate(-12.34567));
            Assert.AreEqual("1.333333", XpsNumberFormat.Matrix(4.0 / 3.0));
            Assert.AreEqual("1,0,0,-1,0.5,0", XpsNumberFormat.Matrix(1, 0, 0, -1, 0.5, 0));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }
}

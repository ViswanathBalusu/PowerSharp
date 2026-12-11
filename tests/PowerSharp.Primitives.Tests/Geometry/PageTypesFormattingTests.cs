// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Geometry;

// Changes the current culture of the test thread (restored in finally), so the class runs alone.
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-087")]
public sealed class PageTypesFormattingTests
{
    [TestMethod]
    public void ToString_DefaultCulture_UsesInvariantFormat()
    {
        Assert.AreEqual("(1.5, -2)", new PointF(1.5f, -2f).ToString());
        Assert.AreEqual("720 x 540", new SizeF(720f, 540f).ToString());
        Assert.AreEqual("(10, 20, 300.25, 150)", new RectangleF(10f, 20f, 300.25f, 150f).ToString());
    }

    [TestMethod]
    public void ToString_CultureWithCommaDecimalSeparator_IsUnaffected()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        comma.NumberFormat.NumberDecimalSeparator = ",";
        comma.NumberFormat.NegativeSign = "~";
        try
        {
            CultureInfo.CurrentCulture = comma;

            Assert.AreEqual("(1.5, -2.25)", new PointF(1.5f, -2.25f).ToString());
            Assert.AreEqual("0.5 x -1.5", new SizeF(0.5f, -1.5f).ToString());
            Assert.AreEqual("(0.1, 0.2, 0.3, -0.4)", new RectangleF(0.1f, 0.2f, 0.3f, -0.4f).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [TestMethod]
    public void ToString_NonFiniteValues_UseInvariantNames()
    {
        Assert.AreEqual("(NaN, Infinity)", new PointF(float.NaN, float.PositiveInfinity).ToString());
        Assert.AreEqual("-Infinity x 1", new SizeF(float.NegativeInfinity, 1f).ToString());
    }

    [TestMethod]
    public void ToString_ShortestRoundTripDigits_ReparseToTheSameValue()
    {
        PointF point = new(0.1f + 0.2f, 1f / 3f);

        string text = point.ToString();
        string[] parts = text.Trim('(', ')').Split(", ");
        PointF parsed = new(
            float.Parse(parts[0], CultureInfo.InvariantCulture),
            float.Parse(parts[1], CultureInfo.InvariantCulture));

        Assert.AreEqual(point, parsed);
    }
}

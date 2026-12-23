// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Tests.Charts.Axes;

[TestClass]
public sealed class ValueTickLabelerTests
{
    [TestMethod]
    [DataRow("General", 0.5, 1.0, "0.5")]
    [DataRow("General", -1200.0, 1.0, "-1200")]
    [DataRow("\"$\"#,##0", 1500.0, 1.0, "$1,500")]
    [DataRow("0%", 0.25, 1.0, "25%")]
    [DataRow("yyyy\\-mm\\-dd", 45292.0, 1.0, "2024-01-01")]
    [DataRow("General", 2500000.0, 1e6, "2.5")]
    [DataRow("0.0", 2500000.0, 1e6, "2.5")]
    [DataRow("General", 4e6, 1e12, "0.000004")]
    public void GetLabel_Formats(string code, double value, double divisor, string expected)
    {
        Assert.AreEqual(expected, new ValueTickLabeler(code, date1904: false).GetLabel(value, divisor));
    }

    // The two date systems are 1,462 days apart.
    [TestMethod]
    public void GetLabel_Date1904_CountsFrom1904()
    {
        Assert.AreEqual("2024-01-01", new ValueTickLabeler("yyyy\\-mm\\-dd", date1904: true).GetLabel(45292 - 1462));
    }

    [TestMethod]
    [DataRow("0.00", false, "0.0", false, "0.00")]
    [DataRow("0.00", true, "0.0", false, "0.0")]
    [DataRow("0.00", true, null, false, "0.00")]
    [DataRow(null, true, null, false, "General")]
    [DataRow(null, true, "0.0", true, "0%")]
    [DataRow("0.00", false, "0.0", true, "0.00")]
    public void GetFormatCode_ChoosesTheSource(string? declared, bool isLinked, string? source, bool isPercent, string expected)
    {
        Assert.AreEqual(expected, ValueTickLabeler.GetFormatCode(declared, isLinked, source, isPercent));
    }

    [TestMethod]
    public void GetLabels_GivesOneForEachTick()
    {
        double[] ticks = [.. Enumerable.Range(0, 200).Select(static i => (double)i)];
        ChartTestDeck.AssertItems(string.Join('|', Enumerable.Range(0, 200)), new ValueTickLabeler("General", false).GetLabels(ticks, new AxisScale(0, 199, 1, 1)));
    }
}

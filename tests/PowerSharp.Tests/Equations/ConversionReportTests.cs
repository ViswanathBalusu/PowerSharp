// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Formats.Conversion;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations;

/// <summary>Tests of the losses of the LaTeX writer (T19.07.03, FR-MTH-124).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-124")]
public sealed class ConversionReportTests
{
    [TestMethod]
    public void ExactContent_HasNoLoss()
    {
        _ = MathConverter.ToLatexWithReport(MathConverter.ParseLatex(@"\frac{a}{b}", false), out MathConversionReport report);

        Assert.IsTrue(report.IsLossless);
        Assert.IsEmpty(report.Losses);
    }

    [TestMethod]
    public void LinearAndSkewedFractions_AreReportedOncePerKindWithTheirCount()
    {
        var zone = new MathZone();
        for (int i = 0; i < 2; i++)
        {
            var fraction = (MathFraction)((MathZone)MathConverter.ParseLatex(@"\frac{a}{b}", false)).Nodes[0].Clone();
            fraction.Kind = MathFractionKind.Linear;
            zone.Add(fraction);
        }

        string latex = MathConverter.ToLatexWithReport(zone, out MathConversionReport report);

        Assert.AreEqual("{a}/{b}{a}/{b}", latex);
        ConversionLoss loss = Assert.ContainsSingle(report.Losses);
        Assert.AreEqual("PS1909", loss.Code);
        Assert.AreEqual(ConversionLossKind.Approximated, loss.Kind);
        Assert.AreEqual(2, loss.Occurrences);
        Assert.AreEqual("linear fraction", loss.Feature);
    }

    [TestMethod]
    public void ManualBreak_IsReportedAsDropped()
    {
        var run = new MathRun("x");
        run.Properties.Literal = true;
        var zone = new MathZone();
        zone.Add(run);

        _ = MathConverter.ToLatexWithReport(zone, out MathConversionReport report);

        Assert.AreEqual(ConversionLossKind.Dropped, Assert.ContainsSingle(report.Losses).Kind);
    }
}

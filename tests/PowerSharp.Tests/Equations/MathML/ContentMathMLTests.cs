// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Formats.Conversion;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations.MathML;

/// <summary>Tests that content MathML is ignored with a conversion warning (T19.10.03, FR-MTH-145).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-145")]
public sealed class ContentMathMLTests
{
    [TestMethod]
    public void ContentMarkup_IsLeftOutWithAWarning()
    {
        MathContent content = MathConverter.ParseMathMLWithReport("<math><apply><plus/><ci>a</ci><ci>b</ci></apply><mi>x</mi></math>", out MathConversionReport report);

        Assert.AreEqual("x", MathConverter.ToLatex(content));
        ConversionLoss loss = Assert.ContainsSingle(report.Losses);
        Assert.AreEqual("PS1909", loss.Code);
        Assert.AreEqual("content MathML", loss.Feature);
        Assert.AreEqual(ConversionLossKind.Dropped, loss.Kind);
    }

    [TestMethod]
    public void ContentAnnotationOfSemantics_IsIgnored()
    {
        MathContent content = MathConverter.ParseMathMLWithReport(
            "<math><semantics><mi>x</mi><annotation-xml encoding=\"MathML-Content\"><ci>x</ci></annotation-xml></semantics></math>",
            out MathConversionReport report);

        Assert.AreEqual("x", MathConverter.ToLatex(content));
        Assert.IsTrue(report.IsLossless);
    }
}

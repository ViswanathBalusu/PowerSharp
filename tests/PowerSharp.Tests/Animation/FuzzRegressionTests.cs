// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Animation.Formulas;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>
/// Inputs at the edges of the parsers of animations (T20.27.05, FR-ANI-812). A finding of the nightly campaign goes to <c>fuzz/regressions/&lt;target&gt;</c>, which <c>tests/PowerSharp.Conformance/Fuzz/FuzzRegressionTests.cs</c> runs again;
/// here are the small inputs whose answer is known, so that it is checked too.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-ANI-009")]
[Requirement("FR-ANI-812")]
public sealed class FuzzRegressionTests
{
    [TestMethod]
    [DataRow("")]
    [DataRow("(")]
    [DataRow("wipe(")]
    [DataRow("wipe(left")]
    [DataRow(";")]
    [DataRow("wipe(left))")]
    [DataRow("\0")]
    [DataRow("wheel(99999999999999999999)")]
    public void AFilter_IsParsedOrRefusedWithAPosition(string text)
    {
        if (FilterSpec.TryParse(text, out FilterSpec? filter, out FilterParseError error))
        {
            Assert.AreEqual(text, filter.RawText);
            Assert.AreEqual(filter.ToCanonicalString(), FilterSpec.Parse(filter.ToCanonicalString()).ToCanonicalString());
        }
        else
        {
            Assert.IsInRange(0, text.Length, error.Position);
        }
    }

    [TestMethod]
    [DataRow("M")]
    [DataRow("M 0")]
    [DataRow("M 1e999 0")]
    [DataRow("M 0 0 C 1 1 1 1 1")]
    [DataRow("M 0 0 L nan inf")]
    public void ADamagedPath_IsRefused(string text)
    {
        Assert.IsFalse(MotionPath.TryParse(text, out _));
    }

    [TestMethod]
    public void AFormula_ThatIsNestedTooDeeply_IsRefusedAtItsLimit()
    {
        string text = new string('(', 100_000) + "1" + new string(')', 100_000);

        Assert.IsFalse(AnimationFormula.TryParse(text, int.MaxValue, 64, out _, out FormulaParseError error));
        Assert.IsTrue(error.IsLimitExceeded);
    }

    [TestMethod]
    public void APathWithTooManyPoints_IsRefusedAtItsLimit()
    {
        string text = "M 0 0" + string.Concat(Enumerable.Repeat(" L 1 1", 100));

        Assert.IsFalse(MotionPath.TryParse(text, 50, out _, out MotionPathParseError error));
        Assert.IsTrue(error.IsLimitExceeded);
    }
}

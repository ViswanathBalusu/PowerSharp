// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations.UnicodeMath;

/// <summary>
/// Tests of the UnicodeMath import (T19.10.04, FR-MTH-161): the structures that the build-up rules of UTN #28 make. The expected values are
/// canonical LaTeX. The examples of the note are read in <see cref="Utn28ExampleTests"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-161")]
public sealed class UnicodeMathImportTests
{
    [TestMethod]
    [DataRow("a/b", @"\frac{a}{b}")]
    [DataRow("(a+c)/d", @"\frac{a+c}{d}")]
    [DataRow("a/b/c", @"\frac{\frac{a}{b}}{c}")]
    [DataRow("a_1^2+x", @"a_{1}^{2}+x")]
    [DataRow("a^2_1", @"a_{1}^{2}")]
    [DataRow("2 n^2", @"2n^{2}")]
    [DataRow("2n^2", @"{2n}^{2}")]
    [DataRow("x^-1", @"x^{-1}")]
    [DataRow("√(n&x+1)", @"\sqrt[n]{x+1}")]
    [DataRow("∑_(k=0)^n k", @"\sum_{k=0}^{n}{k}")]
    [DataRow("(■(1&0@0&1))", @"\left(\begin{matrix}1&0\\0&1\end{matrix}\right)")]
    [DataRow("sin⁡x", @"\sin{x}")]
    [DataRow("|x|", @"\left|x\right|")]
    public void BuildUp_MakesTheStructures(string text, string latex)
    {
        Assert.AreEqual(latex, MathConverter.ToLatex(MathConverter.ParseUnicodeMath(text, display: false)));
    }

    [TestMethod]
    public void UnpairedBar_IsAnOrdinaryCharacter()
    {
        var zone = (MathZone)MathConverter.ParseUnicodeMath("P(A|B)", display: false);

        var delimiter = (MathDelimiter)zone.Nodes[1];
        Assert.AreEqual("A|B", ((MathRun)delimiter.Arguments[0].Nodes[0]).Text);
    }

    [TestMethod]
    [DataRow("(a", "PSA1901")]
    [DataRow("a)", "PSA1901")]
    [DataRow("\"a", "PSA1901")]
    [DataRow("■a", "PSA1901")]
    [DataRow("a\u000Fb", "PSA1901")]
    public void UnbalancedInput_IsASyntaxError(string text, string code)
    {
        Assert.AreEqual(code, Assert.ThrowsExactly<MathParseException>(() => MathConverter.ParseUnicodeMath(text, display: false)).Code.Value);
    }

    [TestMethod]
    [DataRow("(")]
    [DataRow("√")]
    [DataRow("a_")]
    [DataRow("a/")]
    public void DeepNesting_IsLimited(string unit)
    {
        string text = string.Concat(Enumerable.Repeat(unit, 5000)) + "x";

        MathParseException error = Assert.ThrowsExactly<MathParseException>(() => MathConverter.ParseUnicodeMath(text, display: false));

        Assert.AreEqual("PSA1906", error.Code.Value);
    }

    [TestMethod]
    public void LoneSurrogate_IsASyntaxError_AndLineEndsAreSpaces()
    {
        // Built here: an attribute argument cannot carry a lone surrogate.
        string lone = new('\uD835', 1);

        Assert.AreEqual("PSA1901", Assert.ThrowsExactly<MathParseException>(() => MathConverter.ParseUnicodeMath(lone, display: false)).Code.Value);
        Assert.AreEqual(@"a+b", MathConverter.ToLatex(MathConverter.ParseUnicodeMath("a\n+\u2028b", display: false)));
    }

    [TestMethod]
    public void FromUnicodeMath_MakesADisplayItem()
    {
        var item = MathItem.FromUnicodeMath("a/b", display: true);

        Assert.IsTrue(item.IsDisplay);
        Assert.AreEqual("a/b", item.ToUnicodeMath());
    }
}

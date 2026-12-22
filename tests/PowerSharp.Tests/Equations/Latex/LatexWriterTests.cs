// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations.Latex;

/// <summary>Tests of the canonical LaTeX writer (T19.07.01): the output rules of chapter 19 section 6.4, with the expected text written from them.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-122")]
public sealed class LatexWriterTests
{
    [TestMethod]
    [DataRow(@"a+b", @"a+b")]
    [DataRow(@"\frac12", @"\frac{1}{2}")]
    [DataRow(@"x^2", @"x^{2}")]
    [DataRow(@"x_i^2", @"x_{i}^{2}")]
    [DataRow(@"f'", @"f^{\prime}")]
    [DataRow(@"\sqrt 2", @"\sqrt{2}")]
    [DataRow(@"\sqrt[3]{x}", @"\sqrt[3]{x}")]
    [DataRow(@"\sum_{i=1}^n i", @"\sum_{i=1}^{n}{i}")]
    [DataRow(@"\int\limits_0^1 f", @"\int\limits_{0}^{1}{f}")]
    [DataRow(@"\left(x\right]", @"\left(x\right]")]
    [DataRow(@"\left.x\right\rangle", @"\left.x\right\rangle")]
    [DataRow(@"\left\{a\middle|b\right\}", @"\left\{a\middle|b\right\}")]
    [DataRow(@"\binom nk", @"\binom{n}{k}")]
    [DataRow(@"\sin x", @"\sin{x}")]
    [DataRow(@"\sin^2 x", @"\sin^{2}{x}")]
    [DataRow(@"\lim_{x\to 0} f", @"\lim_{x\rightarrow0}{f}")]
    [DataRow(@"\operatorname{tr} A", @"\operatorname{tr}{A}")]
    [DataRow(@"\hat x + \vec{y}", @"\hat{x}+\vec{y}")]
    [DataRow(@"\overline{ab}\underline{c}", @"\overline{ab}\underline{c}")]
    [DataRow(@"\underbrace{a}_{t}", @"\underbrace{a}_{t}")]
    [DataRow(@"\xrightarrow[b]{a}", @"\xrightarrow[b]{a}")]
    [DataRow(@"\begin{pmatrix}1&2\\3&4\end{pmatrix}", @"\left(\begin{matrix}1&2\\3&4\end{matrix}\right)")]
    [DataRow(@"\begin{array}{lr}a&b\end{array}", @"\begin{array}{lr}a&b\end{array}")]
    [DataRow(@"\begin{aligned}a&=b\\c&=d\end{aligned}", @"\begin{aligned}a&=b\\c&=d\end{aligned}")]
    [DataRow(@"\begin{gathered}a\\b\end{gathered}", @"\begin{gathered}a\\b\end{gathered}")]
    [DataRow(@"\boxed{x}\cancel{y}\bcancel{z}\xcancel{w}", @"\boxed{x}\cancel{y}\bcancel{z}\xcancel{w}")]
    [DataRow(@"\phantom{x}\hphantom{y}\vphantom{z}\smash{a}\smash[t]{b}", @"\phantom{x}\hphantom{y}\vphantom{z}\smash{a}\smash[t]{b}")]
    [DataRow(@"a\,b\:c\;d\quad e", @"a\,b\:c\;d\quad e")]
    [DataRow(@"{}_2^3 x", @"{}_{2}^{3}{x}")]
    public void ToLatex_WritesTheCanonicalForm(string source, string expected)
    {
        Assert.AreEqual(expected, MathConverter.ToLatex(MathConverter.ParseLatex(source, false)));
    }

    [TestMethod]
    public void WithoutAlwaysBrace_SingleTokensAreBare()
    {
        MathContent content = MathConverter.ParseLatex(@"\frac12+x^{\alpha}+y^{10}", false);

        Assert.AreEqual(@"\frac12+x^\alpha+y^{10}", MathConverter.ToLatex(content, new LatexWriteOptions(AlwaysBrace: false)));
    }

    [TestMethod]
    public void UseUnicodeSymbols_KeepsTheCharacters()
    {
        MathContent content = MathConverter.ParseLatex(@"\alpha\le\infty", false);

        Assert.AreEqual(@"\alpha\leq\infty", MathConverter.ToLatex(content));
        Assert.AreEqual("\u03B1\u2264\u221E", MathConverter.ToLatex(content, new LatexWriteOptions(UseUnicodeSymbols: true)));
    }

    [TestMethod]
    public void DisplayMath_IsOneLine_AndAZoneEach()
    {
        string latex = MathConverter.ToLatex(MathConverter.ParseLatex("a\n+\nb", true));

        Assert.AreEqual("a+b", latex);
    }

    [TestMethod]
    public void MathItem_RoundTripsThroughItsFacade()
    {
        var item = MathItem.FromLatex(@"E=mc^2", display: true);

        Assert.IsTrue(item.IsDisplay);
        Assert.AreEqual("E=mc^{2}", item.ToLatex());
    }

    [TestMethod]
    public void Options_AreChecked()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LatexReadOptions(MaxLength: 0));
        Assert.ThrowsExactly<MathParseException>(() => MathConverter.ParseLatex("abc", false, new LatexReadOptions(MaxLength: 2)));
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations.MathML;

/// <summary>Tests of the two MathML profiles and the LaTeX annotation (T19.09.03, FR-MTH-141, FR-MTH-142, FR-MTH-143).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-141")]
[Requirement("FR-MTH-142")]
[Requirement("FR-MTH-143")]
public sealed class MathMLProfileTests
{
    private const string Root = "<math xmlns=\"http://www.w3.org/1998/Math/MathML\" display=\"inline\">";

    private static readonly MathMLWriteOptions s_full = new(MathMLProfile.Full, IncludeLatexAnnotation: false);

    private static string Full(MathNode node)
    {
        var zone = new MathZone();
        zone.Add(node);
        return MathConverter.ToMathML(zone, s_full);
    }

    private static MathNode Parse(string latex)
    {
        return ((MathZone)MathConverter.ParseLatex(latex, false)).Nodes[0].Clone();
    }

    [TestMethod]
    public void ByDefault_TheContentIsInSemanticsWithTheLatex()
    {
        var item = MathItem.FromLatex("a<b");

        Assert.AreEqual(
            Root + "<semantics><mrow><mi>a</mi><mo>&lt;</mo><mi>b</mi></mrow><annotation encoding=\"application/x-tex\">a&lt;b</annotation></semantics></math>",
            item.ToMathML());
    }

    [TestMethod]
    public void Display_FollowsTheKindOfTheContent_UnlessSwitchedOff()
    {
        var item = MathItem.FromLatex("x", display: true);

        Assert.Contains("display=\"block\"", item.ToMathML());
        Assert.Contains("display=\"inline\"", item.ToMathML(new MathMLWriteOptions(Display: false)));
    }

    [TestMethod]
    public void SkewedAndLinearFractions_AreBevelled()
    {
        var fraction = (MathFraction)Parse(@"\frac{a}{b}");
        fraction.Kind = MathFractionKind.Skewed;

        Assert.AreEqual(Root + "<mfrac bevelled=\"true\"><mi>a</mi><mi>b</mi></mfrac></math>", Full(fraction));
    }

    [TestMethod]
    public void BorderBoxes_AreMenclose()
    {
        Assert.AreEqual(Root + "<menclose notation=\"box\"><mi>x</mi></menclose></math>", Full(Parse(@"\boxed{x}")));
        Assert.AreEqual(Root + "<menclose notation=\"updiagonalstrike downdiagonalstrike\"><mi>x</mi></menclose></math>", Full(Parse(@"\xcancel{x}")));
    }

    [TestMethod]
    public void AlignedColumns_UseColumnAlign()
    {
        Assert.AreEqual(
            Root + "<mtable columnalign=\"left right\"><mtr><mtd><mi>a</mi></mtd><mtd><mi>b</mi></mtd></mtr></mtable></math>",
            Full(Parse(@"\begin{array}{lr}a&b\end{array}")));
    }

    [TestMethod]
    public void EquationArrays_UseAlignmentGroups()
    {
        Assert.AreEqual(
            Root + "<mtable><mtr><mtd><maligngroup /><mi>a</mi><maligngroup /><mo>=</mo><mi>b</mi></mtd></mtr></mtable></math>",
            Full(Parse(@"\begin{aligned}a&=b\end{aligned}")));
    }
}

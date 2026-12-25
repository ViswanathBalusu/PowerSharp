// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations.MathML;

/// <summary>
/// MathML goldens of every structure (T19.09.04, FR-MTH-140), written from the mapping of chapter 19 section 6.5.1, and a check of the
/// output against the elements of MathML Core and the number of children that MathML Core gives the layout elements.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-140")]
[Requirement("FR-MTH-143")]
public sealed class MathMLGoldenTests
{
    private const string Ns = "http://www.w3.org/1998/Math/MathML";

    // The elements of MathML Core (https://www.w3.org/TR/mathml-core/).
    private static readonly string[] s_core =
    [
        "math", "merror", "mfrac", "mi", "mmultiscripts", "mn", "mo", "mover", "mpadded", "mphantom", "mprescripts", "mroot", "mrow", "ms",
        "mspace", "msqrt", "mstyle", "msub", "msubsup", "msup", "mtable", "mtd", "mtext", "mtr", "munder", "munderover", "semantics",
        "annotation", "annotation-xml", "maction",
    ];

    private static readonly Dictionary<string, int> s_arity = new(StringComparer.Ordinal)
    {
        ["mfrac"] = 2,
        ["mroot"] = 2,
        ["msub"] = 2,
        ["msup"] = 2,
        ["msubsup"] = 3,
        ["munder"] = 2,
        ["mover"] = 2,
        ["munderover"] = 3,
    };

    [TestMethod]
    [DataRow(@"\frac{a}{2}", "<mfrac><mi>a</mi><mn>2</mn></mfrac>")]
    [DataRow(@"\binom{n}{k}", "<mrow><mo fence=\"true\" stretchy=\"true\" symmetric=\"true\">(</mo><mfrac linethickness=\"0\"><mi>n</mi><mi>k</mi></mfrac><mo fence=\"true\" stretchy=\"true\" symmetric=\"true\">)</mo></mrow>")]
    [DataRow(@"\sqrt{x}", "<msqrt><mi>x</mi></msqrt>")]
    [DataRow(@"\sqrt[3]{x}", "<mroot><mi>x</mi><mn>3</mn></mroot>")]
    [DataRow(@"x_i", "<msub><mi>x</mi><mi>i</mi></msub>")]
    [DataRow(@"x^2", "<msup><mi>x</mi><mn>2</mn></msup>")]
    [DataRow(@"x_i^2", "<msubsup><mi>x</mi><mi>i</mi><mn>2</mn></msubsup>")]
    [DataRow(@"{}_a^b x", "<mmultiscripts><mi>x</mi><mprescripts /><mi>a</mi><mi>b</mi></mmultiscripts>")]
    [DataRow(@"\sum_{i}^{n}{i}", "<mrow><munderover><mo largeop=\"true\" movablelimits=\"false\">\u2211</mo><mi>i</mi><mi>n</mi></munderover><mrow><mi>i</mi></mrow></mrow>")]
    [DataRow(@"\int_{0}{x}", "<mrow><msub><mo largeop=\"true\" movablelimits=\"false\">\u222B</mo><mn>0</mn></msub><mrow><mi>x</mi></mrow></mrow>")]
    [DataRow(@"\overline{a}", "<mover><mi>a</mi><mo>\u203E</mo></mover>")]
    [DataRow(@"\underline{a}", "<munder><mi>a</mi><mo>_</mo></munder>")]
    [DataRow(@"\underbrace{a}_{t}", "<munder><munder><mi>a</mi><mo stretchy=\"true\">\u23DF</mo></munder><mi>t</mi></munder>")]
    [DataRow(@"\overset{a}{b}", "<mover><mi>b</mi><mi>a</mi></mover>")]
    [DataRow(@"\begin{matrix}1&2\end{matrix}", "<mtable><mtr><mtd><mn>1</mn></mtd><mtd><mn>2</mn></mtd></mtr></mtable>")]
    [DataRow(@"\begin{array}{lr}1&2\end{array}", "<mtable><mtr><mtd style=\"text-align:left\"><mn>1</mn></mtd><mtd style=\"text-align:right\"><mn>2</mn></mtd></mtr></mtable>")]
    [DataRow(@"\sin x", "<mrow><mi>sin</mi><mo>\u2061</mo><mi>x</mi></mrow>")]
    [DataRow(@"\boxed{x}", "<mrow style=\"border:0.05em solid\"><mi>x</mi></mrow>")]
    [DataRow(@"\phantom{x}", "<mphantom><mi>x</mi></mphantom>")]
    [DataRow(@"a\,b", "<mi>a</mi><mspace width=\"0.1667em\" /><mi>b</mi>")]
    [DataRow(@"\text{if }", "<mtext>if </mtext>")]
    public void Core_MatchesTheGolden_AndIsCoreMathML(string latex, string body)
    {
        string mathml = MathConverter.ToMathML(MathConverter.ParseLatex(latex, false), new MathMLWriteOptions(IncludeLatexAnnotation: false));

        Assert.AreEqual("<math xmlns=\"" + Ns + "\" display=\"inline\">" + body + "</math>", mathml);
        AssertIsCore(mathml);
    }

    [TestMethod]
    public void EveryStructure_IsValidCore_WithTheAnnotation()
    {
        const string Latex = @"\begin{aligned}a&=\left[\frac{\hat{x}}{\sqrt{2}}\middle|\vec{y}\right]\\ b&=\lim_{n\to\infty}\cancel{q}+\smash{r}+\vphantom{s}+\xrightarrow[u]{v}\end{aligned}";

        string mathml = MathConverter.ToMathML(MathConverter.ParseLatex(Latex, true));

        AssertIsCore(mathml);
        Assert.AreEqual(mathml, MathConverter.ToMathML(MathConverter.ParseLatex(Latex, true)));
    }

    private static void AssertIsCore(string mathml)
    {
        XElement root = XDocument.Parse(mathml).Root!;
        Assert.AreEqual(XName.Get("math", Ns), root.Name);
        foreach (XElement element in root.DescendantsAndSelf())
        {
            string name = element.Name.LocalName;
            Assert.AreEqual(Ns, element.Name.NamespaceName);
            Assert.Contains(name, s_core);
            if (s_arity.TryGetValue(name, out int children))
            {
                Assert.HasCount(children, element.Elements(), name);
            }

            if (name is "mtable")
            {
                Assert.IsTrue(element.Elements().All(static e => e.Name.LocalName == "mtr"), "mtable holds rows.");
            }

            if (name is "mtr")
            {
                Assert.IsTrue(element.Elements().All(static e => e.Name.LocalName == "mtd"), "mtr holds cells.");
            }

            if (name is "mi" or "mn" or "mo" or "mtext" or "mspace" or "annotation")
            {
                Assert.IsFalse(element.HasElements, name + " is a token.");
            }
        }
    }
}

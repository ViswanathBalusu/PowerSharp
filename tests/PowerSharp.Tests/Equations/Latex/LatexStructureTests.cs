// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Equations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations.Latex;

/// <summary>
/// Tests of the structure mapper of the LaTeX reader (T19.06.02, FR-MTH-110, FR-MTH-118, FR-MTH-119): scripts, primes, prescripts, fractions,
/// binomials, radicals, large operators with their limits and body, functions and <c>\operatorname</c> against OMML goldens written from the
/// table of chapter 19 section 6.3 (ECMA-376-1 section 22.1), and the nesting limit of the model as PSA1906.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-110")]
[Requirement("FR-MTH-118")]
[Requirement("FR-MTH-119")]
public sealed class LatexStructureTests
{
    // ---- Helpers: the expected OMML is composed here from the schema, not taken from the mapper ----

    private static string R(string text)
    {
        return "<m:r><m:t>" + text + "</m:t></m:r>";
    }

    private static string Tag(string name, string content = "")
    {
        return content.Length == 0 ? "<" + name + "/>" : "<" + name + ">" + content + "</" + name + ">";
    }

    private static string Zone(string content = "")
    {
        return "<m:oMath>" + content + "</m:oMath>";
    }

    private static string Value(string name, string value)
    {
        return "<" + name + " m:val=\"" + value + "\"/>";
    }

    private static string Fraction(string numerator, string denominator, string? type = null)
    {
        string properties = type is null ? string.Empty : Tag("m:fPr", Value("m:type", type));
        return Tag("m:f", properties + Tag("m:num", numerator) + Tag("m:den", denominator));
    }

    private static string Sup(string @base, string superscript)
    {
        return Tag("m:sSup", Tag("m:e", @base) + Tag("m:sup", superscript));
    }

    private static string Sub(string @base, string subscript)
    {
        return Tag("m:sSub", Tag("m:e", @base) + Tag("m:sub", subscript));
    }

    private static string SubSup(string @base, string subscript, string superscript)
    {
        return Tag("m:sSubSup", Tag("m:e", @base) + Tag("m:sub", subscript) + Tag("m:sup", superscript));
    }

    private static string Nary(string character, string? lower, string? upper, string body, string? limitLocation = null)
    {
        string properties = Value("m:chr", character)
            + (limitLocation is null ? string.Empty : Value("m:limLoc", limitLocation))
            + (lower is null ? Value("m:subHide", "1") : string.Empty)
            + (upper is null ? Value("m:supHide", "1") : string.Empty);
        return Tag("m:nary", Tag("m:naryPr", properties) + Tag("m:sub", lower ?? string.Empty) + Tag("m:sup", upper ?? string.Empty) + Tag("m:e", body));
    }

    private static string Function(string name, string argument = "")
    {
        return Tag("m:func", Tag("m:fName", name) + Tag("m:e", argument));
    }

    private static string LimitBelow(string @base, string limit)
    {
        return Tag("m:limLow", Tag("m:e", @base) + Tag("m:lim", limit));
    }

    private static string LimitAbove(string @base, string limit)
    {
        return Tag("m:limUpp", Tag("m:e", @base) + Tag("m:lim", limit));
    }

    private static string Delimiters(string open, string close, string content)
    {
        return Tag("m:d", Tag("m:dPr", Value("m:begChr", open) + Value("m:endChr", close)) + Tag("m:e", content));
    }

    private static MathZone Map(string latex, bool allowUnknown = false, DiagnosticsReporter? reporter = null)
    {
        return LatexStructureMapper.Map(LatexParser.Parse(latex, allowUnknown, reporter: reporter), latex, reporter);
    }

    private static string Omml(string latex, bool allowUnknown = false)
    {
        return MathOmmlSketch.Write(Map(latex, allowUnknown));
    }

    private static void Check(string latex, string expectedContent)
    {
        Assert.AreEqual(Zone(expectedContent), Omml(latex), latex);
    }

    private static MathParseException Fails(string latex, bool allowUnknown = false)
    {
        return Assert.Throws<MathParseException>(() => Map(latex, allowUnknown));
    }

    // ---- Runs ----

    [TestMethod]
    public void Characters_AreGatheredIntoOneRun()
    {
        Check(string.Empty, string.Empty);
        Check("x+1", R("x+1"));
        Check("a b  c", R("abc"));
        Check("{ab}c{d}", R("abcd"));
        Check(@"\alpha\leq\beta", R("\u03B1\u2264\u03B2"));
        Check("x~y", R("x\u00A0y"));
        Check("\u00E9\u2211\U0001D465", R("\u00E9\u2211\U0001D465"));
    }

    [TestMethod]
    public void UnknownCommand_WithTheOption_IsNormalText()
    {
        Assert.AreEqual(
            Zone(R("x") + "<m:r><m:rPr><m:nor m:val=\"1\"/></m:rPr><m:t>\\foo</m:t></m:r>" + R("y")),
            Omml(@"x\foo y", allowUnknown: true));
    }

    [TestMethod]
    public void CharactersThatMathTextCannotHold_Fail_WithPSA1901()
    {
        foreach (int codePoint in new[] { 0x2028, 0x2029, 0xFFFE, 0xFFFF })
        {
            string latex = "a" + (char)codePoint + "b";

            MathParseException error = Assert.Throws<MathParseException>(() => Map(latex));

            Assert.AreEqual(LatexErrorCodes.Syntax, error.Code, latex);
        }
    }

    // ---- Scripts and primes ----

    [TestMethod]
    public void Scripts_MapToSubscriptSuperscriptAndBoth()
    {
        Check("x^a", Sup(R("x"), R("a")));
        Check("x_a", Sub(R("x"), R("a")));
        Check("x_a^b", SubSup(R("x"), R("a"), R("b")));
        Check("x^b_a", SubSup(R("x"), R("a"), R("b")));
        Check("x^{ab}", Sup(R("x"), R("ab")));
        Check("{x+y}^2", Sup(R("x+y"), R("2")));
        Check("x^{y^z}", Sup(R("x"), Sup(R("y"), R("z"))));
        Check("x_{}", Sub(R("x"), string.Empty));
        Check("ab^2", R("a") + Sup(R("b"), R("2")));
        Check("^2", Tag("m:sSup", Tag("m:e") + Tag("m:sup", R("2"))));
    }

    [TestMethod]
    public void Primes_MapToSuperscriptsWithThePrimeCharacters()
    {
        Check("x'", Sup(R("x"), R("\u2032")));
        Check("x''", Sup(R("x"), R("\u2033")));
        Check("x'''", Sup(R("x"), R("\u2034")));
        Check("x''''", Sup(R("x"), R("\u2057")));
        Check("x'''''", Sup(R("x"), R("\u2057\u2032")));
        Check("f'_1", SubSup(R("f"), R("1"), R("\u2032")));
        Check("f'^2", Sup(R("f"), R("\u20322")));
        Check("f'^{n}_1", SubSup(R("f"), R("1"), R("\u2032n")));
    }

    [TestMethod]
    public void Prescripts_MapToPreSubSuperscript()
    {
        string expected = Tag("m:sPre", Tag("m:sub", R("a")) + Tag("m:sup", R("b")) + Tag("m:e", R("x")));
        Check("{}_a^b x", expected);
        Check("{}^b_a x", expected);
        Check(@"\prescript{b}{a}{x}", expected);
        Check("{}^{14}C", Tag("m:sPre", Tag("m:sub") + Tag("m:sup", R("14")) + Tag("m:e", R("C"))));
        Check("{}_a x_1", Tag("m:sPre", Tag("m:sub", R("a")) + Tag("m:sup") + Tag("m:e", Sub(R("x"), R("1")))));
        Check("y{}_a", R("y") + Tag("m:sSub", Tag("m:e") + Tag("m:sub", R("a"))));
    }

    [TestMethod]
    public void LimitsModifier_OnAnOrdinaryAtom_IsDroppedWithAWarning()
    {
        var mapper = new LatexStructureMapper(@"x\limits^2");
        MathZone zone = mapper.MapFormula(LatexParser.Parse(@"x\limits^2"));

        Assert.AreEqual(Zone(Sup(R("x"), R("2"))), MathOmmlSketch.Write(zone));
        LatexMappingWarning warning = mapper.Warnings.Single();
        Assert.AreEqual(0, warning.Position);
        Assert.AreEqual(10, warning.Length);
    }

    // ---- Fractions and binomials ----

    [TestMethod]
    public void Fractions_MapToFractionsWithABar()
    {
        string expected = Fraction(R("a"), R("b"));
        Check(@"\frac{a}{b}", expected);
        Check(@"\dfrac{a}{b}", expected);
        Check(@"\tfrac{a}{b}", expected);
        Check(@"\cfrac{a}{b}", expected);
        Check(@"\frac ab", expected);
        Check(@"\frac12", Fraction(R("1"), R("2")));
        Check(@"\frac{a+1}{\frac{b}{c}}", Fraction(R("a+1"), Fraction(R("b"), R("c"))));
        Check(@"\frac{}{x}", Fraction(string.Empty, R("x")));
    }

    [TestMethod]
    public void ContinuedFraction_DropsItsAlignmentWithAWarning()
    {
        var mapper = new LatexStructureMapper(@"\cfrac[l]{a}{b}");
        MathZone zone = mapper.MapFormula(LatexParser.Parse(@"\cfrac[l]{a}{b}"));

        Assert.AreEqual(Zone(Fraction(R("a"), R("b"))), MathOmmlSketch.Write(zone));
        Assert.AreEqual(0, mapper.Warnings.Single().Position);
    }

    [TestMethod]
    public void SlashedFraction_IsSkewed()
    {
        Check(@"\sfrac{a}{b}", Fraction(R("a"), R("b"), "skw"));
    }

    [TestMethod]
    public void Binomials_MapToParenthesesAroundAFractionWithoutABar()
    {
        string expected = Delimiters("(", ")", Fraction(R("n"), R("k"), "noBar"));
        Check(@"\binom{n}{k}", expected);
        Check(@"\dbinom{n}{k}", expected);
        Check(@"\tbinom{n}{k}", expected);
        Check(@"\binom nk", expected);
    }

    [TestMethod]
    public void Genfrac_MapsDelimitersAndThickness()
    {
        Check(@"\genfrac{}{}{0pt}{}{a}{b}", Fraction(R("a"), R("b"), "noBar"));
        Check(@"\genfrac{}{}{0.0pt}{}{a}{b}", Fraction(R("a"), R("b"), "noBar"));
        Check(@"\genfrac{}{}{}{}{a}{b}", Fraction(R("a"), R("b")));
        Check(@"\genfrac{}{}{1pt}{}{a}{b}", Fraction(R("a"), R("b")));
        Check(@"\genfrac{}{}{0.4pt}{}{a}{b}", Fraction(R("a"), R("b")));
        Check(@"\genfrac{[}{]}{0pt}{}{a}{b}", Delimiters("[", "]", Fraction(R("a"), R("b"), "noBar")));
        Check(@"\genfrac{\langle}{)}{1pt}{}{a}{b}", Delimiters("\u27E8", ")", Fraction(R("a"), R("b"))));
    }

    [TestMethod]
    public void Genfrac_StyleIsDroppedWithAWarning_AndBadDelimitersFail()
    {
        var mapper = new LatexStructureMapper(@"\genfrac{}{}{}{0}{a}{b}");
        MathZone zone = mapper.MapFormula(LatexParser.Parse(@"\genfrac{}{}{}{0}{a}{b}"));

        Assert.AreEqual(Zone(Fraction(R("a"), R("b"))), MathOmmlSketch.Write(zone));
        Assert.HasCount(1, mapper.Warnings);
        Assert.AreEqual(LatexErrorCodes.Syntax, Fails(@"\genfrac{ab}{}{}{}{a}{b}").Code);
    }

    // ---- Radicals ----

    [TestMethod]
    public void Radicals_HideTheDegreeUnlessOneIsGiven()
    {
        Check(@"\sqrt{a}", Tag("m:rad", Tag("m:radPr", Value("m:degHide", "1")) + Tag("m:deg") + Tag("m:e", R("a"))));
        Check(@"\sqrt a", Tag("m:rad", Tag("m:radPr", Value("m:degHide", "1")) + Tag("m:deg") + Tag("m:e", R("a"))));
        Check(@"\sqrt[]{a}", Tag("m:rad", Tag("m:radPr", Value("m:degHide", "1")) + Tag("m:deg") + Tag("m:e", R("a"))));
        Check(@"\sqrt[3]{a}", Tag("m:rad", Tag("m:deg", R("3")) + Tag("m:e", R("a"))));
        Check(@"\sqrt[n+1]{\sqrt x}", Tag("m:rad", Tag("m:deg", R("n+1")) + Tag("m:e", Tag("m:rad", Tag("m:radPr", Value("m:degHide", "1")) + Tag("m:deg") + Tag("m:e", R("x"))))));
    }

    // ---- Large operators ----

    [TestMethod]
    [DataRow(@"\sum", "\u2211")]
    [DataRow(@"\prod", "\u220F")]
    [DataRow(@"\coprod", "\u2210")]
    [DataRow(@"\bigcap", "\u22C2")]
    [DataRow(@"\bigcup", "\u22C3")]
    [DataRow(@"\bigwedge", "\u22C0")]
    [DataRow(@"\bigvee", "\u22C1")]
    [DataRow(@"\bigodot", "\u2A00")]
    [DataRow(@"\bigoplus", "\u2A01")]
    [DataRow(@"\bigotimes", "\u2A02")]
    [DataRow(@"\biguplus", "\u2A04")]
    [DataRow(@"\bigsqcup", "\u2A06")]
    [DataRow(@"\int", "\u222B")]
    [DataRow(@"\iint", "\u222C")]
    [DataRow(@"\iiint", "\u222D")]
    [DataRow(@"\oint", "\u222E")]
    [DataRow(@"\oiint", "\u222F")]
    [DataRow(@"\oiiint", "\u2230")]
    public void LargeOperators_MapToNaryWithTheirCharacter(string command, string character)
    {
        Check(command + "_a^b x", Nary(character, R("a"), R("b"), R("x")));
    }

    [TestMethod]
    public void LargeOperator_AbsentLimits_AreHidden()
    {
        Check(@"\sum x", Nary("\u2211", null, null, R("x")));
        Check(@"\sum_a x", Nary("\u2211", R("a"), null, R("x")));
        Check(@"\sum^b x", Nary("\u2211", null, R("b"), R("x")));
        Check(@"\sum_{}^{} x", Nary("\u2211", string.Empty, string.Empty, R("x")));
        Check(@"\sum", Nary("\u2211", null, null, string.Empty));
    }

    [TestMethod]
    public void LargeOperator_Limits_FollowTheModifiers()
    {
        // The sum takes its limits under and over by itself, the integral beside the sign (spec 19 section 6.1); the location is declared
        // only when the modifier asks for the other one.
        Check(@"\sum\limits_a^b x", Nary("\u2211", R("a"), R("b"), R("x")));
        Check(@"\sum\nolimits_a^b x", Nary("\u2211", R("a"), R("b"), R("x"), "subSup"));
        Check(@"\sum\displaylimits_a^b x", Nary("\u2211", R("a"), R("b"), R("x")));
        Check(@"\int\limits_a^b x", Nary("\u222B", R("a"), R("b"), R("x"), "undOvr"));
        Check(@"\int\nolimits_a^b x", Nary("\u222B", R("a"), R("b"), R("x")));
        Check(@"\oint\limits x", Nary("\u222E", null, null, R("x"), "undOvr"));
        Check(@"\bigcup\nolimits^b x", Nary("\u22C3", null, R("b"), R("x"), "subSup"));
    }

    [TestMethod]
    public void DisplayStyle_PutsTheLimitsUnderAndOver_ToTheEndOfItsGroup()
    {
        Check(@"\displaystyle\int_a^b x", Nary("\u222B", R("a"), R("b"), R("x"), "undOvr"));
        Check(@"\displaystyle\sum_a x", Nary("\u2211", R("a"), null, R("x")));
        Check(@"\displaystyle\int\nolimits_a x", Nary("\u222B", R("a"), null, R("x")));
        Check(@"\int x+\displaystyle\int y", Nary("\u222B", null, null, R("x")) + R("+") + Nary("\u222B", null, null, R("y"), "undOvr"));
        Check(@"{\displaystyle a}\int x", R("a") + Nary("\u222B", null, null, R("x")));
        Check(@"\displaystyle\sqrt{\int x}", Tag("m:rad", Tag("m:radPr", Value("m:degHide", "1")) + Tag("m:deg") + Tag("m:e", Nary("\u222B", null, null, R("x"), "undOvr"))));

        // Scripts and the parts of a fraction have a smaller style, and the other switches end the display style.
        Check(@"\displaystyle\frac{\int x}{2}", Fraction(Nary("\u222B", null, null, R("x")), R("2")));
        Check(@"\displaystyle a^{\int x}", Sup(R("a"), Nary("\u222B", null, null, R("x"))));
        Check(@"\displaystyle\textstyle\int x", Nary("\u222B", null, null, R("x")));
    }

    [TestMethod]
    [DataRow("displaystyle", 0)]
    [DataRow("textstyle", 1)]
    [DataRow("scriptstyle", 1)]
    [DataRow("scriptscriptstyle", 1)]
    public void AStyleSwitchWithoutACounterpart_IsDroppedWithAWarning(string command, int warnings)
    {
        string latex = "a\\" + command + " b";
        var mapper = new LatexStructureMapper(latex);
        Assert.AreEqual(Zone(R("ab")), MathOmmlSketch.Write(mapper.MapFormula(LatexParser.Parse(latex))));
        Assert.HasCount(warnings, mapper.Warnings);
        Assert.IsTrue(mapper.Warnings.All(static warning => warning.Position == 1));
    }

    // ---- Negated relations ----

    [TestMethod]
    public void Not_TakesTheNegatedRelation_OrAStroke()
    {
        Check(@"a \not= b", R("a\u2260b"));
        Check(@"a \not\in b", R("a\u2209b"));
        Check(@"a\not\leqq b", R("a\u2266\u0338b"));
        Check(@"a\not\Rightarrow b", R("a\u21CFb"));

        // It ends the body of a large operator and the argument of a function as the relation does.
        Check(@"\sum a \not= b", Nary("\u2211", null, null, R("a")) + R("\u2260b"));
        Check(@"\sin\not= b", Function(R("sin")) + R("\u2260b"));
    }

    [TestMethod]
    public void LargeOperator_Primes_StartTheUpperLimit()
    {
        Check(@"\sum' x", Nary("\u2211", null, R("\u2032"), R("x")));
    }

    [TestMethod]
    public void NaryBody_ExtendsToTheNextRelationOrBinaryOperator()
    {
        Check(@"\sum_i a_i + b", Nary("\u2211", R("i"), null, Sub(R("a"), R("i"))) + R("+b"));
        Check(@"\sum_i a_i = b", Nary("\u2211", R("i"), null, Sub(R("a"), R("i"))) + R("=b"));
        Check(@"\sum_i a_i \cdot b", Nary("\u2211", R("i"), null, Sub(R("a"), R("i"))) + R("\u22C5b"));
        Check(@"\sum_i a_i \leq b", Nary("\u2211", R("i"), null, Sub(R("a"), R("i"))) + R("\u2264b"));
        Check(@"\sum_i a_i / b", Nary("\u2211", R("i"), null, Sub(R("a"), R("i"))) + R("/b"));
        Check(@"\int_0^1 f(x)\,dx", Nary("\u222B", R("0"), R("1"), R("f(x)\u2009dx")));
        Check(@"\sum_i i, j", Nary("\u2211", R("i"), null, R("i,j")));
    }

    [TestMethod]
    public void NaryBody_StopsAtTheEndOfItsGroup()
    {
        Check(@"{\sum a}b", Nary("\u2211", null, null, R("a")) + R("b"));
        Check(@"x^{\sum a}+c", Sup(R("x"), Nary("\u2211", null, null, R("a"))) + R("+c"));
        Check(@"\frac{\sum a + 1}{2}", Fraction(Nary("\u2211", null, null, R("a")) + R("+1"), R("2")));
    }

    [TestMethod]
    public void NaryBody_InBraces_IsTheBracedGroup()
    {
        Check(@"\sum_i {a+b} c", Nary("\u2211", R("i"), null, R("a+b")) + R("c"));
        Check(@"\int {x} + 1", Nary("\u222B", null, null, R("x")) + R("+1"));
    }

    [TestMethod]
    public void NaryBody_MayStartWithASign_ButNotWithAnotherOperator()
    {
        Check(@"\sum -x + y", Nary("\u2211", null, null, R("-x")) + R("+y"));
        Check(@"\sum_i \pm a_i = 0", Nary("\u2211", R("i"), null, R("\u00B1") + Sub(R("a"), R("i"))) + R("=0"));
        Check(@"\sum + y", Nary("\u2211", null, null, R("+y")));
        Check(@"\sum = y", Nary("\u2211", null, null, string.Empty) + R("=y"));
        Check(@"\sum \cdot y", Nary("\u2211", null, null, string.Empty) + R("\u22C5y"));
    }

    [TestMethod]
    public void NaryBody_MayHoldAnotherLargeOperator()
    {
        Check(
            @"\sum_i \sum_j a_{ij} + c",
            Nary("\u2211", R("i"), null, Nary("\u2211", R("j"), null, Sub(R("a"), R("ij")))) + R("+c"));
        Check(
            @"\int \int f",
            Nary("\u222B", null, null, Nary("\u222B", null, null, R("f"))));
    }

    // ---- Functions ----

    [TestMethod]
    public void EveryFunctionName_MapsToAFunctionWithTheNameAsText()
    {
        string[] names =
        [
            "sin", "cos", "tan", "csc", "sec", "cot", "sinh", "cosh", "tanh", "csch", "sech", "coth",
            "arcsin", "arccos", "arctan", "arccsc", "arcsec", "arccot",
            "arsinh", "arcosh", "artanh", "arcsch", "arsech", "arcoth", "arcsinh", "arccosh", "arctanh", "arccsch", "arcsech", "arccoth",
            "lg", "ln", "exp", "det", "dim", "ker", "arg", "deg", "gcd", "hom", "Pr",
            "log", "lim", "min", "max", "sup", "inf", "limsup", "liminf",
        ];

        foreach (string name in names)
        {
            Check("\\" + name + " x", Function(R(name), R("x")));
        }
    }

    [TestMethod]
    public void FunctionArgument_IsTheNextTerm()
    {
        Check(@"\sin x + 1", Function(R("sin"), R("x")) + R("+1"));
        Check(@"\sin x y", Function(R("sin"), R("x")) + R("y"));
        Check(@"\sin x^2", Function(R("sin"), Sup(R("x"), R("2"))));
        Check(@"\sin{x+y}z", Function(R("sin"), R("x+y")) + R("z"));
        Check(@"\sin\theta", Function(R("sin"), R("\u03B8")));
        Check(@"\sin\cos x", Function(R("sin"), Function(R("cos"), R("x"))));
        Check(@"\sin\cos x y", Function(R("sin"), Function(R("cos"), R("x"))) + R("y"));
        Check(@"\sin\sum a + b", Function(R("sin"), Nary("\u2211", null, null, R("a"))) + R("+b"));
        Check(@"\sin{}_a x", Function(R("sin"), Tag("m:sPre", Tag("m:sub", R("a")) + Tag("m:sup") + Tag("m:e", R("x")))));
        Check(@"\sin \frac{a}{b}", Function(R("sin"), Fraction(R("a"), R("b"))));
        Check(@"\sin", Function(R("sin")));
        Check(@"\sin = 0", Function(R("sin")) + R("=0"));
        Check(@"\sin + x", Function(R("sin"), R("+x")));
        Check(@"\sin \cdot x", Function(R("sin")) + R("\u22C5x"));
        Check(@"\sin -x", Function(R("sin"), R("-x")));
    }

    [TestMethod]
    public void FunctionArgument_CoversANumberAndAParenthesis()
    {
        Check(@"\sin 30 x", Function(R("sin"), R("30")) + R("x"));
        Check(@"\sin 3.5", Function(R("sin"), R("3.5")));
        Check(@"\sin 30^2", Function(R("sin"), R("3") + Sup(R("0"), R("2"))));
        Check(@"\sin(x+1)y", Function(R("sin"), R("(x+1)")) + R("y"));
        Check(@"\sin(x)^2", Function(R("sin"), R("(x") + Sup(R(")"), R("2"))));
        Check(@"\cos[(a)]b", Function(R("cos"), R("[(a)]")) + R("b"));
        Check(@"\sin(x", Function(R("sin"), R("(")) + R("x"));
    }

    [TestMethod]
    public void FunctionScripts_AreOnTheName()
    {
        Check(@"\sin^2 x", Function(Sup(R("sin"), R("2")), R("x")));
        Check(@"\sin_a x", Function(Sub(R("sin"), R("a")), R("x")));
        Check(@"\sin_a^b x", Function(SubSup(R("sin"), R("a"), R("b")), R("x")));
        Check(@"\sin' x", Function(Sup(R("sin"), R("\u2032")), R("x")));
        Check(@"\sin^{-1}(x)", Function(Sup(R("sin"), R("-1")), R("(x)")));
        Check(@"\log_2 x", Function(Sub(R("log"), R("2")), R("x")));
        Check(@"\det_a x", Function(Sub(R("det"), R("a")), R("x")));
        Check(@"\ln\limits_a x", Function(LimitBelow(R("ln"), R("a")), R("x")));
    }

    [TestMethod]
    public void LimitTakingFunctions_PutTheSubscriptBelowTheName()
    {
        foreach (string name in new[] { "lim", "limsup", "liminf", "max", "min", "sup", "inf" })
        {
            Check("\\" + name + "_{i} x", Function(LimitBelow(R(name), R("i")), R("x")));
        }

        Check(@"\lim_{x\to 0} f", Function(LimitBelow(R("lim"), R("x\u21920")), R("f")));
        Check(@"\lim_a^b x", Function(LimitAbove(LimitBelow(R("lim"), R("a")), R("b")), R("x")));
        Check(@"\lim^b x", Function(LimitAbove(R("lim"), R("b")), R("x")));
        Check(@"\lim\nolimits_a x", Function(Sub(R("lim"), R("a")), R("x")));
    }

    [TestMethod]
    public void OperatorName_MapsToAFunctionWithItsName()
    {
        Check(@"\operatorname{rank} A", Function(R("rank"), R("A")));
        Check(@"\operatorname{Tr}(A)", Function(R("Tr"), R("(A)")));
        Check(@"\operatorname{f}_2 x", Function(Sub(R("f"), R("2")), R("x")));
        Check(@"\operatorname*{argmax}_x f", Function(LimitBelow(R("argmax"), R("x")), R("f")));
        Check(@"\operatorname{lim}_x f", Function(Sub(R("lim"), R("x")), R("f")));
        Check(@"\operatorname{sgn}", Function(R("sgn")));
    }

    // ---- Combinations ----

    [TestMethod]
    public void Combinations_MapStructureInsideStructure()
    {
        Check(
            @"e^{i\pi}+1=0",
            Sup(R("e"), R("i\u03C0")) + R("+1=0"));
        Check(
            @"\frac{\sqrt{a^2+b^2}}{\sum_{i=1}^n x_i}",
            Fraction(
                Tag("m:rad", Tag("m:radPr", Value("m:degHide", "1")) + Tag("m:deg") + Tag("m:e", Sup(R("a"), R("2")) + R("+") + Sup(R("b"), R("2")))),
                Nary("\u2211", R("i=1"), R("n"), Sub(R("x"), R("i")))));
        Check(
            @"x = \frac{-b \pm \sqrt{b^2-4ac}}{2a}",
            R("x=") + Fraction(
                R("-b\u00B1") + Tag("m:rad", Tag("m:radPr", Value("m:degHide", "1")) + Tag("m:deg") + Tag("m:e", Sup(R("b"), R("2")) + R("-4ac"))),
                R("2a")));
    }

    [TestMethod]
    public void MappedNodes_BelongToTheZoneAndAreDetachedFromAnyPresentation()
    {
        MathZone zone = Map(@"\frac{a}{b}x^2");

        Assert.HasCount(2, zone.Nodes);
        Assert.IsInstanceOfType<MathFraction>(zone.Nodes[0]);
        Assert.IsInstanceOfType<MathSuperscript>(zone.Nodes[1]);
        Assert.AreSame(zone, zone.Nodes[0].Parent);
        Assert.IsNull(zone.Parent);
        Assert.IsTrue(zone.Nodes.All(static node => node.Parent is not null));
    }

    // ---- Limits and failures ----

    [TestMethod]
    public void NestingAtTheModelLimit_Maps()
    {
        string latex = Repeat(@"\frac{", 64) + "x" + Repeat("}{1}", 64);

        MathZone zone = Map(latex);

        int depth = 0;
        MathNode node = zone.Nodes[0];
        while (node is MathFraction fraction)
        {
            depth++;
            node = fraction.Numerator.Nodes[0];
        }

        Assert.IsInstanceOfType<MathRun>(node);
        Assert.AreEqual(64, depth);
    }

    [TestMethod]
    public void NestingBeyondTheModelLimit_FailsWithPSA1906_AtTheConstructThatDoesNotFit()
    {
        // A binomial is a delimiter around a fraction, so 40 of them pass the parser (40 levels) and are 80 levels in the model. The
        // mapper builds from the inside out: the subtree of the 8th binomial from the outside (index 7) is the first with 66 levels.
        string latex = Repeat(@"\binom{", 40) + "x" + Repeat("}{1}", 40);

        MathParseException error = Fails(latex);

        Assert.AreEqual(LatexErrorCodes.Limit, error.Code);
        Assert.AreEqual(7 * @"\binom{".Length, error.Position);
        Assert.Contains("MathMaxNestingDepth", error.Message);
    }

    [TestMethod]
    public void NestingFailure_IsReportedBeforeItIsThrown()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        string latex = Repeat(@"\binom{", 40) + "x" + Repeat("}{1}", 40);

        MathParseException error = Assert.Throws<MathParseException>(() => Map(latex, reporter: reporter));

        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual(error.Code, diagnostic.Code);
        Assert.AreEqual(error.Message, diagnostic.Message);
    }

    [TestMethod]
    [DataRow(@"\sum ")]
    [DataRow(@"\sin ")]
    [DataRow(@"{}^1 ")]
    [DataRow(@"\int ")]
    public void LongChains_FailWithPSA1906_WithoutExhaustingTheStack(string link)
    {
        // The parser sees a flat sequence, so only the mapper bounds the recursion of these chains.
        string latex = Repeat(link, 12_000) + "x";

        MathParseException error = Fails(latex);

        Assert.AreEqual(LatexErrorCodes.Limit, error.Code);
    }

    [TestMethod]
    public void WideInput_Maps()
    {
        string latex = Repeat("x^2+", 15_000) + "y";

        MathZone zone = Map(latex);

        Assert.HasCount(30_000, zone.Nodes);
    }

    private static string Repeat(string text, int count)
    {
        var builder = new StringBuilder(text.Length * count);
        for (int i = 0; i < count; i++)
        {
            builder.Append(text);
        }

        return builder.ToString();
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations.MathML;

/// <summary>
/// Golden tests of the structure mapping of the MathML writer: one expected document per structure and form (T19.09.01, FR-MTH-140,
/// FR-MTH-143, chapter 19 section 6.5.1). Runs hold single tokens, so the expectations do not depend on the token rules of T19.09.02.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-140")]
[Requirement("FR-MTH-143")]
public sealed class MathMLStructureTests
{
    private const string Ns = "http://www.w3.org/1998/Math/MathML";
    private const string InlineOpen = "<math xmlns=\"" + Ns + "\" display=\"inline\">";
    private const string BlockOpen = "<math xmlns=\"" + Ns + "\" display=\"block\">";
    private const string Close = "</math>";

    private static readonly string[] s_coreElements =
    [
        "annotation", "annotation-xml", "maction", "math", "merror", "mfrac", "mi", "mmultiscripts", "mn", "mo", "mover", "mpadded",
        "mphantom", "mprescripts", "mroot", "mrow", "ms", "mspace", "msqrt", "mstyle", "msub", "msubsup", "msup", "mtable", "mtd", "mtext",
        "mtr", "munder", "munderover", "semantics",
    ];

    // ---- Helpers ----

    private static MathRun R(string text)
    {
        return new MathRun(text);
    }

    private static MathZone Zone(params MathNode[] nodes)
    {
        var zone = new MathZone();
        foreach (MathNode node in nodes)
        {
            zone.Add(node);
        }

        return zone;
    }

    private static T Fill<T>(T node, MathArgument argument, params string[] runs)
        where T : MathNode
    {
        foreach (string run in runs)
        {
            argument.Add(R(run));
        }

        return node;
    }

    private static string Inline(params MathNode[] nodes)
    {
        return MathMLWriter.Write(Zone(nodes));
    }

    private static string Expect(string body)
    {
        return InlineOpen + body + Close;
    }

    private static string Fence(string character, bool stretchy = true, bool symmetric = true)
    {
        return "<mo fence=\"true\" stretchy=\"" + (stretchy ? "true" : "false") + "\" symmetric=\"" + (symmetric ? "true" : "false") + "\">"
            + character + "</mo>";
    }

    private static MathFraction Fraction(MathFractionKind? kind, string numerator = "a", string denominator = "b")
    {
        var fraction = new MathFraction { Kind = kind };
        fraction.Numerator.Add(R(numerator));
        fraction.Denominator.Add(R(denominator));
        return fraction;
    }

    private static MathNary Nary(string? character, bool hideLower, bool hideUpper, MathLimitLocation? location = null)
    {
        var nary = new MathNary { Operator = character, HideSubscript = hideLower, HideSuperscript = hideUpper, LimitLocation = location };
        nary.Subscript.Add(R("i"));
        nary.Superscript.Add(R("n"));
        nary.Base.Add(R("a"));
        return nary;
    }

    private static MathBorderBox Border(Action<MathBorderBox> configure)
    {
        var box = new MathBorderBox();
        box.Base.Add(R("x"));
        configure(box);
        return box;
    }

    private static MathPhantom Phantom(Action<MathPhantom> configure)
    {
        var phantom = new MathPhantom();
        phantom.Base.Add(R("x"));
        configure(phantom);
        return phantom;
    }

    // Attaches without the nesting check of the public API, to build a tree deeper than the model lets an application build.
    private static void AttachUnchecked(MathArgument argument, MathNode node)
    {
        FieldInfo field = typeof(MathArgument).GetField("_nodes", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var list = (MathNodeList)field.GetValue(argument)!;
        list.AttachLast(node);
    }

    // ---- Roots ----

    [TestMethod]
    public void Zone_IsInlineMath_InTheMathMLNamespace()
    {
        Assert.AreEqual(InlineOpen + "<mi>x</mi>" + Close, Inline(R("x")));
    }

    [TestMethod]
    public void EmptyZone_IsAnEmptyMathElement()
    {
        Assert.AreEqual("<math xmlns=\"" + Ns + "\" display=\"inline\" />", Inline());
    }

    [TestMethod]
    public void Paragraph_WithOneZone_IsBlockMath()
    {
        var paragraph = new MathParagraph();
        paragraph.Zones[0].Add(R("x"));

        Assert.AreEqual(BlockOpen + "<mi>x</mi>" + Close, MathMLWriter.Write(paragraph));
    }

    [TestMethod]
    [DataRow(MathJustification.Left, " style=\"text-align:left\"")]
    [DataRow(MathJustification.Right, " style=\"text-align:right\"")]
    [DataRow(MathJustification.Center, "")]
    [DataRow(MathJustification.CenterGroup, "")]
    public void Paragraph_LeftAndRightJustification_AreCarriedAsTextAlign(MathJustification justification, string attribute)
    {
        var paragraph = new MathParagraph { Justification = justification };
        paragraph.Zones[0].Add(R("x"));

        Assert.AreEqual("<math xmlns=\"" + Ns + "\" display=\"block\"" + attribute + "><mi>x</mi>" + Close, MathMLWriter.Write(paragraph));
    }

    [TestMethod]
    [DataRow(MathJustification.CenterGroup, "text-align:left")]
    [DataRow(MathJustification.Left, "text-align:left")]
    [DataRow(MathJustification.Right, "text-align:right")]
    [DataRow(MathJustification.Center, "text-align:center")]
    public void Paragraph_WithSeveralZones_IsATableOfLines(MathJustification justification, string align)
    {
        var paragraph = new MathParagraph { Justification = justification };
        paragraph.Zones[0].Add(R("a"));
        var second = new MathZone();
        second.Add(R("b"));
        paragraph.AddZone(second);

        string cell = "<mtd style=\"" + align + "\">";
        string expected = BlockOpen + "<mtable><mtr>" + cell + "<mi>a</mi></mtd></mtr><mtr>" + cell + "<mi>b</mi></mtd></mtr></mtable>" + Close;
        Assert.AreEqual(expected, MathMLWriter.Write(paragraph));
    }

    // ---- Fractions ----

    [TestMethod]
    public void Fraction_Bar_IsMfrac()
    {
        Assert.AreEqual(Expect("<mfrac><mi>a</mi><mi>b</mi></mfrac>"), Inline(Fraction(null)));
    }

    [TestMethod]
    public void Fraction_NoBar_HasZeroLineThickness()
    {
        Assert.AreEqual(Expect("<mfrac linethickness=\"0\"><mi>a</mi><mi>b</mi></mfrac>"), Inline(Fraction(MathFractionKind.NoBar)));
    }

    [TestMethod]
    [DataRow(MathFractionKind.Skewed)]
    [DataRow(MathFractionKind.Linear)]
    public void Fraction_SkewedAndLinear_AreARowAroundASlash(MathFractionKind kind)
    {
        Assert.AreEqual(Expect("<mrow><mi>a</mi><mo>/</mo><mi>b</mi></mrow>"), Inline(Fraction(kind)));
    }

    [TestMethod]
    public void Fraction_CompoundArgument_IsGroupedInAnMrow()
    {
        var fraction = new MathFraction();
        Fill(fraction, fraction.Numerator, "a", "+", "b");
        Fill(fraction, fraction.Denominator, "c");

        Assert.AreEqual(Expect("<mfrac><mrow><mi>a</mi><mo>+</mo><mi>b</mi></mrow><mi>c</mi></mfrac>"), Inline(fraction));
    }

    [TestMethod]
    public void Fraction_ArgumentThatIsOneStructure_IsNotWrapped()
    {
        var outer = new MathFraction();
        outer.Numerator.Add(Fraction(null, "a", "b"));
        outer.Denominator.Add(R("c"));

        Assert.AreEqual(Expect("<mfrac><mfrac><mi>a</mi><mi>b</mi></mfrac><mi>c</mi></mfrac>"), Inline(outer));
    }

    [TestMethod]
    public void Fraction_EmptyArgument_IsAnEmptyMrow()
    {
        var fraction = new MathFraction();
        fraction.Numerator.Add(R("a"));

        Assert.AreEqual(Expect("<mfrac><mi>a</mi><mrow /></mfrac>"), Inline(fraction));
    }

    // ---- Radicals ----

    [TestMethod]
    public void Radical_WithoutDegree_IsMsqrt_WhetherHiddenOrEmpty()
    {
        var empty = new MathRadical();
        empty.Base.Add(R("x"));
        var hidden = new MathRadical { HideDegree = true };
        hidden.Base.Add(R("x"));
        hidden.Degree.Add(R("3"));

        Assert.AreEqual(Expect("<msqrt><mi>x</mi></msqrt>"), Inline(empty));
        Assert.AreEqual(Expect("<msqrt><mi>x</mi></msqrt>"), Inline(hidden));
    }

    [TestMethod]
    public void Radical_RadicandOfSeveralNodes_ArePlainChildrenOfMsqrt()
    {
        var radical = new MathRadical { HideDegree = true };
        Fill(radical, radical.Base, "a", "b");

        Assert.AreEqual(Expect("<msqrt><mi>a</mi><mi>b</mi></msqrt>"), Inline(radical));
    }

    [TestMethod]
    public void Radical_WithDegree_IsMrootWithTheBaseFirst()
    {
        var radical = new MathRadical();
        radical.Base.Add(R("x"));
        radical.Degree.Add(R("3"));

        Assert.AreEqual(Expect("<mroot><mi>x</mi><mn>3</mn></mroot>"), Inline(radical));
    }

    // ---- Scripts ----

    [TestMethod]
    public void Subscript_IsMsub()
    {
        var node = new MathSubscript();
        node.Base.Add(R("x"));
        node.Subscript.Add(R("i"));

        Assert.AreEqual(Expect("<msub><mi>x</mi><mi>i</mi></msub>"), Inline(node));
    }

    [TestMethod]
    public void Superscript_IsMsup()
    {
        var node = new MathSuperscript();
        node.Base.Add(R("x"));
        node.Superscript.Add(R("2"));

        Assert.AreEqual(Expect("<msup><mi>x</mi><mn>2</mn></msup>"), Inline(node));
    }

    [TestMethod]
    public void SubSuperscript_IsMsubsup()
    {
        var node = new MathSubSuperscript();
        node.Base.Add(R("x"));
        node.Subscript.Add(R("i"));
        node.Superscript.Add(R("2"));

        Assert.AreEqual(Expect("<msubsup><mi>x</mi><mi>i</mi><mn>2</mn></msubsup>"), Inline(node));
    }

    [TestMethod]
    public void PreSubSuperscript_IsMmultiscriptsWithPrescripts()
    {
        var node = new MathPreSubSuperscript();
        node.Base.Add(R("x"));
        node.Subscript.Add(R("a"));
        node.Superscript.Add(R("b"));

        Assert.AreEqual(Expect("<mmultiscripts><mi>x</mi><mprescripts /><mi>a</mi><mi>b</mi></mmultiscripts>"), Inline(node));
    }

    [TestMethod]
    public void ArgumentSize_IsCarriedAsScriptLevel()
    {
        var smaller = new MathSuperscript();
        smaller.Base.Add(R("x"));
        smaller.Superscript.Add(R("2"));
        smaller.Superscript.ArgumentSize = -1;
        var larger = new MathSuperscript();
        larger.Base.Add(R("x"));
        larger.Superscript.Add(R("2"));
        larger.Superscript.ArgumentSize = 2;

        Assert.AreEqual(Expect("<msup><mi>x</mi><mrow scriptlevel=\"+1\"><mn>2</mn></mrow></msup>"), Inline(smaller));
        Assert.AreEqual(Expect("<msup><mi>x</mi><mrow scriptlevel=\"-2\"><mn>2</mn></mrow></msup>"), Inline(larger));
    }

    // ---- N-ary operators ----

    private const string Sum = "\u2211";
    private const string Integral = "\u222B";

    [TestMethod]
    [DataRow(false, false, "munderover", "<mi>i</mi><mi>n</mi>")]
    [DataRow(true, false, "mover", "<mi>n</mi>")]
    [DataRow(false, true, "munder", "<mi>i</mi>")]
    public void Nary_UnderOver_UsesTheUnderOverElements(bool hideLower, bool hideUpper, string element, string limits)
    {
        MathNary nary = Nary(Sum, hideLower, hideUpper);

        string expected = "<mrow><" + element + "><mo largeop=\"true\" movablelimits=\"false\">" + Sum + "</mo>" + limits + "</" + element
            + "><mrow><mi>a</mi></mrow></mrow>";
        Assert.AreEqual(Expect(expected), Inline(nary));
    }

    [TestMethod]
    [DataRow(false, false, "msubsup", "<mi>i</mi><mi>n</mi>")]
    [DataRow(false, true, "msub", "<mi>i</mi>")]
    [DataRow(true, false, "msup", "<mi>n</mi>")]
    public void Nary_SubSup_UsesTheScriptElements(bool hideLower, bool hideUpper, string element, string limits)
    {
        MathNary nary = Nary(Integral, hideLower, hideUpper);

        string expected = "<mrow><" + element + "><mo largeop=\"true\" movablelimits=\"false\">" + Integral + "</mo>" + limits + "</" + element
            + "><mrow><mi>a</mi></mrow></mrow>";
        Assert.AreEqual(Expect(expected), Inline(nary));
    }

    [TestMethod]
    public void Nary_BothLimitsHidden_IsABareOperator()
    {
        MathNary nary = Nary(Sum, hideLower: true, hideUpper: true);

        Assert.AreEqual(
            Expect("<mrow><mo largeop=\"true\" movablelimits=\"false\">" + Sum + "</mo><mrow><mi>a</mi></mrow></mrow>"),
            Inline(nary));
    }

    [TestMethod]
    public void Nary_ExplicitLimitLocation_OverridesTheOperatorDefault()
    {
        MathNary integral = Nary(Integral, false, false, MathLimitLocation.UnderOver);
        MathNary sum = Nary(Sum, false, false, MathLimitLocation.SubSuperscript);

        StringAssert.Contains(Inline(integral), "<munderover>");
        StringAssert.Contains(Inline(sum), "<msubsup>");
    }

    [TestMethod]
    public void Nary_Grow_MakesTheOperatorStretchy()
    {
        MathNary nary = Nary(Integral, true, true);
        nary.Grow = true;

        StringAssert.Contains(Inline(nary), "<mo largeop=\"true\" movablelimits=\"false\" stretchy=\"true\">" + Integral + "</mo>");
    }

    [TestMethod]
    public void Nary_WithoutAGlyph_KeepsAnEmptyBaseForItsLimits()
    {
        MathNary nary = Nary(string.Empty, false, true);

        Assert.AreEqual(Expect("<mrow><munder><mrow /><mi>i</mi></munder><mrow><mi>a</mi></mrow></mrow>"), Inline(nary));
    }

    // ---- Delimiters ----

    [TestMethod]
    public void Delimiter_Default_IsParenthesesThatGrowAndCenter()
    {
        var delimiter = new MathDelimiter();
        delimiter.Arguments[0].Add(R("x"));

        Assert.AreEqual(Expect("<mrow>" + Fence("(") + "<mi>x</mi>" + Fence(")") + "</mrow>"), Inline(delimiter));
    }

    [TestMethod]
    public void Delimiter_SeveralArguments_AreSeparated()
    {
        var delimiter = new MathDelimiter();
        delimiter.Arguments[0].Add(R("a"));
        delimiter.AddArgument().Add(R("b"));
        delimiter.AddArgument().Add(R("c"));

        string separator = "<mo separator=\"true\" stretchy=\"true\" symmetric=\"true\">|</mo>";
        string expected = "<mrow>" + Fence("(") + "<mi>a</mi>" + separator + "<mi>b</mi>" + separator + "<mi>c</mi>" + Fence(")") + "</mrow>";
        Assert.AreEqual(Expect(expected), Inline(delimiter));
    }

    [TestMethod]
    public void Delimiter_GrowAndShape_SetStretchyAndSymmetric()
    {
        var delimiter = new MathDelimiter { BeginCharacter = "[", EndCharacter = "]", Grow = false, Shape = MathDelimiterShape.Match };
        delimiter.Arguments[0].Add(R("x"));

        Assert.AreEqual(Expect("<mrow>" + Fence("[", stretchy: false, symmetric: false) + "<mi>x</mi>" + Fence("]", false, false) + "</mrow>"), Inline(delimiter));
    }

    [TestMethod]
    public void Delimiter_EmptyCharacters_LeaveOutTheOperator()
    {
        var delimiter = new MathDelimiter { BeginCharacter = string.Empty, SeparatorCharacter = string.Empty, EndCharacter = "|" };
        delimiter.Arguments[0].Add(R("a"));
        delimiter.AddArgument().Add(R("b"));

        Assert.AreEqual(Expect("<mrow><mi>a</mi><mi>b</mi>" + Fence("|") + "</mrow>"), Inline(delimiter));
    }

    [TestMethod]
    public void Delimiter_SeveralArgumentsOfSeveralNodes_AreEachGrouped()
    {
        var delimiter = new MathDelimiter { SeparatorCharacter = "," };
        Fill(delimiter, delimiter.Arguments[0], "a", "+", "b");
        delimiter.AddArgument().Add(R("c"));

        string separator = "<mo separator=\"true\" stretchy=\"true\" symmetric=\"true\">,</mo>";
        Assert.AreEqual(
            Expect("<mrow>" + Fence("(") + "<mrow><mi>a</mi><mo>+</mo><mi>b</mi></mrow>" + separator + "<mi>c</mi>" + Fence(")") + "</mrow>"),
            Inline(delimiter));
    }

    // ---- Accents, bars, group characters, limits ----

    [TestMethod]
    public void Accent_IsMoverWithTheSpacingForm()
    {
        var hat = new MathAccent();
        hat.Base.Add(R("x"));
        var dot = new MathAccent { Character = "\u0307" };
        dot.Base.Add(R("x"));

        Assert.AreEqual(Expect("<mover accent=\"true\"><mi>x</mi><mo>\u02C6</mo></mover>"), Inline(hat));
        Assert.AreEqual(Expect("<mover accent=\"true\"><mi>x</mi><mo>\u02D9</mo></mover>"), Inline(dot));
    }

    [TestMethod]
    public void Accent_UnderAccent_IsMunderWithAccentUnder()
    {
        var accent = new MathAccent { Character = "\u0332" };
        accent.Base.Add(R("x"));

        Assert.AreEqual(Expect("<munder accentunder=\"true\"><mi>x</mi><mo>_</mo></munder>"), Inline(accent));
    }

    [TestMethod]
    public void Accent_WithoutACharacter_IsAGroup()
    {
        var accent = new MathAccent { Character = string.Empty };
        accent.Base.Add(R("x"));

        Assert.AreEqual(Expect("<mrow><mi>x</mi></mrow>"), Inline(accent));
    }

    [TestMethod]
    public void Bar_BelowIsMunderWithALowLine_AboveIsMoverWithAnOverline()
    {
        var below = new MathBar();
        below.Base.Add(R("x"));
        var above = new MathBar { Position = MathVerticalPosition.Top };
        above.Base.Add(R("x"));

        Assert.AreEqual(Expect("<munder><mi>x</mi><mo>_</mo></munder>"), Inline(below));
        Assert.AreEqual(Expect("<mover><mi>x</mi><mo>\u203E</mo></mover>"), Inline(above));
    }

    [TestMethod]
    public void GroupCharacter_IsAStretchyOperatorUnderOrOver()
    {
        var below = new MathGroupCharacter();
        below.Base.Add(R("x"));
        var above = new MathGroupCharacter { Character = "\u23DE", Position = MathVerticalPosition.Top };
        above.Base.Add(R("x"));

        Assert.AreEqual(Expect("<munder><mi>x</mi><mo stretchy=\"true\">\u23DF</mo></munder>"), Inline(below));
        Assert.AreEqual(Expect("<mover><mi>x</mi><mo stretchy=\"true\">\u23DE</mo></mover>"), Inline(above));
    }

    [TestMethod]
    public void Limits_AreMunderAndMover()
    {
        var lower = new MathLowerLimit();
        lower.Base.Add(R("f"));
        lower.Limit.Add(R("x"));
        var upper = new MathUpperLimit();
        upper.Base.Add(R("f"));
        upper.Limit.Add(R("y"));

        Assert.AreEqual(Expect("<munder><mi>f</mi><mi>x</mi></munder>"), Inline(lower));
        Assert.AreEqual(Expect("<mover><mi>f</mi><mi>y</mi></mover>"), Inline(upper));
    }

    // ---- Matrices and equation arrays ----

    [TestMethod]
    public void Matrix_IsAnMtableAndNonCentredColumnsGetTextAlign()
    {
        var matrix = new MathMatrix(2, 3);
        matrix.SetColumnAlignment(0, MathHorizontalAlignment.Left);
        matrix.SetColumnAlignment(2, MathHorizontalAlignment.Right);
        string[] names = ["a", "b", "c", "d", "e", "f"];
        for (int i = 0; i < names.Length; i++)
        {
            matrix[i / 3, i % 3].Add(R(names[i]));
        }

        matrix[1, 1].Clear();
        string left = "<mtd style=\"text-align:left\">";
        string right = "<mtd style=\"text-align:right\">";
        string expected = "<mtable>"
            + "<mtr>" + left + "<mi>a</mi></mtd><mtd><mi>b</mi></mtd>" + right + "<mi>c</mi></mtd></mtr>"
            + "<mtr>" + left + "<mi>d</mi></mtd><mtd />" + right + "<mi>f</mi></mtd></mtr>"
            + "</mtable>";
        Assert.AreEqual(Expect(expected), Inline(matrix));
    }

    [TestMethod]
    public void Matrix_CellOfSeveralNodes_ArePlainChildrenOfMtd()
    {
        var matrix = new MathMatrix(1, 1);
        matrix[0, 0].Add(R("a"));
        matrix[0, 0].Add(R("b"));

        Assert.AreEqual(Expect("<mtable><mtr><mtd><mi>a</mi><mi>b</mi></mtd></mtr></mtable>"), Inline(matrix));
    }

    [TestMethod]
    public void EquationArray_SplitsRowsAtTheAlignmentPoint()
    {
        var array = new MathEquationArray();
        MathArgument first = array.Rows[0];
        first.Add(R("a"));
        MathRun equals = R("=");
        equals.Properties.AlignmentPoint = true;
        first.Add(equals);
        first.Add(R("b"));
        MathArgument second = array.InsertRow(1);
        second.Add(R("c"));
        MathRun equalsAgain = R("=");
        equalsAgain.Properties.AlignmentPoint = true;
        second.Add(equalsAgain);
        second.Add(R("d"));

        string rightCell = "<mtd style=\"text-align:right;padding-right:0\">";
        string leftCell = "<mtd style=\"text-align:left;padding-left:0\">";
        string expected = "<mtable>"
            + "<mtr>" + rightCell + "<mi>a</mi></mtd>" + leftCell + "<mo>=</mo><mi>b</mi></mtd></mtr>"
            + "<mtr>" + rightCell + "<mi>c</mi></mtd>" + leftCell + "<mo>=</mo><mi>d</mi></mtd></mtr>"
            + "</mtable>";
        Assert.AreEqual(Expect(expected), Inline(array));
    }

    [TestMethod]
    public void EquationArray_RowWithoutAPoint_SpansTheColumns_AndMoreThanOnePointAlternates()
    {
        var array = new MathEquationArray();
        MathArgument first = array.Rows[0];
        first.Add(R("a"));
        MathRun one = R("=");
        one.Properties.AlignmentPoint = true;
        first.Add(one);
        first.Add(R("b"));
        MathRun two = R("+");
        two.Properties.AlignmentPoint = true;
        first.Add(two);
        first.Add(R("c"));
        array.InsertRow(1).Add(R("z"));

        string right = "<mtd style=\"text-align:right;padding-right:0\">";
        string left = "<mtd style=\"text-align:left;padding-left:0\">";
        string expected = "<mtable>"
            + "<mtr>" + right + "<mi>a</mi></mtd>" + left + "<mo>=</mo><mi>b</mi></mtd>" + right + "<mo>+</mo><mi>c</mi></mtd></mtr>"
            + "<mtr><mtd columnspan=\"3\"><mi>z</mi></mtd></mtr>"
            + "</mtable>";
        Assert.AreEqual(Expect(expected), Inline(array));
    }

    [TestMethod]
    public void EquationArray_WithoutAlignmentPoints_IsOneColumnOfRows()
    {
        var array = new MathEquationArray();
        array.Rows[0].Add(R("a"));
        array.InsertRow(1).Add(R("b"));

        Assert.AreEqual(Expect("<mtable><mtr><mtd><mi>a</mi></mtd></mtr><mtr><mtd><mi>b</mi></mtd></mtr></mtable>"), Inline(array));
    }

    [TestMethod]
    public void EquationArray_PointAtTheStartOfARow_LeavesTheLeftCellEmpty()
    {
        var array = new MathEquationArray();
        MathRun point = R("=");
        point.Properties.AlignmentPoint = true;
        array.Rows[0].Add(point);
        array.Rows[0].Add(R("b"));

        string expected = "<mtable><mtr><mtd style=\"text-align:right;padding-right:0\" /><mtd style=\"text-align:left;padding-left:0\">"
            + "<mo>=</mo><mi>b</mi></mtd></mtr></mtable>";
        Assert.AreEqual(Expect(expected), Inline(array));
    }

    // ---- Function, box, border box, phantom ----

    [TestMethod]
    public void Function_IsNameApplyFunctionArgument()
    {
        var function = new MathFunction();
        function.Name.Add(R("f"));
        function.Base.Add(R("x"));

        Assert.AreEqual(Expect("<mrow><mi>f</mi><mo>\u2061</mo><mi>x</mi></mrow>"), Inline(function));
    }

    [TestMethod]
    public void Box_IsAnMrowOfItsNodes()
    {
        var box = new MathBox();
        Fill(box, box.Base, "a", "b");

        Assert.AreEqual(Expect("<mrow><mi>a</mi><mi>b</mi></mrow>"), Inline(box));
    }

    [TestMethod]
    public void BorderBox_AllSides_IsOneBorder()
    {
        Assert.AreEqual(Expect("<mrow style=\"border:0.05em solid\"><mi>x</mi></mrow>"), Inline(Border(static _ => { })));
    }

    [TestMethod]
    public void BorderBox_PartialBorder_ListsTheVisibleSides()
    {
        MathBorderBox box = Border(static b =>
        {
            b.HideTop = true;
            b.HideRight = true;
        });

        Assert.AreEqual(
            Expect("<mrow style=\"border-bottom:0.05em solid;border-left:0.05em solid\"><mi>x</mi></mrow>"),
            Inline(box));
    }

    [TestMethod]
    public void BorderBox_Strikes_AreBackgroundLayers()
    {
        MathBorderBox box = Border(static b =>
        {
            b.HideTop = true;
            b.HideBottom = true;
            b.HideLeft = true;
            b.HideRight = true;
            b.StrikeHorizontal = true;
            b.StrikeVertical = true;
            b.StrikeBottomLeftToTopRight = true;
            b.StrikeTopLeftToBottomRight = true;
        });

        string diagonal = ",currentcolor calc(50% - 0.025em),currentcolor calc(50% + 0.025em),transparent calc(50% + 0.025em))";
        string expected = "<mrow style=\"background:"
            + "linear-gradient(currentcolor,currentcolor) center/100% 0.05em no-repeat,"
            + "linear-gradient(currentcolor,currentcolor) center/0.05em 100% no-repeat,"
            + "linear-gradient(to bottom right,transparent calc(50% - 0.025em)" + diagonal + ","
            + "linear-gradient(to top right,transparent calc(50% - 0.025em)" + diagonal
            + "\"><mi>x</mi></mrow>";
        Assert.AreEqual(Expect(expected), Inline(box));
    }

    [TestMethod]
    public void BorderBox_WithNothingVisible_IsAPlainMrow()
    {
        MathBorderBox box = Border(static b =>
        {
            b.HideTop = true;
            b.HideBottom = true;
            b.HideLeft = true;
            b.HideRight = true;
        });

        Assert.AreEqual(Expect("<mrow><mi>x</mi></mrow>"), Inline(box));
    }

    [TestMethod]
    public void Phantom_Hidden_IsMphantom()
    {
        Assert.AreEqual(Expect("<mphantom><mi>x</mi></mphantom>"), Inline(Phantom(static p => p.Show = false)));
    }

    [TestMethod]
    public void Phantom_Shown_IsAGroup()
    {
        Assert.AreEqual(Expect("<mrow><mi>x</mi></mrow>"), Inline(Phantom(static _ => { })));
    }

    [TestMethod]
    public void Phantom_ZeroSizes_AreMpadded()
    {
        MathPhantom smashed = Phantom(static p =>
        {
            p.ZeroWidth = true;
            p.ZeroAscent = true;
            p.ZeroDescent = true;
        });
        MathPhantom invisible = Phantom(static p =>
        {
            p.Show = false;
            p.ZeroAscent = true;
            p.ZeroDescent = true;
        });

        Assert.AreEqual(Expect("<mpadded width=\"0\" height=\"0\" depth=\"0\"><mi>x</mi></mpadded>"), Inline(smashed));
        Assert.AreEqual(Expect("<mpadded height=\"0\" depth=\"0\"><mphantom><mi>x</mi></mphantom></mpadded>"), Inline(invisible));
    }

    // ---- Text, preserved nodes, determinism ----

    [TestMethod]
    public void Text_IsEscaped()
    {
        // "<" and ">" are relations (math class R, mo); "&" is class N, so it is an mi (chapter 19 section 6.5.2).
        Assert.AreEqual(Expect("<mo>&lt;</mo><mi>&amp;</mi><mo>&gt;</mo>"), Inline(R("<"), R("&"), R(">")));
    }

    [TestMethod]
    public void Clean_RemovesCharactersThatXmlCannotCarry()
    {
        string dirty = "a\u0001b\uFFFEc\uD800d\uDC00e\U0001D400f\t";

        Assert.AreEqual("abcde\U0001D400f\t", MathMLWriter.Clean(dirty));
        Assert.AreSame("clean", MathMLWriter.Clean("clean"));
    }

    [TestMethod]
    public void PreservedNode_IsLeftOutWithOneWarning()
    {
        var warnings = new List<MathMLWarning>();
        MathZone zone = Zone(
            R("a"),
            new PreservedMathNode(MathStructureFixtures.Payload("one")),
            R("b"),
            new PreservedMathNode(MathStructureFixtures.Payload("two")));

        string xml = MathMLWriter.Write(zone, warnings);

        Assert.AreEqual(Expect("<mi>a</mi><mi>b</mi>"), xml);
        Assert.AreEqual(1, warnings.Count);
        Assert.AreEqual("PS1909", warnings[0].Code);
        StringAssert.StartsWith(warnings[0].Message, "2 preserved");
    }

    [TestMethod]
    public void PreservedNode_NextToOneNode_DoesNotForceAnMrow()
    {
        var fraction = new MathFraction();
        fraction.Numerator.Add(R("a"));
        fraction.Numerator.Add(new PreservedMathNode(MathStructureFixtures.Payload("one")));
        fraction.Denominator.Add(R("b"));

        Assert.AreEqual(Expect("<mfrac><mi>a</mi><mi>b</mi></mfrac>"), Inline(fraction));
    }

    [TestMethod]
    public void Output_IsDeterministic_AndTheSameInEveryCulture()
    {
        MathZone zone = BigEquation();
        string baseline = MathMLWriter.Write(zone);
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            // The test runtime may be in invariant-globalization mode, so a culture is made up: odd signs and digits.
            var odd = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            odd.NumberFormat.NegativeSign = "~";
            odd.NumberFormat.PositiveSign = "#";
            CultureInfo.CurrentCulture = odd;
            Assert.AreEqual(baseline, MathMLWriter.Write(zone));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }

        Assert.AreEqual(baseline, MathMLWriter.Write(zone.Clone()));
    }

    [TestMethod]
    public void Output_IsWellFormed_AndUsesOnlyMathMLCoreElements()
    {
        var document = XDocument.Parse(MathMLWriter.Write(BigEquation()));

        XNamespace ns = Ns;
        Assert.AreEqual(ns + "math", document.Root!.Name);
        foreach (XElement element in document.Descendants())
        {
            Assert.AreEqual(ns, element.Name.Namespace, element.Name.LocalName);
            CollectionAssert.Contains(s_coreElements, element.Name.LocalName);
        }

        Assert.AreEqual("inline", (string?)document.Root.Attribute("display"));
    }

    [TestMethod]
    public void WriteToAnXmlWriter_EmbedsTheMathElement()
    {
        var builder = new System.Text.StringBuilder();
        using (var xml = XmlWriter.Create(builder, new XmlWriterSettings { OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Fragment }))
        {
            xml.WriteStartElement("p");
            MathMLWriter.Write(Zone(R("x")), xml);
            xml.WriteEndElement();
        }

        Assert.AreEqual("<p><math xmlns=\"" + Ns + "\" display=\"inline\"><mi>x</mi></math></p>", builder.ToString());
    }

    // ---- Depth ----

    [TestMethod]
    public void DeepTree_IsWrittenWithoutRecursion()
    {
        const int Depth = 20_000;

        // Built from the inside out, so that each attachment looks at one ancestor only.
        var root = new MathSuperscript();
        root.Base.Add(R("x"));
        root.Superscript.Add(R("1"));
        for (int i = 1; i < Depth; i++)
        {
            var outer = new MathSuperscript();
            outer.Base.Add(R("x"));
            AttachUnchecked(outer.Superscript, root);
            root = outer;
        }
        var zone = new MathZone();
        FieldInfo nodes = typeof(MathZone).GetField("_nodes", BindingFlags.Instance | BindingFlags.NonPublic)!;
        ((MathNodeList)nodes.GetValue(zone)!).AttachLast(root);

        string? xml = null;
        Exception? failure = null;

        // A small stack proves the walk does not recurse: a recursive writer needs several hundred bytes per level.
        var thread = new Thread(
            () =>
            {
                try
                {
                    xml = MathMLWriter.Write(zone);
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            },
            maxStackSize: 256 * 1024);
        thread.Start();
        thread.Join();

        Assert.IsNull(failure, failure?.ToString());
        Assert.IsNotNull(xml);
        int opened = 0;
        int deepest = 0;
        int depth = 0;
        using var reader = XmlReader.Create(new StringReader(xml));
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "msup")
            {
                opened++;
            }

            if (reader.NodeType == XmlNodeType.Element && !reader.IsEmptyElement)
            {
                depth++;
                deepest = Math.Max(deepest, depth);
            }
            else if (reader.NodeType == XmlNodeType.EndElement)
            {
                depth--;
            }
        }

        Assert.AreEqual(Depth, opened);
        Assert.AreEqual(Depth + 2, deepest, "math, then one msup per level, and the innermost mn.");
        Assert.AreEqual(0, depth);
    }

    [TestMethod]
    public void DeepTreeAtTheModelLimit_IsWritten()
    {
        // The model refuses more than 64 levels: a chain of fractions at that limit through the public API.
        var root = new MathFraction();
        root.Denominator.Add(R("d"));
        MathFraction current = root;
        for (int level = 2; level <= 64; level++)
        {
            var next = new MathFraction();
            next.Denominator.Add(R("d"));
            current.Numerator.Add(next);
            current = next;
        }

        current.Numerator.Add(R("n"));
        var tooDeep = new MathFraction();
        Assert.ThrowsExactly<InvalidOperationException>(() => current.Numerator.Add(tooDeep));

        string xml = Inline(root);

        Assert.AreEqual(64, CountOf(xml, "<mfrac>"));
        Assert.AreEqual(64, CountOf(xml, "</mfrac>"));
    }

    private static int CountOf(string text, string value)
    {
        int count = 0;
        for (int index = text.IndexOf(value, StringComparison.Ordinal); index >= 0; index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static MathZone BigEquation()
    {
        MathFraction fraction = Fraction(MathFractionKind.NoBar);
        var radical = new MathRadical();
        radical.Base.Add(R("x"));
        radical.Degree.Add(R("3"));
        var delimiter = new MathDelimiter { SeparatorCharacter = "," };
        delimiter.Arguments[0].Add(radical);
        delimiter.AddArgument().Add(Nary(Sum, false, false));
        var matrix = new MathMatrix(2, 2);
        matrix.SetColumnAlignment(1, MathHorizontalAlignment.Right);
        matrix[0, 0].Add(R("a"));
        matrix[1, 1].Add(R("d"));
        var array = new MathEquationArray();
        array.Rows[0].Add(R("p"));
        MathRun point = R("=");
        point.Properties.AlignmentPoint = true;
        array.Rows[0].Add(point);
        array.Rows[0].Add(R("q"));
        var accent = new MathAccent();
        accent.Base.Add(R("v"));
        var function = new MathFunction();
        function.Name.Add(R("f"));
        function.Base.Add(accent);
        var script = new MathPreSubSuperscript();
        script.Base.Add(R("y"));
        script.Superscript.Add(R("2"));
        var group = new MathGroupCharacter();
        group.Base.Add(Border(static b => b.StrikeHorizontal = true));
        var limit = new MathUpperLimit();
        limit.Base.Add(R("t"));
        limit.Limit.Add(Phantom(static p => p.ZeroWidth = true));
        var bar = new MathBar { Position = MathVerticalPosition.Top };
        bar.Base.Add(new MathBox());
        bar.Base.ArgumentSize = -1;
        return Zone(fraction, delimiter, matrix, array, function, script, group, limit, bar);
    }
}

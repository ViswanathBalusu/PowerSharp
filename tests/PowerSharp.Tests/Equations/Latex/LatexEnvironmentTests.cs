// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Equations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations.Latex;

/// <summary>
/// Tests of the environment mapper of the LaTeX reader (T19.06.04, FR-MTH-113): the matrix family, <c>array</c> with its column
/// specification, <c>cases</c>, the aligning and gathering environments and <c>equation</c> against OMML goldens written from the table of
/// chapter 19 section 6.3 (ECMA-376-1 section 22.1). The sketch writer shows neither the alignment points of runs nor the column alignments of
/// a matrix, so those are checked through the model with the helpers below.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-113")]
public sealed class LatexEnvironmentTests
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

    // An argument element, with the size when the model declares one.
    private static string E(string content, int? size = null)
    {
        string sized = size is null ? string.Empty : "<m:argPr><m:argSz m:val=\"" + size + "\"/></m:argPr>";
        return Tag("m:e", sized + content);
    }

    private static string Matrix(params string[][] rows)
    {
        return Tag("m:m", string.Concat(rows.Select(static row => Tag("m:mr", string.Concat(row)))));
    }

    private static string Delimited(string open, string close, string content)
    {
        return Tag("m:d", Tag("m:dPr", Value("m:begChr", open) + Value("m:endChr", close)) + E(content));
    }

    private static string EqArr(params string[] rows)
    {
        return Tag("m:eqArr", string.Concat(rows.Select(static row => E(row))));
    }

    private static string Fraction(string numerator, string denominator)
    {
        return Tag("m:f", Tag("m:num", numerator) + Tag("m:den", denominator));
    }

    private static MathZone Map(string latex)
    {
        return LatexStructureMapper.Map(LatexParser.Parse(latex), latex);
    }

    private static void Check(string latex, string expectedContent)
    {
        Assert.AreEqual(Zone(expectedContent), MathOmmlSketch.Write(Map(latex)), latex);
    }

    private static MathParseException Fails(string latex)
    {
        return Assert.Throws<MathParseException>(() => Map(latex));
    }

    private static (MathZone Zone, IReadOnlyList<LatexMappingWarning> Warnings) MapWithWarnings(string latex)
    {
        var mapper = new LatexStructureMapper(latex);
        MathZone zone = mapper.MapFormula(LatexParser.Parse(latex));
        return (zone, mapper.Warnings);
    }

    private static T Only<T>(MathZone zone)
        where T : MathNode
    {
        Assert.HasCount(1, zone.Nodes);
        return Assert.IsInstanceOfType<T>(zone.Nodes[0]);
    }

    // The text of a row of an equation array with "&" in front of each run that declares an alignment point and a placeholder for a structure.
    private static string Shape(MathArgument row)
    {
        var text = new StringBuilder();
        foreach (MathNode node in row.Nodes)
        {
            if (node is MathRun run)
            {
                text.Append(run.Properties.AlignmentPoint == true ? "&" : string.Empty).Append(run.Text);
            }
            else
            {
                text.Append('[').Append(node.GetType().Name).Append(']');
            }
        }

        return text.ToString();
    }

    private static void AssertShapes(MathEquationArray array, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, array.Rows.Select(Shape).ToArray());
    }

    // The declared alignment of each column: l, r, or "." for a column that declares none.
    private static string Alignments(MathMatrix matrix)
    {
        var text = new StringBuilder();
        for (int column = 0; column < matrix.ColumnCount; column++)
        {
            text.Append(matrix.GetDeclaredColumnAlignment(column) switch
            {
                MathHorizontalAlignment.Left => 'l',
                MathHorizontalAlignment.Right => 'r',
                MathHorizontalAlignment.Center => 'c',
                _ => '.',
            });
        }

        return text.ToString();
    }

    private static string Repeat(string text, int count)
    {
        return string.Concat(Enumerable.Repeat(text, count));
    }

    // ---- The matrix family ----

    [TestMethod]
    public void Matrix_MapsToAMatrixWithoutDelimiters()
    {
        Check(
            @"\begin{matrix} a & b \\ c & d \end{matrix}",
            Matrix([E(R("a")), E(R("b"))], [E(R("c")), E(R("d"))]));
    }

    [TestMethod]
    public void MatrixCells_AreFormulas()
    {
        Check(
            @"\begin{matrix} \frac{a}{b} & x^2 \end{matrix}",
            Matrix([E(Fraction(R("a"), R("b"))), E(Tag("m:sSup", Tag("m:e", R("x")) + Tag("m:sup", R("2"))))]));
    }

    [TestMethod]
    [DataRow("pmatrix", "(", ")")]
    [DataRow("bmatrix", "[", "]")]
    [DataRow("Bmatrix", "{", "}")]
    [DataRow("vmatrix", "|", "|")]
    [DataRow("Vmatrix", "‖", "‖")]
    public void DelimitedMatrices_MapToAMatrixInsideDelimiters(string name, string open, string close)
    {
        Check(
            @"\begin{" + name + @"} a & b \\ c & d \end{" + name + "}",
            Delimited(open, close, Matrix([E(R("a")), E(R("b"))], [E(R("c")), E(R("d"))])));
    }

    [TestMethod]
    public void SmallMatrix_GivesEveryCellTheArgumentSizeMinusOne()
    {
        Check(
            @"\begin{smallmatrix} a & b \\ c \end{smallmatrix}",
            Matrix([E(R("a"), -1), E(R("b"), -1)], [E(R("c"), -1), E(string.Empty, -1)]));
    }

    [TestMethod]
    public void ShortRows_AreCompletedWithEmptyCells()
    {
        Check(
            @"\begin{matrix} a & b & c \\ d \\ & e \end{matrix}",
            Matrix(
                [E(R("a")), E(R("b")), E(R("c"))],
                [E(R("d")), E(string.Empty), E(string.Empty)],
                [E(string.Empty), E(R("e")), E(string.Empty)]));
    }

    [TestMethod]
    public void AMatrixWithOneCell_IsAOneByOneMatrix()
    {
        Check(@"\begin{matrix} a \end{matrix}", Matrix([E(R("a"))]));
        Check(@"\begin{matrix}\end{matrix}", Matrix([E(string.Empty)]));
    }

    [TestMethod]
    public void ARowBreakBeforeTheEnd_DoesNotStartARow()
    {
        Check(@"\begin{matrix} a & b \\ \end{matrix}", Matrix([E(R("a")), E(R("b"))]));
    }

    [TestMethod]
    public void TheVerticalSpaceAfterARowBreak_IsSkipped()
    {
        Check(@"\begin{matrix} a \\[2pt] b \end{matrix}", Matrix([E(R("a"))], [E(R("b"))]));
    }

    [TestMethod]
    public void Matrices_NestAndTakeScripts()
    {
        Check(
            @"\begin{pmatrix} \begin{matrix} a \end{matrix} & b \end{pmatrix}^2",
            Tag(
                "m:sSup",
                Tag("m:e", Delimited("(", ")", Matrix([E(Matrix([E(R("a"))])), E(R("b"))]))) + Tag("m:sup", R("2"))));
        Check(
            @"A = \begin{bmatrix} 1 \end{bmatrix} + x",
            R("A=") + Delimited("[", "]", Matrix([E(R("1"))])) + R("+x"));
    }

    [TestMethod]
    public void MatrixColumns_DeclareNoAlignment()
    {
        MathMatrix matrix = Only<MathMatrix>(Map(@"\begin{matrix} a & b \end{matrix}"));

        Assert.AreEqual("..", Alignments(matrix));
        Assert.IsNull(matrix.BaseJustification);
    }

    // ---- array ----

    [TestMethod]
    public void Array_DeclaresTheAlignmentOfItsLeftAndRightColumns()
    {
        MathMatrix matrix = Only<MathMatrix>(Map(@"\begin{array}{lcr} a & b & c \\ d & e & f \end{array}"));

        Assert.AreEqual(2, matrix.RowCount);
        Assert.AreEqual(3, matrix.ColumnCount);
        Assert.AreEqual("l.r", Alignments(matrix));
        Assert.AreEqual(MathHorizontalAlignment.Left, matrix.GetColumnAlignment(0));
        Assert.AreEqual(MathHorizontalAlignment.Center, matrix.GetColumnAlignment(1));
        Assert.AreEqual(MathHorizontalAlignment.Right, matrix.GetColumnAlignment(2));
        Check(
            @"\begin{array}{lcr} a & b & c \\ d & e & f \end{array}",
            Matrix([E(R("a")), E(R("b")), E(R("c"))], [E(R("d")), E(R("e")), E(R("f"))]));
    }

    [TestMethod]
    public void Array_HasAsManyColumnsAsItsSpecification()
    {
        MathMatrix matrix = Only<MathMatrix>(Map(@"\begin{array}{rrr} a \end{array}"));

        Assert.AreEqual(1, matrix.RowCount);
        Assert.AreEqual(3, matrix.ColumnCount);
        Assert.AreEqual("rrr", Alignments(matrix));
    }

    [TestMethod]
    public void ArrayRules_AreDroppedWithOneWarning()
    {
        const string Latex = @"\begin{array}{|l|r|} a & b \\ \hline c & d \end{array}";

        (MathZone zone, IReadOnlyList<LatexMappingWarning> warnings) = MapWithWarnings(Latex);

        MathMatrix matrix = Only<MathMatrix>(zone);
        Assert.AreEqual("lr", Alignments(matrix));
        Assert.AreEqual(2, warnings.Count);
        Assert.AreEqual(Latex.IndexOf('|', StringComparison.Ordinal), warnings[0].Position);
        Assert.AreEqual(1, warnings[0].Length);
        Assert.AreEqual(Latex.IndexOf(@"\hline", StringComparison.Ordinal), warnings[1].Position);
        Assert.AreEqual(@"\hline".Length, warnings[1].Length);
        Assert.Contains("rule", warnings[0].Message);
        Assert.Contains("rule", warnings[1].Message);
    }

    [TestMethod]
    public void ColumnMaterial_IsDroppedWithAWarning()
    {
        const string Latex = @"\begin{array}{@{}l@{\,}>{\bf}r<{x}c !{ab}} a & b & c \end{array}";

        (MathZone zone, IReadOnlyList<LatexMappingWarning> warnings) = MapWithWarnings(Latex);

        Assert.AreEqual("lr.", Alignments(Only<MathMatrix>(zone)));
        Assert.AreEqual(5, warnings.Count);
        Assert.AreEqual(Latex.IndexOf("@{}", StringComparison.Ordinal), warnings[0].Position);
        Assert.AreEqual(3, warnings[0].Length);
        Assert.AreEqual(Latex.IndexOf(@"@{\,}", StringComparison.Ordinal), warnings[1].Position);
        Assert.AreEqual(5, warnings[1].Length);
        Assert.AreEqual(Latex.IndexOf(">{", StringComparison.Ordinal), warnings[2].Position);
        Assert.AreEqual(@">{\bf}".Length, warnings[2].Length);
        Assert.AreEqual(Latex.IndexOf("<{", StringComparison.Ordinal), warnings[3].Position);
        Assert.AreEqual("<{x}".Length, warnings[3].Length);
        Assert.AreEqual(Latex.IndexOf("!{", StringComparison.Ordinal), warnings[4].Position);
        Assert.AreEqual("!{ab}".Length, warnings[4].Length);
    }

    [TestMethod]
    public void Array_TakesThePositionAsTheVerticalAlignment()
    {
        Assert.AreEqual(MathVerticalAlignment.Top, Only<MathMatrix>(Map(@"\begin{array}[t]{c} a \end{array}")).BaseJustification);
        Assert.AreEqual(MathVerticalAlignment.Bottom, Only<MathMatrix>(Map(@"\begin{array}[b]{c} a \end{array}")).BaseJustification);
        Assert.IsNull(Only<MathMatrix>(Map(@"\begin{array}[c]{c} a \end{array}")).BaseJustification);
        Assert.IsNull(Only<MathMatrix>(Map(@"\begin{array}{c} a \end{array}")).BaseJustification);
    }

    [TestMethod]
    public void ARowWithMoreCellsThanColumns_FailsAtTheExtraCell()
    {
        const string Latex = @"\begin{array}{lr} a & b \\ c & d & e \end{array}";

        MathParseException error = Fails(Latex);

        Assert.AreEqual(LatexErrorCodes.Syntax, error.Code);
        Assert.AreEqual(Latex.LastIndexOf('&'), error.Position);
        Assert.AreEqual(1, error.Length);
        Assert.Contains("more cells", error.Message);
    }

    [TestMethod]
    [DataRow(@"\begin{array}{lxr} a \end{array}", 15, false)]
    [DataRow(@"\begin{array}{l p{3cm}} a \end{array}", 16, true)]
    [DataRow(@"\begin{array}{*{2}{c}} a \end{array}", 14, true)]
    [DataRow(@"\begin{array}{l@} a \end{array}", 15, false)]
    [DataRow(@"\begin{array}{|} a \end{array}", 14, false)]
    [DataRow(@"\begin{array}{} a \end{array}", 0, false)]
    public void ABadColumnSpecification_FailsAtTheCharacter(string latex, int position, bool unsupported)
    {
        MathParseException error = Fails(latex);

        Assert.AreEqual(unsupported ? LatexErrorCodes.Unsupported : LatexErrorCodes.Syntax, error.Code);
        Assert.AreEqual(position, error.Position);
    }

    // ---- cases ----

    [TestMethod]
    [DataRow("cases")]
    [DataRow("dcases")]
    public void Cases_MapToABraceOverAnEquationArrayWithAlignmentPoints(string name)
    {
        string latex = @"f = \begin{" + name + @"} a & x \\ b & y \end{" + name + "}";

        Check(
            latex,
            R("f=") + Tag("m:d", Tag("m:dPr", Value("m:begChr", "{") + Value("m:endChr", string.Empty)) + E(EqArr(R("a") + R("x"), R("b") + R("y")))));
        var delimiter = (MathDelimiter)Map(latex).Nodes[1];
        MathEquationArray array = Assert.IsInstanceOfType<MathEquationArray>(delimiter.Arguments[0].Nodes.Single());
        AssertShapes(array, "a&x", "b&y");
        Assert.AreEqual("{", delimiter.BeginCharacter);
        Assert.AreEqual(string.Empty, delimiter.EndCharacter);
    }

    [TestMethod]
    public void ACaseWithoutACondition_HasNoAlignmentPoint()
    {
        MathDelimiter delimiter = Only<MathDelimiter>(Map(@"\begin{cases} a \\ b & c \end{cases}"));
        MathEquationArray array = Assert.IsInstanceOfType<MathEquationArray>(delimiter.Arguments[0].Nodes.Single());

        AssertShapes(array, "a", "b&c");
    }

    // ---- aligned, align, split ----

    [TestMethod]
    [DataRow("aligned")]
    [DataRow("align")]
    [DataRow("align*")]
    [DataRow("split")]
    public void AligningEnvironments_MapToAnEquationArrayWithAnAlignmentPointAtEachAmpersand(string name)
    {
        string latex = @"\begin{" + name + @"} a &= b \\ c &= d \end{" + name + "}";

        Check(latex, EqArr(R("a") + R("=b"), R("c") + R("=d")));
        AssertShapes(Only<MathEquationArray>(Map(latex)), "a&=b", "c&=d");
    }

    [TestMethod]
    public void AnAlignmentPoint_IsTheFirstRunOfItsCell()
    {
        MathEquationArray array = Only<MathEquationArray>(Map(@"\begin{aligned} x &= y + 1 \end{aligned}"));

        MathNode[] nodes = [.. array.Rows[0].Nodes];
        Assert.HasCount(2, nodes);
        var first = (MathRun)nodes[0];
        var second = (MathRun)nodes[1];
        Assert.AreEqual("x", first.Text);
        Assert.IsNull(first.Properties.AlignmentPoint);
        Assert.AreEqual("=y+1", second.Text);
        Assert.IsTrue(second.Properties.EffectiveAlignmentPoint);
    }

    [TestMethod]
    public void ALeadingAmpersand_PutsTheAlignmentPointAtTheStartOfTheRow()
    {
        MathEquationArray array = Only<MathEquationArray>(Map(@"\begin{aligned} &= b \\ &= c \end{aligned}"));

        AssertShapes(array, "&=b", "&=c");
    }

    [TestMethod]
    public void SeveralAmpersands_MakeSeveralAlignmentPoints()
    {
        MathEquationArray array = Only<MathEquationArray>(Map(@"\begin{align} a &= b & c &= d \\ e &= f \end{align}"));

        AssertShapes(array, "a&=b&c&=d", "e&=f");
    }

    [TestMethod]
    public void AnEmptyCell_KeepsItsAlignmentPointWithAnEmptyRun()
    {
        MathEquationArray array = Only<MathEquationArray>(Map(@"\begin{align} a && b \end{align}"));

        AssertShapes(array, "a&&b");
        Assert.AreEqual(3, array.Rows[0].Nodes.Count);
    }

    [TestMethod]
    public void ACellThatStartsWithAStructure_GetsAnEmptyRunAsItsAlignmentPoint()
    {
        string latex = @"\begin{aligned} a &\frac{b}{c} \end{aligned}";

        MathEquationArray array = Only<MathEquationArray>(Map(latex));

        AssertShapes(array, "a&[MathFraction]");
        Check(latex, EqArr(R("a") + R(string.Empty) + Fraction(R("b"), R("c"))));
    }

    [TestMethod]
    public void ARowWithoutAmpersand_HasNoAlignmentPoint()
    {
        MathEquationArray array = Only<MathEquationArray>(Map(@"\begin{aligned} a &= b \\ c \end{aligned}"));

        AssertShapes(array, "a&=b", "c");
    }

    [TestMethod]
    public void AnEquationArray_HasAtLeastOneRow()
    {
        MathEquationArray array = Only<MathEquationArray>(Map(@"\begin{aligned}\end{aligned}"));

        Assert.HasCount(1, array.Rows);
        Assert.IsEmpty(array.Rows[0].Nodes);
    }

    [TestMethod]
    public void TheRowsOfAnArray_AreOneArgumentEach()
    {
        Check(
            @"\begin{aligned} a \\ b \\ c \end{aligned}",
            EqArr(R("a"), R("b"), R("c")));
    }

    [TestMethod]
    public void TheCellsOfAnEquationArray_AreFormulas()
    {
        Check(
            @"\begin{aligned} \sum_{i} x_i &= \frac{1}{2} \end{aligned}",
            EqArr(
                Tag(
                    "m:nary",
                    Tag("m:naryPr", Value("m:chr", "∑") + Value("m:supHide", "1"))
                    + Tag("m:sub", R("i")) + Tag("m:sup") + Tag("m:e", Tag("m:sSub", Tag("m:e", R("x")) + Tag("m:sub", R("i")))))
                + R("=") + Fraction(R("1"), R("2"))));
    }

    // ---- gathered, gather ----

    [TestMethod]
    [DataRow("gathered")]
    [DataRow("gather")]
    public void GatheringEnvironments_MapToAnEquationArrayWithoutAlignmentPoints(string name)
    {
        string latex = @"\begin{" + name + @"} a = b \\ c \end{" + name + "}";

        Check(latex, EqArr(R("a=b"), R("c")));
        AssertShapes(Only<MathEquationArray>(Map(latex)), "a=b", "c");
    }

    [TestMethod]
    [DataRow("gathered")]
    [DataRow("gather")]
    public void AnAmpersandInAGatheringEnvironment_FailsAtTheAmpersand(string name)
    {
        string latex = @"\begin{" + name + @"} a \\ b & c \end{" + name + "}";

        MathParseException error = Fails(latex);

        Assert.AreEqual(LatexErrorCodes.Syntax, error.Code);
        Assert.AreEqual(latex.IndexOf('&', StringComparison.Ordinal), error.Position);
        Assert.AreEqual(1, error.Length);
        Assert.Contains("aligned", error.Message);
    }

    // ---- position ----

    [TestMethod]
    public void TheOptionalPosition_DeclaresTheVerticalAlignmentOfTheArray()
    {
        Assert.AreEqual(MathVerticalAlignment.Top, Only<MathEquationArray>(Map(@"\begin{aligned}[t] a &= b \end{aligned}")).BaseJustification);
        Assert.AreEqual(MathVerticalAlignment.Bottom, Only<MathEquationArray>(Map(@"\begin{gathered}[b] a \end{gathered}")).BaseJustification);
        Assert.IsNull(Only<MathEquationArray>(Map(@"\begin{aligned}[c] a &= b \end{aligned}")).BaseJustification);
        Assert.IsNull(Only<MathEquationArray>(Map(@"\begin{aligned} a &= b \end{aligned}")).BaseJustification);
    }

    [TestMethod]
    [DataRow(@"\begin{aligned}[x] a \end{aligned}", 16)]
    [DataRow(@"\begin{array}[top]{c} a \end{array}", 14)]
    public void AnUnknownPosition_FailsAtTheOption(string latex, int position)
    {
        MathParseException error = Fails(latex);

        Assert.AreEqual(LatexErrorCodes.Syntax, error.Code);
        Assert.AreEqual(position, error.Position);
    }

    // ---- equation ----

    [TestMethod]
    [DataRow("equation")]
    [DataRow("equation*")]
    public void Equation_IsItsContent(string name)
    {
        Check(@"\begin{" + name + @"} a = \frac{b}{c} \end{" + name + "}", R("a=") + Fraction(R("b"), R("c")));
    }

    [TestMethod]
    public void Equation_JoinsTheRunsAroundIt()
    {
        Check(@"x + \begin{equation} y \end{equation} + z", R("x+y+z"));
    }

    [TestMethod]
    public void ASecondRowInEquation_FailsAtTheRowBreak()
    {
        const string Latex = @"\begin{equation} a \\ b \end{equation}";

        MathParseException error = Fails(Latex);

        Assert.AreEqual(LatexErrorCodes.Syntax, error.Code);
        Assert.AreEqual(Latex.IndexOf(@"\\", StringComparison.Ordinal), error.Position);
        Assert.AreEqual(2, error.Length);
        Assert.Contains("aligned", error.Message);
    }

    [TestMethod]
    public void AnAmpersandInEquation_FailsAtTheAmpersand()
    {
        const string Latex = @"\begin{equation*} a & b \end{equation*}";

        MathParseException error = Fails(Latex);

        Assert.AreEqual(LatexErrorCodes.Syntax, error.Code);
        Assert.AreEqual(Latex.IndexOf('&', StringComparison.Ordinal), error.Position);
        Assert.AreEqual(1, error.Length);
    }

    // ---- commands that have no counterpart ----

    [TestMethod]
    [DataRow(@"\label{eq:1}")]
    [DataRow(@"\tag{1}")]
    [DataRow(@"\tag*{(1)}")]
    [DataRow(@"\nonumber")]
    [DataRow(@"\notag")]
    [DataRow(@"\hline")]
    public void NumberingAndRules_AreDroppedWithAWarning(string command)
    {
        string latex = @"\begin{aligned} a &= b " + command + @" \end{aligned}";

        (MathZone zone, IReadOnlyList<LatexMappingWarning> warnings) = MapWithWarnings(latex);

        AssertShapes(Only<MathEquationArray>(zone), "a&=b");
        LatexMappingWarning warning = warnings.Single();
        Assert.AreEqual(latex.IndexOf(command, StringComparison.Ordinal), warning.Position);
        Assert.AreEqual(command.Length, warning.Length);
        Assert.Contains("dropped", warning.Message);
    }

    [TestMethod]
    public void ATagOutsideAnEnvironment_IsDroppedToo()
    {
        (MathZone zone, IReadOnlyList<LatexMappingWarning> warnings) = MapWithWarnings(@"E = m c^2 \tag{1}");

        Assert.AreEqual(1, warnings.Count);
        Assert.AreEqual(Zone(R("E=m") + Tag("m:sSup", Tag("m:e", R("c")) + Tag("m:sup", R("2")))), MathOmmlSketch.Write(zone));
    }

    // ---- limits ----

    [TestMethod]
    public void AMatrixOfTheLimit_Maps()
    {
        string row = Repeat("& ", 99) + "x";
        string latex = @"\begin{matrix} " + string.Join(@" \\ ", Enumerable.Repeat(row, 100)) + @" \end{matrix}";

        MathMatrix matrix = Only<MathMatrix>(Map(latex));

        Assert.AreEqual(100, matrix.RowCount);
        Assert.AreEqual(100, matrix.ColumnCount);
    }

    [TestMethod]
    public void AMatrixBeyondTheLimit_FailsWithPSA1906AtTheEnvironment()
    {
        string row = Repeat("& ", 99) + "x";
        string latex = @"\begin{matrix} " + string.Join(@" \\ ", Enumerable.Repeat(row, 101)) + @" \end{matrix}";

        MathParseException error = Fails(latex);

        Assert.AreEqual(LatexErrorCodes.Limit, error.Code);
        Assert.AreEqual(0, error.Position);
        Assert.Contains("Math.MaxMatrixCells", error.Message);
    }

    [TestMethod]
    public void NestedEnvironmentsAtTheNestingLimit_MapAndBeyondItFail()
    {
        // A delimited matrix is two structures: the delimiter and the matrix.
        string open = Repeat(@"\begin{pmatrix}", 32);
        string close = Repeat(@"\end{pmatrix}", 32);

        MathZone zone = Map(open + "x" + close);

        int depth = 0;
        MathNode node = zone.Nodes[0];
        while (true)
        {
            depth++;
            if (node is MathDelimiter delimiter)
            {
                node = delimiter.Arguments[0].Nodes[0];
            }
            else if (node is MathMatrix matrix && matrix[0, 0].Nodes.Count > 0 && matrix[0, 0].Nodes[0] is not MathRun)
            {
                node = matrix[0, 0].Nodes[0];
            }
            else
            {
                break;
            }
        }

        Assert.AreEqual(64, depth);
        Assert.AreEqual(LatexErrorCodes.Limit, Fails(Repeat(@"\begin{pmatrix}", 33) + "x" + Repeat(@"\end{pmatrix}", 33)).Code);
    }

    [TestMethod]
    public void FailuresAreReportedToTheReporter()
    {
        const string Latex = @"\begin{gather} a & b \end{gather}";
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        Assert.Throws<MathParseException>(() => LatexStructureMapper.Map(LatexParser.Parse(Latex, reporter: reporter), Latex, reporter));

        Assert.AreEqual(LatexErrorCodes.Syntax, sink.Diagnostics.Single().Code);
    }
}

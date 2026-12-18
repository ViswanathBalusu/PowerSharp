// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Package;
using PowerSharp.Testing;
using PowerSharp.Tests.Spreadsheet.Package;

namespace PowerSharp.Tests.Spreadsheet.Formulas;

/// <summary>
/// Tests of the formula parser and syntax tree (T16.20.02, spec 16 FR-CHM-300, FR-CHM-303, FR-CHM-273 and FR-CHM-901, section 6.11.2): the
/// precedence table and left associativity, the comma rule at the top level, inside arguments and inside parentheses, the offsets of errors, the
/// limits on length, nesting, function nesting and arguments, <c>Cell.SetFormula</c>, and PS1620 for a stored formula that does not parse. The
/// expected trees, offsets and values are worked out by hand from the grammar of section 6.11.2; the numeric results of <c>-2^2</c> and
/// <c>2^3^2</c> come from a small evaluator in this file, not from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FormulaParserTests
{
    private static string Tree(string text, FormulaParseContext context = FormulaParseContext.CellFormula, ChartWorkbookOptions? options = null)
    {
        return FormulaParser.Parse(text, context, options).ToString();
    }

    private static FormulaSyntaxException Rejected(string text, FormulaParseContext context = FormulaParseContext.CellFormula, ChartWorkbookOptions? options = null)
    {
        return Assert.ThrowsExactly<FormulaSyntaxException>(() => FormulaParser.Parse(text, context, options), text);
    }

    private static ChartWorkbook NewBook(ChartWorkbookOptions? options = null)
    {
        var book = new ChartWorkbook(options ?? ChartWorkbookOptions.Default);
        book.AddWorksheet("Sheet1");
        return book;
    }

    // Numbers, the arithmetic operators, groups and signs only: enough to check what the shape of a tree means.
    private static double Evaluate(FormulaExpression node)
    {
        return node switch
        {
            FormulaNumberExpression number => number.Value,
            FormulaParenthesesExpression group => Evaluate(group.Inner),
            FormulaUnaryExpression { Operator: FormulaUnaryOperator.Negate } unary => -Evaluate(unary.Operand),
            FormulaUnaryExpression { Operator: FormulaUnaryOperator.Plus } unary => Evaluate(unary.Operand),
            FormulaUnaryExpression { Operator: FormulaUnaryOperator.Percent } unary => Evaluate(unary.Operand) / 100d,
            FormulaBinaryExpression binary => binary.Operator switch
            {
                FormulaBinaryOperator.Power => Math.Pow(Evaluate(binary.Left), Evaluate(binary.Right)),
                FormulaBinaryOperator.Multiply => Evaluate(binary.Left) * Evaluate(binary.Right),
                FormulaBinaryOperator.Divide => Evaluate(binary.Left) / Evaluate(binary.Right),
                FormulaBinaryOperator.Add => Evaluate(binary.Left) + Evaluate(binary.Right),
                FormulaBinaryOperator.Subtract => Evaluate(binary.Left) - Evaluate(binary.Right),
                _ => throw new AssertFailedException("unexpected operator"),
            },
            _ => throw new AssertFailedException("unexpected node " + node.Kind),
        };
    }

    // ------------------------------------------------------------------ precedence and associativity

    [TestMethod]
    [Requirement("FR-CHM-303")]
    public void Precedence_NegationBindsTighterThanPower_SoMinusTwoSquaredIsFour()
    {
        FormulaExpression root = FormulaParser.Parse("-2^2");

        Assert.AreEqual("(^ (neg 2) 2)", root.ToString());
        Assert.AreEqual(4d, Evaluate(root));
    }

    [TestMethod]
    [Requirement("FR-CHM-303")]
    public void Associativity_PowerIsLeftAssociative_SoTwoCubedSquaredIs64()
    {
        FormulaExpression root = FormulaParser.Parse("2^3^2");

        Assert.AreEqual("(^ (^ 2 3) 2)", root.ToString());
        Assert.AreEqual(64d, Evaluate(root));
    }

    [TestMethod]
    [Requirement("FR-CHM-303")]
    [DataRow("1+2*3", "(+ 1 (* 2 3))", 7d)]
    [DataRow("1*2+3", "(+ (* 1 2) 3)", 5d)]
    [DataRow("10-4-3", "(- (- 10 4) 3)", 3d)]
    [DataRow("16/4/2", "(/ (/ 16 4) 2)", 2d)]
    [DataRow("2*3^2", "(* 2 (^ 3 2))", 18d)]
    [DataRow("-3*2", "(* (neg 3) 2)", -6d)]
    [DataRow("2^-1", "(^ 2 (neg 1))", 0.5d)]
    [DataRow("2^-1^2", "(^ (^ 2 (neg 1)) 2)", 0.25d)]
    [DataRow("50%^2", "(^ (% 50) 2)", 0.25d)]
    [DataRow("2^200%", "(^ 2 (% 200))", 4d)]
    [DataRow("-50%", "(% (neg 50))", -0.5d)]
    [DataRow("--1", "(neg (neg 1))", 1d)]
    [DataRow("+-+1", "(plus (neg (plus 1)))", -1d)]
    [DataRow("(1+2)*3", "(* (group (+ 1 2)) 3)", 9d)]
    [DataRow("1-(2-3)", "(- 1 (group (- 2 3)))", 2d)]
    [DataRow("2^(3^2)", "(^ 2 (group (^ 3 2)))", 512d)]
    [DataRow("1%%", "(% (% 1))", 0.0001d)]
    public void Precedence_ArithmeticFollowsTheTable(string text, string tree, double value)
    {
        FormulaExpression root = FormulaParser.Parse(text);

        Assert.AreEqual(tree, root.ToString(), text);
        Assert.AreEqual(value, Evaluate(root), 1e-12, text);
    }

    [TestMethod]
    [Requirement("FR-CHM-303")]
    [DataRow("1&2=3", "(= (& 1 2) 3)")]
    [DataRow("1+2&3", "(& (+ 1 2) 3)")]
    [DataRow("\"a\"&\"b\"&\"c\"", "(& (& \"a\" \"b\") \"c\")")]
    [DataRow("1<2<3", "(< (< 1 2) 3)")]
    [DataRow("1=2<>3", "(<> (= 1 2) 3)")]
    [DataRow("1<=2>=3", "(>= (<= 1 2) 3)")]
    [DataRow("A1>B1", "(> A1 B1)")]
    [DataRow("-A1:B2", "(neg A1:B2)")]
    [DataRow("-A1%", "(% (neg A1))")]
    [DataRow("A1:B2 B1:C3", "(isect A1:B2 B1:C3)")]
    [DataRow("A1 B1:C1", "(isect A1 B1:C1)")]
    [DataRow("A1:B1:C1", "(: A1:B1 C1)")]
    [DataRow("A1 :B1", "(: A1 B1)")]
    [DataRow("(A1):B1", "(: (group A1) B1)")]
    [DataRow("A1:'Sheet2'!B1", "(: A1 Sheet2!B1)")]
    [DataRow("-A1 B1", "(neg (isect A1 B1))")]
    [DataRow("A1 B1+1", "(+ (isect A1 B1) 1)")]
    [DataRow("@A1:A3", "(@ A1:A3)")]
    [DataRow("-@A1", "(neg (@ A1))")]
    [DataRow("A1#", "(# A1)")]
    [DataRow("A1:B2#", "(# A1:B2)")]
    [DataRow("-A1#", "(neg (# A1))")]
    [DataRow("A1 B1#", "(isect A1 (# B1))")]
    [DataRow("(A1)#", "(# (group A1))")]
    [DataRow("Name#*2", "(* (# Name) 2)")]
    public void Precedence_ReferenceTextAndComparisonOperatorsFollowTheTable(string text, string tree)
    {
        Assert.AreEqual(tree, Tree(text), text);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    [DataRow(" 1 + 2 ", "(+ 1 2)")]
    [DataRow("SUM( A1 , B1 )", "(call SUM A1 B1)")]
    [DataRow("( 1 )", "(group 1)")]
    [DataRow("-\r\n1", "(neg 1)")]
    [DataRow("A1 (B1)", "(isect A1 (group B1))")]
    [DataRow("A1 SUM(B1)", "(isect A1 (call SUM B1))")]
    [DataRow("A1 -B1", "(- A1 B1)")]
    [DataRow("50 %", "(% 50)")]
    public void Whitespace_IsAnOperatorOnlyBetweenTwoOperands(string text, string tree)
    {
        Assert.AreEqual(tree, Tree(text), text);
    }

    // ------------------------------------------------------------------ operands

    [TestMethod]
    [Requirement("FR-CHM-300")]
    [DataRow("1.5", "1.5")]
    [DataRow("\"say \"\"hi\"\"\"", "\"say \"\"hi\"\"\"")]
    [DataRow("true", "TRUE")]
    [DataRow("#n/a", "#N/A")]
    [DataRow("{1,\"a\";TRUE,#REF!}", "{1,\"a\";TRUE,#REF!}")]
    [DataRow("$B$2", "$B$2")]
    [DataRow("Sheet1!$A$1:$B$5", "Sheet1!$A$1:$B$5")]
    [DataRow("'My sheet'!B2", "My sheet!B2")]
    [DataRow("Sheet1:Sheet3!A1", "Sheet1:Sheet3!A1")]
    [DataRow("[1]Sheet1!A1", "[1]Sheet1!A1")]
    [DataRow("A:C", "A:C")]
    [DataRow("Sheet1!$1:$3", "Sheet1!$1:$3")]
    [DataRow("Sales", "Sales")]
    [DataRow("Sheet1!Local", "Sheet1!Local")]
    [DataRow("[0]!Name", "[0]!Name")]
    [DataRow("Sheet1!#REF!", "Sheet1!#REF!")]
    [DataRow("Table1[[#This Row],[Col]]", "Table1[[#This Row],[Col]]")]
    [DataRow("_xlpm.x", "_xlpm.x")]
    [DataRow("_xlfn.XLOOKUP(1,A:A,B:B)", "(call _xlfn.XLOOKUP 1 A:A B:B)")]
    [DataRow("[1]!Ext(1)", "(call [1]!Ext 1)")]
    public void Operands_EveryPrimaryFormIsALeafOrACall(string text, string tree)
    {
        Assert.AreEqual(tree, Tree(text), text);
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    public void Operands_CellsAndAreasCarryRowsColumnsMarkersAndPrefix()
    {
        var area = (FormulaAreaExpression)FormulaParser.Parse("Sheet2!$B2:C$10");

        Assert.AreEqual("Sheet2", area.Sheet!.FirstSheet);
        Assert.AreEqual(new FormulaCellAddress(1, 1, false, true), area.First);
        Assert.AreEqual(new FormulaCellAddress(9, 2, true, false), area.Last);
        Assert.AreEqual(0, area.Start);
        Assert.AreEqual(15, area.Length);

        var cell = (FormulaCellExpression)FormulaParser.Parse("XFD1048576");
        Assert.AreEqual(new FormulaCellAddress(1_048_575, 16_383, false, false), cell.Cell);
        Assert.IsNull(cell.Sheet);

        var rows = (FormulaLineRangeExpression)FormulaParser.Parse("$3:5");
        Assert.IsFalse(rows.IsColumns);
        Assert.AreEqual(2, rows.First);
        Assert.AreEqual(4, rows.Last);
        Assert.IsTrue(rows.FirstAbsolute);
        Assert.IsFalse(rows.LastAbsolute);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Spans_CoverEachNodeWithItsOperatorsAndParentheses()
    {
        string text = "SUM(1, -A1:B2)*(2)";
        var root = (FormulaBinaryExpression)FormulaParser.Parse(text);
        var call = (FormulaFunctionCallExpression)root.Left;

        Assert.AreEqual(text, root.Slice(text).ToString());
        Assert.AreEqual(14, root.OperatorPosition);
        Assert.AreEqual("SUM(1, -A1:B2)", call.Slice(text).ToString());
        Assert.AreEqual("1", call.Arguments[0].Slice(text).ToString());
        Assert.AreEqual("-A1:B2", call.Arguments[1].Slice(text).ToString());
        Assert.AreEqual("A1:B2", ((FormulaUnaryExpression)call.Arguments[1]).Operand.Slice(text).ToString());
        Assert.AreEqual("(2)", root.Right.Slice(text).ToString());

        var percent = (FormulaUnaryExpression)FormulaParser.Parse("A1 %");
        Assert.AreEqual(0, percent.Start);
        Assert.AreEqual(4, percent.Length);
        Assert.AreEqual(3, percent.OperatorPosition);
        Assert.IsTrue(percent.IsPostfix);

        var isect = (FormulaBinaryExpression)FormulaParser.Parse("A1  B1");
        Assert.AreEqual(FormulaBinaryOperator.Intersection, isect.Operator);
        Assert.AreEqual(2, isect.OperatorPosition);
    }

    // ------------------------------------------------------------------ the comma rule

    [TestMethod]
    [Requirement("FR-CHM-300")]
    [Requirement("FR-CHM-301")]
    public void CommaRule_TopLevelOfACellFormulaIsAnError()
    {
        Assert.AreEqual(2, Rejected("A1,B1").Position);
        Assert.AreEqual(4, Rejected("1+A1,B1").Position);
        Assert.Contains("parentheses", Rejected("A1,B1").Message);
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    [DataRow(1)]
    [DataRow(2)]
    public void CommaRule_TopLevelOfANameOrAChartReferenceIsTheUnion(int contextValue)
    {
        // 1 is a defined name and 2 a chart reference.
        var context = (FormulaParseContext)contextValue;
        Assert.AreEqual("(union Sheet1!$A$1:$A$3 Sheet1!$C$1)", Tree("Sheet1!$A$1:$A$3,Sheet1!$C$1", context));
        Assert.AreEqual("(union (union A1 B1) C1)", Tree("A1,B1,C1", context));
        Assert.AreEqual("(union (isect A1 B1) C1)", Tree("A1 B1,C1", context));
        Assert.AreEqual("(neg (union A1 B1))", Tree("-A1,B1", context));
        Assert.AreEqual("(+ 1 (union A1 B1))", Tree("1+A1,B1", context));
        Assert.AreEqual("(call SUM A1 B1)", Tree("SUM(A1,B1)", context));
    }

    [TestMethod]
    [Requirement("FR-CHM-301")]
    [DataRow("(A1,B1)", "(group (union A1 B1))")]
    [DataRow("SUM((A1,C1))", "(call SUM (group (union A1 C1)))")]
    [DataRow("SUM(A1,(B1,C1))", "(call SUM A1 (group (union B1 C1)))")]
    [DataRow("(SUM(A1,B1),C1)", "(group (union (call SUM A1 B1) C1))")]
    [DataRow("SUM(A1,B1)", "(call SUM A1 B1)")]
    [DataRow("SUM(A1 B1,C1)", "(call SUM (isect A1 B1) C1)")]
    public void CommaRule_InsideParenthesesItIsTheUnionAndInsideArgumentsASeparator(string text, string tree)
    {
        Assert.AreEqual(tree, Tree(text), text);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    [DataRow("PI()", "(call PI)", 0)]
    [DataRow("PI( )", "(call PI)", 0)]
    [DataRow("F(,)", "(call F missing missing)", 2)]
    [DataRow("F(1,)", "(call F 1 missing)", 2)]
    [DataRow("F(,1)", "(call F missing 1)", 2)]
    [DataRow("IF(A1,,2)", "(call IF A1 missing 2)", 3)]
    [DataRow("F( ,1)", "(call F missing 1)", 2)]
    [DataRow("F(G(),H(1,2))", "(call F (call G) (call H 1 2))", 2)]
    public void Arguments_EmptyArgumentsAreMissingAndEmptyCallsHaveNone(string text, string tree, int count)
    {
        var call = (FormulaFunctionCallExpression)FormulaParser.Parse(text);

        Assert.AreEqual(tree, call.ToString(), text);
        Assert.HasCount(count, call.Arguments, text);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void Arguments_MissingArgumentSitsWhereTheArgumentStarts()
    {
        var call = (FormulaFunctionCallExpression)FormulaParser.Parse("IF(A1,,2)");

        Assert.AreEqual(FormulaExpressionKind.MissingArgument, call.Arguments[1].Kind);
        Assert.AreEqual(6, call.Arguments[1].Start);
        Assert.AreEqual(0, call.Arguments[1].Length);
    }

    // ------------------------------------------------------------------ errors and their offsets

    [TestMethod]
    [Requirement("FR-CHM-300")]
    [DataRow("", 0)]
    [DataRow("   ", 3)]
    [DataRow("1+", 2)]
    [DataRow("1+*2", 2)]
    [DataRow(")", 0)]
    [DataRow("1)", 1)]
    [DataRow("(1", 0)]
    [DataRow("((1)", 0)]
    [DataRow("SUM(1,2", 3)]
    [DataRow("SUM(", 3)]
    [DataRow("()", 1)]
    [DataRow("(1+)", 3)]
    [DataRow("1(2)", 1)]
    [DataRow("1 2+", 4)]
    [DataRow("A1\"x\"", 2)]
    [DataRow("Sheet1!+1", 7)]
    [DataRow("Sheet1! A1", 7)]
    [DataRow("Sheet1!#DIV/0!", 7)]
    [DataRow("Sheet1!TRUE", 7)]
    [DataRow("Sheet1!SUM(1)", 7)]
    [DataRow("[1]!A1", 4)]
    [DataRow("@-1", 1)]
    [DataRow("@@A1", 1)]
    [DataRow("A1#:B2", 3)]
    [DataRow("1+~", 2)]
    [DataRow("=1", 0)]
    public void Errors_ReportTheOffsetOfTheFirstOffendingCharacter(string text, int position)
    {
        FormulaSyntaxException exception = Rejected(text);

        Assert.AreEqual(position, exception.Position, text);
        Assert.AreEqual("PS1620", exception.Code.Value);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void TryParse_ReportsTheErrorWithoutThrowingAndParseThrowsThroughTheReporter()
    {
        Assert.IsFalse(FormulaParser.TryParse("SUM(1,", FormulaParseContext.CellFormula, null, null, out FormulaExpression? none, out int position, out string? reason));
        Assert.IsNull(none);
        Assert.AreEqual(3, position);
        Assert.IsFalse(string.IsNullOrEmpty(reason));
        Assert.IsTrue(FormulaParser.TryParse("1", FormulaParseContext.CellFormula, null, null, out FormulaExpression? one, out _, out string? noReason));
        Assert.IsNotNull(one);
        Assert.IsNull(noReason);

        var sink = new CollectingDiagnosticsSink();
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(sink), CancellationToken.None);
        FormulaSyntaxException exception = Assert.ThrowsExactly<FormulaSyntaxException>(
            () => FormulaParser.Parse("1+", FormulaParseContext.CellFormula, null, budget, "Sheet1!B2"));
        Assert.AreEqual("Sheet1!B2", exception.CellReference);
        Assert.HasCount(1, sink.Diagnostics);
        Assert.AreEqual("PS1620", sink.Diagnostics[0].Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Error, sink.Diagnostics[0].Severity);
        Assert.ThrowsExactly<ArgumentNullException>(() => FormulaParser.Parse(null!));
    }

    // ------------------------------------------------------------------ limits

    [TestMethod]
    [Requirement("FR-CHM-300")]
    [Requirement("FR-CHM-901")]
    public void Limit_TextLongerThanMaxFormulaLengthIsRejected()
    {
        var options = new ChartWorkbookOptions { MaxFormulaLength = 5 };

        Assert.AreEqual("(+ (+ 1 1) 1)", Tree("1+1+1", options: options));
        Assert.AreEqual(5, Rejected("1+1+11", options: options).Position);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    [Requirement("FR-CHM-901")]
    public void Limit_PrefixOperatorsParenthesesAndCallsCountTowardsMaxEvaluationDepth()
    {
        var options = new ChartWorkbookOptions { MaxEvaluationDepth = 3 };

        Assert.AreEqual("(neg (neg (neg 1)))", Tree("---1", options: options));
        Assert.AreEqual(3, Rejected("----1", options: options).Position);
        Assert.AreEqual(3, Rejected("-(-(1))", options: options).Position);
        Assert.AreEqual(5, Rejected("-F(-G(1))", options: options).Position);

        // Levels close again: a long chain of groups side by side is not deep.
        Assert.AreEqual("(+ (+ (neg (group 1)) (neg (group 2))) (neg (group 3)))", Tree("-(1)+-(2)+-(3)", options: options));
        Assert.Contains("MaxEvaluationDepth", Rejected("----1", options: options).Message);
    }

    [TestMethod]
    [Requirement("FR-CHM-901")]
    public void Limit_DefaultDepthIs256ForSignChains()
    {
        string ok = new string('-', 256) + "1";
        string deep = new string('-', 257) + "1";

        Assert.AreEqual(FormulaExpressionKind.Unary, FormulaParser.Parse(ok).Kind);
        Assert.AreEqual(256, Rejected(deep).Position);
    }

    [TestMethod]
    [Requirement("FR-CHM-901")]
    public void Limit_FunctionCallsNestAtMost64LevelsDeep()
    {
        static string Nested(int levels)
        {
            var builder = new StringBuilder();
            builder.Insert(0, "F(", levels).Append('1').Append(')', levels);
            return builder.ToString();
        }

        Assert.AreEqual(FormulaExpressionKind.FunctionCall, FormulaParser.Parse(Nested(64)).Kind);

        // The 65th "F(" starts at offset 64 * 2.
        FormulaSyntaxException exception = Rejected(Nested(65));
        Assert.AreEqual(128, exception.Position);
        Assert.Contains("64", exception.Message);

        // Groups between the calls do not count as calls.
        Assert.AreEqual(FormulaExpressionKind.FunctionCall, FormulaParser.Parse("F((" + Nested(63) + "))").Kind);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    [Requirement("FR-CHM-901")]
    public void Limit_CallsTakeAtMost255Arguments()
    {
        static string Call(int arguments)
        {
            return "SUM(" + string.Join(",", Enumerable.Repeat("1", arguments)) + ")";
        }

        Assert.HasCount(255, ((FormulaFunctionCallExpression)FormulaParser.Parse(Call(255))).Arguments);

        // The k-th comma is at 3 + 2k, so the 255th, which would start the 256th argument, is at 513.
        FormulaSyntaxException exception = Rejected(Call(256));
        Assert.AreEqual(513, exception.Position);
        Assert.Contains("255", exception.Message);

        // Missing arguments count too.
        Assert.AreEqual(256, Rejected("F(" + new string(',', 256) + ")").Position);
    }

    [TestMethod]
    [Requirement("FR-CHM-325")]
    public void Limit_MaxFormulaDepthOfTheBudgetCountsPrefixOperators()
    {
        var sink = new CollectingDiagnosticsSink();
        using var budget = new ResourceBudget(new ResourceLimits { MaxFormulaDepth = 2 }, new DiagnosticsReporter(sink), CancellationToken.None);

        Assert.AreEqual("(neg (group 1))", FormulaParser.Parse("-(1)", budget: budget).ToString());

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => FormulaParser.Parse("--(1)", budget: budget));
        Assert.AreEqual(LimitIds.MaxFormulaDepth, exception.LimitId);
        Assert.AreEqual(3L, exception.ObservedValue);
        Assert.AreEqual("PS0511", sink.Diagnostics[^1].Code.Value);
    }

    [TestMethod]
    [Requirement("FR-CHM-901")]
    public void Limit_LongChainsParseWithoutRecursion()
    {
        var options = new ChartWorkbookOptions { MaxFormulaLength = 400_001, MaxEvaluationDepth = int.MaxValue };

        // 200,000 signs: one level each, handled on the parser's own stack.
        string signs = new string('-', 200_000) + "1";
        FormulaExpression negated = FormulaParser.Parse(signs, options: options);
        Assert.AreEqual(FormulaExpressionKind.Unary, negated.Kind);
        Assert.IsTrue(negated.ToString().StartsWith("(neg (neg ", StringComparison.Ordinal));

        // 100,000 additions: a left spine of 99,999 binary nodes, described without recursion.
        string sum = string.Join("+", Enumerable.Repeat("1", 100_000));
        var root = (FormulaBinaryExpression)FormulaParser.Parse(sum, options: options);
        Assert.AreEqual(0, root.Start);
        Assert.AreEqual(sum.Length, root.Length);
        Assert.AreEqual(sum.Length - 1, root.Right.Start);
        Assert.AreEqual((5 * 99_999) + 100_000, root.ToString().Length);
    }

    [TestMethod]
    [Requirement("FR-CHM-325")]
    public void Limit_CancellationIsObserved()
    {
        using var source = new CancellationTokenSource();
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), source.Token);
        string text = string.Join("+", Enumerable.Repeat("1", 3000));

        Assert.AreEqual(FormulaExpressionKind.Binary, FormulaParser.Parse(text, budget: budget).Kind);

        source.Cancel();
        Assert.Throws<OperationCanceledException>(() => FormulaParser.Parse(text, budget: budget));
    }

    // ------------------------------------------------------------------ Cell.SetFormula

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void SetFormula_KeepsTheTextVerbatimWithoutTheEqualsSign()
    {
        Cell cell = NewBook().GetCell("B2");

        cell.SetFormula("=SUM( A1 , _xlfn.XLOOKUP(1,A:A,B:B) )");

        // The API shows the function without its future-function prefix (T16.20.05); the stored text is what was typed.
        Assert.AreEqual("SUM( A1 , XLOOKUP(1,A:A,B:B) )", cell.Formula);

        cell.SetFormula("1+1");
        Assert.AreEqual("1+1", cell.Formula);
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void SetFormula_KeepsTheValueAsTheCachedValueAndTellsTheListeners()
    {
        ChartWorkbook book = NewBook();
        Cell cell = book.GetCell("A1");
        cell.SetValue(7);
        var listener = new Listener();
        book.AddChangeListener(listener);

        cell.SetFormula("B1*2");
        cell.SetFormula("B1*2");

        Assert.AreEqual(7d, cell.Value.Number);
        Assert.AreEqual("B1*2", cell.Formula);
        Assert.AreEqual("Sheet1!0,0 Formula", listener.Events.Single());
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    [Requirement("FR-CHM-261")]
    public void SetFormula_InvalidTextThrowsWithTheOffsetAndLeavesTheCellUnchanged()
    {
        ChartWorkbook book = NewBook();
        Cell cell = book.GetCell("B2");
        cell.SetFormula("1+1");
        var listener = new Listener();
        book.AddChangeListener(listener);

        FormulaSyntaxException exception = Assert.ThrowsExactly<FormulaSyntaxException>(() => cell.SetFormula("=SUM(1,,"));

        Assert.AreEqual(3, exception.Position);
        Assert.AreEqual("Sheet1!B2", exception.CellReference);
        Assert.AreEqual("1+1", cell.Formula);
        Assert.IsEmpty(listener.Events);
        Assert.AreEqual(2, Assert.ThrowsExactly<FormulaSyntaxException>(() => cell.SetFormula("A1,B1")).Position);
        Assert.AreEqual(0, Assert.ThrowsExactly<FormulaSyntaxException>(() => cell.SetFormula("=")).Position);
        Assert.ThrowsExactly<ArgumentNullException>(() => cell.SetFormula(null!));
    }

    [TestMethod]
    [Requirement("FR-CHM-300")]
    [Requirement("FR-CHM-901")]
    public void SetFormula_EnforcesTheLimitsOfTheWorkbook()
    {
        ChartWorkbook book = NewBook(new ChartWorkbookOptions { MaxFormulaLength = 10, MaxEvaluationDepth = 2 });
        Cell cell = book.GetCell("A1");

        Assert.AreEqual(10, Assert.ThrowsExactly<FormulaSyntaxException>(() => cell.SetFormula("=1+1+1+1+1+1")).Position);
        Assert.AreEqual(2, Assert.ThrowsExactly<FormulaSyntaxException>(() => cell.SetFormula("---1")).Position);
        Assert.IsNull(cell.Formula);

        cell.SetFormula("=1+1+1+1+1");
        Assert.AreEqual("1+1+1+1+1", cell.Formula);
    }

    // ------------------------------------------------------------------ stored formulas that do not parse (PS1620)

    [TestMethod]
    [Requirement("FR-CHM-273")]
    public void StoredFormula_ThatDoesNotParse_IsReportedOnceWithPS1620AndKeepsItsTextAndValue()
    {
        ChartWorkbook book = NewBook();
        Cell cell = book.GetCell("C3");
        cell.StoreValue(CellValue.FromNumber(3));
        cell.StoreFormula("SUM(1,");
        var sink = new CollectingDiagnosticsSink();
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(sink), CancellationToken.None);

        Assert.IsFalse(cell.TryParseFormula(budget, out FormulaExpression? none));
        Assert.IsFalse(cell.TryParseFormula(budget, out _));

        Assert.IsNull(none);
        Assert.AreEqual("SUM(1,", cell.Formula);
        Assert.AreEqual(3d, cell.Value.Number);
        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual("PS1620", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Contains(new KeyValuePair<string, string>("cell", "Sheet1!C3"), diagnostic.Arguments);
        Assert.Contains(new KeyValuePair<string, string>("position", "3"), diagnostic.Arguments);
    }

    [TestMethod]
    [Requirement("FR-CHM-273")]
    public void StoredFormula_ThatParses_GivesItsTreeWithoutAReport()
    {
        ChartWorkbook book = NewBook();
        Cell cell = book.GetCell("A1");
        cell.StoreFormula("1+2");
        var sink = new CollectingDiagnosticsSink();
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(sink), CancellationToken.None);

        Assert.IsTrue(cell.TryParseFormula(budget, out FormulaExpression? tree));
        Assert.AreEqual("(+ 1 2)", tree.ToString());
        Assert.IsFalse(book.GetCell("A2").TryParseFormula(budget, out _));
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-CHM-273")]
    public void LoadedFormula_ThatDoesNotParse_LoadsWithoutAReportAndIsReportedWhenItIsParsed()
    {
        byte[] sheet = WorkbookTestPackages.Utf8(
            "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>"
            + "<row r=\"2\"><c r=\"B2\"><f>SUM(1,,</f><v>42</v></c><c r=\"C2\"><f>B2*2</f><v>84</v></c></row>"
            + "</sheetData></worksheet>");
        byte[] package = WorkbookTestPackages.Package(worksheetParts: [sheet]);
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));

        ChartWorkbook workbook = WorkbookPackageReader.Read(new MemorySource(package), ChartWorkbookOptions.Default, scope).Workbook!;
        Cell broken = workbook.GetCell("B2");
        Cell good = workbook.GetCell("C2");

        Assert.AreEqual("SUM(1,,", broken.Formula);
        Assert.AreEqual(42d, broken.Value.Number);
        Assert.IsEmpty(sink.Diagnostics);

        Assert.IsFalse(broken.TryParseFormula(scope.Budget, out _));
        Assert.IsTrue(good.TryParseFormula(scope.Budget, out FormulaExpression? tree));
        Assert.AreEqual("(* B2 2)", tree.ToString());
        Assert.AreEqual("SUM(1,,", broken.Formula);
        Assert.AreEqual(42d, broken.Value.Number);
        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual("PS1620", diagnostic.Code.Value);
        Assert.Contains(new KeyValuePair<string, string>("cell", "Sheet1!B2"), diagnostic.Arguments);
    }

    // ------------------------------------------------------------------ invariants for any text

    [TestMethod]
    [Requirement("FR-CHM-300")]
    public void AnyText_ParsesOrFailsInsideTheTextAndEveryNodeLiesInsideItsParent()
    {
        string[] pieces = ["1", "A1", "(", ")", ",", " ", "-", "+", "*", "^", "%", ":", "#", "@", "SUM(", "Sheet1!", "\"a\"", "{1,2}", "&", "=", "B2"];
        var random = new Random(20_201);
        for (int round = 0; round < 3_000; round++)
        {
            var builder = new StringBuilder();
            int count = random.Next(1, 12);
            for (int i = 0; i < count; i++)
            {
                builder.Append(pieces[random.Next(pieces.Length)]);
            }

            string text = builder.ToString();
            foreach (FormulaParseContext context in new[] { FormulaParseContext.CellFormula, FormulaParseContext.DefinedName })
            {
                if (!FormulaParser.TryParse(text, context, null, null, out FormulaExpression? root, out int position, out string? reason))
                {
                    Assert.IsTrue(position >= 0 && position <= text.Length, text);
                    Assert.DoesNotContain("\n", reason, text);
                    continue;
                }

                Assert.AreEqual(text.Length - text.TrimStart(' ').Length, root.Start, text);
                Assert.AreEqual(text.TrimEnd(' ').Length, root.End, text);
                AssertNested(root, text);
            }
        }
    }

    private static void AssertNested(FormulaExpression root, string text)
    {
        var pending = new Stack<FormulaExpression>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            FormulaExpression node = pending.Pop();
            Assert.IsTrue(node.Start >= 0 && node.End <= text.Length, text);
            foreach (FormulaExpression child in node.Children)
            {
                Assert.IsTrue(child.Start >= node.Start && child.End <= node.End, text);
                pending.Push(child);
            }
        }
    }

    private sealed class Listener : IWorkbookChangeListener
    {
        public List<string> Events { get; } = [];

        public void OnCellChanged(Worksheet worksheet, int row, int column, WorkbookCellChange change)
        {
            Events.Add(string.Create(CultureInfo.InvariantCulture, $"{worksheet.Name}!{row},{column} {change}"));
        }

        public void OnWorksheetCleared(Worksheet worksheet)
        {
        }

        public void OnWorksheetAdded(Worksheet worksheet)
        {
        }

        public void OnWorksheetRenamed(Worksheet worksheet, string oldName)
        {
        }

        public void OnDefinedNameChanged(DefinedName name, bool added)
        {
        }
    }

    private sealed class MemorySource(byte[] bytes) : IBlobSource
    {
        public long Length => bytes.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(bytes, writable: false);
        }
    }
}

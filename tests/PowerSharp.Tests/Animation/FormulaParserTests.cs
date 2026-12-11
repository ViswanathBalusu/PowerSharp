// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Animation.Formulas;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>
/// Tests of <see cref="AnimationFormula"/>, its syntax tree and the lexer and parser behind it (T20.07.04, chapter 20 section 6.6,
/// FR-ANI-235, FR-ANI-236, FR-ANI-430, FR-ANI-433, FR-ANI-801).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-235")]
[Requirement("FR-ANI-236")]
[Requirement("FR-ANI-430")]
[Requirement("FR-ANI-433")]
public sealed class FormulaParserTests
{
    // Formulas as PowerPoint writes them, and as other producers may.
    private static readonly string[] s_corpus =
    [
        "#ppt_x",
        "#ppt_y",
        "#ppt_w",
        "#ppt_h",
        "ppt_x",
        "$",
        "#ppt_x+(cos(2*pi*$)*0.25)",
        "#ppt_y+(sin(2*pi*$)*0.25)",
        "#ppt_y-sin(3.14159*$)*0.15",
        "#ppt_x+0.5*$",
        "ppt_w*(1-$)",
        "1-$",
        "$*360",
        "deg($)",
        "rad(90)*$",
        "abs(sin(pi*$*4))*0.1",
        "max(0,min(1,$*2-0.5))",
        "sqrt($)*ppt_w",
        "exp(-$*5)*cos($*20)",
        "ln(1+$)",
        "floor($*4)/4",
        "ceil(rand(10))",
        "$%0.25",
        "  #ppt_x +\t( 1 - $ )\r\n * 2 ",
        "2^3^2",
        "-2^2",
        "1e3*$",
        "1.5E-3+.5",
        "tanh(cosh(sinh(atan(asin(acos(tan($)))))))",
        "(((($))))",
    ];

    // The tree as a fully parenthesized prefix expression, so that precedence and associativity can be read off it.
    private static string Shape(FormulaNode node)
    {
        return node switch
        {
            FormulaNumberNode number => number.Value.ToString("R", CultureInfo.InvariantCulture),
            FormulaVariableNode variable => (variable.IsDeclared ? "#" : string.Empty) + variable.Name,
            FormulaUnaryNode unary => "(" + (unary.Operator == FormulaUnaryOperator.Negate ? "neg " : "pos ") + Shape(unary.Operand) + ")",
            FormulaBinaryNode binary => "(" + Symbol(binary.Operator) + " " + Shape(binary.Left) + " " + Shape(binary.Right) + ")",
            FormulaCallNode call => "(" + call.Name + " " + string.Join(' ', call.Arguments.Select(Shape)) + ")",
            _ => throw new InvalidOperationException(node.GetType().Name),
        };
    }

    private static string Symbol(FormulaBinaryOperator op)
    {
        return op switch
        {
            FormulaBinaryOperator.Add => "+",
            FormulaBinaryOperator.Subtract => "-",
            FormulaBinaryOperator.Multiply => "*",
            FormulaBinaryOperator.Divide => "/",
            FormulaBinaryOperator.Modulo => "%",
            _ => "^",
        };
    }

    private static string ShapeOf(string text)
    {
        return Shape(AnimationFormula.Parse(text).Root);
    }

    // ---- Raw text and the canonical form (FR-ANI-236) ----

    [TestMethod]
    public void Corpus_ParsesAndFormatsBackToTheOriginalText()
    {
        foreach (string text in s_corpus)
        {
            var formula = AnimationFormula.Parse(text);

            Assert.AreEqual(text, formula.ToString(), text);
            Assert.AreEqual(text, formula.RawText, text);
            Assert.IsTrue(formula.IsSupported, text);
        }
    }

    [TestMethod]
    public void Corpus_CanonicalFormIsStable_AndParsesBackToAnEqualTree()
    {
        foreach (string text in s_corpus)
        {
            var formula = AnimationFormula.Parse(text);
            string canonical = formula.ToCanonicalString();
            var again = AnimationFormula.Parse(canonical);

            Assert.AreEqual(formula, again, text);
            Assert.AreEqual(formula.Root, again.Root, text);
            Assert.AreEqual(canonical, again.ToCanonicalString(), text);
            Assert.AreEqual(canonical, again.ToString(), text);
            Assert.AreEqual(formula.GetHashCode(), again.GetHashCode(), text);
            Assert.AreEqual(canonical, formula.Root.ToString(), text);
        }
    }

    [TestMethod]
    [DataRow("( 1 + 2 ) * 3", "(1+2)*3")]
    [DataRow("1+(2*3)", "1+2*3")]
    [DataRow("(1+2)+3", "1+2+3")]
    [DataRow("1+(2+3)", "1+(2+3)")]
    [DataRow("1-(2-3)", "1-(2-3)")]
    [DataRow("(1-2)-3", "1-2-3")]
    [DataRow("(1*2)*3", "1*2*3")]
    [DataRow("1*(2*3)", "1*(2*3)")]
    [DataRow("1/(2/3)", "1/(2/3)")]
    [DataRow("(1/2)/3", "1/2/3")]
    [DataRow("(1%2)%3", "1%2%3")]
    [DataRow("1%(2%3)", "1%(2%3)")]
    [DataRow("2*(3+4)", "2*(3+4)")]
    [DataRow("(2*3)+4", "2*3+4")]
    [DataRow("(2^3)^2", "(2^3)^2")]
    [DataRow("2^(3^2)", "2^3^2")]
    [DataRow("(-2)^2", "-2^2")]
    [DataRow("-(2^2)", "-(2^2)")]
    [DataRow("-(2)", "-2")]
    [DataRow("-(-2)", "-(-2)")]
    [DataRow("+(+2)", "+(+2)")]
    [DataRow("2^(-2)", "2^-2")]
    [DataRow("(1+2)^2", "(1+2)^2")]
    [DataRow("2^(1+2)", "2^(1+2)")]
    [DataRow("1-(-2)", "1--2")]
    [DataRow("2*(-3)", "2*-3")]
    [DataRow("-(1+2)", "-(1+2)")]
    [DataRow("0.50", "0.5")]
    [DataRow("1E3", "1000")]
    [DataRow("1e21", "1E21")]
    [DataRow("1e-7", "0.0000001")]
    [DataRow("1e-8", "1E-8")]
    [DataRow("007", "7")]
    [DataRow("5.", "5")]
    [DataRow(".25", "0.25")]
    [DataRow("max( 1 , 2 ,3 )", "max(1,2,3)")]
    [DataRow("sin( ( 1 ) )", "sin(1)")]
    [DataRow("# ppt_x", "#ppt_x")]
    public void CanonicalForm_NeedsOnlyTheParenthesesOfTheGrammar(string text, string expected)
    {
        var formula = AnimationFormula.Parse(text);

        Assert.AreEqual(expected, formula.ToCanonicalString());
        Assert.AreEqual(formula.Root, AnimationFormula.Parse(expected).Root);
    }

    [TestMethod]
    public void RandomFormulas_RoundTripThroughTheCanonicalForm()
    {
        var random = new Random(20_261_211);
        for (int i = 0; i < 400; i++)
        {
            string text = RandomFormula(random, 5);
            var formula = AnimationFormula.Parse(text);
            string canonical = formula.ToCanonicalString();

            Assert.AreEqual(text, formula.ToString());
            Assert.AreEqual(formula.Root, AnimationFormula.Parse(canonical).Root, text + " -> " + canonical);
            Assert.AreEqual(canonical, AnimationFormula.Parse(canonical).ToCanonicalString(), text);
        }
    }

    private static string RandomFormula(Random random, int depth)
    {
        string[] atoms = ["1", "0.5", "2e3", ".25", "$", "pi", "e", "ppt_x", "#ppt_y", "#ppt_w", "ppt_h", "foo"];
        string[] unary = ["", "", "", "-", "+"];
        string[] functions = ["abs", "sin", "cos", "sqrt", "rand", "floor", "max", "min", "bar"];
        string[] operators = ["+", "-", "*", "/", "%", "^"];
        string space = random.Next(3) == 0 ? " " : string.Empty;
        if (depth == 0 || random.Next(4) == 0)
        {
            return unary[random.Next(unary.Length)] + atoms[random.Next(atoms.Length)];
        }

        switch (random.Next(4))
        {
            case 0:
                return RandomFormula(random, depth - 1) + space + operators[random.Next(operators.Length)] + space + RandomFormula(random, depth - 1);
            case 1:
                return unary[random.Next(unary.Length)] + "(" + space + RandomFormula(random, depth - 1) + space + ")";
            case 2:
                string name = functions[random.Next(functions.Length)];
                int arguments = name is "max" or "min" ? random.Next(1, 4) : 1;
                StringBuilder builder = new StringBuilder(unary[random.Next(unary.Length)]).Append(name).Append('(');
                for (int i = 0; i < arguments; i++)
                {
                    builder.Append(i > 0 ? "," + space : string.Empty).Append(RandomFormula(random, depth - 1));
                }

                return builder.Append(')').ToString();
            default:
                return RandomFormula(random, depth - 1) + operators[random.Next(operators.Length)] + RandomFormula(random, depth - 1);
        }
    }

    // ---- Precedence and associativity (FR-ANI-430) ----

    [TestMethod]
    [DataRow("1+2*3", "(+ 1 (* 2 3))")]
    [DataRow("1*2+3", "(+ (* 1 2) 3)")]
    [DataRow("1-2-3", "(- (- 1 2) 3)")]
    [DataRow("1+2-3+4", "(+ (- (+ 1 2) 3) 4)")]
    [DataRow("8/4/2", "(/ (/ 8 4) 2)")]
    [DataRow("8/4*2", "(* (/ 8 4) 2)")]
    [DataRow("2*3%4", "(% (* 2 3) 4)")]
    [DataRow("7%3*2", "(* (% 7 3) 2)")]
    [DataRow("1+2%3", "(+ 1 (% 2 3))")]
    [DataRow("2^3^2", "(^ 2 (^ 3 2))")]
    [DataRow("2*3^2", "(* 2 (^ 3 2))")]
    [DataRow("2^3*2", "(* (^ 2 3) 2)")]
    [DataRow("1+2^3^4*5", "(+ 1 (* (^ 2 (^ 3 4)) 5))")]
    [DataRow("-2^2", "(^ (neg 2) 2)")]
    [DataRow("2^-2", "(^ 2 (neg 2))")]
    [DataRow("-2*3", "(* (neg 2) 3)")]
    [DataRow("2*-3", "(* 2 (neg 3))")]
    [DataRow("1--2", "(- 1 (neg 2))")]
    [DataRow("1 - -2", "(- 1 (neg 2))")]
    [DataRow("1++2", "(+ 1 (pos 2))")]
    [DataRow("-$", "(neg $)")]
    [DataRow("+$", "(pos $)")]
    [DataRow("-sin($)", "(neg (sin $))")]
    [DataRow("-(1+2)", "(neg (+ 1 2))")]
    [DataRow("(1+2)*3", "(* (+ 1 2) 3)")]
    [DataRow("1*(2+3)", "(* 1 (+ 2 3))")]
    [DataRow("(1+2)^2", "(^ (+ 1 2) 2)")]
    [DataRow("((2))", "2")]
    [DataRow("(1)", "1")]
    [DataRow("sin(1+2*3)", "(sin (+ 1 (* 2 3)))")]
    [DataRow("max(1,2,3)", "(max 1 2 3)")]
    [DataRow("max(1+2,3*4)", "(max (+ 1 2) (* 3 4))")]
    [DataRow("min(1)", "(min 1)")]
    [DataRow("abs(abs(-1))", "(abs (abs (neg 1)))")]
    [DataRow("1+max(2,sin(3))*4", "(+ 1 (* (max 2 (sin 3)) 4))")]
    [DataRow("#ppt_x+(cos(2*pi*$)*0.25)", "(+ #ppt_x (* (cos (* (* 2 pi) $)) 0.25))")]
    public void Precedence_AndAssociativity_FollowTheGrammar(string text, string expected)
    {
        Assert.AreEqual(expected, ShapeOf(text));
    }

    [TestMethod]
    public void Whitespace_MayBeBetweenAnyTwoTokens()
    {
        Assert.AreEqual("(+ 1 (* 2 3))", ShapeOf(" 1\t+\r\n2 *   3 "));
        Assert.AreEqual("(sin (+ 1 2))", ShapeOf("sin ( 1 + 2 )"));
        Assert.AreEqual("(max 1 2)", ShapeOf(" max ( 1 , 2 ) "));
        Assert.AreEqual("#ppt_x", ShapeOf("# ppt_x"));
        Assert.AreEqual("(neg 1)", ShapeOf("- 1"));
        Assert.AreEqual(" 1\t+\r\n2 *   3 ", AnimationFormula.Parse(" 1\t+\r\n2 *   3 ").ToString());
    }

    // ---- Numbers ----

    [TestMethod]
    [DataRow("1", 1.0)]
    [DataRow("1.5", 1.5)]
    [DataRow("1.", 1.0)]
    [DataRow(".5", 0.5)]
    [DataRow("0", 0.0)]
    [DataRow("007", 7.0)]
    [DataRow("1e3", 1000.0)]
    [DataRow("1E3", 1000.0)]
    [DataRow("1e+3", 1000.0)]
    [DataRow("1E-3", 0.001)]
    [DataRow("2.5e2", 250.0)]
    [DataRow(".5e1", 5.0)]
    [DataRow("1.7976931348623157e308", double.MaxValue)]
    public void Numbers_ParseToTheirValue(string text, double expected)
    {
        var number = (FormulaNumberNode)AnimationFormula.Parse(text).Root;

        Assert.AreEqual(expected, number.Value);
    }

    [TestMethod]
    public void AnExponentNeedsDigits_SoTheVariableEFollowsANumber()
    {
        // "2e" is the number 2 followed by the variable e, which the grammar does not allow without an operator.
        AssertRejected("2e", 1);
        Assert.AreEqual("(* 2 e)", ShapeOf("2*e"));
        Assert.AreEqual("(+ 1 e)", ShapeOf("1+e"));
        AssertRejected("1e+", 1);
        AssertRejected("1e+ 3", 1);
    }

    // ---- Variables and functions ----

    [TestMethod]
    public void EveryVariable_IsKnown()
    {
        (string Text, FormulaVariableKind Kind, bool Declared, string Name)[] cases =
        [
            ("$", FormulaVariableKind.Value, false, "$"),
            ("pi", FormulaVariableKind.Pi, false, "pi"),
            ("e", FormulaVariableKind.E, false, "e"),
            ("ppt_x", FormulaVariableKind.PptX, false, "ppt_x"),
            ("ppt_y", FormulaVariableKind.PptY, false, "ppt_y"),
            ("ppt_w", FormulaVariableKind.PptW, false, "ppt_w"),
            ("ppt_h", FormulaVariableKind.PptH, false, "ppt_h"),
            ("#ppt_x", FormulaVariableKind.PptX, true, "ppt_x"),
            ("#ppt_y", FormulaVariableKind.PptY, true, "ppt_y"),
            ("#ppt_w", FormulaVariableKind.PptW, true, "ppt_w"),
            ("#ppt_h", FormulaVariableKind.PptH, true, "ppt_h"),
        ];

        foreach ((string text, FormulaVariableKind kind, bool declared, string name) in cases)
        {
            var formula = AnimationFormula.Parse(text);
            var variable = (FormulaVariableNode)formula.Root;

            Assert.AreEqual(kind, variable.Kind, text);
            Assert.AreEqual(declared, variable.IsDeclared, text);
            Assert.AreEqual(name, variable.Name, text);
            Assert.IsTrue(formula.IsSupported, text);
            Assert.AreEqual(text, formula.ToCanonicalString(), text);
        }
    }

    [TestMethod]
    public void EveryFunction_IsKnown()
    {
        string[] names = ["abs", "acos", "asin", "atan", "ceil", "cos", "cosh", "deg", "exp", "floor", "ln", "max", "min", "rad", "rand", "sin", "sinh", "sqrt", "tan", "tanh"];
        FormulaFunction[] functions =
        [
            FormulaFunction.Abs, FormulaFunction.Acos, FormulaFunction.Asin, FormulaFunction.Atan, FormulaFunction.Ceil, FormulaFunction.Cos,
            FormulaFunction.Cosh, FormulaFunction.Deg, FormulaFunction.Exp, FormulaFunction.Floor, FormulaFunction.Ln, FormulaFunction.Max,
            FormulaFunction.Min, FormulaFunction.Rad, FormulaFunction.Rand, FormulaFunction.Sin, FormulaFunction.Sinh, FormulaFunction.Sqrt,
            FormulaFunction.Tan, FormulaFunction.Tanh,
        ];

        for (int i = 0; i < names.Length; i++)
        {
            string text = names[i] + "($*2)";
            var formula = AnimationFormula.Parse(text);
            var call = (FormulaCallNode)formula.Root;

            Assert.AreEqual(functions[i], call.Function, text);
            Assert.AreEqual(names[i], call.Name, text);
            Assert.HasCount(1, call.Arguments, text);
            Assert.IsTrue(formula.IsSupported, text);
            Assert.AreEqual(names[i] + "($*2)", formula.ToCanonicalString(), text);
        }
    }

    [TestMethod]
    public void MaxAndMin_TakeOneOrMoreArguments_AndTheOthersExactlyOne()
    {
        Assert.HasCount(4, ((FormulaCallNode)AnimationFormula.Parse("max(1,2,3,4)").Root).Arguments);
        Assert.HasCount(1, ((FormulaCallNode)AnimationFormula.Parse("min(1)").Root).Arguments);
        AssertRejected("sin(1,2)", 0);
        AssertRejected("rand(1,2)", 0);
        AssertRejected("1+abs(1,2)", 2);
        AssertRejected("sin()", 4);
        AssertRejected("max()", 4);
    }

    [TestMethod]
    [DataRow("foo(1)")]
    [DataRow("Sin(1)")]
    [DataRow("SIN(1)")]
    [DataRow("atan2(1)")]
    [DataRow("pi(2)")]
    [DataRow("e(2)")]
    [DataRow("foo(1,2,3)")]
    [DataRow("if(1)")]
    [DataRow("x")]
    [DataRow("Pi")]
    [DataRow("PI")]
    [DataRow("E")]
    [DataRow("sin")]
    [DataRow("PPT_X")]
    [DataRow("ppt_c")]
    [DataRow("#pi")]
    [DataRow("#e")]
    [DataRow("#foo")]
    [DataRow("#sin")]
    [DataRow("NaN")]
    [DataRow("Infinity")]
    [DataRow("1+sin(foo*2)")]
    public void UnknownNames_ParseButMakeTheFormulaUnsupported(string text)
    {
        var formula = AnimationFormula.Parse(text);

        Assert.IsFalse(formula.IsSupported, text);
        Assert.AreEqual(text, formula.ToString());
        Assert.AreEqual(formula.Root, AnimationFormula.Parse(formula.ToCanonicalString()).Root);
    }

    [TestMethod]
    public void UnknownNames_AreKeptAsWritten()
    {
        var call = (FormulaCallNode)AnimationFormula.Parse("Sin(1)").Root;
        var variable = (FormulaVariableNode)AnimationFormula.Parse("#pi").Root;

        Assert.AreEqual(FormulaFunction.Unknown, call.Function);
        Assert.AreEqual("Sin", call.Name);
        Assert.AreEqual(FormulaVariableKind.Unknown, variable.Kind);
        Assert.IsTrue(variable.IsDeclared);
        Assert.AreEqual("pi", variable.Name);
        Assert.AreEqual("#pi", variable.ToString());
        Assert.AreEqual("Sin(1)", call.ToString());
    }

    // ---- Equality and immutability ----

    [TestMethod]
    public void Trees_CompareByValue_WhateverTheSpelling()
    {
        var first = AnimationFormula.Parse("sin( pi * $ ) + 1.0");
        var second = AnimationFormula.Parse("sin(pi*$)+1");

        Assert.AreEqual(first, second);
        Assert.AreEqual(first.Root, second.Root);
        Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
        Assert.IsTrue(first.Equals((object)second));
        Assert.AreNotEqual(first.ToString(), second.ToString());
        Assert.AreNotEqual(first, AnimationFormula.Parse("sin(pi*$)+2"));
        Assert.AreNotEqual(first, AnimationFormula.Parse("cos(pi*$)+1"));
        Assert.AreNotEqual(AnimationFormula.Parse("max(1,2)"), AnimationFormula.Parse("max(1,2,3)"));
        Assert.AreNotEqual(AnimationFormula.Parse("$"), AnimationFormula.Parse("#ppt_x"));
        Assert.AreNotEqual(AnimationFormula.Parse("ppt_x"), AnimationFormula.Parse("#ppt_x"));
        Assert.AreNotEqual(AnimationFormula.Parse("-1"), AnimationFormula.Parse("+1"));
        Assert.AreNotEqual(AnimationFormula.Parse("1-2"), AnimationFormula.Parse("1+2"));
        Assert.IsFalse(first.Equals((AnimationFormula?)null));
    }

    [TestMethod]
    public void CallArguments_CannotBeChanged()
    {
        var call = (FormulaCallNode)AnimationFormula.Parse("max(1,2)").Root;

        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<FormulaNode>)call.Arguments)[0] = call);
        Assert.IsTrue(typeof(FormulaBinaryNode).IsSealed);
        Assert.IsEmpty(typeof(FormulaNode).GetConstructors(), "A tree node cannot be created outside the library.");
        Assert.IsEmpty(typeof(FormulaBinaryNode).GetConstructors());
        Assert.IsEmpty(typeof(FormulaCallNode).GetConstructors());
    }

    // ---- Malformed formulas ----

    private static void AssertRejected(string text, int position)
    {
        Assert.IsFalse(AnimationFormula.TryParse(text, AnimationFormula.DefaultMaxLength, AnimationFormula.DefaultMaxDepth, out AnimationFormula? formula, out FormulaParseError error), text);

        Assert.IsNull(formula, text);
        Assert.AreEqual(position, error.Position, text + ": " + error.Message);
        Assert.IsFalse(error.IsLimitExceeded, text);
        Assert.IsFalse(string.IsNullOrEmpty(error.Message), text);
        Assert.IsFalse(AnimationFormula.TryParse(text, out AnimationFormula? simple), text);
        Assert.IsNull(simple, text);
        FormatException exception = Assert.ThrowsExactly<FormatException>(() => AnimationFormula.Parse(text), text);
        StringAssert.Contains(exception.Message, "position " + position.ToString(CultureInfo.InvariantCulture));
    }

    [TestMethod]
    [DataRow("", 0)]
    [DataRow("   ", 0)]
    [DataRow("1+", 2)]
    [DataRow("1 +", 3)]
    [DataRow("*1", 0)]
    [DataRow("1*", 2)]
    [DataRow("1 2", 2)]
    [DataRow("$ $", 2)]
    [DataRow("pi pi", 3)]
    [DataRow("2pi", 1)]
    [DataRow("2(3)", 1)]
    [DataRow("(1", 2)]
    [DataRow("(1+2", 4)]
    [DataRow("1)", 1)]
    [DataRow(")", 0)]
    [DataRow("()", 1)]
    [DataRow("sin(", 4)]
    [DataRow("sin(1", 5)]
    [DataRow("sin(1,)", 6)]
    [DataRow("max(1,,2)", 6)]
    [DataRow("max(,1)", 4)]
    [DataRow("abs(1 2)", 6)]
    [DataRow("--1", 1)]
    [DataRow("-+1", 1)]
    [DataRow("+-1", 1)]
    [DataRow("- - 1", 2)]
    [DataRow("1+*2", 2)]
    [DataRow("1^", 2)]
    [DataRow("^1", 0)]
    [DataRow("1 ^^ 2", 3)]
    [DataRow("#", 1)]
    [DataRow("# 5", 2)]
    [DataRow("##ppt_x", 1)]
    [DataRow("#(1)", 1)]
    [DataRow("1 & 2", 2)]
    [DataRow("1 = 2", 2)]
    [DataRow("1 > 2", 2)]
    [DataRow("a.b", 1)]
    [DataRow("1;", 1)]
    [DataRow("1.2.3", 3)]
    [DataRow("1..2", 2)]
    [DataRow(".", 0)]
    [DataRow("1e999", 0)]
    [DataRow("0x10", 1)]
    [DataRow("1_000", 1)]
    [DataRow("1  + 2", 2)]
    [DataRow("é", 0)]
    [DataRow("١", 0)]
    [DataRow("$(1)", 1)]
    [DataRow("sin 1", 4)]
    public void MalformedFormula_IsRejectedAtThePosition(string text, int position)
    {
        AssertRejected(text, position);
    }

    [TestMethod]
    public void NullText_IsRejected()
    {
        Assert.IsFalse(AnimationFormula.TryParse(null, out AnimationFormula? formula));
        Assert.IsNull(formula);
        Assert.IsFalse(AnimationFormula.TryParse(null, 10, 10, out _, out FormulaParseError error));
        Assert.AreEqual(0, error.Position);
        Assert.ThrowsExactly<ArgumentNullException>(() => AnimationFormula.Parse(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AnimationFormula.TryParse("1", 0, 10, out _, out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AnimationFormula.TryParse("1", 10, 0, out _, out _));
    }

    [TestMethod]
    public void Errors_DoNotEchoLongOrBinaryText()
    {
        AnimationFormula.TryParse("1 + \u0001", 100, 100, out _, out FormulaParseError error);

        StringAssert.Contains(error.Message, "U+0001");
    }

    // ---- Limits (FR-ANI-235, FR-ANI-800, FR-ANI-801) ----

    [TestMethod]
    public void DefaultLimits_AreTheOnesOfTheSpec()
    {
        Assert.AreEqual(4096, AnimationFormula.DefaultMaxLength);
        Assert.AreEqual(256, AnimationFormula.DefaultMaxDepth);
    }

    [TestMethod]
    public void Length_IsLimited()
    {
        string atLimit = "1" + string.Concat(Enumerable.Repeat(" ", AnimationFormula.DefaultMaxLength - 1));
        string overLimit = atLimit + " ";

        Assert.IsTrue(AnimationFormula.TryParse(atLimit, out _));
        Assert.IsFalse(AnimationFormula.TryParse(overLimit, AnimationFormula.DefaultMaxLength, AnimationFormula.DefaultMaxDepth, out _, out FormulaParseError error));
        Assert.IsTrue(error.IsLimitExceeded);
        Assert.AreEqual(AnimationFormula.DefaultMaxLength, error.Position);
        Assert.ThrowsExactly<FormatException>(() => AnimationFormula.Parse(overLimit));
        Assert.IsTrue(AnimationFormula.TryParse(overLimit, 5_000, 256, out _, out _));
        Assert.IsFalse(AnimationFormula.TryParse("1+1", 2, 256, out _, out FormulaParseError tiny));
        Assert.IsTrue(tiny.IsLimitExceeded);
    }

    [TestMethod]
    public void ParenthesesDepth_IsLimited()
    {
        string Nested(int count)
        {
            return new string('(', count) + "1" + new string(')', count);
        }

        Assert.IsTrue(AnimationFormula.TryParse(Nested(255), 4096, 256, out _, out _));
        Assert.IsFalse(AnimationFormula.TryParse(Nested(256), 4096, 256, out _, out FormulaParseError error));
        Assert.IsTrue(error.IsLimitExceeded);
        Assert.IsFalse(AnimationFormula.TryParse(Nested(2_000), 1_000_000, 256, out _, out FormulaParseError deep));
        Assert.IsTrue(deep.IsLimitExceeded);
        Assert.IsFalse(AnimationFormula.TryParse(new string('(', 500_000), 1_000_000, 256, out _, out FormulaParseError open));
        Assert.IsTrue(open.IsLimitExceeded);
        Assert.IsTrue(AnimationFormula.TryParse(Nested(2), 4096, 3, out _, out _));
        Assert.IsFalse(AnimationFormula.TryParse(Nested(3), 4096, 3, out _, out _));
    }

    [TestMethod]
    public void NestedCallsAndPowers_AreLimited()
    {
        string calls255 = string.Concat(Enumerable.Repeat("abs(", 255)) + "1" + new string(')', 255);
        string calls256 = string.Concat(Enumerable.Repeat("abs(", 256)) + "1" + new string(')', 256);
        string powers255 = string.Join('^', Enumerable.Repeat("2", 256));
        string powers256 = string.Join('^', Enumerable.Repeat("2", 257));

        Assert.IsTrue(AnimationFormula.TryParse(calls255, 100_000, 256, out _, out _));
        Assert.IsFalse(AnimationFormula.TryParse(calls256, 100_000, 256, out _, out FormulaParseError callError));
        Assert.IsTrue(callError.IsLimitExceeded);
        Assert.IsTrue(AnimationFormula.TryParse(powers255, 100_000, 256, out _, out _));
        Assert.IsFalse(AnimationFormula.TryParse(powers256, 100_000, 256, out _, out FormulaParseError powerError));
        Assert.IsTrue(powerError.IsLimitExceeded);
        Assert.IsFalse(AnimationFormula.TryParse(string.Join('^', Enumerable.Repeat("2", 200_000)), 1_000_000, 256, out _, out FormulaParseError longError));
        Assert.IsTrue(longError.IsLimitExceeded);
    }

    [TestMethod]
    public void TreeHeight_IsLimited_SoLeftLeaningChainsCannotBeWalkedTooDeep()
    {
        string sum256 = string.Join('+', Enumerable.Repeat("1", 256));
        string sum257 = string.Join('+', Enumerable.Repeat("1", 257));

        Assert.IsTrue(AnimationFormula.TryParse(sum256, 100_000, 256, out _, out _));
        Assert.IsFalse(AnimationFormula.TryParse(sum257, 100_000, 256, out _, out FormulaParseError error));
        Assert.IsTrue(error.IsLimitExceeded);
    }

    [TestMethod]
    public void ALargerLimit_ParsesAndFormatsLongChainsWithoutRecursionInTheParser()
    {
        string sum = string.Join('+', Enumerable.Repeat("1", 1_000));

        Assert.IsTrue(AnimationFormula.TryParse(sum, 100_000, 10_000, out AnimationFormula? formula, out _));
        Assert.AreEqual(sum, formula.ToCanonicalString());
    }

    // ---- Culture ----

    [TestMethod]
    public void ParsingAndFormatting_DoNotDependOnTheCulture()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = TestGlobalization.IsInvariant ? CultureInfo.InvariantCulture : new CultureInfo("de-DE");
            var formula = AnimationFormula.Parse("0.5*$+1.25e1");

            Assert.AreEqual("(+ (* 0.5 $) 12.5)", Shape(formula.Root));
            Assert.AreEqual("0.5*$+12.5", formula.ToCanonicalString());
            AssertRejected("0,5*$", 1);

            CultureInfo.CurrentCulture = TestGlobalization.IsInvariant ? CultureInfo.InvariantCulture : new CultureInfo("tr-TR");

            Assert.IsTrue(AnimationFormula.Parse("sin($)").IsSupported);
            Assert.IsFalse(AnimationFormula.Parse("SIN($)").IsSupported);
            Assert.IsFalse(AnimationFormula.Parse("I").IsSupported);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}

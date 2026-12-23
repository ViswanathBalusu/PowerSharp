// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formats.Odf.Geometry;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Geometry;

/// <summary>Formulas of enhanced geometry (T23.06.03, FR-ODP-143), read, computed and turned into guides.</summary>
[TestClass]
public sealed class OdfFormulaParserTests
{
    private static readonly double[] s_modifiers = [5400, 90, 1234.5];

    private static OdfGeometrySpace Space => new(new OdfViewBox(0, 0, 21600, 21600), Length.FromCentimeters(4), Length.FromCentimeters(2), 10800, null, true, false);

    private static OdfFormulaToGuides Convert(OdfReadRun run, params (string Name, string? Formula)[] equations)
    {
        return new OdfFormulaToGuides(s_modifiers, equations, Space, run.Scope.Diagnostics, null);
    }

    private static double Evaluate(string formula)
    {
        Assert.IsTrue(OdfFormulaParser.TryParse(formula, out OdfExpression? expression), formula);
        return expression.Evaluate(static i => i < s_modifiers.Length ? s_modifiers[i] : 0, static _ => 0, Space.ValueOf);
    }

    // The value of the guides, as the evaluator of the model computes them.
    private static double EvaluateGuides(OdfFormulaToGuides formulas, GeometryValue value)
    {
        var geometry = new CustomGeometry(formulas.Adjusts, formulas.Guides, [], [], null, [new GeometryPath(0, 0, PathFillMode.Normal, true, true, [new MoveToCommand(new GeometryPoint(value, GeometryValue.Of(0)))])]);
        return GeometryEvaluator.Evaluate(geometry, Space.Width, Space.Height).Paths[0].Segments[0].X1;
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-143")]
    [DataRow("1+2*3", 7.0)]
    [DataRow("(1+2)*3", 9.0)]
    [DataRow("10-4-3", 3.0, DisplayName = "from left to right")]
    [DataRow("100/10/5", 2.0)]
    [DataRow("-3*-2", 6.0)]
    [DataRow("--3", 3.0)]
    [DataRow(" 1.5e2 + .5 ", 150.5)]
    [DataRow("$0/2", 2700.0)]
    [DataRow("$7+1", 1.0, DisplayName = "a modifier that is missing is 0")]
    [DataRow("right-left", 21600.0)]
    [DataRow("logwidth", 4000.0)]
    [DataRow("logheight", 2000.0)]
    [DataRow("xstretch", 10800.0)]
    [DataRow("hasstroke*2+hasfill", 2.0)]
    [DataRow("sin(pi/2)", 1.0, DisplayName = "angles are radians")]
    [DataRow("sin(90*(pi/180))", 1.0)]
    [DataRow("cos(pi)", -1.0)]
    [DataRow("tan(pi/4)", 1.0)]
    [DataRow("atan(1)*4", Math.PI)]
    [DataRow("atan2(1,-1)*4", 3 * Math.PI)]
    [DataRow("sqrt(144)", 12.0)]
    [DataRow("abs(-2)", 2.0)]
    [DataRow("min(3,-4)", -4.0)]
    [DataRow("max(3,-4)", 3.0)]
    [DataRow("if(1,5,6)", 5.0)]
    [DataRow("if(0,5,6)", 6.0)]
    [DataRow("if(-1,5,6)", 6.0)]
    [DataRow("1/0", 0.0)]
    [DataRow("sqrt(-1)", 0.0)]
    public void Formula_HasItsValue(string formula, double expected)
    {
        Assert.AreEqual(expected, Evaluate(formula), 1e-9);
        using var run = new OdfReadRun();
        OdfFormulaToGuides guides = Convert(run, ("f0", formula));
        Assert.AreEqual(expected, EvaluateGuides(guides, guides.ToValue(new OdfExpression(OdfExpressionKind.Equation) { Name = "f0" })), 1e-6);
        Assert.AreEqual(0, run.Count("PS2312"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-143")]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("1+")]
    [DataRow("(1")]
    [DataRow("1)")]
    [DataRow("1 2")]
    [DataRow("$")]
    [DataRow("?")]
    [DataRow("foo(1)")]
    [DataRow("min(1)")]
    [DataRow("abs(1,2)")]
    [DataRow("Width")]
    [DataRow("1e999")]
    public void Mistakes_AreNoFormula(string? formula)
    {
        Assert.IsFalse(OdfFormulaParser.TryParse(formula, out _));
        using var run = new OdfReadRun();
        Assert.AreEqual(0, Convert(run, ("f0", formula)).Evaluate(new OdfExpression(OdfExpressionKind.Equation) { Name = "f0" }));
        Assert.AreEqual(1, run.Count("PS2312"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-143")]
    public void DeepNesting_IsRefused_WithoutUsingUpTheStack()
    {
        Assert.IsTrue(OdfFormulaParser.TryParse(new string('(', 200) + "1" + new string(')', 200), out _));
        Assert.IsFalse(OdfFormulaParser.TryParse(new string('(', 100_000) + "1", out _));
        Assert.IsFalse(OdfFormulaParser.TryParse("1" + string.Concat(Enumerable.Repeat("+1", 100_000)), out _));
        Assert.IsTrue(OdfFormulaParser.TryParse(new string('-', 100_001) + "1", out OdfExpression? negative));
        Assert.AreEqual(-1, negative.Number);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-143")]
    public void Equations_MayStandInAnyOrder_AndRefersToItselfIsZero()
    {
        using var run = new OdfReadRun();
        OdfFormulaToGuides guides = Convert(run, ("a", "?b+1"), ("b", "?c*2"), ("c", "$0"), ("x", "?y+1"), ("y", "?x+1"));
        Assert.AreEqual(10_801, guides.Evaluate(new OdfExpression(OdfExpressionKind.Equation) { Name = "a" }));
        Assert.AreEqual(0, run.Count("PS2312"));
        Assert.IsTrue(double.IsFinite(guides.Evaluate(new OdfExpression(OdfExpressionKind.Equation) { Name = "x" })));
        Assert.AreEqual(1, run.Count("PS2312"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-143")]
    public void Equations_InALongChain_AreResolved()
    {
        using var run = new OdfReadRun();
        var equations = new List<(string Name, string? Formula)>();
        for (int i = 0; i < 1000; i++)
        {
            equations.Add(("f" + i.ToString(CultureInfo.InvariantCulture), i == 999 ? "1" : "?f" + (i + 1).ToString(CultureInfo.InvariantCulture) + "+1"));
        }

        Assert.AreEqual(1000, Convert(run, [.. equations]).Evaluate(new OdfExpression(OdfExpressionKind.Equation) { Name = "f0" }));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-143")]
    public void HundredRandomFormulas_AgreeWithTheReference()
    {
        var random = new Random(20_260_314);
        using var run = new OdfReadRun();
        for (int i = 0; i < 100; i++)
        {
            (string text, double expected) = Random(random, 4);
            Assert.AreEqual(expected, Evaluate(text), Math.Max(1, Math.Abs(expected)) * 1e-9, text);

            // The guides hold fractions as quotients of integers; what stays below 2^40 agrees as well.
            OdfFormulaToGuides guides = Convert(run, ("f0", text));
            double value = EvaluateGuides(guides, guides.ToValue(new OdfExpression(OdfExpressionKind.Equation) { Name = "f0" }));
            Assert.AreEqual(expected, value, Math.Max(1, Math.Abs(expected)) * 1e-7, text);
        }
    }

    // A formula and its value, computed along with the text and not by the parser. Every value stays between 0.001 and 100,000 in size.
    private static (string Text, double Value) Random(Random random, int depth)
    {
        while (true)
        {
            (string Text, double Value) candidate = Next(random, depth);
            if (Math.Abs(candidate.Value) is > 0.001 and < 100_000)
            {
                return candidate;
            }
        }
    }

    private static (string Text, double Value) Next(Random random, int depth)
    {
        if (depth == 0)
        {
            int number = random.Next(1, 2000);
            return random.Next(4) switch
            {
                0 => ("$0", 5400),
                1 => ("logheight", 2000),
                2 => (EnhancedGeometryRun.Number(number / 8.0), number / 8.0),
                _ => (number.ToString(CultureInfo.InvariantCulture), number),
            };
        }

        (string a, double x) = Random(random, depth - 1);
        (string b, double y) = Random(random, depth - 1);
        return random.Next(12) switch
        {
            0 => ("(" + a + "+" + b + ")", x + y),
            1 => ("(" + a + "-(" + b + "))", x - y),
            2 => ("(" + a + ")*(" + b + ")/1000", x * y / 1000),
            3 => ("(" + a + ")/(" + b + ")", x / y),
            4 => ("-(" + a + ")", -x),
            5 => ("abs(" + a + ")", Math.Abs(x)),
            6 => ("sqrt(abs(" + a + "))", Math.Sqrt(Math.Abs(x))),
            7 => ("100*sin((" + a + ")*(pi/180))", 100 * Math.Sin(x * Math.PI / 180)),
            8 => ("(" + b + ")*cos(atan2(" + a + "," + b + "))", y * Math.Cos(Math.Atan2(x, y))),
            9 => ("min(" + a + "," + b + ")", Math.Min(x, y)),
            10 => ("max(" + a + "," + b + ")", Math.Max(x, y)),
            _ => ("if(" + a + "," + b + ",7)", x > 0 ? y : 7),
        };
    }
}

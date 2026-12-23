// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Import.Pdf.Color.Functions;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Color;

/// <summary>Tests of <see cref="PostScriptCalculator"/> (T31.08.05): every operator and each way to fail.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-148")]
public sealed class PostScriptCalculatorTests
{
    private readonly PdfOpenContext _context = new();

    // The program gets no input but a dummy, which stays at the bottom. The range is wide, and its minimum marks a failure.
    private string Run(string program, int outputs = 1, PdfImportLimits? limits = null)
    {
        double[] range = [.. Enumerable.Repeat(new double[] { -9999, 9999 }, outputs).SelectMany(static pair => pair)];
        PostScriptCalculator? function = Compile("{" + program + "}", range, limits);
        Assert.IsNotNull(function, program);
        double[] result = new double[outputs];
        function.Evaluate([0.5], result);
        return string.Join(' ', result.Select(static value => Math.Round(value, 6).ToString(CultureInfo.InvariantCulture)));
    }

    private PostScriptCalculator? Compile(string program, double[]? range = null, PdfImportLimits? limits = null)
    {
        return PostScriptCalculator.Compile(Encoding.ASCII.GetBytes(program), [0, 1], range ?? [0, 1], _context.Guard, limits ?? PdfImportLimits.Default);
    }

    [TestMethod]
    [DataRow("-4.5 abs", "4.5")]
    [DataRow("3 4 add", "7")]
    [DataRow("1.5 2 add", "3.5")]
    [DataRow("0 1 atan", "0")]
    [DataRow("1 0 atan", "90")]
    [DataRow("-100 0 atan", "270")]
    [DataRow("4 4 atan", "45")]
    [DataRow("3.2 ceiling", "4")]
    [DataRow("-4.8 ceiling", "-4")]
    [DataRow("0 cos", "1")]
    [DataRow("90 cos", "0")]
    [DataRow("60 cos", "0.5")]
    [DataRow("-47.8 cvi", "-47")]
    [DataRow("7 cvr", "7")]
    [DataRow("3 2 div", "1.5")]
    [DataRow("4 2 div", "2")]
    [DataRow("9 0.5 exp", "3")]
    [DataRow("-9 -1 exp", "-0.111111")]
    [DataRow("3.7 floor", "3")]
    [DataRow("-4.8 floor", "-5")]
    [DataRow("7 2 idiv", "3")]
    [DataRow("-5 2 idiv", "-2")]
    [DataRow("100 ln", "4.60517")]
    [DataRow("100 log", "2")]
    [DataRow("5 3 mod", "2")]
    [DataRow("-5 3 mod", "-2")]
    [DataRow("5 -3 mod", "2")]
    [DataRow("6 7 mul", "42")]
    [DataRow("4.5 neg", "-4.5")]
    [DataRow("6.5 round", "7")]
    [DataRow("-6.5 round", "-6")]
    [DataRow("99 round", "99")]
    [DataRow("30 sin", "0.5")]
    [DataRow("180 sin", "0")]
    [DataRow("2.25 sqrt", "1.5")]
    [DataRow("3 4 sub", "-1")]
    [DataRow("3.2 truncate", "3")]
    [DataRow("-4.8 truncate", "-4")]
    [DataRow("99 1 and", "1")]
    [DataRow("52 7 and", "4")]
    [DataRow("7 3 bitshift", "56")]
    [DataRow("142 -3 bitshift", "17")]
    [DataRow("1 40 bitshift", "0")]
    [DataRow("52 not", "-53")]
    [DataRow("17 5 or", "21")]
    [DataRow("12 3 xor", "15")]
    [DataRow("1 2 exch", "2 1")]
    [DataRow("1 dup", "1 1")]
    [DataRow("1 2 pop", "1")]
    [DataRow("1 2 3 2 copy", "1 2 3 2 3")]
    [DataRow("1 2 3 0 copy", "1 2 3")]
    [DataRow("1 2 3 4 0 index", "1 2 3 4 4")]
    [DataRow("1 2 3 4 3 index", "1 2 3 4 1")]
    [DataRow("1 2 3 3 -1 roll", "2 3 1")]
    [DataRow("1 2 3 3 1 roll", "3 1 2")]
    [DataRow("1 2 3 3 0 roll", "1 2 3")]
    [DataRow("1 2 3 3 -7 roll", "2 3 1")]
    [DataRow("7 1 2 2 5 roll", "7 2 1")]
    [DataRow("1 0 5 roll", "1")]
    [DataRow("2147483647 1 add 2147483648 sub", "0")]
    public void Arithmetic_IsThatOfPostScript(string program, string expected)
    {
        Assert.AreEqual(expected, Run(program, expected.Split(' ').Length));
        Assert.AreEqual(0, _context.Count("PS3104"));
    }

    [TestMethod]
    [DataRow("4.0 4 eq", true)]
    [DataRow("4 5 eq", false)]
    [DataRow("true true eq", true)]
    [DataRow("true 1 eq", false)]
    [DataRow("true 1 ne", true)]
    [DataRow("4 5 ne", true)]
    [DataRow("4.2 4 ge", true)]
    [DataRow("4 4 ge", true)]
    [DataRow("4 4 gt", false)]
    [DataRow("5 4 gt", true)]
    [DataRow("4 4 le", true)]
    [DataRow("5 4 le", false)]
    [DataRow("4 4 lt", false)]
    [DataRow("3 4 lt", true)]
    [DataRow("true false and", false)]
    [DataRow("true false or", true)]
    [DataRow("true true xor", false)]
    [DataRow("true false xor", true)]
    [DataRow("true not", false)]
    [DataRow("false not", true)]
    public void Conditions_ChooseTheBlock(string condition, bool expected)
    {
        Assert.AreEqual(expected ? "1" : "2", Run(condition + " { 1 } { 2 } ifelse"));
        Assert.AreEqual(expected ? "1" : "2", Run("2 " + condition + " { pop 1 } if"));
        Assert.AreEqual(expected ? "3 1" : "4 2", Run(condition + " { 3 true { 1 } { 9 } ifelse } { 4 false { 9 } if 2 } ifelse", 2));
    }

    [TestMethod]
    public void EveryOperator_IsTested()
    {
        // The operators of table 42, which the two methods above use; if and ifelse are not in the list of names.
        string[] table =
        [
            "abs", "add", "atan", "ceiling", "cos", "cvi", "cvr", "div", "exp", "floor", "idiv", "ln", "log", "mod", "mul", "neg", "round", "sin", "sqrt", "sub", "truncate",
            "and", "bitshift", "eq", "false", "ge", "gt", "le", "lt", "ne", "not", "or", "true", "xor", "copy", "dup", "exch", "index", "pop", "roll",
        ];
        CollectionAssert.AreEquivalent(table, PostScriptCalculator.OperatorNames.ToArray());
    }

    [TestMethod]
    [DataRow("pop pop")]
    [DataRow("pop")]
    [DataRow("pop 1 add")]
    [DataRow("true 1 add")]
    [DataRow("1 true and")]
    [DataRow("1.5 not")]
    [DataRow("1.5 1 and")]
    [DataRow("true neg")]
    [DataRow("1 0 div")]
    [DataRow("1 0 idiv")]
    [DataRow("1 0 mod")]
    [DataRow("1.5 1 idiv")]
    [DataRow("0 0 atan")]
    [DataRow("0 ln")]
    [DataRow("-1 log")]
    [DataRow("-1 sqrt")]
    [DataRow("-1 0.5 exp")]
    [DataRow("1e20 cvi")]
    [DataRow("true")]
    [DataRow("1 { 2 } if")]
    [DataRow("1 2 9 copy")]
    [DataRow("1 -1 copy")]
    [DataRow("1 1.5 copy")]
    [DataRow("1 5 index")]
    [DataRow("1 -1 index")]
    [DataRow("1 5 1 roll")]
    [DataRow("1 -1 1 roll")]
    public void Failures_GiveTheMinimumOfTheRange(string program)
    {
        Assert.AreEqual("-9999", Run(program));
        Assert.AreEqual(1, _context.Count("PS3104"));
    }

    [TestMethod]
    public void TheStack_HasAHundredEntries()
    {
        // One entry is the input.
        Assert.AreEqual("7", Run(string.Concat(Enumerable.Repeat("7 ", 99))));
        Assert.AreEqual("-9999", Run(string.Concat(Enumerable.Repeat("7 ", 100))));
        Assert.AreEqual("7", Run(string.Concat(Enumerable.Repeat("7 ", 49)) + "50 copy pop"), "50 values twice.");
        Assert.AreEqual("-9999", Run(string.Concat(Enumerable.Repeat("7 ", 50)) + "50 copy"));
        Assert.AreEqual(2, _context.Count("PS3104"));
    }

    [TestMethod]
    public void TheBudget_LimitsAnEvaluation()
    {
        var limits = new PdfImportLimits { MaxType4Operations = 10 };
        Assert.AreEqual("1", Run("1 " + string.Concat(Enumerable.Repeat("neg ", 8)), 1, limits));
        Assert.AreEqual("-9999", Run("1 " + string.Concat(Enumerable.Repeat("neg ", 10)), 1, limits));
    }

    [TestMethod]
    public void AFailure_IsReportedOnce()
    {
        PostScriptCalculator? function = Compile("{ pop 1 0 div }");
        double[] result = new double[1];
        function!.Evaluate([0], result);
        function.Evaluate([1], result);
        Assert.AreEqual(1, _context.Count("PS3104"));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("1")]
    [DataRow("{ 1")]
    [DataRow("{ unknown }")]
    [DataRow("{ { 1 } }")]
    [DataRow("{ true { 1 } }")]
    [DataRow("{ { 1 } { 2 } if }")]
    [DataRow("{ { 1 } ifelse }")]
    [DataRow("{ { 1 } 5 if }")]
    [DataRow("{ { 1 } dup if }")]
    [DataRow("{ if }")]
    [DataRow("{ (text) }")]
    [DataRow("{ { 1 } { 2 } { 3 } ifelse }")]
    public void BadPrograms_AreNoFunction(string program)
    {
        Assert.IsNull(Compile(program));
    }

    [TestMethod]
    public void DeepPrograms_AreNoFunction()
    {
        Assert.IsNull(Compile(new string('{', 100_000)));
        string nested = string.Concat(Enumerable.Repeat("{ true ", 40)) + "{ 1 } if" + string.Concat(Enumerable.Repeat(" } if", 39)) + " }";
        Assert.IsNotNull(Compile(nested));
    }

    [TestMethod]
    public void Inputs_AreOnTheStackInOrder()
    {
        var function = PostScriptCalculator.Compile("{ sub }"u8, [0, 10, 0, 10], [-10, 10], _context.Guard, PdfImportLimits.Default);
        double[] result = new double[1];
        function!.Evaluate([7, 3], result);
        Assert.AreEqual(4, result[0]);
        function.Evaluate([70, 3], result);
        Assert.AreEqual(7, result[0], "The input is clipped to the domain.");
    }
}

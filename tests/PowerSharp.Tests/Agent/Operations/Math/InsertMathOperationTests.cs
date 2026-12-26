// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Equations;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Text;

// Not ...Operations.Math: that namespace would hide System.Math from the tests beside it.
namespace PowerSharp.Tests.Agent.Operations.Equations;

[TestClass]
[Requirement("FR-MTH-402")]
public sealed class InsertMathOperationTests
{
    private const string M = "http://schemas.openxmlformats.org/officeDocument/2006/math";

    private const string Fraction = "<m:f><m:num><m:r><m:t>a</m:t></m:r></m:num><m:den><m:r><m:t>b</m:t></m:r></m:den></m:f>";

    [TestMethod]
    public void AText_GetsAParagraphOfDisplayMath()
    {
        ApplyResult result = TextOps.Same(
            """{ "ops": [ { "op": "insertMath", "target": "@B/text", "latex": "\\frac{a}{b}", "paragraphIndex": 1 } ] }""",
            static deck => TextOps.Body(deck).InsertMathParagraph(1, MathItem.FromLatex(@"\frac{a}{b}", display: true)));

        CollectionAssert.AreEqual(
            new[] { TextOps.Json("@B/text/para:1/math:0"), TextOps.Json("@B/text/para:1") }, result.Operations[0].Created.Select(static reference => reference.ToString()).ToArray());
    }

    [TestMethod]
    public void AText_GetsItAtTheEnd_AndAShapeWithoutTextIsFilled()
    {
        _ = TextOps.Same(
            """{ "ops": [ { "op": "insertMath", "target": "@B", "latex": "x" } ] }""",
            static deck => TextOps.Body(deck).InsertMathParagraph(3, MathItem.FromLatex("x", display: true)));

        Presentation deck = Apply("""{ "op": "insertMath", "target": "@E", "latex": "x" }""");
        Paragraph only = TextOps.Body(deck, "E").Paragraphs.Single();
        Assert.IsTrue(((MathItem)only.Items.Single()).IsDisplay);
    }

    [TestMethod]
    public void AnOffset_GetsMathInTheLine()
    {
        ApplyResult result = TextOps.Same(
            """{ "ops": [ { "op": "insertMath", "target": "@B/text/para:0@3..3", "latex": "x^2" } ] }""",
            static deck => TextOps.Body(deck).Paragraphs[0].InsertMath(3, MathItem.FromLatex("x^2")));

        Assert.AreEqual(TextOps.Json("@B/text/para:0/math:0"), result.Operations[0].Created.Single().ToString());
    }

    [TestMethod]
    public void AnEmptyParagraph_IsFilledWithDisplayMath_UnlessToldOtherwise()
    {
        const string Empty = """{ "op": "setText", "target": "@B", "text": "" }, """;
        Presentation display = Apply(Empty + """{ "op": "insertMath", "target": "@B/text/para:0@0..0", "latex": "x", "justification": "left" }""");
        Presentation inline = Apply(Empty + """{ "op": "insertMath", "target": "@B/text/para:0@0..0", "latex": "x", "display": false }""");
        Presentation whole = Apply(Empty + """{ "op": "insertMath", "target": "@B/text", "latex": "x" }""");

        Assert.AreEqual(MathJustification.Left, ((MathParagraph)Single(display).Content).Justification);
        Assert.IsFalse(Single(inline).IsDisplay);
        Assert.IsTrue(Single(whole).IsDisplay);
    }

    [TestMethod]
    [DataRow("\"mathml\": \"<math><mfrac><mi>a</mi><mi>b</mi></mfrac></math>\"")]
    [DataRow("\"unicodeMath\": \"a/b\"")]
    [DataRow("\"omml\": \"<m:oMath>" + Fraction + "</m:oMath>\"")]
    [DataRow("\"omml\": \"<m:oMathPara xmlns:m='" + M + "'><m:oMathParaPr><m:jc m:val='right'/></m:oMathParaPr><m:oMath>" + Fraction + "</m:oMath></m:oMathPara>\"")]
    [DataRow("\"omml\": \"<oMath xmlns='http://purl.oclc.org/ooxml/officeDocument/math'><f><num><r><t>a</t></r></num><den><r><t>b</t></r></den></f></oMath>\"")]
    public void EveryNotation_GivesTheSameEquation(string member)
    {
        Presentation deck = Apply("{ \"op\": \"insertMath\", \"target\": \"@E\", " + member + " }");

        MathItem item = Single(deck, "E");
        Assert.AreEqual(MathItem.FromLatex(@"\frac{a}{b}").ToLatex(), item.ToLatex());
        Assert.IsTrue(item.IsDisplay);
        var fraction = (MathFraction)((MathParagraph)item.Content).Zones.Single().Nodes.Single();
        Assert.AreEqual("Cambria Math", ((MathRun)fraction.Numerator.Nodes.Single()).DrawingProperties!.Latin!.Typeface);
    }

    [TestMethod]
    public void TheFormat_GoesToEveryRun()
    {
        Presentation deck = Apply("""{ "op": "insertMath", "target": "@E", "latex": "\\frac{a}{b}", "font": "STIX Two Math", "size": 32, "color": "#C00000", "justification": "center" }""");

        var content = (MathParagraph)Single(deck, "E").Content;
        var fraction = (MathFraction)content.Zones[0].Nodes.Single();
        Assert.AreEqual(MathJustification.Center, content.Justification);
        foreach (MathRun run in new[] { fraction.Numerator, fraction.Denominator }.Select(static part => (MathRun)part.Nodes.Single()))
        {
            Assert.AreEqual("STIX Two Math", run.DrawingProperties!.Latin!.Typeface);
            Assert.AreEqual(Length.FromPoints(32), run.DrawingProperties.Size);
            Assert.IsInstanceOfType<SolidFill>(run.DrawingProperties.Fill);
        }
    }

    [TestMethod]
    [DataRow("""{ "op": "insertMath", "target": "@B", "latex": "\\frac{a}{b" }""", "PSA1901", "/latex")]
    [DataRow("""{ "op": "insertMath", "target": "@B", "latex": "\\farc{a}{b}" }""", "PSA1902", "/latex")]
    [DataRow("""{ "op": "insertMath", "target": "@B", "mathml": "<math><mfrac></math>" }""", "PSA1903", "/mathml")]
    [DataRow("""{ "op": "insertMath", "target": "@B", "omml": "<m:oMath><m:f><m:den/><m:num/></m:f></m:oMath>" }""", "PSA1904", "/omml")]
    [DataRow("""{ "op": "insertMath", "target": "@B", "omml": "<m:oMath><m:f><m:num/></m:f></m:oMath>" }""", "PSA1904", "/omml")]
    [DataRow("""{ "op": "insertMath", "target": "@B", "omml": "<m:oMath>x</m:oMath>" }""", "PSA1904", "/omml")]
    [DataRow("""{ "op": "insertMath", "target": "@B", "omml": "<m:oMath><m:r><m:t>x</m:t></m:oMath>" }""", "PSA1904", "/omml")]
    [DataRow("""{ "op": "insertMath", "target": "@B", "omml": "<!DOCTYPE m [ <!ENTITY e 'x'> ]><m:oMath/>" }""", "PSA1904", "/omml")]
    [DataRow("""{ "op": "insertMath", "target": "@B", "omml": "<m:f><m:num/><m:den/></m:f>" }""", "PSA1904", "/omml")]
    [DataRow("""{ "op": "insertMath", "target": "@B", "omml": "x" }""", "PSA1904", "/omml")]
    [DataRow("""{ "op": "insertMath", "target": "@B", "latex": "{}" }""", "PSA3806", "/latex")]
    [DataRow("""{ "op": "insertMath", "target": "@B" }""", "PSA3805", "/latex")]
    [DataRow("""{ "op": "insertMath", "target": "@B", "latex": "x", "unicodeMath": "x" }""", "PSA3805", "/latex")]
    [DataRow("""{ "op": "insertMath", "target": "@B/text/para:0", "latex": "x" }""", "PSA1102", "/target")]
    [DataRow("""{ "op": "insertMath", "target": "@B/text/para:0@0..3", "latex": "x" }""", "PSA1102", "/target")]
    [DataRow("""{ "op": "insertMath", "target": "@B/text/para:0@99..99", "latex": "x" }""", "PSA1102", "/target")]
    [DataRow("""{ "op": "insertMath", "target": "@B/text/para:0@1..1", "latex": "x", "paragraphIndex": 1 }""", "PSA3805", "/paragraphIndex")]
    [DataRow("""{ "op": "insertMath", "target": "@B", "latex": "x", "paragraphIndex": 4 }""", "PSA3806", "/paragraphIndex")]
    [DataRow("""{ "op": "insertMath", "target": "@B/text/para:0@1..1", "latex": "x", "display": true }""", "PSA3806", "/display")]
    [DataRow("""{ "op": "insertMath", "target": "@B/text/para:0@1..1", "latex": "x", "justification": "left" }""", "PSA3806", "/justification")]
    [DataRow("""{ "op": "insertMath", "target": "@B", "latex": "x", "font": "" }""", "PSA3806", "/font")]
    [DataRow("""{ "op": "insertMath", "target": "@S", "latex": "x" }""", "PSA3804", "/target")]
    [DataRow("""{ "op": "insertMath", "target": "@B/text/para:9@0..0", "latex": "x" }""", "PSA3803", "/target")]
    [DataRow("""{ "op": "insertMath", "target": "@L", "latex": "x" }""", "PSA0905", "/target")]
    public void AnError_NamesTheMemberAndSaysWhatToDo(string json, string code, string path)
    {
        _ = TextOps.Error("{ \"ops\": [ " + json + " ] }", code, path);
    }

    [TestMethod]
    [Requirement("FR-MTH-406")]
    public void TheHints_SayWhatIsExpected()
    {
        OpError command = TextOps.Error("""{ "ops": [ { "op": "insertMath", "target": "@B", "latex": "\\farc{a}{b}" } ] }""", "PSA1902");
        CollectionAssert.Contains(command.Expected!.ToArray(), @"\frac");

        OpError order = TextOps.Error("""{ "ops": [ { "op": "insertMath", "target": "@B", "omml": "<m:oMath>\n<m:f><m:den/></m:f></m:oMath>" } ] }""", "PSA1904");
        StringAssert.Contains(order.Message, "Line 2", StringComparison.Ordinal);
        StringAssert.Contains(string.Join(" ", order.Expected!), "m:num", StringComparison.Ordinal);
    }

    [TestMethod]
    public void AnEquationBeyondTheLimits_IsRefused()
    {
        string deep = string.Concat(Enumerable.Repeat(@"\\sqrt{", 70)) + "x" + new string('}', 70);
        _ = TextOps.Error("{ \"ops\": [ { \"op\": \"insertMath\", \"target\": \"@B\", \"latex\": \"" + deep + "\" } ] }", "PSA1906", "/latex");

        string roots = string.Concat(Enumerable.Repeat("<m:rad><m:deg/><m:e>", 70)) + "<m:r><m:t>x</m:t></m:r>" + string.Concat(Enumerable.Repeat("</m:e></m:rad>", 70));
        _ = TextOps.Error("{ \"ops\": [ { \"op\": \"insertMath\", \"target\": \"@B\", \"omml\": \"<m:oMath>" + roots + "</m:oMath>\" } ] }", "PSA1906", "/omml");
    }

    private static Presentation Apply(string operations)
    {
        Presentation deck = TextOps.Deck();
        ApplyResult result = TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json("{ \"ops\": [ " + operations + " ] }"));
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors.Select(static error => error.Code + " " + error.JsonPointer + " " + error.Message)));
        return deck;
    }

    private static MathItem Single(Presentation deck, string shape = "B")
    {
        return (MathItem)TextOps.Body(deck, shape).Paragraphs.Single().Items.Single();
    }
}

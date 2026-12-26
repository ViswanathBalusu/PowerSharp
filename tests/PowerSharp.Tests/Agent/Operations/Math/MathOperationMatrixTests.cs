// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Equations;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Text;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Agent.Operations.Equations;

/// <summary>Every math operation: a valid use, whose dry run says the same, a rollback, and its errors.</summary>
[TestClass]
[Requirement("FR-MTH-406")]
public sealed class MathOperationMatrixTests
{
    private const string Invalid = """{ "op": "setLanguage", "target": "@B", "language": "not a tag" }""";

    private const string Diagram = """{ "op": "addSmartArt", "target": "@S", "bounds": { "x": "10%", "y": "10%", "width": "50%", "height": "50%" }, "nodes": [ { "text": "One" } ], "as": "art" }, """;

    private static readonly Dictionary<string, (string Valid, (string Json, string Code)[] Errors)> s_matrix = new(StringComparer.Ordinal)
    {
        ["insertMath"] = (
            """{ "op": "insertMath", "target": "@B/text/para:1@5..5", "latex": "\\alpha" }""",
            [
                ("""{ "op": "insertMath", "target": "@B", "latex": "}" }""", "PSA1901"),
                ("""{ "op": "insertMath", "target": "@B", "latex": "\\newcommand{\\a}{b}" }""", "PSA1902"),
                ("""{ "op": "insertMath", "target": "@B", "mathml": "<p/>" }""", "PSA1903"),
                ("""{ "op": "insertMath", "target": "@B", "omml": "<m:oMath><m:x/></m:oMath>" }""", "PSA1904"),
            ]),
        ["setMath"] = (
            """{ "op": "setMath", "target": "@B/text/para:0/math:1", "latex": "\\beta" }""",
            [
                ("""{ "op": "setMath", "target": "@B/text/para:0/math:1", "latex": "}" }""", "PSA1901"),
                ("""{ "op": "setMath", "target": "@B/text/para:0/math:1", "latex": "\\nope" }""", "PSA1902"),
                ("""{ "op": "setMath", "target": "@B/text/para:0/math:1", "mathml": "x" }""", "PSA1903"),
                ("""{ "op": "setMath", "target": "@B/text/para:0/math:1", "omml": "<m:oMath><m:r><m:rPr/><m:rPr/></m:r></m:oMath>" }""", "PSA1904"),
                ("""{ "op": "setMath", "target": "@B/text/para:0", "latex": "x" }""", "PSA1905"),
                ("""{ "op": "setMath", "target": "@B/text/para:0/math:1", "latex": "x", "expectLatex": "a" }""", "PSA3802"),
                ("""{ "op": "setMath", "target": "@B/text/para:0/math:9", "latex": "x" }""", "PSA3803"),
            ]),
        ["deleteMath"] = (
            """{ "op": "deleteMath", "target": "@B/text/para:0/math:0" }""",
            [
                ("""{ "op": "deleteMath", "target": "@B/text/para:1" }""", "PSA1905"),
                ("""{ "op": "deleteMath", "target": "@B/text/para:0/run:0" }""", "PSA1905"),
                ("""{ "op": "deleteMath", "targets": [ "@B/text/para:0/math:0", "@B/text/para:0/math:0" ] }""", "PSA3806"),
                ("""{ "op": "deleteMath" }""", "PSA3805"),
            ]),
        ["setMathFormat"] = (
            """{ "op": "setMathFormat", "target": "@B/text/para:3", "size": 28, "italic": false }""",
            [
                ("""{ "op": "setMathFormat", "target": "@B/text/para:0/run:0", "size": 28 }""", "PSA1905"),
                ("""{ "op": "setMathFormat", "target": "@B", "size": 5000 }""", "PSA3806"),
                ("""{ "op": "setMathFormat", "target": "@B/text/para:0/math:0", "justification": "left" }""", "PSA3806"),
                ("""{ "op": "setMathFormat", "target": "@B" }""", "PSA3805"),
            ]),
        ["convertLatexText"] = (
            """{ "op": "setText", "target": "@B", "text": "a $x$ b" }, { "op": "convertLatexText", "target": "@B" }""",
            [
                ("""{ "op": "convertLatexText", "target": "@B", "inline": false, "display": false }""", "PSA3805"),
                ("""{ "op": "convertLatexText", "target": "@B/text/para:0/math:0" }""", "PSA3804"),
            ]),
        ["convertMathToText"] = (
            """{ "op": "convertMathToText", "target": "@B" }""",
            [
                ("""{ "op": "convertMathToText", "target": "@B/text/para:0/run:0" }""", "PSA1905"),
                ("""{ "op": "convertMathToText", "target": "@B/text/para:9" }""", "PSA3803"),
            ]),
    };

    public static IEnumerable<object[]> Names => s_matrix.Keys.Select(static name => new object[] { name });

    public static IEnumerable<object[]> Errors => s_matrix.SelectMany(static pair => pair.Value.Errors.Select(static error => new object[] { error.Json, error.Code }));

    [TestMethod]
    public void EveryOperationOfTheModule_IsInTheMatrix()
    {
        CollectionAssert.AreEquivalent(MathOperationModule.Instance.Operations.Select(static operation => operation.Name).ToArray(), s_matrix.Keys.ToArray());
    }

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void Applies_AndItsDryRunSaysTheSame(string name)
    {
        _ = TextOps.Kit.WithSnapshot(static deck => Convert.ToBase64String(ObjectDecks.Save(deck)))
            .DryRunEqualsRealRun(static () => TextOps.Touch(MathDecks.Deck()), [.. Read(s_matrix[name].Valid)]);
    }

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void ALaterError_RollsItBack(string name)
    {
        Presentation deck = MathDecks.Deck();
        long version = deck.Version;

        ApplyResult result = TextOps.Kit.Engine.Apply(deck, Read(s_matrix[name].Valid + ", " + Invalid));

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual("PSA1106", result.Errors.Single().Code);
        Assert.AreEqual(version, deck.Version);
        Assert.AreEqual(
            ObjectDecks.Text(ObjectDecks.Save(TextOps.Touch(MathDecks.Deck())), ObjectDecks.Slide1),
            ObjectDecks.Text(ObjectDecks.Save(TextOps.Touch(deck)), ObjectDecks.Slide1));
    }

    [TestMethod]
    [DynamicData(nameof(Errors))]
    public void EachValidationError_HasACodeAPlaceAndAHint(string json, string code)
    {
        OpError error = MathDecks.Error(json, code);

        StringAssert.StartsWith(error.JsonPointer, "/ops/0", StringComparison.Ordinal);
    }

    [TestMethod]
    public void ATargetThatIsNoEquation_IsAnsweredWithTheEquationsOfItsParagraph()
    {
        OpError error = MathDecks.Error("""{ "op": "deleteMath", "target": "@B/text/para:0/run:0" }""", "PSA1905");

        CollectionAssert.AreEqual(new[] { TextOps.Json("@B/text/para:0/math:0"), TextOps.Json("@B/text/para:0/math:1") }, error.Expected!.ToArray());
    }

    [TestMethod]
    public void TheTextOfASmartArtNode_TakesNoEquation()
    {
        Presentation deck = MathDecks.Deck();
        string node = MathDecks.Apply(deck, Diagram.TrimEnd(' ', ',')).Operations[0].Created.Select(static reference => reference.ToString()).First();
        PowerSharp.SmartArt.SmartArtNode first = deck.Slides[0].Shapes.Shapes.OfType<PowerSharp.SmartArt.SmartArtFrame>().Single().Diagram!.Nodes[0];
        string target = PowerSharp.AgentInterface.ElementRef.Of(first) + "/text";

        ApplyResult result = TextOps.Kit.Engine.ApplyJson(deck, "{ \"ops\": [ { \"op\": \"insertMath\", \"target\": \"" + target + "\", \"latex\": \"x\" } ] }");

        StringAssert.StartsWith(target, node, StringComparison.Ordinal);
        Assert.AreEqual("PSA1907", result.Errors.Single().Code, result.Errors.Single().Message);
    }

    private static IReadOnlyList<DeckOperation> Read(string operations)
    {
        return TextOps.Read("{ \"ops\": [ " + operations + " ] }");
    }
}

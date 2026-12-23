// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.RichText;

namespace PowerSharp.Tests.Agent.Operations.Text;

[TestClass]
public sealed class ReplaceTextOperationTests
{
    private static string Paragraph(Presentation deck, int index)
    {
        return TextOps.Body(deck).Paragraphs[index].Text;
    }

    private static (Presentation Deck, ApplyResult Result) Apply(string json)
    {
        Presentation deck = TextOps.Deck();
        ApplyResult result = TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json(json));
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors.Select(static error => error.Message)));
        return (deck, result);
    }

    [TestMethod]
    public void TheDeckIsTheDefaultScopeAndTheOperationMatchesTheTypedCall()
    {
        _ = TextOps.Same(
            """{ "ops": [ { "op": "replaceText", "find": "grew", "replace": "rose" } ] }""",
            static deck => deck.ReplaceText("grew", "rose"));
    }

    [TestMethod]
    public void RegexGroupsAndCaseAndScopeRefsAreHonoured()
    {
        (Presentation deck, ApplyResult result) = Apply(
            """{ "ops": [ { "op": "replaceText", "target": "@B/text/para:1", "find": "(costs) (fell)", "replace": "$2 $1", "regex": true } ] }""");

        Assert.AreEqual("fell Costs", Paragraph(deck, 1));
        Assert.HasCount(1, result.Operations[0].Changed);
    }

    [TestMethod]
    public void MatchesInAFieldAreLeftWithAWarning()
    {
        (Presentation deck, ApplyResult result) = Apply("""{ "ops": [ { "op": "replaceText", "target": "@B", "find": "12", "replace": "x", "includeFields": true } ] }""");

        Assert.AreEqual("Page 12", Paragraph(deck, 2));
        Assert.Contains("SpansField", result.Operations[0].Diagnostics.Single().Message);
    }

    [TestMethod]
    public void ARegularExpressionThatDoesNotFinishIsRefused()
    {
        Presentation deck = TextOps.Deck();
        TextOps.Body(deck).Paragraphs[1].GetRange(0, 10).SetText(new string('a', 40) + "b");

        ApplyResult result = TextOps.Kit.Engine.ApplyJson(
            deck, TextOps.Json("""{ "ops": [ { "op": "replaceText", "find": "^(a+)+\\1$", "replace": "x", "regex": true } ] }"""));

        Assert.AreEqual("PSA1105", result.Errors.Single().Code);
    }
}

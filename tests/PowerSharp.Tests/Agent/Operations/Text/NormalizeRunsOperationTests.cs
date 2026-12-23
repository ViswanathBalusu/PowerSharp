// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.RichText;

using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations.Text;

[TestClass]
[Requirement("FR-TXT-274")]
[Requirement("FR-TXT-431")]
public sealed class NormalizeRunsOperationTests
{
    private const string Split = """{ "op": "formatText", "target": "@B/text/para:1@0..5", "normalize": false, "format": { "language": "fr-FR" } }""";

    [TestMethod]
    public void RunsThatDifferOnlyInIgnoredPropertiesJoin()
    {
        Presentation deck = TextOps.Deck();
        ApplyResult kept = TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json("{ \"ops\": [ " + Split + """, { "op": "normalizeRuns", "target": "@B" } ] }"""));
        Assert.HasCount(2, TextOps.Body(deck).Paragraphs[1].Items);

        ApplyResult joined = TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json("""{ "ops": [ { "op": "normalizeRuns", "target": "@B", "ignore": [ "language" ] } ] }"""));

        Assert.IsEmpty(kept.Operations[1].Changed);
        Assert.HasCount(1, joined.Operations[0].Changed);
        Assert.AreEqual("Costs fell", ((Run)TextOps.Body(deck).Paragraphs[1].Items.Single()).Text);
    }

    [TestMethod]
    public void NormalizingIsOneUndoStep()
    {
        Presentation deck = TextOps.Deck();
        _ = TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json("{ \"ops\": [ " + Split + " ] }"));
        _ = deck.EnableHistory(PowerSharp.AgentInterface.History.HistoryOptions.Default);

        _ = TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json("""{ "ops": [ { "op": "normalizeRuns", "target": "@B", "ignore": [ "language" ] } ] }"""));
        Assert.HasCount(1, TextOps.Body(deck).Paragraphs[1].Items);
        Assert.IsNotNull(deck.History!.Undo());

        Assert.HasCount(2, TextOps.Body(deck).Paragraphs[1].Items);
    }
}

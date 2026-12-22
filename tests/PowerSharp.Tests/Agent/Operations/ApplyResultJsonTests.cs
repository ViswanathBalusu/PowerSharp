// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Shapes;
using PowerSharp.Tests.Shapes;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>Tests of the JSON form of apply results (T38.11.08, FR-AIX-035).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-035")]
public sealed class ApplyResultJsonTests
{
    private static OperationRegistry Registry => OperationRegistry.Core;

    [TestMethod]
    public void RoundTrip_WarningsAndRefs()
    {
        (ShapeDeck deck, AutoShape a, _, _) = ShapeOps.Three();

        ApplyResult result = ShapeOps.Kit.Apply(
            deck.Presentation,
            new SetRotationOperation { Id = "turn", Target = ShapeOps.Ref(a), Degrees = 10 },
            new AlignShapesOperation { Targets = [ShapeOps.Ref(a)], Alignment = ShapeAlignment.Left }).Result;

        ApplyResult read = RoundTrip(result);
        Assert.AreEqual("turn", read.Operations[0].Id);
        Assert.AreEqual("PSA0914", read.Operations[1].Diagnostics.Single().Code);
        Assert.AreEqual(1, read.Operations[0].Changed.Count);
    }

    [TestMethod]
    public void RoundTrip_Errors()
    {
        (ShapeDeck deck, _, _, _) = ShapeOps.Three();

        ApplyResult result = ShapeOps.Kit.Apply(deck.Presentation, new SetRotationOperation { Target = "slide:999/shape:1", Degrees = 4000 }).Result;

        Assert.AreEqual(ApplyStatus.Rejected, RoundTrip(result).Status);
        Assert.IsTrue(result.Errors.Count > 0);
    }

    [TestMethod]
    public void RoundTrip_LintFindingsWithSuggestedOperations()
    {
        var operation = new SetZOrderOperation { Targets = ["slide:256/shape:2"], Action = ZOrderAction.MoveTo, Index = 0 };
        var finding = new LintFinding(
            "PSL3810",
            Primitives.Diagnostics.DiagnosticSeverity.Warning,
            ElementRef.Parse("slide:256/shape:2"),
            "Small.",
            [new LintValue("fontSize", 8.5), new LintValue("kind", "body")],
            [new LintValue("minimum", 12)],
            [operation]);
        var note = new LintNote(LintNoteKind.LayoutUnavailable, null, null, "No layout.");
        var report = new LintReport(7, false, [finding], [note]);
        var result = new ApplyResult(ApplyStatus.Applied, false, 6, 7, [], [], false, report);

        ApplyResult read = RoundTrip(result);

        Assert.AreEqual(report.ToJson(Registry), read.Lint!.ToJson(Registry));
        Assert.AreEqual(ZOrderAction.MoveTo, ((SetZOrderOperation)read.Lint.Findings[0].SuggestedOps[0]).Action);
    }

    [TestMethod]
    public void FromJson_DamagedText_IsAJsonException()
    {
        Assert.Throws<JsonException>(() => ApplyResult.FromJson("null", Registry));
        Assert.Throws<JsonException>(() => ApplyResult.FromJson("{}", Registry));
        Assert.Throws<JsonException>(() => ApplyResult.FromJson("{\"status\":\"applied\",\"isDryRun\":false,\"versionBefore\":1,\"versionAfter\":1,\"operations\":[null],\"errors\":[],\"hasMoreErrors\":false}", Registry));
    }

    // Writes, checks the text against the published schema, reads it and compares.
    private static ApplyResult RoundTrip(ApplyResult result)
    {
        string json = result.ToJson(Registry);
        Assert.IsTrue(AgentSchemas.TryGetText("apply-result", out string? schema));
        var compiled = JsonSchemaValidator.Create(JsonElement.Parse(schema));
        using var document = JsonDocument.Parse(json);
        Assert.AreEqual(string.Empty, string.Join("; ", compiled.Validate(document.RootElement).Violations));

        var read = ApplyResult.FromJson(json, Registry);
        Assert.AreEqual(json, read.ToJson(Registry));
        Assert.AreEqual((result.Status, result.VersionBefore, result.VersionAfter, result.Errors.Count, result.Operations.Count), (read.Status, read.VersionBefore, read.VersionAfter, read.Errors.Count, read.Operations.Count));
        return read;
    }
}

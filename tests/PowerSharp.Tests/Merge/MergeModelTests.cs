// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Diffing;
using PowerSharp.Testing;

namespace PowerSharp.Tests.DeckMerge;

/// <summary>The options and the result of a merge (T40.04.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-006")]
[Requirement("FR-ENH-007")]
public sealed class MergeModelTests
{
    [TestMethod]
    public void TheDefaults_FailOnAConflict()
    {
        Assert.AreEqual(MergePolicy.Fail, MergeOptions.Default.Policy);
        Assert.AreEqual(DiffOptions.Default, MergeOptions.Default.Diff);
        Assert.AreEqual(new MergeOptions(), MergeOptions.Default);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new MergeOptions { Policy = (MergePolicy)9 });
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => new MergeOptions { Diff = null! });
    }

    [TestMethod]
    public void AConflict_HasThreeValuesAndThreeRefs()
    {
        using var decks = new MergeDecks(static deck => deck.Properties.Core.Title = "Ours", static deck => deck.Properties.Core.Title = "Theirs");
        using var shapes = new MergeDecks(static deck => MergeDecks.Find(deck, "Box").AltText = "Ours", static deck => MergeDecks.Find(deck, "Box").AltText = "Theirs");

        using MergeResult property = decks.Merge();
        using MergeResult shape = shapes.Merge();

        MergeConflict title = Assert.ContainsSingle(property.Conflicts);
        Assert.AreEqual("\"Start\"|\"Ours\"|\"Theirs\"", title.BaseValue.GetRawText() + "|" + title.OursValue.GetRawText() + "|" + title.TheirsValue.GetRawText());
        MergeConflict text = Assert.ContainsSingle(shape.Conflicts);
        Assert.AreEqual(DiffElementKind.Shape, text.ElementKind);
        Assert.IsTrue(text.BaseRef is not null && text.OursRef is not null && text.TheirsRef is not null);
        Assert.AreEqual(MergeResolution.Unresolved, text.Resolution);
        Assert.IsFalse(text.IsUnsupported);
    }

    [TestMethod]
    [Requirement("FR-ENH-904")]
    public void TheReport_FollowsTheSchema()
    {
        using var decks = new MergeDecks(static deck => MergeDecks.Fill(deck, "Box", 255, 0, 0), static deck => MergeDecks.Fill(deck, "Box", 0, 0, 255));
        Assert.IsTrue(AgentSchemas.TryGetText(MergeReportContract.SchemaName, out string? schema));
        var validator = JsonSchemaValidator.Create(JsonElement.Parse(schema));
        foreach (MergePolicy policy in Enum.GetValues<MergePolicy>())
        {
            using MergeResult result = decks.Merge(policy);
            var report = JsonElement.Parse(result.ToJson());
            JsonSchemaValidationResult validation = validator.Validate(report);
            Assert.IsTrue(validation.IsValid, string.Join('\n', validation.Violations));
            Assert.AreEqual(policy != MergePolicy.Fail, report.GetProperty("merged").GetBoolean());
            Assert.AreEqual(1, report.GetProperty("conflicts").GetArrayLength());
        }
    }
}

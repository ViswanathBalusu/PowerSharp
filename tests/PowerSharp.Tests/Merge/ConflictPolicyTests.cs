// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Diffing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.DeckMerge;

/// <summary>What happens when both sides changed the same thing (T40.04.04): no change is lost without a conflict that has both values.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-006")]
[Requirement("TR-ENH-003")]
public sealed class ConflictPolicyTests
{
    [TestMethod]
    public void Fail_GivesNoDeck_ButTheConflicts()
    {
        using MergeDecks decks = Words();
        using MergeResult result = decks.Merge();

        Assert.IsNull(result.Merged);
        Assert.AreEqual("PSA4011", result.ErrorCode);
        MergeConflict conflict = Assert.ContainsSingle(result.Conflicts, MergeDecks.Conflicts(result));
        Assert.AreEqual((DiffElementKind.Text, "text", MergeResolution.Unresolved), (conflict.ElementKind, conflict.Property, conflict.Resolution));
        Assert.AreEqual("First point|Ours|Theirs", conflict.BaseValue.GetString() + "|" + conflict.OursValue.GetString() + "|" + conflict.TheirsValue.GetString());
    }

    [TestMethod]
    [DataRow(MergePolicy.PreferOurs, "Ours|Second point|Third point", MergeResolution.Ours)]
    [DataRow(MergePolicy.PreferTheirs, "Theirs|Second point|Third point", MergeResolution.Theirs)]
    public void APreference_DecidesOnlyTheConflict(MergePolicy policy, string text, MergeResolution resolution)
    {
        using MergeDecks decks = Words();
        MergeDecks.Fill(decks.Theirs, "Text", 9, 9, 9);

        using MergeResult result = decks.Merge(policy);

        Assert.AreEqual(text, MergeDecks.Lines(result.Merged!, "Text"));
        Assert.AreEqual(resolution, Assert.ContainsSingle(result.Conflicts).Resolution);
        Assert.AreEqual(((AutoShape)MergeDecks.Find(decks.Theirs, "Text")).Format.Fill, ((AutoShape)MergeDecks.Find(result.Merged!, "Text")).Format.Fill);
    }

    [TestMethod]
    public void KeepBoth_AddsACopyOfTheirs()
    {
        using MergeDecks decks = Words();
        using MergeResult result = decks.Merge(MergePolicy.KeepBoth);

        Assert.AreEqual("Ours|Second point|Third point", MergeDecks.Lines(result.Merged!, "Text"));
        Assert.AreEqual("Theirs|Second point|Third point", MergeDecks.Lines(result.Merged!, "Text (theirs)"));
        Assert.AreEqual(MergeResolution.Both, Assert.ContainsSingle(result.Conflicts).Resolution);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DeletedVersusEdited_IsAConflict(bool oursDeleted)
    {
        Action<Presentation> delete = static deck => MergeDecks.Find(deck, "Box").ParentCollection!.Remove(MergeDecks.Find(deck, "Box"));
        Action<Presentation> edit = static deck => MergeDecks.Move(deck, "Box", 10, 10);
        using var decks = new MergeDecks(oursDeleted ? delete : edit, oursDeleted ? edit : delete);

        using MergeResult failed = decks.Merge();
        using MergeResult ours = decks.Merge(MergePolicy.PreferOurs);
        using MergeResult theirs = decks.Merge(MergePolicy.PreferTheirs);
        using MergeResult both = decks.Merge(MergePolicy.KeepBoth);

        Assert.AreEqual(MergeConflict.Existence, Assert.ContainsSingle(failed.Conflicts, MergeDecks.Conflicts(failed)).Property);
        Assert.AreEqual(!oursDeleted, Has(ours));
        Assert.AreEqual(oursDeleted, Has(theirs));
        Assert.IsTrue(Has(both));

        static bool Has(MergeResult result)
        {
            return result.Merged!.Slides[0].Shapes.Shapes.Any(static shape => shape.Name == "Box");
        }
    }

    [TestMethod]
    public void ASlideDeletedByOurs_AndEditedByTheirs_IsAConflict()
    {
        using var decks = new MergeDecks(static ours => ours.Slides.RemoveAt(2), static theirs => MergeDecks.TextOf(theirs, "End").SetText("Not the end"));

        using MergeResult failed = decks.Merge();
        using MergeResult theirs = decks.Merge(MergePolicy.PreferTheirs);

        Assert.AreEqual(DiffElementKind.Slide, Assert.ContainsSingle(failed.Conflicts, MergeDecks.Conflicts(failed)).ElementKind);
        Assert.HasCount(3, theirs.Merged!.Slides);
        Assert.AreEqual("Not the end", MergeDecks.Lines(theirs.Merged, "End"));
    }

    [TestMethod]
    public void TheSameChange_OnBothSides_IsNoConflict()
    {
        Action<Presentation> edit = static deck => MergeDecks.TextOf(deck, "End").SetText("Same");
        using var decks = new MergeDecks(edit, edit);
        using MergeResult result = decks.Merge();

        Assert.IsNotNull(result.Merged, MergeDecks.Conflicts(result));
        Assert.AreEqual("Same", MergeDecks.Lines(result.Merged, "End"));
    }

    [TestMethod]
    public void WhatAMergeCannotCarryOver_IsAnUnsupportedConflict_WhateverThePolicyIs()
    {
        using var decks = new MergeDecks(null, static theirs => theirs.SlideSize = SlideSize.FromPreset(SlideSizePreset.Screen4x3));
        using MergeResult result = decks.Merge(MergePolicy.PreferTheirs);

        MergeConflict conflict = Assert.ContainsSingle(result.Conflicts, MergeDecks.Conflicts(result));
        Assert.IsTrue(conflict.IsUnsupported);
        Assert.AreEqual(MergeResolution.Ours, conflict.Resolution);
        Assert.AreNotEqual(conflict.OursValue.GetRawText(), conflict.TheirsValue.GetRawText());
    }

    [TestMethod]
    [Requirement("FR-ENH-904")]
    public void TheOperation_KeepsTheNewDeck_OrSaysWhy()
    {
        using MergeDecks decks = Words();
        long version = decks.Ours.Version;
        Presentation? kept = null;

        NewDeckResult conflict = Run("ours", null);
        NewDeckResult missing = Run("nobody", null);
        NewDeckResult policy = Run("ours", "best");
        Assert.IsNull(kept);
        NewDeckResult merged = Run("ours", "keepBoth");

        Assert.AreEqual("PSA4011|/policy", conflict.ErrorCode + "|" + conflict.JsonPointer);
        Assert.IsTrue(AgentSchemas.TryGetText(MergeReportContract.SchemaName, out string? schema));
        var validator = JsonSchemaValidator.Create(JsonElement.Parse(schema));
        Assert.IsTrue(validator.Validate(JsonElement.Parse(conflict.Report!)).IsValid, conflict.Report);
        Assert.IsTrue(validator.Validate(JsonElement.Parse(merged.Report!)).IsValid, merged.Report);
        Assert.AreEqual("PSA4010|/ours", missing.ErrorCode + "|" + missing.JsonPointer);
        Assert.AreEqual("PSA3805|/policy", policy.ErrorCode + "|" + policy.JsonPointer);
        Assert.AreEqual("merged", merged.Deck);
        Assert.IsNotNull(kept);
        Assert.AreEqual(version, decks.Ours.Version);
        kept.Dispose();

        NewDeckResult Run(string ours, string? chosen)
        {
            return MergeDecksOperation.Run(
                "base", ours, "theirs", chosen, handle => handle switch { "base" => decks.Base, "ours" => decks.Ours, "theirs" => decks.Theirs, _ => null }, deck =>
                {
                    kept = deck;
                    return "merged";
                });
        }
    }

    private static MergeDecks Words()
    {
        return new MergeDecks(static ours => MergeDecks.TextOf(ours, "Text").Paragraphs[0].Runs.First().Text = "Ours", static theirs => MergeDecks.TextOf(theirs, "Text").Paragraphs[0].Runs.First().Text = "Theirs");
    }
}

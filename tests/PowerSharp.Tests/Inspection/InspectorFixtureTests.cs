// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Contracts;
using PowerSharp.Charts;
using PowerSharp.Inspection;
using PowerSharp.Objects;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Inspection.Fixtures;

namespace PowerSharp.Tests.Inspection;

/// <summary>The inspection of the seeded decks (T40.12.07): every category that has a detector is found, and the reports match committed snapshots.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-080")]
[Requirement("FR-ENH-081")]
[Requirement("TR-ENH-005")]
public sealed class InspectorFixtureTests
{
    [TestMethod]
    public void TheSeededFile_HasAFindingInEveryDefaultCategory()
    {
        using Presentation deck = ObjectDecks.Load(SeededDeckBuilder.Build());

        InspectionReport report = deck.Inspect();

        CollectionAssert.AreEqual(InspectionOptions.DefaultCategories.ToArray(), report.InspectedCategories.ToArray());
        CollectionAssert.AreEqual(InspectionOptions.DefaultCategories.ToArray(), report.Findings.Select(static finding => finding.Category).Distinct().ToArray());
        string json = InspectionReportContract.ToJson(report);
        Assert.DoesNotContain(SeededDeckBuilder.Secret, json, StringComparison.OrdinalIgnoreCase);
        Snapshot.Match(json, extension: ".json");
    }

    [TestMethod]
    public void TheSeededModel_IsInspectedWithoutAFile()
    {
        using Presentation deck = SeededDeckBuilder.Create();

        string json = InspectionReportContract.ToJson(deck.Inspect());

        Assert.DoesNotContain(SeededDeckBuilder.Secret, json, StringComparison.OrdinalIgnoreCase);
        Snapshot.Match(json, extension: ".json");
    }

    [TestMethod]
    public void TheReport_FollowsTheEditsOfALoadedDeck()
    {
        using Presentation deck = ObjectDecks.Load(SeededDeckBuilder.Build());
        long version = deck.Version;
        InspectionReport before = deck.Inspect();
        Assert.AreEqual(version, deck.Version);
        Assert.AreEqual(before, deck.Inspect());

        Slide slide = deck.Slides[0];
        foreach (Shape shape in slide.Shapes.Shapes.Where(static shape => shape is ChartFrame or OleObjectFrame).ToList())
        {
            _ = slide.Shapes.Shapes.Remove(shape);
        }

        Assert.IsTrue(deck.Fonts.RemoveEmbeddedFont(SeededDeckBuilder.Secret));
        _ = deck.RemoveVbaProject();
        InspectionCategory[] gone = [InspectionCategory.EmbeddedObjects, InspectionCategory.EmbeddedFonts, InspectionCategory.Macros];

        InspectionReport after = deck.Inspect(new InspectionOptions { Categories = gone });

        Assert.IsTrue(gone.All(category => before.GetTotalCount(category) > 0));
        Assert.IsTrue(after.IsEmpty);
        CollectionAssert.AreEqual(gone.Order().ToArray(), after.InspectedCategories.ToArray());
    }

    [TestMethod]
    public void AnEmptyDeck_HasNoFindingOfContent()
    {
        using var deck = Presentation.Create();

        InspectionReport report = deck.Inspect();

        Assert.AreEqual(0, report.GetTotalCount(InspectionCategory.Comments) + report.GetTotalCount(InspectionCategory.EmbeddedObjects) + report.GetTotalCount(InspectionCategory.Macros));
    }

    [TestMethod]
    public void TheInspectedCategories_AreTheOnesOfTheOptions()
    {
        using var deck = Presentation.Create();

        InspectionReport report = deck.Inspect(new InspectionOptions { Categories = [InspectionCategory.AiContentWithoutDisclosure, InspectionCategory.Comments] });

        Assert.HasCount(2, report.InspectedCategories);
        Assert.Contains(InspectionCategory.AiContentWithoutDisclosure, report.InspectedCategories);
        Assert.IsEmpty(report.Findings);
        _ = Assert.ThrowsExactly<ArgumentException>(() => deck.Inspect(new InspectionOptions { Categories = [] }));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => DocumentInspector.Inspect(null!));
    }
}

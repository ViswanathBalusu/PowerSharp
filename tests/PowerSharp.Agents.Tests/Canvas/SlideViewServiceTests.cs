// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Agents.Tests.Runs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Canvas;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SlideViewServiceTests
{
    private static readonly ElementRef s_first = ElementRef.Parse("slide:256");
    private static readonly SlideImageOptions s_size = new(480, 480);

    [TestMethod]
    [Requirement("FR-AGT-169")]
    public async Task View_HasOneSlideAtTheLevelOfDetail()
    {
        await using var host = new AgentHost(TestHost.Options());
        string workspace = await host.CreateAsync(TestHost.Ann, "One", "Two");
        _ = await host.ApplyAsync(TestHost.Ann, workspace, """{"op":"setSlideHidden","slides":["slide:257"],"hidden":true}""");
        var lengths = new List<int>();
        foreach (DetailLevel detail in Enum.GetValues<DetailLevel>())
        {
            string json = await host.GetSlideViewAsync(TestHost.Ann, workspace, ElementRef.Parse("slide:257"), detail);
            JsonElement slide = JsonElement.Parse(json).GetProperty("deck").GetProperty("slides").EnumerateArray().Single();
            Assert.AreEqual("slide:257", slide.GetProperty("ref").GetString());
            Assert.Contains("Two", json);
            Assert.DoesNotContain("slide:256", json);
            lengths.Add(json.Length);
        }

        CollectionAssert.AreEqual(lengths.Order().ToArray(), lengths, "A level has at least what the one below it has.");
        _ = await TestHost.FailsAsync("PSA3803", async () => await host.GetSlideViewAsync(TestHost.Ann, workspace, ElementRef.Parse("slide:999")));
        _ = await TestHost.FailsAsync("PSA3803", async () => await host.GetSlideViewAsync(TestHost.Ann, workspace, ElementRef.Parse("slide:256/shape:2")));
        _ = await TestHost.FailsAsync("PSA4110", async () => await host.GetSlideViewAsync(TestHost.Ann, workspace, s_first, (DetailLevel)99));
        _ = await TestHost.FailsAsync("PSA4101", async () => await host.GetSlideViewAsync(TestHost.Bob, workspace, s_first));
    }

    [TestMethod]
    [Requirement("FR-AGT-170")]
    public async Task Lint_IsFilteredAndPaged_AndAgreesWithTheState()
    {
        await using var host = new AgentHost(TestHost.Options());
        string workspace = await host.CreateAsync(TestHost.Ann, "One", "Two");
        _ = await host.ApplyAsync(
            TestHost.Ann,
            workspace,
            """
            {"op":"addShape","parent":"slide:257","kind":"autoShape","preset":"rect","bounds":{"x":"30cm","y":"15cm","width":"12cm","height":"9cm"},"text":"Out"},
            {"op":"addShape","parent":"slide:257","kind":"autoShape","preset":"rect","bounds":{"x":"2cm","y":"8cm","width":"3cm","height":"2cm"},"text":"In"}
            """);
        LintSummary summary = (await host.GetStateAsync(TestHost.Ann, workspace)).Lint;

        LintPage all = await host.GetLintAsync(TestHost.Ann, workspace, new LintQuery { Limit = LintQuery.MaxLimit });

        Assert.IsGreaterThan(1, all.Total, "The deck of the test has findings.");
        Assert.AreEqual(summary.Counts, all.Counts);
        Assert.HasCount(all.Total, all.Findings);
        Assert.IsFalse(all.IsIncomplete);
        CollectionAssert.AreEqual(
            all.Findings.Select(item => (int)item.Finding.Severity).OrderDescending().ToArray(), all.Findings.Select(item => (int)item.Finding.Severity).ToArray());
        foreach (DiagnosticSeverity severity in Enum.GetValues<DiagnosticSeverity>())
        {
            LintPage some = await host.GetLintAsync(TestHost.Ann, workspace, new LintQuery { Severity = severity });
            Assert.AreEqual(all.Findings.Count(item => item.Finding.Severity == severity), some.Total);
            Assert.AreEqual(all.Counts, some.Counts, "The numbers for the filter stay.");
        }

        LintPage second = await host.GetLintAsync(TestHost.Ann, workspace, new LintQuery { Offset = 1, Limit = 1 });
        Assert.AreEqual(all.Findings[1].Finding.ToJson(OperationRegistry.Core), second.Findings.Single().Finding.ToJson(OperationRegistry.Core));
        LintPage slide = await host.GetLintAsync(TestHost.Ann, workspace, new LintQuery { Slide = ElementRef.Parse("slide:257") });
        Assert.IsTrue(slide.Findings.All(item => item.Finding.Ref.Scope.Id == 257));
        Assert.IsGreaterThan(0, slide.Total);

        _ = await TestHost.FailsAsync("PSA3803", async () => await host.GetLintAsync(TestHost.Ann, workspace, new LintQuery { Slide = ElementRef.Parse("slide:9") }));
        _ = await TestHost.FailsAsync("PSA4110", async () => await host.GetLintAsync(TestHost.Ann, workspace, new LintQuery { Offset = -1 }));
        _ = await TestHost.FailsAsync("PSA4110", async () => await host.GetLintAsync(TestHost.Ann, workspace, new LintQuery { Limit = 201 }));
        _ = await TestHost.FailsAsync("PSA4101", async () => await host.GetLintAsync(TestHost.Bob, workspace, new LintQuery()));
    }

    [TestMethod]
    [Requirement("FR-AGT-171")]
    public async Task Compare_WithAVersionOfTheHistory_ShowsWhatChangedAndLeavesTheDeck()
    {
        await using var host = new AgentHost(TestHost.Options());
        string workspace = await host.CreateAsync(TestHost.Ann, "One", "Two");
        SlideImage original = await host.Canvas.GetSlideImageAsync(TestHost.Ann, workspace, s_first, s_size);
        _ = await host.ApplyAsync(TestHost.Ann, workspace, RunTest.SetTitle("slide:256", "Another title"));
        _ = await host.ApplyAsync(TestHost.Ann, workspace, RunTest.SetTitle("slide:257", "Not this slide"));
        AgentUiState state = await host.GetStateAsync(TestHost.Ann, workspace);
        SlideImage present = await host.Canvas.GetSlideImageAsync(TestHost.Ann, workspace, s_first, s_size);

        SlideComparison changed = await host.CompareSlideAsync(TestHost.Ann, workspace, s_first, SlideBaseline.OfVersion(original.DeckVersion), s_size);

        Assert.IsFalse(changed.IsSame);
        CollectionAssert.AreEqual(original.Data.ToArray(), changed.Before!.Data.ToArray(), "The image from before is the one that was shown then.");
        Assert.AreEqual("slide:256/shape:2", changed.Changed.Single().ToString());
        Assert.AreEqual(state.Workspace.Version, changed.DeckVersion);

        // The change after the baseline did not touch the slide.
        ChangePage changes = await host.GetChangesAsync(TestHost.Ann, workspace);
        SlideComparison same = await host.CompareSlideAsync(TestHost.Ann, workspace, s_first, SlideBaseline.OfVersion(changes.Changes[0].VersionBefore), s_size);
        Assert.IsTrue(same.IsSame);

        // Nothing of the way back is left.
        AgentUiState after = await host.GetStateAsync(TestHost.Ann, workspace);
        Assert.AreEqual(state.Seq, after.Seq);
        Assert.AreEqual(state.Workspace.Etag, after.Workspace.Etag);
        CollectionAssert.AreEqual(present.Data.ToArray(), (await host.Canvas.GetSlideImageAsync(TestHost.Ann, workspace, s_first, s_size)).Data.ToArray());
        CollectionAssert.AreEqual((string[])["Another title", "Not this slide"], await host.TitlesAsync(TestHost.Ann, workspace));
        Assert.AreEqual(2, (await host.UndoAsync(new UserHistoryEdit(TestHost.Ann, workspace, after.Workspace.Version), 5)).Steps);
        CollectionAssert.AreEqual((string[])["One", "Two"], await host.TitlesAsync(TestHost.Ann, workspace));
    }

    [TestMethod]
    [Requirement("FR-AGT-171")]
    public async Task Compare_WithAVersionThatLeftTheHistory_IsRefused()
    {
        await using var host = new AgentHost(TestHost.Options());
        string workspace = await host.CreateAsync(TestHost.Ann, "One");
        _ = await host.ApplyAsync(TestHost.Ann, workspace, RunTest.SetTitle("slide:256", "Given up"));
        long gone = (await host.GetStateAsync(TestHost.Ann, workspace)).Workspace.Version;
        _ = await host.UndoAsync(new UserHistoryEdit(TestHost.Ann, workspace, gone));
        _ = await host.ApplyAsync(TestHost.Ann, workspace, RunTest.SetTitle("slide:256", "New"));
        foreach (long version in new[] { gone, 99999, -1 })
        {
            AgentHostException refused = await TestHost.FailsAsync(
                "PSA4110", async () => await host.CompareSlideAsync(TestHost.Ann, workspace, s_first, SlideBaseline.OfVersion(version), s_size));
            Assert.AreEqual("/fromVersion", refused.RequestPointer);
        }
    }

    [TestMethod]
    [Requirement("FR-AGT-171")]
    [Requirement("FR-AGT-030")]
    public async Task Compare_WithASnapshot_KnowsSlidesThatCameOrWent()
    {
        await using var host = new AgentHost(TestHost.Options());
        string workspace = await host.CreateAsync(TestHost.Ann, "One", "Two");
        long version = (await host.GetStateAsync(TestHost.Ann, workspace)).Workspace.Version;
        Assert.IsNotNull(await host.CreateCheckpointAsync(new UserHistoryEdit(TestHost.Ann, workspace, version), "Before"));
        await host.AddSlideAsync(TestHost.Ann, workspace, "Three");
        _ = await host.ApplyAsync(TestHost.Ann, workspace, """{"op":"deleteSlide","slides":["slide:256"]},""" + RunTest.SetTitle("slide:257", "Zwei"));
        var snapshot = SlideBaseline.OfSnapshot(1);

        SlideComparison deleted = await host.CompareSlideAsync(TestHost.Ann, workspace, s_first, snapshot, s_size);
        SlideComparison changed = await host.CompareSlideAsync(TestHost.Ann, workspace, ElementRef.Parse("slide:257"), snapshot, s_size);
        SlideComparison added = await host.CompareSlideAsync(TestHost.Ann, workspace, ElementRef.Parse("slide:258"), snapshot, s_size);

        Assert.IsNotNull(deleted.Before);
        Assert.IsNull(deleted.After);
        Assert.AreEqual("slide:257/shape:2", changed.Changed.Single().ToString());
        Assert.IsNull(added.Before);
        Assert.IsNotNull(added.After);
        Assert.IsFalse(deleted.IsSame || changed.IsSame || added.IsSame);
        _ = await TestHost.FailsAsync("PSA3803", async () => await host.CompareSlideAsync(TestHost.Ann, workspace, ElementRef.Parse("slide:900"), snapshot, s_size));
        _ = await TestHost.FailsAsync("PSA4110", async () => await host.CompareSlideAsync(TestHost.Ann, workspace, s_first, SlideBaseline.OfSnapshot(2), s_size));
        _ = await TestHost.FailsAsync("PSA4110", async () => await host.CompareSlideAsync(TestHost.Ann, workspace, s_first, snapshot, new SlideImageOptions(0, 10)));
        _ = await TestHost.FailsAsync("PSA4101", async () => await host.CompareSlideAsync(TestHost.Bob, workspace, s_first, snapshot, s_size));
    }
}

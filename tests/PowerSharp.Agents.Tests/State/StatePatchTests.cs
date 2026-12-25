// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Conversion;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.State;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-072")]
public sealed class StatePatchTests
{
    private static readonly AgentUiState s_state = new()
    {
        Seq = 7,
        Workspace = new WorkspaceSummary("w_1", "Deck", 3, "aa-3", new SlideDimensions(100, 50), false, false, true, null),
        Slides = [.. Enumerable.Range(1, 6).Select(Slide)],
        Lint = new LintSummary(new LintCounts(0, 1, 0), false, [Finding("PSL0001")]),
        Artifacts = [new ArtifactSummary("a_1", "one.pdf", "application/pdf", 1)],
    };

    [TestMethod]
    public void NumberOnly_ReplacesItFirst()
    {
        Assert.AreEqual("""[{"op":"replace","path":"/seq","value":8}]""", Patch(s_state));
    }

    [TestMethod]
    public void Members_AreComparedOneByOneInTheOrderOfTheSchema()
    {
        AgentUiState next = s_state with
        {
            Workspace = s_state.Workspace with { Version = 4, Etag = "aa-4", Saved = false, Error = "PSA4114" },
            Lint = s_state.Lint with { Counts = new LintCounts(1, 1, 0) },
        };

        Assert.AreEqual(
            """
            [{"op":"replace","path":"/seq","value":8},{"op":"replace","path":"/workspace/version","value":4},{"op":"replace","path":"/workspace/etag","value":"aa-4"},
            {"op":"replace","path":"/workspace/saved","value":false},{"op":"replace","path":"/workspace/error","value":"PSA4114"},{"op":"replace","path":"/lint/counts/error","value":1}]
            """.ReplaceLineEndings(string.Empty),
            Patch(next));
    }

    [TestMethod]
    public void MemberFromAndToNull_IsReplacedAsAWhole()
    {
        AgentUiState focused = s_state with { Focus = new StateFocus(ElementRef.Parse("slide:1"), [ElementRef.Parse("slide:1/shape:2")]) };

        Assert.AreEqual(
            """[{"op":"replace","path":"/seq","value":8},{"op":"replace","path":"/focus","value":{"slide":"slide:1","refs":["slide:1/shape:2"]}}]""", Patch(focused));
        Assert.AreEqual("""[{"op":"replace","path":"/seq","value":8},{"op":"replace","path":"/focus","value":null}]""", Patch(focused, s_state));
    }

    [TestMethod]
    public void ListOutsideTheRule_IsReplaced()
    {
        AgentUiState one = s_state with { Focus = new StateFocus(ElementRef.Parse("slide:1"), [ElementRef.Parse("slide:1/shape:2")]) };
        AgentUiState two = s_state with { Focus = new StateFocus(ElementRef.Parse("slide:1"), [ElementRef.Parse("slide:1/shape:2"), ElementRef.Parse("slide:1/shape:3")]) };

        Assert.AreEqual(
            """[{"op":"replace","path":"/seq","value":8},{"op":"replace","path":"/focus/refs","value":["slide:1/shape:2","slide:1/shape:3"]}]""", Patch(one, two));
    }

    [TestMethod]
    public void ListOfTheSameLength_ReplacesTheItemsThatDiffer()
    {
        AgentUiState next = s_state with { Slides = [.. s_state.Slides.Select((slide, i) => i == 2 ? slide with { Rev = 4, Title = null } : slide)] };

        Assert.AreEqual(
            """[{"op":"replace","path":"/seq","value":8},{"op":"replace","path":"/slides/2","value":{"ref":"slide:3","index":3,"hidden":false,"layout":"Blank","rev":4,"lint":{"error":0,"warning":0,"info":0}}}]""",
            Patch(next));
    }

    [TestMethod]
    public void ListWithNewItemsAtTheEnd_AddsThem()
    {
        AgentUiState next = s_state with
        {
            Artifacts = [.. s_state.Artifacts, new ArtifactSummary("a_2", "two.pdf", "application/pdf", 2), new ArtifactSummary("a_3", "three.pdf", "application/pdf", 3)],
        };

        Assert.AreEqual(
            """
            [{"op":"replace","path":"/seq","value":8},{"op":"add","path":"/artifacts/-","value":{"id":"a_2","name":"two.pdf","mediaType":"application/pdf","size":2}},
            {"op":"add","path":"/artifacts/-","value":{"id":"a_3","name":"three.pdf","mediaType":"application/pdf","size":3}}]
            """.ReplaceLineEndings(string.Empty),
            Patch(next));
    }

    [TestMethod]
    public void ItemInTheMiddle_IsAddedOrRemovedAtItsPlace()
    {
        AgentUiState three = s_state with { Lint = s_state.Lint with { Top = [Finding("PSL0001"), Finding("PSL0003"), Finding("PSL0004")] } };
        AgentUiState four = s_state with { Lint = s_state.Lint with { Top = [Finding("PSL0001"), Finding("PSL0002"), Finding("PSL0003"), Finding("PSL0004")] } };
        AgentUiState other = s_state with { Lint = s_state.Lint with { Top = [Finding("PSL0001"), Finding("PSL0005"), Finding("PSL0004")] } };

        string added = Patch(three, four)!;
        Assert.StartsWith("""[{"op":"replace","path":"/seq","value":8},{"op":"add","path":"/lint/top/1","value":{"code":"PSL0002",""", added);
        Assert.DoesNotContain("PSL0003", added);
        Assert.AreEqual("""[{"op":"replace","path":"/seq","value":8},{"op":"remove","path":"/lint/top/1"}]""", Patch(four, three));

        // One is replaced and one is removed.
        string both = Patch(four, other)!;
        Assert.StartsWith("""[{"op":"replace","path":"/seq","value":8},{"op":"replace","path":"/lint/top/1","value":{"code":"PSL0005",""", both);
        Assert.EndsWith(""",{"op":"remove","path":"/lint/top/2"}]""", both);
    }

    [TestMethod]
    public void ItemInFront_IsAddedThere()
    {
        AgentUiState inFront = s_state with { Lint = s_state.Lint with { Top = [Finding("PSL0002"), Finding("PSL0001")] } };

        string patch = Patch(inFront)!;
        Assert.StartsWith("""[{"op":"replace","path":"/seq","value":8},{"op":"add","path":"/lint/top/0","value":{"code":"PSL0002",""", patch);
        Assert.DoesNotContain("PSL0001", patch);
    }

    [TestMethod]
    public void ListOfAnotherLength_IsReplacedAsAWholeWhenThatIsShorter()
    {
        AgentUiState none = s_state with { Lint = s_state.Lint with { Top = [] } };
        AgentUiState many = s_state with { Lint = s_state.Lint with { Top = [Finding("PSL0001"), Finding("PSL0002"), Finding("PSL0003")] } };
        AgentUiState others = s_state with { Lint = s_state.Lint with { Top = [Finding("PSL0004"), Finding("PSL0005")] } };

        Assert.AreEqual("""[{"op":"replace","path":"/seq","value":8},{"op":"replace","path":"/lint/top","value":[]}]""", Patch(none));
        Assert.StartsWith("""[{"op":"replace","path":"/seq","value":8},{"op":"replace","path":"/lint/top","value":[{"code":"PSL0004",""", Patch(many, others)!);
    }

    [TestMethod]
    public void PatchOverHalfOfTheState_IsNotUsed()
    {
        Assert.IsNull(Patch(s_state with { Slides = [.. s_state.Slides.Select(slide => slide with { Rev = 9 })] }));
    }

    [TestMethod]
    [Timeout(60_000)]
    [Requirement("NFR-AGT-004")]
    public async Task DeckOf200Slides_StateAndPatchAreSmall()
    {
        await using var host = new AgentHost(TestHost.Options());
        using var file = new MemoryStream();
        using (var presentation = Presentation.Create())
        {
            SlideLayout layout = presentation.Layouts.Single(item => item.Name == "Title Only");
            for (int i = 1; i <= 200; i++)
            {
                var title = (AutoShape)presentation.Slides.Add(layout).Shapes.Shapes[0];
                title.TextBody!.SetText("Result of the quarter number " + i);
            }

            presentation.Save(file, DocumentFormat.Pptx);
        }

        file.Position = 0;
        string id = (await host.Workspaces.CreateFromStreamAsync(TestHost.Ann, file)).Id;
        AgentUiState state = await host.GetStateAsync(TestHost.Ann, id);
        _ = await host.ApplyAsync(TestHost.Ann, id, """{"op":"setText","target":"slide:300/shape:2","text":"Another title"}""");

        await using IAsyncEnumerator<WorkspaceEvent> events = host.WatchAsync(TestHost.Ann, id, state.Seq).GetAsyncEnumerator();
        WorkspaceUpdate update = await events.NextAsync<WorkspaceUpdate>();

        Assert.HasCount(200, state.Slides);
        Assert.IsLessThan(64 * 1024, Encoding.UTF8.GetByteCount(state.ToJson()));
        Assert.IsNotNull(update.Patch);
        Assert.IsLessThan(2 * 1024, update.Patch.Utf8Json.Length, update.Patch.ToJson());
    }

    private static string? Patch(AgentUiState next)
    {
        return Patch(s_state, next);
    }

    private static string? Patch(AgentUiState before, AgentUiState next)
    {
        byte[] old = Encoding.UTF8.GetBytes(before.ToJson());
        byte[] present = Encoding.UTF8.GetBytes((next with { Seq = before.Seq + 1 }).ToJson());
        StatePatch? patch = StatePatchWriter.Write(old, present);
        if (patch is not null)
        {
            CollectionAssert.AreEqual(present, JsonPatch.Apply(old, patch.Utf8Json));
        }

        return patch?.ToJson();
    }

    private static SlideSummary Slide(int index)
    {
        return new SlideSummary
        {
            Ref = ElementRef.Parse("slide:" + index),
            Index = index,
            Title = "Slide " + index,
            Hidden = false,
            Layout = "Blank",
            Rev = 1,
            Lint = new LintCounts(0, 0, 0),
        };
    }

    private static LintEntry Finding(string code)
    {
        return new LintEntry(code, DiagnosticSeverity.Warning, ElementRef.Parse("slide:1"), "Text");
    }
}

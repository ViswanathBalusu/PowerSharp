// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Rendering.Lint;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.State;

/// <summary>
/// Random changes of a deck and of what the host knows apart from it: the patches give the state byte for byte (TR-AGT-008), and a state that followed the changes says
/// the same as one that is made from the deck.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-AGT-008")]
[Requirement("FR-AGT-072")]
public sealed class StatePatchPropertyTests
{
    private const int Steps = 50;
    private const string Run = "r_0123456789abcdef0123456789abcdef";

    [TestMethod]
    [Timeout(60_000)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public async Task RandomChanges_PatchesGiveTheState(int seed)
    {
        var random = new Random(seed);
        AgentHostOptions options = TestHost.Options();
        await using var host = new AgentHost(options with { Limits = options.Limits with { MaxLintFindings = 10_000 } });
        string id = await host.CreateAsync(TestHost.Ann, "One", "Two", "Three", "Four", "Five", "Six");
        AgentUiState start = await host.GetStateAsync(TestHost.Ann, id);
        using WorkspaceAccess access = await host.Catalog().AcquireAsync(TestHost.Ann, id, exclusive: true, CancellationToken.None);
        using WorkspaceState.Subscription subscription = access.Subscribe(start.Seq);
        byte[] state = Encoding.UTF8.GetBytes(start.ToJson());
        int patches = 0;
        int applied = 0;
        for (int step = 0; step < Steps; step++)
        {
            string what = await ChangeAsync(access, random, step);
            applied += what.StartsWith("rejected", StringComparison.Ordinal) ? 0 : 1;
            for (int waiting = subscription.Queue.Count; waiting > 0; waiting--)
            {
                var update = (WorkspaceUpdate)(await subscription.Queue.TakeAsync(CancellationToken.None))!;
                patches += update.Patch is null ? 0 : 1;
                state = update.Patch is { } patch ? JsonPatch.Apply(state, patch.Utf8Json) : Encoding.UTF8.GetBytes(update.Snapshot!.ToJson());
            }

            string present = access.State.Current.ToJson();
            Assert.AreEqual(present, Encoding.UTF8.GetString(state), "Step " + step + ": " + what);
            AgentUiStateContractTests.AssertValid("agent-ui-state", present);
            if (step % 5 == 4)
            {
                // It takes the longest, and what a change left behind is still there a few changes later.
                await AssertSameAsNewAsync(access, "Step " + step + ": " + what);
            }
        }

        Assert.IsGreaterThan(Steps / 3, patches, "Most updates come as a patch.");
        Assert.IsGreaterThan(Steps * 2 / 3, applied, "Most changes are possible.");
    }

    private static async Task AssertSameAsNewAsync(WorkspaceAccess access, string message)
    {
        AgentUiState state = access.State.Current;
        using var measurement = new LayoutMeasurement();
        var linter = new DeckLinter(new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule(measurement)).Build());
        (string[] slides, string[] findings) = await access.ReadAsync(
            presentation =>
            {
                LintReport report = linter.Lint(presentation, new LintOptions());
                return (
                    presentation.Slides.Select(slide => slide.Index + 1 + " slide:" + slide.Id + " " + slide.Hidden + " " + slide.Layout?.Name).ToArray(),
                    report.Findings.Select(finding => finding.Severity + " " + finding.RuleId + " " + finding.Ref).Order(StringComparer.Ordinal).ToArray());
            },
            CancellationToken.None);
        CollectionAssert.AreEqual(slides, state.Slides.Select(slide => slide.Index + " " + slide.Ref + " " + slide.Hidden + " " + slide.Layout).ToArray(), message);
        CollectionAssert.AreEqual(
            findings, state.Lint.Top.Select(entry => entry.Severity + " " + entry.Code + " " + entry.Ref).Order(StringComparer.Ordinal).ToArray(), message);
    }

    // What does not work on the present deck is rejected, which is a case of its own.
    private static async Task<string> ChangeAsync(WorkspaceAccess access, Random random, int step)
    {
        AgentUiState state = access.State.Current;
        string slide = state.Slides.Count == 0 ? "slide:256" : state.Slides[random.Next(state.Slides.Count)].Ref.ToString();
        string other = state.Slides.Count == 0 ? "slide:256" : state.Slides[random.Next(state.Slides.Count)].Ref.ToString();
        int number = random.Next(100);
        string operation;
        switch (random.Next(14))
        {
            case 0:
                _ = await access.UndoAsync(OriginScope.User(ChangeChannel.Web), CancellationToken.None);
                return "undo";
            case 1:
                _ = await access.RedoAsync(OriginScope.User(ChangeChannel.Web), CancellationToken.None);
                return "redo";
            case 2:
                RunState run = random.Next(2) == 0 ? RunState.Running : RunState.Completed;
                access.State.Update(item => item with { Run = new RunSummary(Run, "t_1", run, ChangeChannel.AgUi, TestClock.DefaultStart, new RunUsage(step), [step]) });
                return "run";
            case 3:
                access.State.Update(item => item with
                {
                    Artifacts = random.Next(4) == 0 ? [] : [.. item.Artifacts, new ArtifactSummary("a_" + step, "file.pdf", "application/pdf", step)],
                    Plan = random.Next(2) == 0 ? null : new PlanSummary([new PlanStep("Step " + step, PlanStepStatus.Pending)]),
                });
                return "artifacts and plan";
            case 4:
                operation = """{"op":"addSlide","layout":{"type":"titleOnly"},"position":POSITION,"placeholders":{"title":"Title NUMBER \u6771 <&>"}}""";
                break;
            case 5:
                operation = """{"op":"deleteSlide","slides":["SLIDE"]}""";
                break;
            case 6:
                operation = """{"op":"moveSlide","slides":["SLIDE"],"position":POSITION}""";
                break;
            case 7:
                operation = """{"op":"setSlideHidden","slides":["SLIDE"],"hidden":true}""";
                break;
            case 8:
                operation = """{"op":"duplicateSlide","slide":"SLIDE"}""";
                break;
            case 9:
                operation = """{"op":"setNotes","slide":"SLIDE","text":"Note NUMBER"}""";
                break;
            case 10:
                operation = """{"op":"addShape","parent":"SLIDE","kind":"autoShape","preset":"rect","bounds":{"x":"NUMBERin","y":"1in","width":"3in","height":"1in"},"text":"Text"}""";
                break;
            case 11:
                operation = """{"op":"addShape","parent":"SLIDE","kind":"autoShape","preset":"rect","bounds":{"x":"1in","y":"3in","width":"3in","height":"1in"},"text":"Link","as":"@link"},{"op":"setHyperlink","target":"@link","event":"click","link":{"slide":"OTHER"}}""";
                break;
            case 12:
                operation = """{"op":"setText","target":"SLIDE/shape:2","text":""}""";
                break;
            default:
                operation = """{"op":"setText","target":"SLIDE/shape:2","text":"Title NUMBER"}""";
                break;
        }

        operation = operation.Replace("SLIDE", slide, StringComparison.Ordinal).Replace("OTHER", other, StringComparison.Ordinal)
            .Replace("NUMBER", number.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("POSITION", (state.Slides.Count == 0 ? 0 : number % state.Slides.Count).ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        ApplyResult result = await access.ApplyAsync(
            TestHost.Request(operation), random.Next(2) == 0 ? OriginScope.User(ChangeChannel.Web) : OriginScope.Agent(ChangeChannel.AgUi, Run), CancellationToken.None);
        return (result.Status == ApplyStatus.Applied ? string.Empty : "rejected " + string.Join("; ", result.Errors) + " ") + operation;
    }
}

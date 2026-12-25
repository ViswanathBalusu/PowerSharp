// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using PowerSharp.Agent.Tests.Drivers;
using PowerSharp.Agent.Tests.Scenarios;
using PowerSharp.Agent.Tests.Suite;
using PowerSharp.AgentRecord;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agent.Tests;

/// <summary>Tests of the recorder of agent scripts (T36.27.03, FR-TST-416). The scripted client stands in for a model, so nothing here calls one.</summary>
[TestClass]
[TestCategory(TestCategories.Agent)]
[Requirement("FR-TST-416")]
public sealed class RecordScenarioTests
{
    private const string AddPlan = """{ "ops": [ { "op": "addSlide", "layout": { "type": "titleOnly" }, "placeholders": { "title": "Plan" } } ] }""";

    // What a person writes before there is a script.
    private const string Goal = """
        {
          "schemaVersion": 1,
          "id": "create/plan",
          "kind": "create",
          "goal": "Make a deck with one slide that is called Plan.",
          "start": { "empty": {} },
          "checks": [ { "on": "view", "expect": [ { "at": "/deck/slides", "count": 1 }, { "at": "/deck/slides/0/title", "equals": "Plan" } ] } ]
        }
        """;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Goal_BecomesAScenarioThatPassesInTheSuite()
    {
        Recording recording = await RecordAsync(Goal, Call("call_9f2", "apply_operations", AddPlan), Call("call_1a7", "describe_presentation", """{ "detail": "outline" }"""), Text("I made the slide."));

        Assert.IsEmpty(recording.Problems, string.Join('\n', recording.Problems));
        JsonArray turns = recording.Scenario["script"]!["turns"]!.AsArray();
        Assert.HasCount(3, turns);
        Assert.AreEqual("""["user","assistant","tool"]""", turns[1]!["request"]!["roles"]!.ToJsonString());
        Assert.AreEqual("""["describe_presentation"]""", turns[1]!["request"]!["toolsInclude"]!.ToJsonString());
        Assert.AreEqual("c2", (string)turns[1]!["response"]!["messages"]![0]!["contents"]![0]!["callId"]!);
        Assert.AreEqual("Done.", (string)turns[2]!["response"]!["text"]!);

        // The script does alone what the model did.
        AgentSuiteReport report = await new AgentTaskSuite(new ToolLevelDriver()).RunAsync([AgentScenario.Parse(recording.Scenario.ToJsonString())]);
        Assert.AreEqual(AgentOutcome.Passed, report.Entries.Single(static entry => entry.Level == AgentScenarioLevel.Tool).Outcome, report.ToMarkdown());
    }

    [TestMethod]
    public async Task HandleOfTheDeck_IsNotInTheScript()
    {
        // The handle is in no goal, so the model has to look for it; here any deck argument will do, because the call fails all the same.
        Recording recording = await RecordAsync(Goal, Call("a", "apply_operations", AddPlan), Call("b", "describe_presentation", """{ "deck": "deck-1", "detail": "outline" }"""), Text("Done."));

        Assert.AreEqual("""{"detail":"outline"}""", recording.Scenario["script"]!["turns"]![1]!["response"]!["messages"]![0]!["contents"]![0]!["arguments"]!.ToJsonString());
    }

    [TestMethod]
    public async Task ModelThatMissesTheGoal_IsRecordedWithTheChecksThatDoNotHold()
    {
        Recording recording = await RecordAsync(Goal, Call("a", "apply_operations", AddPlan.Replace("Plan", "Goals", StringComparison.Ordinal)), Text("Done."));

        StringAssert.StartsWith(recording.Problems.Single(), "/checks/0/expect/1 ");
        Assert.HasCount(2, recording.Scenario["script"]!["turns"]!.AsArray());
    }

    [TestMethod]
    public async Task OtherDeckThanThatOfTheSteps_IsAProblem()
    {
        JsonObject scenario = JsonNode.Parse(Goal)!.AsObject();
        scenario["script"] = JsonNode.Parse("""{ "steps": [ { "do": "apply", "ops": [ { "op": "addSlide", "layout": { "type": "title" }, "placeholders": { "title": "Plan" } } ] } ] }""");

        Recording recording = await RecordAsync(scenario.ToJsonString(), Call("a", "apply_operations", AddPlan), Text("Done."));

        StringAssert.StartsWith(recording.Problems.Single(), "The deck is not that of the operation level: ");
        Assert.AreEqual("""["operation","tool","mcp"]""", recording.Scenario["levels"]!.ToJsonString());
    }

    [TestMethod]
    public async Task CallOfAToolThatIsNotThere_IsAProblem()
    {
        Recording recording = await RecordAsync(Goal, Call("a", "apply_changes", AddPlan), Call("b", "apply_operations", AddPlan), Text("Done."));

        StringAssert.StartsWith(recording.Problems.Single(), "The call of apply_changes failed: ");
    }

    [TestMethod]
    [DataRow("[]")]
    [DataRow("{")]
    [DataRow("""{ "schemaVersion": 1, "id": "create/plan" }""")]
    public async Task TextThatIsNoScenario_IsRefused(string text)
    {
        _ = await Assert.ThrowsExactlyAsync<FormatException>(() => RecordAsync(text, Text("Done.")));
    }

    [TestMethod]
    public async Task CommandLine_WritesTheFileOnce()
    {
        using var folder = new TestTempDirectory();
        string scenario = folder.WriteAllText("goal.json", Goal);
        string target = folder.GetPath("plan.json");
        string[] arguments = [scenario, "--client", typeof(PlanModel).Assembly.Location, "--out", target];

        (int code, string output, string error) = await RunAsync(arguments, ci: null);

        Assert.AreEqual(0, code, output + error);
        StringAssert.StartsWith(output, "Recorded 2 turns into ");
        var written = AgentScenario.Parse(await File.ReadAllTextAsync(target, TestContext.CancellationToken));
        Assert.AreEqual(2, written.Turns!.Count);

        (code, _, error) = await RunAsync(arguments, ci: null);
        Assert.AreEqual(2, code);
        StringAssert.Contains(error, " exists.");
    }

    [TestMethod]
    [DataRow("true")]
    [DataRow("1")]
    public async Task Ci_RefusesBeforeAnythingIsRead(string ci)
    {
        (int code, string output, string error) = await RunAsync(["no-such-file.json", "--client", "no-such-client.dll", "--out", "out.json"], ci);

        Assert.AreEqual((2, string.Empty), (code, output));
        StringAssert.Contains(error, "CI is set");
        Assert.IsFalse(File.Exists("out.json"));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("goal.json")]
    [DataRow("goal.json --client c.dll")]
    [DataRow("goal.json --client c.dll --out o.json --max-requests 0")]
    [DataRow("goal.json --client c.dll --out o.json --key secret")]
    public async Task WrongCommandLine_ShowsTheUsage(string line)
    {
        (int code, _, string error) = await RunAsync(line.Split(' ', StringSplitOptions.RemoveEmptyEntries), ci: null);

        Assert.AreEqual(2, code);
        StringAssert.StartsWith(error, "Usage: ");
    }

    private static async Task<(int Code, string Output, string Error)> RunAsync(string[] arguments, string? ci)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        int code = await RecordScenario.RunAsync(arguments, name => name == "CI" ? ci : null, output, error);
        return (code, output.ToString(), error.ToString());
    }

    private static async Task<Recording> RecordAsync(string scenario, params string[] turns)
    {
        using ScriptedChatClient model = Script(turns);
        return await RecordScenario.RecordAsync(scenario, model);
    }

    private static ScriptedChatClient Script(params string[] turns)
    {
        return RecordingReader.Parse("""{ "format": "powersharp.chat-recording", "version": 1, "turns": [ """ + string.Join(", ", turns) + " ] }").CreateClient();
    }

    private static string Call(string id, string tool, string arguments)
    {
        return $$"""{ "response": { "messages": [ { "contents": [ { "type": "functionCall", "callId": "{{id}}", "name": "{{tool}}", "arguments": {{arguments}} } ] } ] } }""";
    }

    private static string Text(string text)
    {
        return new JsonObject { ["response"] = new JsonObject { ["text"] = text } }.ToJsonString();
    }

    /// <summary>What the command line finds in the assembly of a developer: here one that is scripted.</summary>
    public sealed class PlanModel : DelegatingChatClient
    {
        public PlanModel()
            : base(Script(Call("a", "apply_operations", AddPlan), Text("Done.")))
        {
        }
    }
}

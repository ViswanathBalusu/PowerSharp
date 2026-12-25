// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using PowerSharp.Agent.Tests.Drivers;
using PowerSharp.Agent.Tests.Scenarios;
using PowerSharp.Agent.Tests.Suite;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agent.Tests;

/// <summary>Tests of the aggregator of the agent task suite (T36.09.02) with scenarios that pass, fail, diverge and no longer fit the operations, and the suite itself.</summary>
[TestClass]
[TestCategory(TestCategories.Agent)]
[Requirement("FR-TST-410")]
[Requirement("TR-TST-009")]
public sealed class AgentTaskSuiteTests
{
    private const string AddPlan = """{ "op": "addSlide", "layout": { "type": "titleOnly" }, "placeholders": { "title": "Plan" } }""";

    private static readonly Lazy<IReadOnlyList<AgentScenario>> s_scenarios = new(AgentScenario.LoadAll);
    private static readonly ConcurrentDictionary<string, AgentSuiteReport> s_reports = new(StringComparer.Ordinal);

    public static IEnumerable<object[]> Ids => s_scenarios.Value.Select(static scenario => new object[] { scenario.Id });

    // Before the tests, so that no test pays for the compilation of all that code out of its ten seconds.
    [AssemblyInitialize]
    public static async Task WarmUpAsync(TestContext context)
    {
        AgentSuiteReport report = await Repository().RunAsync([Scenario("create/good", ["operation", "tool", "mcp"], AddPlan, ViewCheck)]);
        Assert.IsEmpty(report.Failures, report.ToMarkdown());
        context.CancellationToken.ThrowIfCancellationRequested();
    }

    [TestMethod]
    [Requirement("FR-TST-413")]
    public async Task PassingScenario_PassesAtEachLevel()
    {
        AgentSuiteReport report = await RunAsync(Scenario("create/good", ["operation", "tool", "mcp"], AddPlan, """[ { "on": "view", "expect": [ { "at": "/deck/slides/0/title", "equals": "Plan" } ] }, { "on": "lint", "absent": [ "PSL3801" ] }, { "on": "result", "expect": [ { "at": "/status", "equals": "applied" } ] }, { "on": "result", "step": 0, "expect": [ { "at": "/status", "equals": "applied" } ] }, { "on": "render", "slide": 1, "expect": [ { "at": "/width", "equals": 640 } ] } ]"""));

        Assert.AreEqual("Passed Passed Passed", string.Join(' ', report.Entries.Select(static entry => entry.Outcome)), report.ToMarkdown());
        Assert.IsEmpty(report.Failures);
    }

    [TestMethod]
    [Requirement("FR-TST-413")]
    [DataRow("""{ "on": "view", "expect": [ { "at": "/deck/slides/0/title", "equals": "Goals" } ] }""", "/checks/0/expect/0")]
    [DataRow("""{ "on": "render", "slide": 4, "expect": [ { "at": "/width", "exists": true } ] }""", "/checks/0")]
    [DataRow("""{ "on": "render", "slide": 1, "expect": [ { "at": "/width", "equals": 1 } ] }""", "/checks/0/expect/0")]
    [DataRow("""{ "on": "text", "expect": [ { "at": "/paragraphs/0/text", "equals": "Goals" } ] }""", "/checks/0/expect/0 ")]
    [DataRow("""{ "on": "changes", "only": [] }""", "/checks/0: ppt/slides/slide1.xml is not as in the starting deck.")]
    [DataRow("""{ "on": "changes", "only": [ "ppt/theme/theme1.xml" ] }""", "/checks/0: ppt/theme/theme1.xml is as in the starting deck.")]
    public async Task CheckThatDoesNotHold_FailsAtEachLevel(string check, string place)
    {
        AgentSuiteReport report = await RunAsync(Scenario("edit/bad", ["operation", "tool", "mcp"], AddPlan, "[" + check + "]"));

        Assert.HasCount(3, report.Failures);
        foreach (AgentSuiteEntry entry in report.Entries)
        {
            Assert.AreEqual(AgentOutcome.Failed, entry.Outcome);
            StringAssert.Contains(entry.Detail, place);
        }
    }

    [TestMethod]
    [Requirement("FR-TST-413")]
    public async Task FindingOfAnAbsentRule_Fails()
    {
        // An empty title placeholder is what PSL3801 looks for.
        AgentSuiteReport report = await RunAsync(Scenario("create/untitled", ["operation"], """{ "op": "addSlide", "layout": { "type": "titleOnly" } }""", """[ { "on": "lint", "absent": [ "PSL3801" ] } ]"""));

        Assert.AreEqual(AgentOutcome.Failed, report.Entries.Single().Outcome);
        StringAssert.Contains(report.Entries[0].Detail, "/checks/0: PSL3801 finds: ");
    }

    [TestMethod]
    public async Task StepThatFails_IsNamed()
    {
        AgentSuiteReport report = await RunAsync(Scenario("edit/no-target", ["operation"], """{ "op": "setText", "target": "slide:999/shape:9", "text": "a" }""", ViewCheck));

        Assert.AreEqual(AgentOutcome.Failed, report.Entries.Single().Outcome);
        StringAssert.StartsWith(report.Entries[0].Detail, "step 1 (apply) failed: ");
    }

    [TestMethod]
    [Requirement("FR-TST-411")]
    public async Task RequestThatTheScriptDoesNotExpect_Diverges()
    {
        AgentSuiteReport report = await RunAsync(Scenario("create/other-goal", ["tool", "mcp"], AddPlan, ViewCheck, expectedText: "something that nobody asks for"));

        Assert.AreEqual("Diverged Diverged", string.Join(' ', report.Entries.Select(static entry => entry.Outcome)));
        StringAssert.Contains(report.Entries[0].Detail, "turn 1");
    }

    [TestMethod]
    [Requirement("FR-TST-415")]
    [DataRow("""{ "op": "addSlideOld", "layout": { "type": "titleOnly" } }""", "addSlideOld", "/ops/0/op")]
    [DataRow("""{ "op": "addSlide", "layoutName": "Title" }""", "addSlide", "/ops/0/layoutName")]
    [DataRow("""{ "op": "deleteSlide", "slides": 4 }""", "deleteSlide", "/ops/0/slides")]
    public async Task OperationThatNoLongerFits_NamesTheOperationAndTheField(string operation, string name, string field)
    {
        AgentSuiteReport report = await RunAsync(Scenario("edit/old-script", ["operation", "tool", "mcp"], operation, ViewCheck));

        foreach (AgentSuiteEntry entry in report.Entries)
        {
            Assert.AreEqual(AgentOutcome.ScriptBroken, entry.Outcome, entry.Detail);
            StringAssert.Contains(entry.Detail, "The operation " + name + " does not fit its schema at " + field);
        }
    }

    [TestMethod]
    public async Task LevelWithoutADriver_IsAFailure()
    {
        AgentSuiteReport report = await new AgentTaskSuite(new OperationLevelDriver()).RunAsync([Scenario("create/good", ["operation", "tool"], AddPlan, ViewCheck)]);

        Assert.AreEqual("Passed NoDriver", string.Join(' ', report.Entries.Select(static entry => entry.Outcome)), report.ToMarkdown());
        Assert.HasCount(1, report.Failures);
    }

    [TestMethod]
    public void Report_AddsUpByKindAndLevel()
    {
        var report = new AgentSuiteReport(
        [
            new("create/a", AgentTaskKind.Create, AgentScenarioLevel.Operation, AgentOutcome.Passed, string.Empty),
            new("create/b", AgentTaskKind.Create, AgentScenarioLevel.Operation, AgentOutcome.Failed, "/checks/0: no"),
            new("create/c", AgentTaskKind.Create, AgentScenarioLevel.Operation, AgentOutcome.Passed, string.Empty),
            new("fix-lint/a", AgentTaskKind.FixLint, AgentScenarioLevel.Mcp, AgentOutcome.Inconclusive, "No file."),
            new("translate/a", AgentTaskKind.Translate, AgentScenarioLevel.Tool, AgentOutcome.Passed, string.Empty),
        ]);

        Assert.AreEqual(
            """
            # Agent task suite

            | Task | operation | tool | mcp |
            |---|---|---|---|
            | create | 2 of 3 (66%) | none | none |
            | edit | none | none | none |
            | fixLint | none | none | none |
            | translate | none | 1 of 1 (100%) | none |

            ## create/b (operation): failed

            /checks/0: no

            ## fix-lint/a (mcp): inconclusive

            No file.

            """.ReplaceLineEndings("\n"),
            report.ToMarkdown());
    }

    // The scenarios of the repository, each with the time limit of a test. The report goes next to the other results of the run.
    [TestMethod]
    [DynamicData(nameof(Ids), DynamicDataDisplayName = nameof(NameOf))]
    public async Task Suite_Scenario_PassesAtItsLevels(string id)
    {
        AgentSuiteReport report = await Repository().RunAsync([s_scenarios.Value.Single(scenario => scenario.Id == id)]);
        s_reports[id] = report;

        Assert.IsEmpty(report.Failures, report.ToMarkdown());
    }

    [ClassCleanup]
    public static async Task WriteReportAsync(TestContext context)
    {
        if (!s_reports.IsEmpty)
        {
            var report = new AgentSuiteReport([.. s_scenarios.Value.Where(static scenario => s_reports.ContainsKey(scenario.Id)).SelectMany(static scenario => s_reports[scenario.Id].Entries)]);
            await File.WriteAllTextAsync(Path.Combine(context.TestRunResultsDirectory ?? AppContext.BaseDirectory, "agent-task-suite.md"), report.ToMarkdown(), context.CancellationToken);
        }
    }

    /// <summary>Names a case after its scenario.</summary>
    public static string NameOf(MethodInfo method, object[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return (string)data[0];
    }

    private static AgentTaskSuite Repository()
    {
        return new AgentTaskSuite(new OperationLevelDriver(), new ToolLevelDriver(), new McpLevelDriver());
    }

    private const string ViewCheck = """[ { "on": "view", "expect": [ { "at": "/deck/slides", "count": 1 } ] } ]""";

    private static Task<AgentSuiteReport> RunAsync(AgentScenario scenario)
    {
        return new AgentTaskSuite(new OperationLevelDriver(), new FixtureDriver(AgentScenarioLevel.Tool), new FixtureDriver(AgentScenarioLevel.Mcp)).RunAsync([scenario]);
    }

    private static AgentScenario Scenario(string id, string[] levels, string operation, string checks, string expectedText = "one slide")
    {
        bool hasSteps = levels.Contains("operation");
        bool hasTurns = levels.Any(static level => level != "operation");
        var script = new JsonObject();
        if (hasSteps)
        {
            script["steps"] = new JsonArray(new JsonObject { ["do"] = "apply", ["ops"] = new JsonArray(JsonNode.Parse(operation)) });
        }

        if (hasTurns)
        {
            script["turns"] = JsonNode.Parse($$"""
                [
                  {
                    "request": { "lastMessageContains": "{{expectedText}}" },
                    "response": { "messages": [ { "role": "assistant", "contents": [ { "type": "functionCall", "callId": "c1", "name": "apply_operations", "arguments": { "ops": [ {{operation}} ] } } ] } ] }
                  },
                  { "response": { "text": "Done." } }
                ]
                """);
        }

        string folder = id.Split('/')[0];
        return AgentScenario.Parse(new JsonObject
        {
            ["schemaVersion"] = 1,
            ["id"] = id,
            ["kind"] = folder,
            ["goal"] = "Make a deck with one slide.",
            ["start"] = folder == "create" ? new JsonObject { ["empty"] = new JsonObject() } : new JsonObject { ["outline"] = JsonNode.Parse("""{ "slides": [] }""") },
            ["levels"] = new JsonArray([.. levels.Select(static level => JsonValue.Create(level))]),
            ["script"] = script,
            ["checks"] = JsonNode.Parse(checks),
        }.ToJsonString());
    }

    // The scripted model asks for the operations, and the runner of the operation level does them. The drivers of the tools and of the MCP server are tasks of their own.
    private sealed class FixtureDriver(AgentScenarioLevel level) : IAgentLevelDriver
    {
        public AgentScenarioLevel Level => level;

        public async Task<AgentLevelRun> RunAsync(AgentScenario scenario, byte[]? corpusDeck)
        {
            using ScriptedChatClient model = scenario.Turns!.CreateClient();
            List<ChatMessage> messages = [new(ChatRole.User, scenario.Goal)];
            ChatResponse response = await model.GetResponseAsync(messages);
            FunctionCallContent call = response.Messages.SelectMany(static message => message.Contents).OfType<FunctionCallContent>().Single();
            messages.AddRange(response.Messages);
            messages.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent(call.CallId, "applied")]));
            _ = await model.GetResponseAsync(messages);
            model.VerifyAllConsumed();

            using var run = new Agent.Scenarios.ScenarioRun();
            OperationLevelDriver.Begin(run, scenario, corpusDeck);
            var ops = JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(call.Arguments!["ops"]));
            var step = new Agent.Scenarios.ScenarioStep(0, Agent.Scenarios.ScenarioStepKind.Apply, null, new JsonObject { ["ops"] = ops }, [], []);
            return run.Execute(step) is { } failure ? throw new AgentStepException(string.Join("; ", failure.Messages)) : new AgentLevelRun(run.Save());
        }
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Nodes;
using PowerSharp.Agent.Tests.Drivers;
using PowerSharp.Agent.Tests.Scenarios;
using PowerSharp.Agent.Tests.Suite;
using PowerSharp.Testing;

namespace PowerSharp.Agent.Tests;

/// <summary>Tests of the driver of the tool level (T36.09.03): the scripted model works with the real tools, and its deck is that of the operation level.</summary>
[TestClass]
[TestCategory(TestCategories.Agent)]
[Requirement("FR-TST-411")]
[Requirement("FR-TST-412")]
public sealed class ToolLevelDriverTests
{
    private const string AddPlan = """{ "op": "addSlide", "layout": { "type": "titleOnly" }, "placeholders": { "title": "Plan" } }""";
    private const string AddGoals = """{ "op": "addSlide", "layout": { "type": "titleOnly" }, "placeholders": { "title": "Goals" } }""";
    private const string Done = """{ "response": { "text": "Done." } }""";

    [TestMethod]
    public async Task SameOperations_GiveTheDeckOfTheOperationLevel()
    {
        AgentSuiteReport report = await RunAsync(Scenario("[" + AddPlan + ", " + AddGoals + "]", Call("c1", "apply_operations", Ops(AddPlan, AddGoals)), Done));

        Assert.AreEqual("Passed Passed", Outcomes(report), report.ToMarkdown());
    }

    [TestMethod]
    public async Task ModelThatLooksAndUndoes_GetsTheAnswersOfTheTools()
    {
        // The last request has to hold an answer of a tool behind every call of the model.
        string look = Call("c4", "describe_presentation", """{ "detail": "outline" }""");
        string last = """{ "request": { "roles": [ "user", "assistant", "tool", "assistant", "tool", "assistant", "tool", "assistant", "tool" ] }, "response": { "text": "Done." } }""";
        AgentScenario scenario = Scenario("[]", [Call("c1", "apply_operations", Ops(AddGoals)), Call("c2", "undo", "{}"), Call("c3", "apply_operations", Ops(AddPlan)), look, last], ["tool"]);

        AgentSuiteReport report = await RunAsync(scenario);

        Assert.AreEqual("Passed", Outcomes(report), report.ToMarkdown());
    }

    [TestMethod]
    public async Task OtherDeckThanThatOfTheOperationLevel_FailsAndNamesTheParts()
    {
        AgentSuiteReport report = await RunAsync(Scenario("[" + AddPlan + "]", Call("c1", "apply_operations", Ops(AddGoals)), Done));

        Assert.AreEqual("Passed Failed", Outcomes(report), report.ToMarkdown());
        StringAssert.Contains(report.Failures.Single().Detail, "The deck is not that of the operation level: ");
        StringAssert.Contains(report.Failures.Single().Detail, "ppt/slides/slide1.xml");
    }

    [TestMethod]
    [DataRow("""{ "request": { "lastMessageContains": "something else" }, "response": { "text": "Done." } }""", "turn 2")]
    [DataRow("""{ "request": { "toolsInclude": [ "no_such_tool" ] }, "response": { "text": "Done." } }""", "turn 2")]
    public async Task RequestThatTheScriptDoesNotExpect_DivergesWithItsTurn(string second, string turn)
    {
        AgentSuiteReport report = await RunAsync(Scenario("[" + AddPlan + "]", Call("c1", "apply_operations", Ops(AddPlan)), second));

        Assert.AreEqual("Passed Diverged", Outcomes(report), report.ToMarkdown());
        StringAssert.Contains(report.Failures.Single().Detail, turn);
    }

    [TestMethod]
    public async Task TurnThatIsNotUsed_Diverges()
    {
        AgentSuiteReport report = await RunAsync(Scenario("[" + AddPlan + "]", Call("c1", "apply_operations", Ops(AddPlan)), Done, Done));

        Assert.AreEqual("Passed Diverged", Outcomes(report), report.ToMarkdown());
        StringAssert.Contains(report.Failures.Single().Detail, "turn 3");
    }

    [TestMethod]
    public async Task CallOfAToolThatIsNotThere_Fails()
    {
        AgentSuiteReport report = await RunAsync(Scenario("[" + AddPlan + "]", Call("c1", "apply_changes", Ops(AddPlan)), Done));

        Assert.AreEqual("Passed Failed", Outcomes(report), report.ToMarkdown());
        StringAssert.Contains(report.Failures.Single().Detail, "The call c1 of apply_changes failed: ");
    }

    [TestMethod]
    public async Task DeckBuiltFromAnOutline_IsTheResult()
    {
        AgentScenario scenario = Scenario("[]", [Call("c1", "build_from_outline", """{ "outline": { "slides": [ { "kind": "title", "title": "Plan" } ] } }"""), Done], ["tool"]);

        AgentSuiteReport report = await RunAsync(scenario);

        Assert.AreEqual("Passed", Outcomes(report), report.ToMarkdown());
    }

    private static Task<AgentSuiteReport> RunAsync(AgentScenario scenario)
    {
        return new AgentTaskSuite(new OperationLevelDriver(), new ToolLevelDriver()).RunAsync([scenario]);
    }

    private static string Outcomes(AgentSuiteReport report)
    {
        return string.Join(' ', report.Entries.Select(static entry => entry.Outcome));
    }

    private static string Ops(params string[] operations)
    {
        return "{ \"ops\": [ " + string.Join(", ", operations) + " ] }";
    }

    private static string Call(string id, string tool, string arguments)
    {
        return $$"""{ "response": { "messages": [ { "role": "assistant", "contents": [ { "type": "functionCall", "callId": "{{id}}", "name": "{{tool}}", "arguments": {{arguments}} } ] } ] } }""";
    }

    // A deck with the title that the operations of the operation level give; every level has to have it.
    private static AgentScenario Scenario(string operations, string[] turns, string[] levels)
    {
        var script = new JsonObject { ["turns"] = JsonNode.Parse("[ " + string.Join(", ", turns) + " ]") };
        if (levels.Contains("operation"))
        {
            script["steps"] = new JsonArray(new JsonObject { ["do"] = "apply", ["ops"] = JsonNode.Parse(operations) });
        }

        return AgentScenario.Parse(new JsonObject
        {
            ["schemaVersion"] = 1,
            ["id"] = "create/plan",
            ["kind"] = "create",
            ["goal"] = "Make a deck that is called Plan.",
            ["start"] = new JsonObject { ["empty"] = new JsonObject() },
            ["levels"] = new JsonArray([.. levels.Select(static level => JsonValue.Create(level))]),
            ["script"] = script,
            ["checks"] = JsonNode.Parse("""[ { "on": "view", "expect": [ { "at": "/deck/slides/0/title", "exists": true } ] } ]"""),
        }.ToJsonString());
    }

    private static AgentScenario Scenario(string operations, params string[] turns)
    {
        return Scenario(operations, turns, ["operation", "tool"]);
    }
}

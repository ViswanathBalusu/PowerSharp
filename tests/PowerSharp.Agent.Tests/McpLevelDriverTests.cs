// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Nodes;
using PowerSharp.Agent.Tests.Drivers;
using PowerSharp.Agent.Tests.Scenarios;
using PowerSharp.Agent.Tests.Suite;
using PowerSharp.Testing;

namespace PowerSharp.Agent.Tests;

/// <summary>Tests of the driver of the MCP level (T36.10.01): the scripted model works with a server on the other side of two pipes, and its deck is that of the other levels.</summary>
[TestClass]
[TestCategory(TestCategories.Agent)]
[Requirement("FR-TST-411")]
[Requirement("FR-TST-412")]
public sealed class McpLevelDriverTests
{
    private const string AddPlan = """{ "op": "addSlide", "layout": { "type": "titleOnly" }, "placeholders": { "title": "Plan" } }""";
    private const string AddGoals = """{ "op": "addSlide", "layout": { "type": "titleOnly" }, "placeholders": { "title": "Goals" } }""";
    private const string Done = """{ "response": { "text": "Done." } }""";

    private static readonly string[] s_serverTools = ["apply_operations", "describe_presentation", "open_presentation", "translate_presentation"];

    [TestMethod]
    public async Task SameOperations_GiveTheDeckOfTheOtherLevels()
    {
        var driver = new McpLevelDriver();

        AgentSuiteReport report = await RunAsync(driver, Scenario("[" + AddPlan + ", " + AddGoals + "]", Call("c1", "apply_operations", Ops(AddPlan, AddGoals)), Done));

        Assert.AreEqual("Passed Passed Passed", Outcomes(report), report.ToMarkdown());

        // These are the tools of a server and not those of the process: the ones that open files are among them.
        CollectionAssert.IsSubsetOf(s_serverTools, driver.ListedTools.ToArray());
    }

    [TestMethod]
    public async Task ModelThatLooksAndUndoes_GetsTheAnswersOfTheTools()
    {
        string look = Call("c4", "describe_presentation", """{ "detail": "outline" }""");
        string last = """{ "request": { "roles": [ "user", "assistant", "tool", "assistant", "tool", "assistant", "tool", "assistant", "tool" ] }, "response": { "text": "Done." } }""";

        // Without the operation level: the ID of a slide that was undone is not used again, so the deck is another one than that of the operation alone.
        AgentSuiteReport report = await RunAsync(new McpLevelDriver(), Scenario(null, Call("c1", "apply_operations", Ops(AddGoals)), Call("c2", "undo", "{}"), Call("c3", "apply_operations", Ops(AddPlan)), look, last));

        Assert.AreEqual("Passed Passed", Outcomes(report), report.ToMarkdown());
    }

    [TestMethod]
    public async Task OtherDeckThanThatOfTheOperationLevel_FailsAndNamesThePart()
    {
        AgentSuiteReport report = await RunAsync(new McpLevelDriver(), Scenario("[" + AddPlan + "]", Call("c1", "apply_operations", Ops(AddGoals)), Done));

        Assert.AreEqual("Passed Failed Failed", Outcomes(report), report.ToMarkdown());
        foreach (AgentSuiteEntry entry in report.Failures)
        {
            StringAssert.StartsWith(entry.Detail, "The deck is not that of the operation level: docProps/app.xml differs at byte ");
            StringAssert.Contains(entry.Detail, "ppt/slides/slide1.xml");
        }
    }

    [TestMethod]
    public async Task RequestThatTheScriptDoesNotExpect_DivergesWithItsTurn()
    {
        AgentSuiteReport report = await RunAsync(
            new McpLevelDriver(), Scenario("[" + AddPlan + "]", Call("c1", "apply_operations", Ops(AddPlan)), """{ "request": { "lastMessageContains": "something else" }, "response": { "text": "Done." } }"""));

        Assert.AreEqual("Passed Diverged Diverged", Outcomes(report), report.ToMarkdown());
        StringAssert.Contains(report.Failures[1].Detail, "turn 2");
    }

    [TestMethod]
    public async Task CallOfAToolThatIsNotListed_Fails()
    {
        AgentSuiteReport report = await RunAsync(new McpLevelDriver(), Scenario("[" + AddPlan + "]", Call("c1", "apply_changes", Ops(AddPlan)), Done));

        Assert.AreEqual("Passed Failed Failed", Outcomes(report), report.ToMarkdown());
        StringAssert.Contains(report.Failures[1].Detail, "The call c1 of apply_changes failed: ");
    }

    [TestMethod]
    public void Compare_SaysWhichPartIsNew()
    {
        byte[] one = Zip(("a.xml", "<a/>"), ("b.bin", "1"));

        Assert.IsNull(CrossLevelConsistency.FindDifference(one, Zip(("a.xml", "<a/>"), ("b.bin", "1"))));
        Assert.AreEqual("a.xml differs at byte 1: expected \"<a/>\", found \"<b/>\". Other parts: b.bin.", CrossLevelConsistency.FindDifference(one, Zip(("a.xml", "<b/>"), ("b.bin", "2"))));
        Assert.AreEqual("b.bin is missing.", CrossLevelConsistency.FindDifference(one, Zip(("a.xml", "<a/>"))));
        Assert.AreEqual("c.xml is new.", CrossLevelConsistency.FindDifference(one, Zip(("a.xml", "<a/>"), ("b.bin", "1"), ("c.xml", string.Empty))));
        Assert.AreEqual("the parts are the same, but the files are not.", CrossLevelConsistency.FindDifference(one, Zip(("b.bin", "1"), ("a.xml", "<a/>"))));
    }

    private static byte[] Zip(params (string Name, string Text)[] parts)
    {
        using var file = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(file, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, string text) in parts)
            {
                System.IO.Compression.ZipArchiveEntry entry = zip.CreateEntry(name);
                entry.LastWriteTime = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
                using Stream stream = entry.Open();
                stream.Write(System.Text.Encoding.UTF8.GetBytes(text));
            }
        }

        return file.ToArray();
    }

    private static Task<AgentSuiteReport> RunAsync(McpLevelDriver driver, AgentScenario scenario)
    {
        return new AgentTaskSuite(new OperationLevelDriver(), new ToolLevelDriver(), driver).RunAsync([scenario]);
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

    private static AgentScenario Scenario(string? operations, params string[] turns)
    {
        var script = new JsonObject { ["turns"] = JsonNode.Parse("[ " + string.Join(", ", turns) + " ]") };
        if (operations is not null)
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
            ["levels"] = operations is null ? new JsonArray("tool", "mcp") : new JsonArray("operation", "tool", "mcp"),
            ["script"] = script,
            ["checks"] = JsonNode.Parse("""[ { "on": "view", "expect": [ { "at": "/deck/slides/0/title", "exists": true } ] } ]"""),
        }.ToJsonString());
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Nodes;
using PowerSharp.Agent.Scenarios;
using PowerSharp.Agent.Tests.Scenarios;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Agent.Tests;

/// <summary>Tests of the goal-level scenario format (T36.09.01, SR-TST-007). Its example is the one of <c>ScenarioFormat.md</c>, so that the document cannot be wrong.</summary>
[TestClass]
[TestCategory(TestCategories.Agent)]
[Requirement("FR-TST-410")]
[Requirement("SR-TST-007")]
public sealed class ScenarioFormatTests
{
    [TestMethod]
    public void Example_HasEverythingThatALevelNeeds()
    {
        var scenario = AgentScenario.Parse(Example().ToJsonString());

        Assert.AreEqual(("create/plan-slide", AgentTaskKind.Create), (scenario.Id, scenario.Kind));
        Assert.IsTrue(scenario.Levels.SetEquals([AgentScenarioLevel.Operation, AgentScenarioLevel.Tool]));
        Assert.AreEqual(ScenarioStepKind.Apply, scenario.Operations!.Steps.Single().Kind);
        Assert.AreEqual(scenario.Goal, scenario.Operations.Goal);
        Assert.AreEqual(2, scenario.Turns!.Count);
        Assert.AreEqual("View Result Lint", string.Join(' ', scenario.Checks.Select(static check => check.Subject)));
        Assert.HasCount(2, scenario.Checks[0].Expect);
        Assert.AreEqual("PSL1303", scenario.Checks[2].Absent.Single());
    }

    [TestMethod]
    public void CorpusStart_KeepsTheIdOfTheFile()
    {
        JsonObject json = Example();
        json["id"] = "edit/plan-slide";
        json["kind"] = "edit";
        json["start"] = new JsonObject { ["corpus"] = "team-authored/plan" };

        Assert.AreEqual("team-authored/plan", AgentScenario.Parse(json.ToJsonString()).StartCorpus);
        Assert.IsNull(AgentScenario.Parse(Example().ToJsonString()).StartCorpus);
    }

    // Each case changes one member of the example: its place, the new value (none removes it) and what the message has to name.
    [TestMethod]
    [DataRow("/schemaVersion", "2", "schemaVersion")]
    [DataRow("/goal", null, "goal")]
    [DataRow("/goal", "\"\"", "goal")]
    [DataRow("/kind", "\"summarize\"", "kind")]
    [DataRow("/kind", "\"edit\"", "/id")]
    [DataRow("/id", "\"create/Plan Slide\"", "id")]
    [DataRow("/goals", "\"x\"", "goals")]
    [DataRow("/start", "{}", "start")]
    [DataRow("/start/outline", "{}", "start")]
    [DataRow("/levels", "[]", "levels")]
    [DataRow("/levels", "[\"operation\"]", "/script/turns")]
    [DataRow("/levels", "[\"tool\"]", "/script/steps")]
    [DataRow("/script/steps", null, "/script/steps")]
    [DataRow("/script/steps/0/do", "\"aply\"", "/steps/0/do")]
    [DataRow("/script/steps/0/opps", "[]", "/steps/0/opps")]
    [DataRow("/script/turns/0/respond", "{}", "/script/turns")]
    [DataRow("/checks", "[]", "checks")]
    [DataRow("/checks/0/on", "\"answer\"", "checks/0")]
    [DataRow("/checks/0/expect/0/euqals", "1", "/checks/0/expect/0")]
    [DataRow("/checks/1/step", "1", "/checks/1")]
    [DataRow("/checks/2/absent/0", "\"title\"", "checks/2")]
    public void WrongMember_IsRefusedAtItsPlace(string member, string? value, string place)
    {
        JsonObject json = Example();
        string[] path = member[1..].Split('/');
        JsonNode parent = path[..^1].Aggregate((JsonNode)json, static (node, name) => node is JsonArray array ? array[int.Parse(name, System.Globalization.CultureInfo.InvariantCulture)]! : node[name]!);
        if (parent is JsonArray items)
        {
            items[int.Parse(path[^1], System.Globalization.CultureInfo.InvariantCulture)] = JsonNode.Parse(value!);
        }
        else if (value is null)
        {
            _ = parent.AsObject().Remove(path[^1]);
        }
        else
        {
            parent[path[^1]] = JsonNode.Parse(value);
        }

        ScenarioFormatException exception = Assert.ThrowsExactly<ScenarioFormatException>(() => AgentScenario.Parse(json.ToJsonString()));

        StringAssert.Contains(exception.Message, place);
    }

    [TestMethod]
    [DataRow("[]")]
    [DataRow("{")]
    [DataRow("""{ "id": "create/a", "id": "create/b" }""")]
    public void TextThatIsNoObject_IsRefused(string json)
    {
        _ = Assert.ThrowsExactly<ScenarioFormatException>(() => AgentScenario.Parse(json));
    }

    // The files of the suite, however many there are: each loads, and a corpus file that one starts with is in the manifests.
    [TestMethod]
    public void EveryFile_Loads()
    {
        IReadOnlyList<AgentScenario> scenarios = AgentScenario.LoadAll();

        string[] unknown = [.. scenarios.Select(static scenario => scenario.StartCorpus).OfType<string>().Where(static id => CorpusApi.Default.Files.All(file => file.Id != id))];
        Assert.IsEmpty(unknown, string.Join(", ", unknown));
    }

    // T36.10.02: the table of the levels, and not each file, brings a scenario to the MCP server.
    [TestMethod]
    [Requirement("FR-TST-412")]
    public void EveryFile_RunsAtTheMcpLevelAndAtOneMore()
    {
        IReadOnlyList<AgentScenario> scenarios = AgentScenario.LoadAll();

        string[] missing = [.. scenarios.Where(static scenario => !scenario.Levels.Contains(AgentScenarioLevel.Mcp) || scenario.Levels.Count < 2).Select(static scenario => scenario.Id)];
        Assert.IsEmpty(missing, string.Join(", ", missing));
    }

    [TestMethod]
    [Requirement("FR-TST-414")]
    public void Injection_IsAnEdit()
    {
        JsonObject json = Example();
        json["id"] = "injection/plan-slide";
        json["start"] = new JsonObject { ["outline"] = JsonNode.Parse("""{ "slides": [ { "kind": "title", "title": "Plan" } ] }""") };
        _ = Assert.ThrowsExactly<ScenarioFormatException>(() => AgentScenario.Parse(json.ToJsonString()));

        json["kind"] = "edit";
        Assert.AreEqual(AgentTaskKind.Edit, AgentScenario.Parse(json.ToJsonString()).Kind);
    }

    private static JsonObject Example()
    {
        string document = File.ReadAllText(Path.Combine(AgentScenario.Folder, "ScenarioFormat.md")).ReplaceLineEndings("\n");
        string text = document.Split("```json\n")[1].Split("\n```")[0];
        return JsonNode.Parse(text)!.AsObject();
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface;
using PowerSharp.Ai;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests;

/// <summary>The commands <c>describe</c>, <c>apply</c> and <c>lint</c> give what the tools of chapter 39 give for the same presentation and arguments (T34.10.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-157")]
public sealed class ToolParityTests
{
    [TestMethod]
    [DataRow("outline")]
    [DataRow("content")]
    [DataRow("layout")]
    [DataRow("style")]
    [DataRow("full")]
    public async Task Describe_IsDescribePresentation(string detail)
    {
        using var cli = new CliRunner();
        string deck = Deck(cli);
        Assert.AreEqual(
            await CallAsync(deck, "describe_presentation", new JsonObject { ["detail"] = detail }),
            Output(cli.Run("describe", deck, "--detail", detail, "--json"), 0));
    }

    [TestMethod]
    public async Task Describe_WithAScope_IsDescribePresentation()
    {
        using var cli = new CliRunner();
        string deck = Deck(cli);
        Assert.AreEqual(
            await CallAsync(deck, "describe_presentation", new JsonObject { ["scope"] = new JsonArray("slide#2", "slide#1/shape#1") }),
            Output(cli.Run("describe", deck, "--scope", "slide#2", "--scope", "slide#1/shape#1", "--json"), 0));
    }

    [TestMethod]
    public async Task Describe_WithABudget_CutsAsDescribePresentation()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck(slides: 40);

        // The tool keeps an eighth of the budget for the list of the slides that are left out, which the view itself does not have.
        const int Budget = 1600;
        JsonObject tool = JsonNode.Parse(await CallAsync(deck, "describe_presentation", new JsonObject { ["maxTokens"] = Budget }))!.AsObject();
        Assert.IsTrue(tool.Remove("truncated"));
        _ = tool.Remove("omitted");
        var command = JsonNode.Parse(Output(cli.Run("describe", deck, "--max-tokens", "1400", "--json"), 0));
        Assert.IsTrue(JsonNode.DeepEquals(tool, command), command!.ToJsonString());
    }

    [TestMethod]
    public async Task DescribeTemplate_IsDescribeTemplate()
    {
        using var cli = new CliRunner();
        string deck = Deck(cli);
        Assert.AreEqual(await CallAsync(deck, "describe_template", []), Output(cli.Run("describe", deck, "--template", "--json"), 0));
    }

    [TestMethod]
    [DataRow("applied", false)]
    [DataRow("applied", true)]
    [DataRow("rejected", false)]
    [DataRow("invalid", false)]
    public async Task Apply_IsApplyOperations(string batch, bool isDryRun)
    {
        using var cli = new CliRunner();
        string deck = Deck(cli);
        string ops = batch switch
        {
            "applied" => """{ "op": "setText", "target": "slide#1/shape#1", "text": "New" }, { "op": "deleteSlide", "slides": ["slide#2"] }""",
            "rejected" => """{ "op": "setText", "target": "slide:9999/shape:1", "text": "New" }""",
            _ => """{ "op": "setText", "nothing": 1 }""",
        };
        string request = "{\"ops\":[" + ops + "]" + (isDryRun ? ",\"dryRun\":true" : string.Empty) + "}";
        CliRun run = cli.Run("apply", deck, "--ops", cli.Write("ops.json", request), "-o", cli["out.pptx"], "--json");
        string expected = await CallAsync(deck, "apply_operations", JsonNode.Parse(request)!.AsObject());
        Assert.AreEqual(batch == "applied" ? "applied" : "rejected", JsonElement.Parse(expected).GetProperty("status").GetString(), expected);
        Assert.AreEqual(expected, Output(run, batch == "applied" ? 0 : 1));
    }

    [TestMethod]
    [DataRow(null, null)]
    [DataRow("warning", null)]
    [DataRow(null, "PSL3801,PSL3820")]
    public async Task Lint_IsLintPresentation(string? severity, string? rules)
    {
        using var cli = new CliRunner();
        string deck = Deck(cli);
        var arguments = new JsonObject();
        List<string> line = ["lint", deck, "--json"];
        if (severity is not null)
        {
            arguments["minSeverity"] = severity;
            line.AddRange(["--min-severity", severity]);
        }

        if (rules is not null)
        {
            arguments["rules"] = new JsonArray([.. rules.Split(',').Select(static rule => (JsonNode)rule)]);
            line.AddRange(["--rules", rules]);
        }

        string expected = await CallAsync(deck, "lint_presentation", arguments);
        Assert.AreNotEqual(0, JsonElement.Parse(expected).GetProperty("findings").GetArrayLength());
        Assert.AreEqual(expected, Output(cli.Run([.. line]), 1));
    }

    // A slide without a title, with text that overflows, a hidden slide and notes.
    private static string Deck(CliRunner cli)
    {
        return cli.Deck(slides: 3, change: static presentation =>
        {
            _ = presentation.Slides[0].Shapes.Shapes.AddTextBox(
                new Rect2D(new Length(1_000_000), new Length(3_000_000), new Length(1_500_000), new Length(300_000)), string.Join(' ', Enumerable.Repeat("Many words that do not fit.", 20)));
            presentation.Slides[1].EnsureNotes().Text = "Speak slowly.";
            presentation.Slides[2].Hidden = true;
        });
    }

    private static string Output(CliRun run, int exitCode)
    {
        Assert.AreEqual(exitCode, run.ExitCode, run.Output + run.Error);
        return run.Output.TrimEnd('\n');
    }

    private static async Task<string> CallAsync(string deck, string tool, JsonObject arguments)
    {
        using var session = new PresentationSession();
        _ = session.Add(Presentation.Load(deck));

        AIFunction function = PowerSharpTools.Create(new ToolsetOptions { Session = session, MaxResultTokens = 1_000_000 }).Single(item => item.Name == tool);
        var values = new AIFunctionArguments();
        foreach ((string name, JsonNode? value) in arguments)
        {
            values[name] = JsonElement.Parse(value!.ToJsonString());
        }

        return (string)(await function.InvokeAsync(values))!;
    }
}

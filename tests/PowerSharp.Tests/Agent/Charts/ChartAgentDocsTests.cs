// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Agent.Charts;

/// <summary>Every chart operation and DeckView chart field is documented, with examples that do what the text says (T16.30.01).</summary>
[TestClass]
[Requirement("FR-CHM-437")]
public sealed partial class ChartAgentDocsTests
{
    private static readonly string[] s_operations = [.. ChartOperationModule.Instance.Operations.Select(static operation => operation.Name)];

    [TestMethod]
    public void EveryOperation_HasASectionWithItsParameters()
    {
        foreach (string name in s_operations)
        {
            string section = Section(name);
            using var schema = JsonDocument.Parse(File.ReadAllText(RepositoryFiles.Path("schemas/agent/operations/" + name + ".schema.json")));
            foreach (JsonProperty member in schema.RootElement.GetProperty("properties").EnumerateObject().Where(static member => member.Name != "op"))
            {
                StringAssert.Contains(section, "| `" + member.Name + "` |", StringComparison.Ordinal);
            }

            StringAssert.Contains(File.ReadAllText(RepositoryFiles.Path("docs/agents/schemas/charts/README.md")), "schemas/agent/operations/" + name + ".schema.json", StringComparison.Ordinal);
        }
    }

    // One test for each operation, so that each stays well below the time limit.
    public static IEnumerable<object[]> Operations => s_operations.Select(static name => new object[] { name });

    [TestMethod]
    [DynamicData(nameof(Operations))]
    public void TheExamples_AreValidAndTheErrorExampleGivesTheDocumentedCode(string name)
    {
        string section = Section(name);
        Match[] examples = [.. Fence().Matches(section).Cast<Match>()];
        Assert.HasCount(2, examples, name);
        RequestReadResult valid = RequestReader.Read(examples[0].Groups[1].Value, OperationRegistry.Core, null);
        Assert.IsNotNull(valid.Request, name + ": " + string.Join("; ", valid.Errors.Select(static error => error.Message)));

        using Presentation deck = ChartOps.Load(ChartOps.Package());
        RequestReadResult bad = RequestReader.Read(examples[1].Groups[1].Value, OperationRegistry.Core, null);
        string code = bad.Request is null ? bad.Errors[0].Code : ChartOps.Engine.Apply(deck, bad.Request.Operations, ApplyOptions.Default).Errors[0].Code;
        Assert.AreEqual(Result().Match(section).Groups[1].Value, code);
    }

    [TestMethod]
    public void EveryChartFieldOfADeckView_IsDocumented()
    {
        string document = Document();
        using Presentation deck = ChartOps.Load(ChartOps.Package());
        var missing = new SortedSet<string>(StringComparer.Ordinal);
        foreach (DetailLevel level in Enum.GetValues<DetailLevel>())
        {
            using var view = JsonDocument.Parse(deck.Describe(new DescribeOptions(level)).ToJson());
            missing.UnionWith(Fields(view.RootElement, inChart: false).Where(field => !document.Contains("`" + field + "`", StringComparison.Ordinal)));
        }

        Assert.IsEmpty(missing, string.Join(' ', missing));
    }

    private static IEnumerable<string> Fields(JsonElement element, bool inChart)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            return element.EnumerateArray().SelectMany(item => Fields(item, inChart));
        }

        return element.ValueKind != JsonValueKind.Object ? []
            : element.EnumerateObject().SelectMany(member => (inChart ? [member.Name] : Array.Empty<string>()).Concat(Fields(member.Value, inChart || member.Name == "chart")));
    }

    private static string Document()
    {
        return File.ReadAllText(RepositoryFiles.Path("docs/agents/charts.md")).ReplaceLineEndings("\n");
    }

    private static string Section(string name)
    {
        string document = Document();
        int start = document.IndexOf("\n### " + name + "\n", StringComparison.Ordinal);
        Assert.IsGreaterThan(0, start, name + " has no section.");
        int end = document.IndexOf("\n##", start + 5, StringComparison.Ordinal);
        return document[start..(end < 0 ? document.Length : end)];
    }

    [GeneratedRegex("```json\n(.*?)\n```", RegexOptions.Singleline)]
    private static partial Regex Fence();

    [GeneratedRegex("Result: `rejected` with `(PS[A-Z][0-9]+)`")]
    private static partial Regex Result();
}

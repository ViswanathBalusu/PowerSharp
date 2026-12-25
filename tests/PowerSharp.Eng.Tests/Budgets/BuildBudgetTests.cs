// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Eng.Budgets;
using PowerSharp.Eng.Commands;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Budgets;

/// <summary>The budgets for the time of a build and the results that <c>powersharp-eng measure</c> writes for the trend store (T02.09.01).</summary>
[TestClass]
public sealed class BuildBudgetTests
{
    private const string Commit = "0123456789abcdef0123456789abcdef01234567";

    [TestMethod]
    [DataRow(215.9, true, "Pass")]
    [DataRow(216, true, "Warn")]
    [DataRow(239.9, true, "Warn")]
    [DataRow(240, true, "Fail")]
    [DataRow(500, true, "Fail")]
    [DataRow(500, false, "Warn", DisplayName = "over a budget that is not enforced")]
    public void Judge_WarnsFromNinetyPercent_AndFailsWhenEnforced(double seconds, bool enforced, string expected)
    {
        Assert.AreEqual(expected, new BuildBudget("a", "NFR-PLT-001", 240, enforced).Judge(seconds).ToString());
    }

    [TestMethod]
    public void BudgetsOfTheRepository_AreTheOnesOfTheSpec()
    {
        IReadOnlyList<BuildBudget> budgets = BuildBudgets.Parse(File.ReadAllText(RepoPaths.Combine("eng", "build-budgets.json")));

        Assert.AreEqual(
            "build.clean NFR-PLT-001 240 True, build.no-op NFR-PLT-003 30 True, ci.duration NFR-PLT-005 1500 True",
            string.Join(", ", budgets.Select(static budget => $"{budget.Id} {budget.Requirement} {budget.Seconds} {budget.Enforced}")));
    }

    [TestMethod]
    [DataRow("no JSON")]
    [DataRow("[]")]
    [DataRow("{}")]
    [DataRow("""{"budgets":[{"id":"a","requirement":"R","seconds":1}]}""", DisplayName = "without enforced")]
    [DataRow("""{"budgets":[{"id":"a","requirement":"R","seconds":"1","enforced":true}]}""", DisplayName = "a time in quotes")]
    [DataRow("""{"budgets":[{"id":"a","requirement":"R","seconds":0,"enforced":true}]}""", DisplayName = "no time")]
    [DataRow("""{"budgets":[{"id":"","requirement":"R","seconds":1,"enforced":true}]}""", DisplayName = "an empty ID")]
    [DataRow("""{"budgets":[{"id":"a","requirement":"R","seconds":1,"enforced":true},{"id":"a","requirement":"R","seconds":2,"enforced":true}]}""", DisplayName = "an ID twice")]
    public void Parse_MalformedFile_Fails(string json)
    {
        Assert.Throws<JsonException>(() => BuildBudgets.Parse(json));
    }

    [TestMethod]
    [DataRow("200", 0, "pass: build.clean took 200 s; NFR-PLT-001 wants less than 240 s")]
    [DataRow("230.25", 0, "warn: build.clean took 230.3 s; NFR-PLT-001 wants less than 240 s")]
    [DataRow("300", 1, "fail: build.clean took 300 s; NFR-PLT-001 wants less than 240 s")]
    public void Measure_JudgesAndWritesTheResult_AlsoWhenItFails(string seconds, int expected, string line)
    {
        using TempFolder folder = new();
        string file = folder.Combine("sub", "results.json");
        using StringWriter output = new();

        int exitCode = new MeasureCommand().Run(["build.clean", "--seconds", seconds, "--commit", Commit, "--out", file, "--budgets", RepoPaths.Combine("eng", "build-budgets.json")], output, output);

        Assert.AreEqual(expected, exitCode);
        Assert.AreEqual(line, output.ToString().Trim());
        using var document = JsonDocument.Parse(File.ReadAllText(file));
        JsonElement result = document.RootElement.GetProperty("results")[0];
        Assert.AreEqual(Commit, result.GetProperty("commitSha").GetString());
        Assert.AreEqual(double.Parse(seconds, System.Globalization.CultureInfo.InvariantCulture) * 1000, result.GetProperty("medianMs").GetDouble(), 0.001);
    }

    [TestMethod]
    public void Measure_WritesTheFieldsOfTheSchema()
    {
        string json = MeasurementWriter.ToJson(new BuildBudget("a", "NFR-PLT-001", 240, true), 1.5, Commit, new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));

        using var schema = JsonDocument.Parse(File.ReadAllText(RepoPaths.Combine("schemas", "perf", "benchmark-result.schema.json")));
        using var document = JsonDocument.Parse(json);
        JsonElement definitions = schema.RootElement.GetProperty("definitions");
        JsonElement result = document.RootElement.GetProperty("results")[0];
        CollectionAssert.AreEquivalent(Required(definitions.GetProperty("result")), Names(result));
        CollectionAssert.AreEquivalent(Required(definitions.GetProperty("environment")), Names(result.GetProperty("environment")));

        static string[] Required(JsonElement definition)
        {
            return [.. definition.GetProperty("required").EnumerateArray().Select(static name => name.GetString()!)];
        }

        static string[] Names(JsonElement value)
        {
            return [.. value.EnumerateObject().Select(static property => property.Name)];
        }
    }

    [TestMethod]
    [DataRow]
    [DataRow("build.clean")]
    [DataRow("build.clean", "--seconds", "fast", "--commit", "a", "--out", "x")]
    [DataRow("build.clean", "--seconds", "-1", "--commit", "a", "--out", "x")]
    [DataRow("no.such", "--seconds", "1", "--commit", "a", "--out", "x")]
    public void Measure_WithoutItsValues_IsAUsageError(params string[] args)
    {
        Assert.AreEqual(2, new MeasureCommand().Run([.. args, "--budgets", RepoPaths.Combine("eng", "build-budgets.json")], TextWriter.Null, TextWriter.Null));
    }
}

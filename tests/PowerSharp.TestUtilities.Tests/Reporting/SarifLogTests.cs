// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Testing.Reporting;

namespace PowerSharp.Testing.Tests.Reporting;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-481")]
[Requirement("SR-TST-005")]
[Requirement("TR-TST-011")]
public sealed class SarifLogTests
{
    private static readonly string[] s_sortedNames = ["Alpha", "beta", "gamma", "zeta"];
    private static readonly DateTimeOffset s_start = new(2026, 12, 11, 3, 0, 0, TimeSpan.FromHours(1));
    private static readonly DateTimeOffset s_end = new(2026, 12, 11, 3, 5, 30, 250, TimeSpan.Zero);

    private static HarnessInvocation Invocation()
    {
        return new HarnessInvocation(
            "m1-roundtrip",
            new Dictionary<string, string> { ["veraPDF"] = "1.28.1", ["PowerSharp"] = "0.1.0" },
            SubsetVersion: "3",
            CommandLine: "dotnet test",
            StartTimeUtc: s_start,
            EndTimeUtc: s_end);
    }

    private static List<HarnessFinding> Findings()
    {
        return
        [
            new HarnessFinding(
                "PSH-RT-004",
                "Attribute 'sz' differs: 1800 versus 2000.",
                "m365-0042",
                "ppt/slides/slide1.xml",
                new SarifRegion { StartLine = 12, StartColumn = 3 },
                Metrics: new Dictionary<string, double> { ["differences"] = 3, ["ssim"] = 0.9981 },
                Details: new Dictionary<string, string> { ["path"] = "/p:sld/p:cSld" }),
            new HarnessFinding("PSH-RT-001", "Part 'docProps/thumbnail.jpeg' is missing.", "m365-0007"),
            new HarnessFinding("PSH-RT-004", "Element order differs.", "m365-0007", "ppt/presentation.xml", Level: SarifLevel.Warning),
        ];
    }

    private static SarifRun BuildRun(IEnumerable<HarnessFinding> findings)
    {
        SarifRunBuilder builder = HarnessRules.Create(HarnessRules.RoundTripHarness, "0.1.0");
        foreach (HarnessFinding finding in findings)
        {
            _ = builder.AddFinding(finding);
        }

        return builder.WithInvocation(Invocation()).Build();
    }

    private static string BuildJson(IEnumerable<HarnessFinding> findings)
    {
        return SarifLog.Create(BuildRun(findings)).ToJson();
    }

    // ---- Schema (TR-TST-011) ----

    [TestMethod]
    public void ToJson_LogWithFindings_ValidatesAgainstTheSarifSchema()
    {
        string json = BuildJson(Findings());

        Assert.IsEmpty(SarifSchemaChecker.Check(json), json);
    }

    [TestMethod]
    public void ToJson_RunWithoutFindings_ValidatesAndKeepsAnEmptyResultsArray()
    {
        string json = BuildJson([]);

        Assert.IsEmpty(SarifSchemaChecker.Check(json), json);
        using var document = JsonDocument.Parse(json);
        JsonElement results = document.RootElement.GetProperty("runs")[0].GetProperty("results");
        Assert.AreEqual(JsonValueKind.Array, results.ValueKind);
        Assert.AreEqual(0, results.GetArrayLength());
    }

    [TestMethod]
    public void ToJson_AllHarnessRuleTables_ValidateAgainstTheSarifSchema()
    {
        var log = SarifLog.Create(
        [
            HarnessRules.Create(HarnessRules.RoundTripHarness).WithInvocation(Invocation()).Build(),
            HarnessRules.Create(HarnessRules.SchemaHarness).WithInvocation(Invocation()).Build(),
            HarnessRules.Create(HarnessRules.VisualHarness).WithInvocation(Invocation()).Build(),
            HarnessRules.Create(HarnessRules.FuzzHarness).WithInvocation(Invocation()).Build(),
            HarnessRules.Create(HarnessRules.VeraPdfHarness).WithInvocation(Invocation()).Build(),
            HarnessRules.Create(HarnessRules.ParityHarness).WithInvocation(Invocation()).Build(),
            HarnessRules.Create(HarnessRules.DeterminismHarness).WithInvocation(Invocation()).Build(),
        ]);

        string json = log.ToJson();

        Assert.IsEmpty(SarifSchemaChecker.Check(json), json);
        Assert.AreEqual(7, log.Runs.Count);
    }

    [TestMethod]
    public void SchemaChecker_LogWithoutRunsOrVersion_ReportsTheMissingRequiredProperties()
    {
        // Guards the checker itself: a validator that accepts everything proves nothing.
        List<string> errors = SarifSchemaChecker.Check("{}");

        Assert.Contains("#: required property 'version' is missing.", errors);
        Assert.Contains("#: required property 'runs' is missing.", errors);
    }

    [TestMethod]
    public void SchemaChecker_InvalidParts_AreReported()
    {
        const string Json = """
            {"version":"2.0.0","runs":[{"tool":{"driver":{}},"invocations":[{}],
            "results":[{"message":{"text":"t"},"level":"fatal","ruleIndex":0,"ruleId":"X","locations":[{"physicalLocation":{"region":{"startLine":0}}}],"bogus":1},{"ruleId":"Y"}]}]}
            """;

        List<string> errors = SarifSchemaChecker.Check(Json);

        Assert.Contains("#/version: must be the constant \"2.1.0\".", errors);
        Assert.Contains("#/runs/0/tool/driver: required property 'name' is missing.", errors);
        Assert.Contains("#/runs/0/invocations/0: required property 'executionSuccessful' is missing.", errors);
        Assert.Contains("#/runs/0/results/1: required property 'message' is missing.", errors);
        Assert.Contains("#/runs/0/results/0: property 'bogus' is not allowed (additionalProperties is false).", errors);
        Assert.Contains("#/runs/0/results/0/level: must be one of none, note, warning, error.", errors);
        Assert.Contains("#/runs/0/results/0/locations/0/physicalLocation/region/startLine: must be an integer >= 1.", errors);
    }

    // ---- Content (SR-TST-005) ----

    [TestMethod]
    public void ToJson_Log_HasSchemaVersionAndOneRunPerHarness()
    {
        using var document = JsonDocument.Parse(BuildJson(Findings()));
        JsonElement root = document.RootElement;

        Assert.AreEqual(SarifLog.SchemaUri, root.GetProperty("$schema").GetString());
        Assert.AreEqual("2.1.0", root.GetProperty("version").GetString());
        Assert.AreEqual(1, root.GetProperty("runs").GetArrayLength());
    }

    [TestMethod]
    public void ToJson_Driver_HasHarnessNameVersionAndTheWholeRuleTable()
    {
        using var document = JsonDocument.Parse(BuildJson(Findings()));
        JsonElement driver = document.RootElement.GetProperty("runs")[0].GetProperty("tool").GetProperty("driver");

        Assert.AreEqual(HarnessRules.RoundTripHarness, driver.GetProperty("name").GetString());
        Assert.AreEqual("0.1.0", driver.GetProperty("version").GetString());
        JsonElement rules = driver.GetProperty("rules");
        Assert.AreEqual(HarnessRules.RoundTrip.Count, rules.GetArrayLength());
        string[] ids = [.. rules.EnumerateArray().Select(static r => r.GetProperty("id").GetString()!)];
        CollectionAssert.AreEqual(HarnessRules.RoundTrip.Select(static r => r.Id).Order(StringComparer.Ordinal).ToArray(), ids);
        JsonElement second = rules[1];
        Assert.AreEqual("PSH-RT-002", second.GetProperty("id").GetString());
        Assert.AreEqual("ContentTypeMismatch", second.GetProperty("name").GetString());
        Assert.AreEqual("error", second.GetProperty("defaultConfiguration").GetProperty("level").GetString());
        Assert.AreEqual("FR-TST-091", second.GetProperty("properties").GetProperty("requirement").GetString());
        Assert.IsFalse(string.IsNullOrWhiteSpace(second.GetProperty("shortDescription").GetProperty("text").GetString()));
    }

    [TestMethod]
    public void ToJson_Result_HasRuleLevelMessageCorpusLocationRegionAndMetrics()
    {
        using var document = JsonDocument.Parse(BuildJson(Findings()));
        JsonElement results = document.RootElement.GetProperty("runs")[0].GetProperty("results");
        JsonElement result = results[2]; // sorted: PSH-RT-001, PSH-RT-004 (m365-0007), PSH-RT-004 (m365-0042)

        Assert.AreEqual("PSH-RT-004", result.GetProperty("ruleId").GetString());
        Assert.AreEqual(3, result.GetProperty("ruleIndex").GetInt32());
        Assert.AreEqual("error", result.GetProperty("level").GetString());
        Assert.AreEqual("Attribute 'sz' differs: 1800 versus 2000.", result.GetProperty("message").GetProperty("text").GetString());
        JsonElement physical = result.GetProperty("locations")[0].GetProperty("physicalLocation");
        Assert.AreEqual("corpus://m365-0042/ppt/slides/slide1.xml", physical.GetProperty("artifactLocation").GetProperty("uri").GetString());
        Assert.AreEqual(12, physical.GetProperty("region").GetProperty("startLine").GetInt32());
        Assert.AreEqual(3, physical.GetProperty("region").GetProperty("startColumn").GetInt32());
        JsonElement properties = result.GetProperty("properties");
        Assert.AreEqual(3.0, properties.GetProperty("differences").GetDouble());
        Assert.AreEqual(0.9981, properties.GetProperty("ssim").GetDouble());
        Assert.AreEqual("/p:sld/p:cSld", properties.GetProperty("path").GetString());
    }

    [TestMethod]
    public void ToJson_ResultWithoutPartOrRegion_HasWholeFileUriAndNoRegion()
    {
        using var document = JsonDocument.Parse(BuildJson(Findings()));
        JsonElement result = document.RootElement.GetProperty("runs")[0].GetProperty("results")[0];

        JsonElement physical = result.GetProperty("locations")[0].GetProperty("physicalLocation");
        Assert.AreEqual("corpus://m365-0007", physical.GetProperty("artifactLocation").GetProperty("uri").GetString());
        Assert.IsFalse(physical.TryGetProperty("region", out _));
        Assert.IsFalse(result.TryGetProperty("properties", out _), "A finding without metrics writes no empty property bag.");
    }

    [TestMethod]
    public void ToJson_ResultLevel_IsTheRuleDefaultUnlessTheFindingOverridesIt()
    {
        using var document = JsonDocument.Parse(BuildJson(Findings()));
        JsonElement results = document.RootElement.GetProperty("runs")[0].GetProperty("results");

        Assert.AreEqual("error", results[0].GetProperty("level").GetString());
        Assert.AreEqual("warning", results[1].GetProperty("level").GetString());
    }

    [TestMethod]
    public void ToJson_Invocation_RecordsSubsetToolVersionsAndTimes()
    {
        using var document = JsonDocument.Parse(BuildJson(Findings()));
        JsonElement invocation = document.RootElement.GetProperty("runs")[0].GetProperty("invocations")[0];

        Assert.IsTrue(invocation.GetProperty("executionSuccessful").GetBoolean());
        Assert.AreEqual("dotnet test", invocation.GetProperty("commandLine").GetString());
        Assert.AreEqual("2026-12-11T02:00:00.000Z", invocation.GetProperty("startTimeUtc").GetString());
        Assert.AreEqual("2026-12-11T03:05:30.250Z", invocation.GetProperty("endTimeUtc").GetString());
        JsonElement properties = invocation.GetProperty("properties");
        Assert.AreEqual("m1-roundtrip", properties.GetProperty("subset").GetProperty("name").GetString());
        Assert.AreEqual("3", properties.GetProperty("subset").GetProperty("version").GetString());
        Assert.AreEqual("0.1.0", properties.GetProperty("toolVersions").GetProperty("PowerSharp").GetString());
        Assert.AreEqual("1.28.1", properties.GetProperty("toolVersions").GetProperty("veraPDF").GetString());
    }

    [TestMethod]
    public void ToJson_InvocationWithoutTimes_WritesNoTimestamps()
    {
        SarifRun run = HarnessRules.Create(HarnessRules.SchemaHarness)
            .WithInvocation(new HarnessInvocation("m0", new Dictionary<string, string>()))
            .Build();

        string json = SarifLog.Create(run).ToJson();

        StringAssert.DoesNotMatch(json, new System.Text.RegularExpressions.Regex("TimeUtc"));
        Assert.IsEmpty(SarifSchemaChecker.Check(json), json);
    }

    [TestMethod]
    public void Build_FailedExecution_IsRecordedWithoutBeingAFinding()
    {
        SarifRun run = HarnessRules.Create(HarnessRules.FuzzHarness)
            .WithInvocation(new HarnessInvocation("smoke", new Dictionary<string, string>(), ExecutionSuccessful: false))
            .Build();

        Assert.IsFalse(run.Invocations![0].ExecutionSuccessful);
        Assert.IsEmpty(run.Results);
    }

    // ---- Round trip ----

    [TestMethod]
    public void Parse_WrittenLog_RoundTripsToTheSameText()
    {
        string json = BuildJson(Findings());

        var parsed = SarifLog.Parse(json);

        Assert.AreEqual(json, parsed.ToJson());
        Assert.AreEqual(3, parsed.Runs[0].Results.Count);
        Assert.AreEqual(HarnessRules.RoundTripHarness, parsed.Runs[0].Tool.Driver.Name);
        Assert.AreEqual("corpus://m365-0042/ppt/slides/slide1.xml", parsed.Runs[0].Results[2].Locations![0].PhysicalLocation!.ArtifactLocation!.Uri);
        Assert.AreEqual(12, parsed.Runs[0].Results[2].Locations![0].PhysicalLocation!.Region!.StartLine);
        Assert.AreEqual(SarifLevel.Warning, parsed.Runs[0].Results[1].Level);
    }

    [TestMethod]
    public void Parse_LogWithoutRuns_Throws()
    {
        _ = Assert.Throws<JsonException>(() => SarifLog.Parse("""{"version":"2.1.0"}"""));
    }

    [TestMethod]
    public void Parse_ResultWithoutMessage_Throws()
    {
        const string Json = """{"version":"2.1.0","runs":[{"tool":{"driver":{"name":"h"}},"results":[{"ruleId":"X"}]}]}""";

        _ = Assert.Throws<JsonException>(() => SarifLog.Parse(Json));
    }

    [TestMethod]
    public void Parse_DriverWithoutName_Throws()
    {
        _ = Assert.Throws<JsonException>(() => SarifLog.Parse("""{"version":"2.1.0","runs":[{"tool":{"driver":{}}}]}"""));
    }

    [TestMethod]
    public void Parse_ForeignSarifWithKnownProperties_IsReadAndLevelsAreStrings()
    {
        const string Json = """
            {"version":"2.1.0","runs":[{"tool":{"driver":{"name":"other","rules":[{"id":"R1"}]}},
            "results":[{"ruleId":"R1","level":"note","message":{"text":"hi"}}]}]}
            """;

        var log = SarifLog.Parse(Json);

        Assert.AreEqual(SarifLevel.Note, log.Runs[0].Results[0].Level);
        Assert.AreEqual("R1", log.Runs[0].Tool.Driver.Rules[0].Id);
    }

    // ---- Determinism ----

    [TestMethod]
    public void ToJson_SameInput_IsByteIdenticalAndDoesNotDependOnTheOrderOfFindings()
    {
        List<HarnessFinding> findings = Findings();
        List<HarnessFinding> reversed = [.. findings];
        reversed.Reverse();

        string first = BuildJson(findings);

        Assert.AreEqual(first, BuildJson(findings));
        Assert.AreEqual(first, BuildJson(reversed));
    }

    [TestMethod]
    public void ToJson_RandomOrderOfManyFindings_GivesTheSameText()
    {
        Random random = TestRandom.Create();
        List<HarnessFinding> findings = [];
        for (int i = 0; i < 60; i++)
        {
            HarnessRule rule = HarnessRules.RoundTrip[random.Next(HarnessRules.RoundTrip.Count)];
            findings.Add(new HarnessFinding(
                rule.Id,
                "message " + random.Next(5),
                "id-" + random.Next(6),
                random.Next(2) == 0 ? null : "part" + random.Next(3) + ".xml",
                random.Next(2) == 0 ? null : new SarifRegion { StartLine = random.Next(1, 4), StartColumn = random.Next(1, 3) }));
        }

        string expected = BuildJson(findings);
        for (int round = 0; round < 5; round++)
        {
            List<HarnessFinding> shuffled = [.. findings.OrderBy(_ => random.Next())];

            Assert.AreEqual(expected, BuildJson(shuffled));
        }
    }

    [TestMethod]
    public void ToJson_Output_UsesLfTwoSpaceIndentAndOneFinalLineEnd()
    {
        string json = BuildJson(Findings());

        Assert.IsFalse(json.Contains('\r', StringComparison.Ordinal));
        Assert.IsTrue(json.EndsWith("}\n", StringComparison.Ordinal));
        Assert.IsFalse(json.EndsWith("\n\n", StringComparison.Ordinal));
        StringAssert.StartsWith(json, "{\n  \"$schema\": \"" + SarifLog.SchemaUri + "\",\n  \"version\": \"2.1.0\",\n  \"runs\": [\n    {\n      \"tool\": {");
    }

    [TestMethod]
    public void ToJson_PropertyBags_AreInOrdinalKeyOrder()
    {
        HarnessFinding finding = new(
            "PSH-RT-004",
            "m",
            "id",
            Metrics: new Dictionary<string, double> { ["zeta"] = 1, ["Alpha"] = 2, ["beta"] = 3 },
            Details: new Dictionary<string, string> { ["gamma"] = "g" });

        using var document = JsonDocument.Parse(BuildJson([finding]));
        JsonElement properties = document.RootElement.GetProperty("runs")[0].GetProperty("results")[0].GetProperty("properties");

        string[] names = [.. properties.EnumerateObject().Select(static p => p.Name)];
        CollectionAssert.AreEqual(s_sortedNames, names);
    }

    [TestMethod]
    public void Sorted_NestedObjects_AreSortedAtEveryDepthAndArrayOrderIsKept()
    {
        JsonObject bag = new()
        {
            ["b"] = new JsonObject { ["z"] = 1, ["y"] = new JsonArray(3, 1, 2) },
            ["a"] = true,
        };

        JsonObject sorted = SarifProperties.Sorted(bag)!;

        Assert.AreEqual("""{"a":true,"b":{"y":[3,1,2],"z":1}}""", sorted.ToJsonString());
        Assert.IsNull(SarifProperties.Sorted(null));
    }

    [TestMethod]
    public void ToJson_Numbers_AreWrittenWithInvariantFormat()
    {
        HarnessFinding finding = new(
            "PSH-RT-004",
            "m",
            "id",
            Metrics: new Dictionary<string, double> { ["ssim"] = 0.995, ["share"] = 99.9, ["count"] = 12, ["tiny"] = 1e-7 });

        string json = BuildJson([finding]);

        StringAssert.Contains(json, "\"ssim\": 0.995");
        StringAssert.Contains(json, "\"share\": 99.9");
        StringAssert.Contains(json, "\"count\": 12");
        StringAssert.Contains(json, "\"tiny\": 1E-07");
    }

    // ---- File output ----

    [TestMethod]
    public void WriteTo_Path_WritesUtf8WithoutBomAndCreatesTheFolder()
    {
        using TestTempDirectory dir = new();
        string path = dir.GetPath("reports", "roundtrip.sarif");
        var log = SarifLog.Create(BuildRun(Findings()));

        log.WriteTo(path);

        byte[] bytes = File.ReadAllBytes(path);
        Assert.AreEqual((byte)'{', bytes[0], "No byte order mark.");
        Assert.AreEqual(log.ToJson(), Encoding.UTF8.GetString(bytes));
        Assert.AreEqual(log.ToJson(), SarifLog.Parse(Encoding.UTF8.GetString(bytes)).ToJson());
    }

    [TestMethod]
    public void ToJson_NonAsciiMessage_RoundTripsAndStaysAsciiOnTheWire()
    {
        HarnessFinding finding = new("PSH-RT-004", "Titel äöü € 😀 <b> & \"q\"", "id");

        string json = BuildJson([finding]);

        Assert.IsTrue(json.All(static c => c < 0x80), "The default JSON encoder escapes everything outside ASCII, which keeps files portable.");
        Assert.AreEqual(finding.Message, SarifLog.Parse(json).Runs[0].Results[0].Message.Text);
    }

    // ---- Builder errors ----

    [TestMethod]
    public void AddFinding_UnknownRule_Throws()
    {
        SarifRunBuilder builder = HarnessRules.Create(HarnessRules.RoundTripHarness);

        ArgumentException ex = Assert.Throws<ArgumentException>(() => builder.AddFinding(new HarnessFinding("PSH-XX-999", "m", "id")));

        StringAssert.Contains(ex.Message, "PSH-XX-999");
    }

    [TestMethod]
    public void Build_WithoutInvocation_Throws()
    {
        SarifRunBuilder builder = HarnessRules.Create(HarnessRules.RoundTripHarness);

        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(() => builder.Build());

        StringAssert.Contains(ex.Message, "SR-TST-005");
    }

    [TestMethod]
    public void Constructor_DuplicateRuleId_Throws()
    {
        HarnessRule rule = HarnessRules.RoundTrip[0];

        ArgumentException ex = Assert.Throws<ArgumentException>(() => new SarifRunBuilder("h", [rule, rule]));

        StringAssert.Contains(ex.Message, rule.Id);
    }

    [TestMethod]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    public void AddFinding_MetricNotFinite_Throws(double value)
    {
        SarifRunBuilder builder = HarnessRules.Create(HarnessRules.VisualHarness);
        HarnessFinding finding = new("PSH-VI-001", "m", "id", Metrics: new Dictionary<string, double> { ["ssim"] = value });

        ArgumentException ex = Assert.Throws<ArgumentException>(() => builder.AddFinding(finding));

        StringAssert.Contains(ex.Message, "ssim");
    }

    [TestMethod]
    public void AddFinding_MetricAndDetailWithTheSameName_Throws()
    {
        SarifRunBuilder builder = HarnessRules.Create(HarnessRules.VisualHarness);
        HarnessFinding finding = new(
            "PSH-VI-001",
            "m",
            "id",
            Metrics: new Dictionary<string, double> { ["page"] = 1 },
            Details: new Dictionary<string, string> { ["page"] = "one" });

        _ = Assert.Throws<ArgumentException>(() => builder.AddFinding(finding));
    }

    // ---- corpus:// URIs ----

    [TestMethod]
    [DataRow("m365-0001", null, "corpus://m365-0001")]
    [DataRow("m365-0001", "", "corpus://m365-0001")]
    [DataRow("m365-0001", "ppt/slides/slide1.xml", "corpus://m365-0001/ppt/slides/slide1.xml")]
    [DataRow("m365-0001", "ppt/slides/my slide #1.xml", "corpus://m365-0001/ppt/slides/my%20slide%20%231.xml")]
    [DataRow("a b", "x", "corpus://a%20b/x")]
    public void CorpusUri_Create_BuildsTheUri(string id, string? part, string expected)
    {
        Assert.AreEqual(expected, CorpusUri.Create(id, part));
    }

    [TestMethod]
    [DataRow("", null)]
    [DataRow("  ", null)]
    [DataRow("a/b", null)]
    [DataRow("a\\b", null)]
    [DataRow("a", "x//y")]
    [DataRow("a", "/x")]
    [DataRow("a", "x/")]
    public void CorpusUri_Create_InvalidInput_Throws(string id, string? part)
    {
        _ = Assert.Throws<ArgumentException>(() => CorpusUri.Create(id, part));
    }
}

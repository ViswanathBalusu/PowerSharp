// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Package;
using PowerSharp.Inspection;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Tests.Diagnostics;
using PowerSharp.Reporting;
using PowerSharp.Reporting.Sarif;
using PowerSharp.SecurityScanning;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;
using PowerSharp.Tests.Sanitizing;
using PowerSharp.Tests.SecurityScanning;

namespace PowerSharp.Tests.Reporting;

/// <summary>Tests of the SARIF output of findings (T40.25.02 to T40.25.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-180")]
[Requirement("FR-ENH-181")]
[Requirement("FR-ENH-183")]
public sealed class SarifWriterTests
{
    private static readonly Finding[] s_findings =
    [
        new("PSL4040", DiagnosticSeverity.Info, "Hidden.", [ElementRef.Parse("slide:300")]),
        new("PSL4040", DiagnosticSeverity.Info, "Hidden.", [ElementRef.Parse("slide:256/shape:10"), ElementRef.Parse("slide:256/shape:9")], ["/ppt/slides/slide1.xml"], [new LintValue("count", 2), new LintValue("name", "a")]),
        new("PS4099", DiagnosticSeverity.Error, "No code.", null, ["/ppt/a b.xml", "/ppt/c.xml"]),
        new("PSL4030", DiagnosticSeverity.Error, "See [here](https://evil.test).", [ElementRef.Deck]),
    ];

    [TestMethod]
    public void TheLog_HasTheDriverWithTheRulesThatHaveResults_InOrder()
    {
        JsonElement run = Run(s_findings);
        JsonElement driver = run.GetProperty("tool").GetProperty("driver");

        Assert.AreEqual("PowerSharp", driver.GetProperty("name").GetString());
        Assert.AreEqual(PowerSharp.Diagnostics.CodeCatalog.PowerSharpVersion, driver.GetProperty("version").GetString());
        StringAssert.StartsWith(driver.GetProperty("informationUri").GetString(), "https://", StringComparison.Ordinal);
        JsonElement[] rules = [.. driver.GetProperty("rules").EnumerateArray()];
        Assert.AreEqual("PS4099 PSL4030 PSL4040", string.Join(' ', rules.Select(static rule => rule.GetProperty("id").GetString())));
        Assert.AreEqual("error", rules[0].GetProperty("defaultConfiguration").GetProperty("level").GetString());
        Assert.AreEqual("VBA auto-run entry point present.", rules[1].GetProperty("shortDescription").GetProperty("text").GetString());
        StringAssert.Contains(rules[1].GetProperty("fullDescription").GetProperty("text").GetString(), "Do not run it.", StringComparison.Ordinal);
        StringAssert.EndsWith(rules[1].GetProperty("helpUri").GetString(), "#psl4030", StringComparison.Ordinal);
        Assert.AreEqual("note", rules[2].GetProperty("defaultConfiguration").GetProperty("level").GetString());
        JsonElement[] results = [.. run.GetProperty("results").EnumerateArray()];
        Assert.AreEqual("0 1 2 2", string.Join(' ', results.Select(static result => result.GetProperty("ruleIndex").GetInt32().ToString(CultureInfo.InvariantCulture))));
        Assert.AreEqual("slide:300", results[3].GetProperty("locations")[0].GetProperty("logicalLocations")[0].GetProperty("fullyQualifiedName").GetString());
        Assert.AreEqual("See [here] (https://evil.test).", results[1].GetProperty("message").GetProperty("text").GetString());
    }

    [TestMethod]
    public void TheOutput_DoesNotDependOnTheOrderOrTheCulture()
    {
        using var first = new MemoryStream();
        using var second = new MemoryStream();
        CultureInfo before = CultureInfo.CurrentCulture;
        var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        comma.NumberFormat.NumberDecimalSeparator = ",";
        comma.NumberFormat.NegativeSign = "~";
        try
        {
            s_findings.WriteSarif(first);
            CultureInfo.CurrentCulture = comma;
            s_findings.Reverse().WriteSarif(second);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }

        CollectionAssert.AreEqual(first.ToArray(), second.ToArray());
        Assert.AreEqual(s_findings.ToSarif(), System.Text.Encoding.UTF8.GetString(first.ToArray()));
        Assert.AreEqual((byte)'{', first.ToArray()[0]);
    }

    [TestMethod]
    public void NoFindings_AreAValidLog()
    {
        JsonElement run = Run([]);

        Assert.AreEqual(0, run.GetProperty("results").GetArrayLength());
        Assert.AreEqual(0, run.GetProperty("tool").GetProperty("driver").GetProperty("rules").GetArrayLength());
    }

    [TestMethod]
    [Requirement("FR-ENH-184")]
    public void Locations_AreRefsAndParts()
    {
        JsonElement[] results = [.. Run(s_findings).GetProperty("results").EnumerateArray()];

        JsonElement[] parts = [.. results[0].GetProperty("locations").EnumerateArray()];
        Assert.AreEqual("ppt/a%20b.xml ppt/c.xml", string.Join(' ', parts.Select(Uri)));
        JsonElement[] refs = [.. results[2].GetProperty("locations").EnumerateArray()];
        Assert.HasCount(2, refs);
        Assert.IsTrue(refs.All(static location => Uri(location) == "ppt/slides/slide1.xml" && location.GetProperty("logicalLocations")[0].GetProperty("kind").GetString() == "shape"));
        Assert.AreEqual(2, results[2].GetProperty("properties").GetProperty("count").GetInt32());
        Assert.AreEqual("a", results[2].GetProperty("properties").GetProperty("name").GetString());
    }

    [TestMethod]
    [Requirement("FR-ENH-184")]
    [DataRow("slide:256", "slide")]
    [DataRow("slide:256/shape:4", "shape")]
    [DataRow("slide:256/shape:4/text/para:0/run:1", "text")]
    [DataRow("slide:256/shape:4/cell:r1c2", "cell")]
    [DataRow("slide:256/shape:4/cell:r1c2/para:0", "text")]
    [DataRow("slide:256/shape:4/chart/series:1", "chart")]
    [DataRow("layout:2147483649", "layout")]
    [DataRow("deck", "deck")]
    public void TheKind_IsThatOfTheElement(string reference, string kind)
    {
        JsonElement location = Run([new Finding("PSL4040", DiagnosticSeverity.Info, "x", [ElementRef.Parse(reference)])]).GetProperty("results")[0].GetProperty("locations")[0].GetProperty("logicalLocations")[0];

        Assert.AreEqual(kind, location.GetProperty("kind").GetString());
        Assert.AreEqual(reference, location.GetProperty("fullyQualifiedName").GetString());
    }

    [TestMethod]
    [Requirement("FR-ENH-184")]
    [DataRow("C:\\decks\\A b.pptx", "file:///C:/decks/A%20b.pptx/")]
    [DataRow("/decks/a.pptx", "file:///decks/a.pptx/")]
    [DataRow("//server/a.pptx", "file://server/a.pptx/")]
    [DataRow("a.pptx", null)]
    [DataRow(null, null)]
    public void TheBase_IsTheFile(string? path, string? expected)
    {
        JsonElement deck = Run(s_findings, new SarifOptions { SourcePath = path }).GetProperty("originalUriBaseIds").GetProperty("DECK");

        Assert.AreEqual(expected, deck.TryGetProperty("uri", out JsonElement uri) ? uri.GetString() : null);
        Assert.AreEqual(expected is null, deck.TryGetProperty("description", out _));
    }

    [TestMethod]
    [Requirement("FR-ENH-185")]
    public void AFix_CarriesTheOperations_WhichApplyUnchanged()
    {
        using Presentation deck = SanitizeAssert.Seeded();
        LintReport lint = new DeckLinter(LintRuleRegistry.Core).Lint(deck);
        var finding = lint.Findings.First(static found => found.RuleId == "PSL4043").ToFinding();

        JsonElement result = Run([finding], new SarifOptions { Presentation = deck }).GetProperty("results")[0];
        JsonElement fix = result.GetProperty("fixes")[0];
        string request = "{\"ops\":" + fix.GetProperty("properties").GetProperty("powersharp.operations").GetRawText() + "}";
        ApplyRequest read = RequestReader.Read(request, OperationRegistry.Core).Request!;
        ApplyResult applied = deck.Apply(read.Operations);

        Assert.AreEqual("ppt/slides/slide1.xml", Uri(result.GetProperty("locations")[0]));
        Assert.AreEqual(ApplyStatus.Applied, applied.Status, string.Join('\n', applied.Errors));
        Assert.IsInstanceOfType<SanitizeDocumentOperation>(read.Operations.Single());
        Assert.IsFalse(deck.Counts().ContainsKey(InspectionCategory.Comments));
    }

    [TestMethod]
    public void EveryKindOfFinding_ValidatesAgainstTheSchema_AndHasNoSecret()
    {
        using Presentation deck = SanitizeAssert.Seeded();
        IEnumerable<Finding> all = [.. deck.Inspect(InspectionOptions.Default).ToFindings(), .. deck.ScanSecurity().ToFindings()];

        string json = all.ToSarif(new SarifOptions { Presentation = deck });

        _ = Run([.. all], new SarifOptions { Presentation = deck });
        Assert.DoesNotContain(Inspection.Fixtures.SeededDeckBuilder.Secret, json);
    }

    [TestMethod]
    public void WrongArguments_AreRefused()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => SarifWriter.ToSarif(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => s_findings.WriteSarif(null!));
        Assert.ThrowsExactly<ArgumentException>(() => new Finding[] { null! }.ToSarif());
    }

    // Every log that a test looks at is checked against the schema.
    private static JsonElement Run(Finding[] findings, SarifOptions? options = null)
    {
        string json = findings.ToSarif(options);
        using var schema = JsonDocument.Parse(File.ReadAllText(RepositoryFiles.Path("tests/fixtures/schemas/sarif-schema-2.1.0-subset.json")));
        IReadOnlyList<string> errors = new MiniJsonSchema(schema.RootElement).Validate(JsonElement.Parse(json));
        Assert.IsEmpty(errors, string.Join('\n', errors.Take(10)));
        return JsonElement.Parse(json).GetProperty("runs")[0];
    }

    private static string? Uri(JsonElement location)
    {
        JsonElement artifact = location.GetProperty("physicalLocation").GetProperty("artifactLocation");
        Assert.AreEqual("DECK", artifact.GetProperty("uriBaseId").GetString());
        return artifact.GetProperty("uri").GetString();
    }
}

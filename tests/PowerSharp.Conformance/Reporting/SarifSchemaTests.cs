// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Primitives.Tests.Diagnostics;
using PowerSharp.Reporting;
using PowerSharp.Reporting.Sarif;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;
using PowerSharp.Tests.Inspection.Fixtures;

namespace PowerSharp.Conformance.Reporting;

/// <summary>
/// The SARIF logs of a deck with something of every kind (T40.25.05): they are valid, and the same deck gives the same bytes. The schema is the part of the official one that the
/// repository has (<c>tests/fixtures/schemas</c>), which knows every member that PowerSharp writes.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("FR-ENH-181")]
[Requirement("TR-ENH-006")]
public sealed class SarifSchemaTests
{
    private static readonly Lazy<byte[]> s_deck = new(SeededDeckBuilder.Build);

    private static readonly Dictionary<string, Func<Presentation, string>> s_reports = new(StringComparer.Ordinal)
    {
        ["lint"] = static deck => new DeckLinter().Lint(deck).Findings.Select(static finding => finding.ToFinding()).ToSarif(new SarifOptions { Presentation = deck }),
        ["inspection"] = static deck => InspectDocumentTool.Run(deck, null, "sarif").Report!,
        ["security"] = static deck => ScanSecurityTool.Run(deck, null, "sarif").Report!,
        ["accessibility"] = static deck => CheckAccessibilityTool.Run(deck, null, "sarif").Report!,
        ["brand"] = static deck => CheckBrandKitTool.Run(deck, JsonElement.Parse("""{ "allowedFonts": [ "No such font" ], "gridSpacing": 7 }"""), BrandReportFormat.Sarif).Report!,
    };

    public static IEnumerable<string> Reports => s_reports.Keys;

    [TestMethod]
    [DynamicData(nameof(Reports))]
    public void TheLog_IsValidAgainstTheSchema(string report)
    {
        using Presentation deck = Load();

        var log = JsonElement.Parse(s_reports[report](deck));

        IReadOnlyList<string> errors = Schema().Validate(log);
        Assert.IsEmpty(errors, string.Join('\n', errors.Take(10)));
        Assert.IsGreaterThan(0, log.GetProperty("runs")[0].GetProperty("results").GetArrayLength());
    }

    [TestMethod]
    [DynamicData(nameof(Reports))]
    public void TheSameFile_GivesTheSameBytes(string report)
    {
        using Presentation first = Load();
        using Presentation second = Load();

        string log = s_reports[report](first);

        Assert.AreEqual(log, s_reports[report](first));
        Assert.AreEqual(log, s_reports[report](second));
    }

    [TestMethod]
    public void ALogThatIsWrong_FailsTheSchema()
    {
        using Presentation deck = Load();
        string log = s_reports["security"](deck);

        Assert.IsNotEmpty(Schema().Validate(JsonElement.Parse(log.Replace("\"2.1.0\"", "\"2.0.0\"", StringComparison.Ordinal))));
        Assert.IsNotEmpty(Schema().Validate(JsonElement.Parse(log.Replace("\"message\":", "\"massage\":", StringComparison.Ordinal))));
    }

    private static MiniJsonSchema Schema()
    {
        return new MiniJsonSchema(JsonElement.Parse(File.ReadAllText(RepositoryFiles.Path("tests/fixtures/schemas/sarif-schema-2.1.0-subset.json"))));
    }

    private static Presentation Load()
    {
        return Presentation.Load(new MemoryStream(s_deck.Value, writable: false));
    }
}

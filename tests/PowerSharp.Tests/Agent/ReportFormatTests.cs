// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Enhancements;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Brand.Fixtures;
using PowerSharp.Tests.Diff;
using PowerSharp.Tests.Sanitizing;

namespace PowerSharp.Tests.AgentInterface;

/// <summary>Every report tool writes the same findings as JSON and as SARIF (T40.35.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-906")]
public sealed class ReportFormatTests
{
    private const string Kit = """{ "allowedFonts": [ "Contoso Text" ] }""";

    // Runs a tool on its fixture with a format; the answer is the report and the pointer of an error.
    private static readonly Dictionary<string, Func<string?, (string? Report, string? Pointer)>> s_tools = new(StringComparer.Ordinal)
    {
        ["diffDecks"] = static format =>
        {
            (Presentation before, Presentation after) = DiffFixtureBuilder.All.Single(static fixture => fixture.Name == "shape-changed").Build();
            using (before)
            using (after)
            {
                DiffDecksResult result = DiffDecksTool.Run(before, after, format);
                return (result.Report, result.JsonPointer);
            }
        },
        ["inspectDocument"] = static format =>
        {
            using Presentation deck = SanitizeAssert.Seeded();
            InspectDocumentResult result = InspectDocumentTool.Run(deck, null, format);
            return (result.Report, result.JsonPointer);
        },
        ["scanSecurity"] = static format =>
        {
            using Presentation deck = SanitizeAssert.Seeded();
            ScanSecurityResult result = ScanSecurityTool.Run(deck, null, format);
            return (result.Report, result.JsonPointer);
        },
        ["checkBrandKit"] = static format =>
        {
            (Presentation deck, Slide slide) = BrandDeckBuilder.NewDeck();
            using (deck)
            {
                AutoShape box = slide.Shapes.Shapes.AddTextBox(BrandDeckBuilder.Points(10, 200, 200, 50), "a");
                ((Run)box.TextBody!.Paragraphs[0].Items[0]).Properties.Latin = new TextFont("Comic Sans MS");
                BrandReportFormat chosen = format == "sarif" ? BrandReportFormat.Sarif : BrandReportFormat.Json;
                return (CheckBrandKitTool.Run(deck, JsonElement.Parse(Kit), chosen).Report, null);
            }
        },
        ["checkAccessibility"] = static format =>
        {
            using Presentation deck = SanitizeAssert.Seeded();
            CheckAccessibilityResult result = CheckAccessibilityTool.Run(deck, null, format);
            return (result.Report, result.JsonPointer);
        },
    };

    public static IEnumerable<string> Names => s_tools.Keys;

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void BothFormats_HaveTheSameFindingsAndRefs(string tool)
    {
        string json = s_tools[tool]("json").Report!;
        var log = JsonElement.Parse(s_tools[tool]("sarif").Report!);

        string[] findings = [.. RefsOfJson(tool, JsonElement.Parse(json)).Order(StringComparer.Ordinal)];
        string[] results = [.. log.GetProperty("runs")[0].GetProperty("results").EnumerateArray().Select(RefsOfResult).Order(StringComparer.Ordinal)];

        Assert.AreEqual(json, s_tools[tool](null).Report);
        Assert.AreEqual("2.1.0", log.GetProperty("version").GetString());
        Assert.IsNotEmpty(findings);
        CollectionAssert.AreEqual(findings, results);
    }

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void AnotherFormat_IsAnError(string tool)
    {
        if (tool == "checkBrandKit")
        {
            // Its format is an enumeration.
            return;
        }

        (string? report, string? pointer) = s_tools[tool]("SARIF");

        Assert.IsNull(report);
        Assert.AreEqual("/format", pointer);
    }

    [TestMethod]
    [DataRow(null, true)]
    [DataRow("json", true)]
    [DataRow("sarif", true)]
    [DataRow("Json", false)]
    [DataRow("", false)]
    public void TryParse_TakesTheTwoNames(string? text, bool isKnown)
    {
        Assert.AreEqual(isKnown, ReportFormats.TryParse(text, out ReportFormat format, out string error));
        Assert.AreEqual(text == "sarif" ? ReportFormat.Sarif : ReportFormat.Json, format);
        Assert.AreEqual(isKnown, error.Length == 0);
    }

    // One text of refs for each finding.
    private static IEnumerable<string> RefsOfJson(string tool, JsonElement report)
    {
        return tool switch
        {
            "diffDecks" => report.GetProperty("changes").EnumerateArray().Select(static change => change.TryGetProperty("afterRef", out JsonElement after) ? after.GetString()! : change.GetProperty("beforeRef").GetString()!),
            "checkAccessibility" => report.GetProperty("criteria").EnumerateArray().Where(static criterion => criterion.TryGetProperty("findings", out _)).SelectMany(static criterion => criterion.GetProperty("findings").EnumerateArray()).Select(static finding => finding.GetProperty("ref").GetString()!),
            "checkBrandKit" => report.GetProperty("findings").EnumerateArray().Select(static finding => finding.GetProperty("ref").GetString()!),
            _ => report.GetProperty("findings").EnumerateArray().Select(static finding => finding.TryGetProperty("refs", out JsonElement refs) ? string.Join(' ', refs.EnumerateArray().Select(static item => item.GetString())) : string.Empty),
        };
    }

    private static string RefsOfResult(JsonElement result)
    {
        return result.TryGetProperty("locations", out JsonElement locations)
            ? string.Join(' ', locations.EnumerateArray().Where(static location => location.TryGetProperty("logicalLocations", out _)).Select(static location => location.GetProperty("logicalLocations")[0].GetProperty("fullyQualifiedName").GetString()))
            : string.Empty;
    }
}

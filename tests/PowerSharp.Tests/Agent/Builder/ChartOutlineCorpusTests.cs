// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Builder;

/// <summary>Outlines with charts build the same bytes every time and pass the lint (T38.13.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-184")]
public sealed class ChartOutlineCorpusTests
{
    private const string Outline = """
        { "title": "Numbers", "slides": [
          { "title": "Fuel by month", "chart": { "type": "clusteredColumn", "title": "Litres", "categories": ["July", "August"], "series": [ { "name": "Vans", "values": [5200, 4900] }, { "name": "Trucks", "values": [8100, 8300] } ] } },
          { "title": "Trend", "chart": { "type": "line", "categories": ["2024", "2025", "2026"], "series": [ { "name": "Cost", "values": [10, 12, 11] } ] } },
          { "title": "Share", "chart": { "type": "pie", "categories": ["Vans", "Trucks"], "series": [ { "name": "Share", "values": [40, 60] } ] } },
          { "title": "Load against distance", "chart": { "type": "scatterWithMarkers", "categories": ["10", "20"], "series": [ { "name": "Load", "values": [3, 5] } ] } },
          { "title": "Work by team", "chart": { "type": "clusteredBar", "categories": ["North", "South"], "series": [ { "name": "Jobs", "values": [7, 9] } ] } } ] }
        """;

    [TestMethod]
    public void TheCorpus_BuildsDeterministically()
    {
        CollectionAssert.AreEqual(Save(), Save());
    }

    [TestMethod]
    public void TheCorpus_PassesTheLint()
    {
        DeckBuildResult result = DeckBuilder.Build(DeckOutline.FromJson(Outline));
        using Presentation deck = result.Presentation!;
        Assert.IsEmpty(result.Report.Warnings.Select(static warning => warning.Message).ToArray());
        Assert.IsEmpty(result.Report.Lint!.Findings.Where(static finding => finding.Severity >= DiagnosticSeverity.Warning).Select(static finding => finding.RuleId + " " + finding.Message).ToArray());
    }

    private static byte[] Save()
    {
        DeckBuildResult result = DeckBuilder.Build(DeckOutline.FromJson(Outline));
        using Presentation deck = result.Presentation!;
        using var stream = new MemoryStream();
        deck.Save(stream, DocumentFormat.Pptx, new SaveOptions { TimeProvider = new Clock() });
        return stream.ToArray();
    }

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        }
    }
}

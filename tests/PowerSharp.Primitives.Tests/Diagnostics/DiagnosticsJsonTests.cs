// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Text.Json;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Progress;
using PowerSharp.Primitives.Resources;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Diagnostics;

/// <summary>The JSON contracts of diagnostics, progress and resource requests (T05.07.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-DIA-008")]
public sealed class DiagnosticsJsonTests
{
    private const string DiagnosticText =
        """{"code":"PS0420","severity":"warning","category":"minorFormattingLoss","message":"Clamped.","location":{"partName":"/ppt/a.xml","line":3},"arguments":[{"key":"limit","value":"5"}],"elementRef":"slide:256","occurrences":2}""";

    [TestMethod]
    public void Diagnostic_RoundTrips()
    {
        var diagnostic = new Diagnostic
        {
            Code = DiagnosticCode.Parse("PS0420"),
            Severity = DiagnosticSeverity.Warning,
            Category = DiagnosticCategory.MinorFormattingLoss,
            Message = "Clamped.",
            Location = new DiagnosticLocation("/ppt/a.xml", Line: 3),
            Arguments = ImmutableArray.Create(new KeyValuePair<string, string>("limit", "5")),
            ElementRef = "slide:256",
            Occurrences = 2,
        };

        string json = JsonSerializer.Serialize(diagnostic, DiagnosticsJson.Diagnostic);
        Diagnostic read = JsonSerializer.Deserialize(json, DiagnosticsJson.Diagnostic)!;

        Assert.AreEqual(DiagnosticText, json);
        Assert.AreEqual(diagnostic.Code, read.Code);
        Assert.AreEqual(diagnostic.Location, read.Location);
        Assert.AreEqual(diagnostic.Arguments.Single(), read.Arguments.Single());
        Assert.AreEqual(DiagnosticText, JsonSerializer.Serialize(read, DiagnosticsJson.Diagnostic));
    }

    [TestMethod]
    public void DiagnosticSummary_RoundTrips()
    {
        Diagnostic first = JsonSerializer.Deserialize(DiagnosticText, DiagnosticsJson.Diagnostic)!;
        var summary = new DiagnosticSummary([new DiagnosticSummaryEntry(first.Code, first.Severity, 4, first)], 1);

        string json = JsonSerializer.Serialize(summary, DiagnosticsJson.DiagnosticSummary);
        DiagnosticSummary read = JsonSerializer.Deserialize(json, DiagnosticsJson.DiagnosticSummary)!;

        Assert.AreEqual("""{"entries":[{"code":"PS0420","severity":"warning","count":4,"first":""" + DiagnosticText + """}],"dropped":1}""", json);
        Assert.AreEqual(4, read.Entries.Single().Count);
        Assert.AreEqual(1, read.Dropped);
        Assert.AreEqual(json, JsonSerializer.Serialize(read, DiagnosticsJson.DiagnosticSummary));
    }

    [TestMethod]
    public void ProgressInfo_RoundTrips()
    {
        var progress = new ProgressInfo(default, 0.5, 3, 6, default, "slide 3", 2);

        string json = JsonSerializer.Serialize(progress, DiagnosticsJson.ProgressInfo);

        Assert.AreEqual(progress, JsonSerializer.Deserialize(json, DiagnosticsJson.ProgressInfo));
        StringAssert.Contains(json, "\"fraction\":0.5", StringComparison.Ordinal);
        StringAssert.Contains(json, "\"currentItem\":\"slide 3\"", StringComparison.Ordinal);
    }

    [TestMethod]
    public void ResourceRequest_RoundTrips()
    {
        var request = new ResourceRequest(
            ResourceKind.OleObject,
            ResourcePurpose.Lint,
            "a.bin",
            new Uri("https://example.com/a.bin"),
            null,
            "/ppt/slides/slide1.xml",
            "rId2",
            "slide:256",
            ["image/png"],
            10);

        string json = JsonSerializer.Serialize(request, DiagnosticsJson.ResourceRequest);
        ResourceRequest read = JsonSerializer.Deserialize(json, DiagnosticsJson.ResourceRequest)!;

        StringAssert.StartsWith(json, "{\"kind\":\"oleObject\",\"purpose\":\"lint\",", StringComparison.Ordinal);
        StringAssert.Contains(json, "\"target\":\"a.bin\"", StringComparison.Ordinal);
        Assert.AreEqual(request.ResolvedUri, read.ResolvedUri);
        Assert.AreEqual(10, read.MaxBytes);
        Assert.AreEqual(json, JsonSerializer.Serialize(read, DiagnosticsJson.ResourceRequest));
    }

    [TestMethod]
    [DataRow("""{"code":"XX0001","severity":"warning","category":"minorFormattingLoss","message":"m"}""")]
    [DataRow("""{"code":"PS0420","severity":2,"category":"minorFormattingLoss","message":"m"}""")]
    [DataRow("""{"code":"PS0420","severity":"warning","category":"minorFormattingLoss"}""")]
    public void Diagnostic_ThatIsMalformed_IsNotRead(string json)
    {
        _ = Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize(json, DiagnosticsJson.Diagnostic));
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Export;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PDF-486")]
public sealed class ExportResultJsonTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DryRun_HasTheShapeOfTheSpecification()
    {
        using Presentation presentation = FormatDispatchTests.Deck(2);
        JsonElement result = await ExportHost.RunAsync(
            presentation, """{"format":"pdf","dryRun":true,"pdf":{"compliance":"pdfa-2b"},"output":{"target":"a.pdf"}}""", new ExportHost().Services, TestContext.CancellationToken);
        Assert.AreEqual(
            """{"format":"pdf","written":false,"pageCount":2,"bytesWritten":0,"output":{"target":"a.pdf","mediaType":"application/pdf"},"compliance":"pdfa-2b","adjustments":[],"diagnostics":[],"preflight":[]}""",
            result.GetRawText());
    }

    [TestMethod]
    public async Task Export_HasTheMembersOfTheSpecification()
    {
        using Presentation presentation = FormatDispatchTests.Deck(2);
        JsonElement result = await ExportHost.RunAsync(
            presentation, """{"format":"pdf","pdf":{"compliance":"pdfa-2b","metadata":{"writeXmp":false}},"output":{"target":"a.pdf"}}""", new ExportHost().Services, TestContext.CancellationToken);
        CollectionAssert.AreEqual(
            (string[])["format", "written", "pageCount", "bytesWritten", "output", "compliance", "adjustments", "diagnostics", "statistics", "preflight"],
            result.EnumerateObject().Select(static member => member.Name).ToArray(), result.ToString());
        Assert.AreEqual("""{"code":"PS2702","setting":"writeXmp","value":true}""", result.GetProperty("adjustments").EnumerateArray().Single().GetRawText());
        Assert.IsFalse(result.GetProperty("diagnostics").EnumerateArray().Any(static item => item.GetProperty("code").ValueEquals("PS2702")), "An adjustment is not told twice.");
        foreach (string name in new[] { "fontsSubset", "imagesPassedThrough", "rasterIslands", "linkAnnotations", "outlineItems" })
        {
            Assert.IsGreaterThanOrEqualTo(0, result.GetProperty("statistics").GetProperty(name).GetInt32(), name);
        }
    }
}

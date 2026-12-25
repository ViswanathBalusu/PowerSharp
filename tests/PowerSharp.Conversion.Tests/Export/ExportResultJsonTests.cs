// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text.Json;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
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

    // The deck has no text, so the numbers do not depend on the fonts of the computer.
    [TestMethod]
    public async Task Export_IsTheSameJsonEveryTime()
    {
        using Presentation presentation = FormatDispatchTests.Deck(1);
        presentation.Slides[0].Shapes.Shapes.Clear();
        _ = presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromPoints(20), Length.FromPoints(20), Length.FromPoints(100), Length.FromPoints(50)));
        var host = new ExportHost();
        JsonElement result = await ExportHost.RunAsync(presentation, """{"format":"pdf","output":{"target":"a.pdf"}}""", host.Services, TestContext.CancellationToken);
        byte[] file = host.Files.Single().Value;
        Assert.AreEqual(
            $$$"""{"format":"pdf","written":true,"pageCount":1,"bytesWritten":{{{file.Length}}},"output":{"target":"a.pdf","mediaType":"application/pdf","sha256":"{{{Convert.ToHexStringLower(SHA256.HashData(file))}}}","link":"https://host.test/files/1"},"compliance":"pdf-1.7","adjustments":[],"diagnostics":[],"statistics":{"fontsSubset":0,"fontsFull":0,"fontsOutlined":0,"fontsNotEmbedded":0,"imagesPassedThrough":0,"imagesFlate":0,"imagesJpeg":0,"imagesDownsampled":0,"rasterIslands":0,"rasterIslandPixels":0,"formXObjects":0,"linkAnnotations":0,"outlineItems":1,"structureElements":3,"embeddedFiles":0},"preflight":[]}""",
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

    [TestMethod]
    [Requirement("FR-PDF-485")]
    [Requirement("FR-PDF-488")]
    public async Task DryRun_TellsWhatTheRulesOfTheFormatFind_WithTheFix()
    {
        using Presentation presentation = FormatDispatchTests.Deck(2);
        Hide(presentation, 1);
        LinkTo(presentation, 0, 1);

        JsonElement finding = (await RunAsync(presentation, """{"format":"pdf","dryRun":true}""")).GetProperty("preflight").EnumerateArray().Single();
        Assert.AreEqual("PSL2703", finding.GetProperty("ruleId").GetString());
        Assert.AreEqual("setSlideHidden", finding.GetProperty("suggestedOps")[0].GetProperty("op").GetString());

        // What the request says counts, not only the deck.
        Assert.AreEqual(0, (await RunAsync(presentation, """{"format":"pdf","dryRun":true,"includeHidden":true}""")).GetProperty("preflight").GetArrayLength());
        Assert.AreEqual("PSL2703", (await RunAsync(presentation, """{"format":"xps","dryRun":true}""")).GetProperty("preflight")[0].GetProperty("ruleId").GetString());

        // An image has no links.
        Assert.AreEqual(0, (await RunAsync(presentation, """{"format":"png","dryRun":true}""")).GetProperty("preflight").GetArrayLength());
    }

    [TestMethod]
    [Requirement("FR-PDF-488")]
    public async Task Export_HasTheFindingsToo_AndTheFileIsWritten()
    {
        using Presentation presentation = FormatDispatchTests.Deck(2);
        LinkTo(presentation, 0, 1);
        JsonElement result = await RunAsync(presentation, """{"format":"pdf","slides":"1","output":{"target":"a.pdf"}}""");
        Assert.IsTrue(result.GetProperty("written").GetBoolean());
        JsonElement finding = result.GetProperty("preflight").EnumerateArray().Single();
        Assert.AreEqual("PSL2703", finding.GetProperty("ruleId").GetString());
        Assert.AreEqual("setHyperlink", finding.GetProperty("suggestedOps")[0].GetProperty("op").GetString());
    }

    [TestMethod]
    [Requirement("FR-XPS-112")]
    [Requirement("FR-SVG-155")]
    [DataRow("""{"format":"emf","dryRun":true}""", "PSL2903")]
    [DataRow("""{"format":"emf","dryRun":true,"emf":{"mode":"emfPlusOnly"}}""", null)]
    [DataRow("""{"format":"pdf","dryRun":true,"pdf":{"compliance":"pdfa-1b"}}""", "PSL2702")]
    [DataRow("""{"format":"pdf","dryRun":true,"pdf":{"compliance":"pdfa-2b"}}""", null)]
    public async Task OptionsOfTheRequest_ReachTheRules(string request, string? rule)
    {
        using Presentation presentation = FormatDispatchTests.Deck(1);
        AutoShape shape = presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromPoints(50), Length.FromPoints(60), Length.FromPoints(200), Length.FromPoints(100)));
        shape.Format.Fill = new GradientFill(
            [new GradientStop(Ratio.Zero, ColorSpec.FromSrgb(20, 90, 200).WithAlpha(Ratio.FromPercent(50))), new GradientStop(Ratio.One, ColorSpec.FromSrgb(20, 90, 200))], new LinearShading(Angle.Zero, false), null, TileFlip.None, null);
        long version = presentation.Version;
        string?[] rules = [.. (await RunAsync(presentation, request)).GetProperty("preflight").EnumerateArray().Select(static finding => finding.GetProperty("ruleId").GetString())];
        CollectionAssert.AreEqual(rule is null ? Array.Empty<string>() : [rule], rules);
        Assert.AreEqual(version, presentation.Version);
    }

    private static void Hide(Presentation presentation, int slide)
    {
        presentation.Slides[slide].Hidden = true;
    }

    private static void LinkTo(Presentation presentation, int from, int to)
    {
        presentation.Slides[from].Shapes.Shapes.OfType<AutoShape>().First().ClickAction = Hyperlink.ToSlide(presentation.Slides[to]);
    }

    private Task<JsonElement> RunAsync(Presentation presentation, string request)
    {
        return ExportHost.RunAsync(presentation, request, new ExportHost().Services, TestContext.CancellationToken);
    }
}

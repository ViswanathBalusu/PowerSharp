// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Brand.Fixtures;

namespace PowerSharp.Tests.AgentInterface;

/// <summary>The tool <c>checkBrandKit</c> (T40.16.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-102")]
[Requirement("FR-ENH-906")]
public sealed class CheckBrandKitToolTests
{
    private static Presentation NewDeck()
    {
        (Presentation presentation, Slide slide) = BrandDeckBuilder.NewDeck();
        AutoShape box = slide.Shapes.Shapes.AddTextBox(BrandDeckBuilder.Points(10, 200, 200, 50), "a");
        ((Run)box.TextBody!.Paragraphs[0].Items[0]).Properties.Latin = new TextFont("Comic Sans MS");
        return presentation;
    }

    private static string[] Rules(string json)
    {
        using var document = JsonDocument.Parse(json);
        return [.. document.RootElement.GetProperty("findings").EnumerateArray().Select(static f => f.EnumerateObject().First(static p => p.Value.ValueKind == JsonValueKind.String && p.Value.GetString()!.StartsWith("PSL", System.StringComparison.Ordinal)).Value.GetString()!)];
    }

    [TestMethod]
    public void AValidKit_GivesItsFindingsAsJson()
    {
        Presentation presentation = NewDeck();

        CheckBrandKitResult result = CheckBrandKitTool.Run(presentation, JsonElement.Parse("""{ "allowedFonts": [ "Contoso Text" ] }"""));

        Assert.IsNull(result.ErrorCode);
        Assert.Contains("PSL4001", Rules(result.Report!));
        Assert.Contains("applyBrandKit", result.Report!);
    }

    [TestMethod]
    public void ATemplate_GivesTheDerivedKit()
    {
        Presentation presentation = NewDeck();
        (Presentation template, _) = BrandDeckBuilder.NewDeck();

        CheckBrandKitResult result = CheckBrandKitTool.RunFromTemplate(presentation, template);

        Assert.Contains("PSL4001", Rules(result.Report!));
        Assert.Contains("Comic Sans MS", result.Report!);
    }

    [TestMethod]
    [DataRow("""{ "palette": [ "accent1", "nope" ] }""", "/kit/palette/1")]
    [DataRow("""{ "titles": [ { "layout": "A" } ] }""", "/kit/titles/0")]
    [DataRow("""{ "logos": [ { "imageSha256": "ab", "placements": [] } ] }""", "/kit/logos/0/imageSha256")]
    [DataRow("""{ "gridSpacing": -1 }""", "/kit/gridSpacing")]
    [DataRow("""{ "fonts": [] }""", "/kit/fonts")]
    [DataRow("""[]""", "/kit")]
    public void AnInvalidKit_FailsWithPsa4006AndThePointer(string kit, string expected)
    {
        CheckBrandKitResult result = CheckBrandKitTool.Run(NewDeck(), JsonElement.Parse(kit));

        Assert.AreEqual("PSA4006", result.ErrorCode);
        Assert.AreEqual(expected, result.JsonPointer);
        Assert.IsNull(result.Report);
    }

    [TestMethod]
    public void Sarif_ListsTheRuleAndTheRef()
    {
        CheckBrandKitResult result = CheckBrandKitTool.Run(NewDeck(), JsonElement.Parse("""{ "allowedFonts": [ "Contoso Text" ] }"""), BrandReportFormat.Sarif);

        using var document = JsonDocument.Parse(result.Report!);
        Assert.AreEqual("2.1.0", document.RootElement.GetProperty("version").GetString());
        JsonElement results = document.RootElement.GetProperty("runs")[0].GetProperty("results");
        Assert.IsTrue(results.EnumerateArray().Any(static r => r.GetProperty("ruleId").GetString() == "PSL4001"));
    }
}

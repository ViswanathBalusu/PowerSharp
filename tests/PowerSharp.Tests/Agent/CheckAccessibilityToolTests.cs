// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using PowerSharp.Accessibility;
using PowerSharp.AgentInterface.Enhancements;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.AgentInterface;

/// <summary>The tool <c>checkAccessibility</c> (T40.27.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-903")]
[Requirement("FR-ENH-900")]
public sealed class CheckAccessibilityToolTests
{
    [TestMethod]
    [DataRow(null, "1.1.1")]
    [DataRow("wcag22", "1.1.1")]
    [DataRow("en301549", "10.1.1.1")]
    public void TheReport_IsThatOfTheReporter_AndTheDeckStaysAsItWas(string? standard, string first)
    {
        using Presentation deck = NewDeck();
        long version = deck.Version;

        CheckAccessibilityResult result = CheckAccessibilityTool.Run(deck, standard);

        Assert.IsNull(result.ErrorCode);
        Assert.AreEqual(version, deck.Version);
        AccessibilityStandard expected = standard == "en301549" ? AccessibilityStandard.En301549 : AccessibilityStandard.Wcag22;
        Assert.AreEqual(new AccessibilityReporter().Create(deck).ToJson(OperationRegistry.Core, expected), result.Report);
        var report = JsonElement.Parse(result.Report!);
        Assert.AreEqual(first, report.GetProperty("criteria")[0].GetProperty("id").GetString());
        Assert.IsTrue(AgentSchemas.TryGetText("accessibility-report", out string? schema));
        Assert.IsTrue(JsonSchemaValidator.Create(JsonElement.Parse(schema)).Validate(report).IsValid);
    }

    [TestMethod]
    public void Sarif_NamesTheCriterionInTheNumbersOfTheStandard()
    {
        using Presentation deck = NewDeck();

        var log = JsonElement.Parse(CheckAccessibilityTool.Run(deck, "en301549", "sarif").Report!);

        JsonElement result = log.GetProperty("runs")[0].GetProperty("results").EnumerateArray().Single(static item => item.GetProperty("ruleId").GetString() == "PSL3810");
        Assert.AreEqual("10.1.1.1", result.GetProperty("properties").GetProperty("criterion").GetString());
    }

    [TestMethod]
    [DataRow("wcag21", null, "/standard")]
    [DataRow(null, "markdown", "/format")]
    public void AWrongRequest_IsPsa3805WithItsPlace(string? standard, string? format, string place)
    {
        using Presentation deck = NewDeck();

        CheckAccessibilityResult result = CheckAccessibilityTool.Run(deck, standard, format);

        Assert.AreEqual("PSA3805|" + place, result.ErrorCode + "|" + result.JsonPointer);
        Assert.IsNull(result.Report);
    }

    [TestMethod]
    [Requirement("FR-ENH-905")]
    public void TheCatalog_SaysThatItOnlyReads()
    {
        Assert.IsTrue(EnhancementCatalog.TryGet("checkAccessibility", out EnhancementEntry? entry));
        Assert.IsTrue(entry.IsReadOnlyTool);
        Assert.AreEqual("accessibility-report", entry.OutputSchema);
    }

    private static Presentation NewDeck()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
        slide.Shapes.Shapes.AddPicture(presentation.Images.Add(ObjectDecks.Png).Reference).AltText = null;
        return presentation;
    }
}

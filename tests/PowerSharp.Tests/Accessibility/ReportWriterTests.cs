// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using PowerSharp.Accessibility;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Accessibility;

/// <summary>The formats of the accessibility report (T40.27.03), each against a committed snapshot.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-220")]
[Requirement("FR-ENH-906")]
public sealed class ReportWriterTests
{
    private static readonly string[] s_properties = ["standard", "criterion", "equivalent", "conformanceLevel"];
    private static readonly JsonSerializerOptions s_indented = new() { WriteIndented = true, NewLine = "\n" };

    private static readonly Rect2D s_box = new(Length.FromPoints(100), Length.FromPoints(100), Length.FromPoints(200), Length.FromPoints(100));

    [TestMethod]
    public void Json_IsTheOneOfTheSnapshot()
    {
        using Presentation deck = NewDeck();

        Snapshot.Match(Indent(new AccessibilityReporter().Create(deck).ToJson(OperationRegistry.Core)), null, ".json");
    }

    [TestMethod]
    public void Markdown_HasATablePerStandard()
    {
        using Presentation deck = NewDeck();

        string text = new AccessibilityReporter().Create(deck).ToMarkdown();

        Assert.Contains("\n## WCAG 2.2\n\n| Criterion |", text);
        Assert.Contains("\n## EN 301 549 3.2.1\n\n| Clause |", text);
        Assert.Contains("| 1.1.1 | Non-text Content | A | fail | 1 |\n", text);
        Assert.Contains("| 10.1.1.1 | Non-text Content | A | fail | 1 |\n", text);
        Assert.DoesNotContain("\r", text);
        Snapshot.Match(text, null, ".md");
    }

    [TestMethod]
    [Requirement("FR-ENH-180")]
    public void Sarif_HasTheCriterionInThePropertyBag()
    {
        using Presentation deck = NewDeck();
        AccessibilityReport report = new AccessibilityReporter().Create(deck);

        string sarif = report.ToSarif();

        JsonElement[] results = Results(sarif);
        Assert.HasCount(report.Criteria.Sum(static criterion => criterion.Findings.Count), results);
        JsonElement picture = results.Single(static result => result.GetProperty("ruleId").GetString() == "PSL3810");
        JsonElement properties = picture.GetProperty("properties");
        Assert.AreEqual("wcag22|1.1.1|10.1.1.1|A", string.Join('|', s_properties.Select(name => properties.GetProperty(name).GetString())));
        Assert.IsTrue(picture.TryGetProperty("fixes", out _));
        Assert.AreEqual("10.1.1.1", Results(report.ToSarif(AccessibilityStandard.En301549)).Single(static result => result.GetProperty("ruleId").GetString() == "PSL3810")
            .GetProperty("properties").GetProperty("criterion").GetString());
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => report.ToSarif((AccessibilityStandard)9));
        Snapshot.Match(Indent(sarif), null, ".json");
    }

    [TestMethod]
    public void AnEmptyDeck_HasTablesAndNoFindings()
    {
        using var deck = Presentation.Create();
        deck.Properties.Core.Title = "Empty";
        AccessibilityReport report = new AccessibilityReporter().Create(deck);

        Assert.DoesNotContain("## Findings", report.ToMarkdown());
        Assert.IsEmpty(Results(report.ToSarif()));
    }

    private static JsonElement[] Results(string sarif)
    {
        return [.. JsonElement.Parse(sarif).GetProperty("runs")[0].GetProperty("results").EnumerateArray()];
    }

    private static string Indent(string json)
    {
        return JsonSerializer.Serialize(JsonElement.Parse(json), s_indented) + "\n";
    }

    // One picture without a description. The report has only refs and IDs that the deck hands out in order.
    private static Presentation NewDeck()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
        slide.Shapes.Shapes.Clear();
        ((Run)slide.Shapes.Shapes.AddTextBox(s_box, "Our goals").TextBody!.Paragraphs[0].Items[0]).Properties.Language = "en-US";
        Shape picture = slide.Shapes.Shapes.AddPicture(presentation.Images.Add(ObjectDecks.Png).Reference);
        picture.AltText = null;
        picture.AltTextTitle = "A red | dot";
        return presentation;
    }
}

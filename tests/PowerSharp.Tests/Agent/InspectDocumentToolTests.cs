// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Contracts;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Inspection;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Inspection.Fixtures;

namespace PowerSharp.Tests.AgentInterface;

/// <summary>The tool <c>inspectDocument</c> (T40.12.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-080")]
[Requirement("FR-ENH-900")]
[Requirement("FR-ENH-905")]
public sealed class InspectDocumentToolTests
{
    private static readonly string[] s_selected = ["comments", "speakerNotes"];

    private static readonly string s_reversed = "x" + (char)0x202E + "y\n";

    [TestMethod]
    public void TheReport_IsCompactJsonOfThePublishedSchema()
    {
        using Presentation deck = ObjectDecks.Load(SeededDeckBuilder.Build());
        long version = deck.Version;

        InspectDocumentResult result = InspectDocumentTool.Run(deck);

        Assert.IsNull(result.ErrorCode);
        Assert.AreEqual(version, deck.Version);
        Assert.DoesNotContain("\n", result.Report!);
        Assert.IsTrue(AgentSchemas.TryGetText(InspectionReportContract.SchemaName, out string? text));
        using var schema = JsonDocument.Parse(text);
        using var report = JsonDocument.Parse(result.Report!);
        JsonSchemaValidationResult valid = JsonSchemaValidator.Create(schema.RootElement).Validate(report.RootElement);
        Assert.IsTrue(valid.IsValid, string.Join('\n', valid.Violations.Select(static violation => violation.InstancePointer + " " + violation.Message)));
        Assert.AreEqual(result.Report, InspectDocumentTool.Run(deck).Report);
    }

    [TestMethod]
    public void Categories_SelectWhatIsInspected()
    {
        using Presentation deck = SeededDeckBuilder.Create();

        using var report = JsonDocument.Parse(InspectDocumentTool.Run(deck, ["speakerNotes", "comments"]).Report!);

        CollectionAssert.AreEqual(s_selected, report.RootElement.GetProperty("inspected").EnumerateArray().Select(static item => item.GetString()).ToArray());
        CollectionAssert.AreEqual(s_selected, report.RootElement.GetProperty("findings").EnumerateArray().Select(static item => item.GetProperty("category").GetString()).ToArray());
        Assert.AreEqual("slide:" + deck.Slides[0].Id.ToString(System.Globalization.CultureInfo.InvariantCulture), report.RootElement.GetProperty("findings")[0].GetProperty("refs")[0].GetString()!.Split('/')[0]);
    }

    [TestMethod]
    [Requirement("FR-AIX-014")]
    public void AnUnknownCategory_IsAnErrorWithItsPlaceAndEscapedText()
    {
        using var deck = Presentation.Create();

        InspectDocumentResult result = InspectDocumentTool.Run(deck, ["comments", s_reversed]);

        Assert.IsNull(result.Report);
        Assert.AreEqual("PSA3805", result.ErrorCode);
        Assert.AreEqual("/categories/1", result.JsonPointer);
        Assert.Contains(@"'x\u202Ey\u000A'", result.ErrorMessage!);
        Assert.Contains("speakerNotes", result.ErrorMessage!);
        Assert.AreEqual("/categories", InspectDocumentTool.Run(deck, []).JsonPointer);
        Assert.AreEqual("/categories/0", InspectDocumentTool.Run(deck, ["Comments"]).JsonPointer);
    }

    [TestMethod]
    [Requirement("FR-AIX-014")]
    public void PartNames_AreEscaped()
    {
        var report = new InspectionReport([InspectionCategory.UnusedMedia], [new InspectionFinding(InspectionCategory.UnusedMedia, 1, partNames: ["/ppt/media/" + s_reversed])]);

        using var json = JsonDocument.Parse(InspectionReportContract.ToJson(report));

        Assert.AreEqual(@"/ppt/media/x\u202Ey\u000A", json.RootElement.GetProperty("findings")[0].GetProperty("partNames")[0].GetString());
    }
}

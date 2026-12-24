// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Package;
using PowerSharp.Inspection;
using PowerSharp.Sanitization;
using PowerSharp.Testing;
using PowerSharp.Tests.Inspection.Fixtures;
using PowerSharp.Tests.Sanitizing;

namespace PowerSharp.Tests.Agent;

/// <summary>Tests of <c>sanitizeDocument</c> (T40.14.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-082")]
[Requirement("FR-ENH-900")]
[Requirement("FR-ENH-905")]
public sealed class SanitizeDocumentOperationTests
{
    private static readonly string[] s_all = [.. Enum.GetNames<SanitizeCategory>().Select(JsonNamingPolicy.CamelCase.ConvertName)];

    [TestMethod]
    public void Apply_RemovesTheCategories_AndReportsThemWithoutTheirContent()
    {
        using Presentation deck = SanitizeAssert.Seeded();

        ApplyResult result = deck.Apply([new SanitizeDocumentOperation { Categories = ["comments", "hiddenSlides", "personalDocumentProperties"] }]);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join('\n', result.Errors));
        Dictionary<InspectionCategory, long> counts = deck.Counts();
        Assert.IsFalse(counts.ContainsKey(InspectionCategory.Comments) || counts.ContainsKey(InspectionCategory.HiddenSlides) || counts.ContainsKey(InspectionCategory.PersonalDocumentProperties));
        JsonElement data = result.Operations[0].Data!.Value;
        Assert.AreEqual("comments hiddenSlides personalDocumentProperties", string.Join(' ', data.GetProperty("removed").EnumerateArray().Select(static item => item.GetProperty("category").GetString())));
        Assert.AreEqual(0, data.GetProperty("notRemoved").GetArrayLength());
        Assert.DoesNotContain(SeededDeckBuilder.Secret, data.GetRawText());
    }

    [TestMethod]
    public void AnUnknownCategory_IsPsa4005_AndNothingChanges()
    {
        using Presentation deck = SanitizeAssert.Seeded();
        long version = deck.Version;

        ApplyResult result = deck.Apply([new SanitizeDocumentOperation { Categories = ["comments", "Comments", "everything"] }]);

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual("PSA4005 PSA4005", string.Join(' ', result.Errors.Select(static error => error.Code)));
        StringAssert.EndsWith(result.Errors[0].JsonPointer, "/categories/1", StringComparison.Ordinal);
        Assert.AreEqual(version, deck.Version);
    }

    [TestMethod]
    [DataRow("(a)\\1", null)]
    [DataRow("(", null)]
    [DataRow("[a-z]+", "")]
    public void AWrongPatternOrMask_IsRefused_WithoutQuotingIt(string pattern, string? mask)
    {
        using Presentation deck = SanitizeAssert.Seeded();

        ApplyResult result = deck.Apply([new SanitizeDocumentOperation { Categories = ["piiRedaction"], PiiPatterns = [pattern], Mask = mask }]);

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.HasCount(1, result.Errors);
        Assert.IsFalse(result.Errors[0].Message.Contains("\\1", StringComparison.Ordinal));
    }

    [TestMethod]
    public void ADryRun_ReportsWhatWouldGo_AndLeavesTheDeck()
    {
        using Presentation deck = SanitizeAssert.Seeded();
        using Presentation same = SanitizeAssert.Seeded();

        ApplyResult dry = deck.Apply([new SanitizeDocumentOperation { Categories = s_all }], new ApplyOptions(DryRun: true));

        Assert.AreEqual(ApplyStatus.Applied, dry.Status, string.Join('\n', dry.Errors));
        CollectionAssert.AreEqual(same.Bytes(), deck.Bytes());
        ApplyResult real = deck.Apply([new SanitizeDocumentOperation { Categories = s_all }]);
        Assert.AreEqual(real.Operations[0].Data!.Value.GetProperty("removed").GetArrayLength(), dry.Operations[0].Data!.Value.GetProperty("removed").GetArrayLength());
    }

    [TestMethod]
    public void AFailureLaterInTheBatch_BringsEverythingBack()
    {
        using Presentation deck = SanitizeAssert.Seeded();
        using Presentation same = SanitizeAssert.Seeded();

        ApplyResult result = deck.Apply([new SanitizeDocumentOperation { Categories = s_all }, new RemovePreservedContentOperation { Scope = new PreservedContentScopeJson { Refs = ["slide:99999"] }, Kinds = ["part"] }]);

        Assert.AreNotEqual(ApplyStatus.Applied, result.Status);
        CollectionAssert.AreEqual(same.Bytes(), deck.Bytes());
    }

    [TestMethod]
    [Requirement("FR-ENH-084")]
    public void PatternsAndMask_ReachTheRedaction()
    {
        using Presentation deck = SanitizeAssert.Seeded();

        _ = deck.Apply([new SanitizeDocumentOperation { Categories = ["piiRedaction"], PiiPatterns = [SeededDeckBuilder.Secret], Mask = "***" }]);

        Assert.AreEqual("Remember ***", deck.Slides[0].Notes!.Text);
        Assert.AreEqual("***", deck.Properties.Core.Creator);
    }

    [TestMethod]
    public void TheOperation_IsDestructive_AndItsSchemaListsTheCategories()
    {
        OperationDescriptor descriptor = OperationRegistry.Core.TryGetDescriptor("sanitizeDocument", out OperationDescriptor? found) ? found : throw new InvalidOperationException();

        Assert.IsTrue(descriptor.IsDestructive);
        string described = descriptor.GetSchema().GetProperty("properties").GetProperty("categories").GetProperty("description").GetString()!;
        foreach (string name in s_all)
        {
            StringAssert.Contains(described, name, StringComparison.Ordinal);
        }
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Inspection;
using PowerSharp.Sanitization;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Sanitizing;

/// <summary>The options and result of Sanitize (T40.14.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-082")]
public sealed class SanitizeModelTests
{
    [TestMethod]
    public void Categories_AreOnePerInspectionCategoryPlusPiiRedaction()
    {
        // 23 inspection categories, of which AiContentWithoutDisclosure is removed by AiGenerationRecords, PII redaction, and the two that only the security scan names: programs among the embedded objects and unsafe links.
        Assert.HasCount(26, Enum.GetValues<SanitizeCategory>());
        Assert.HasCount(23, Enum.GetValues<InspectionCategory>().Select(static c => c.GetSanitizeCategory()).Distinct().ToList());
    }

    [TestMethod]
    public void Options_SelectNothingByDefaultAndCheckTheirValues()
    {
        var options = new SanitizeOptions();

        Assert.IsEmpty(options.Categories);
        Assert.ThrowsExactly<ArgumentException>(options.Validate);
        Assert.ThrowsExactly<ArgumentException>(new SanitizeOptions { Categories = [(SanitizeCategory)99] }.Validate);
        (options with { Categories = [SanitizeCategory.Comments] }).Validate();
        Assert.AreEqual("[redacted]", options.PiiRedaction.Mask);
        Assert.HasCount(5, options.PiiRedaction.Kinds);
    }

    [TestMethod]
    public void PiiPatterns_AreCheckedWhenRedactionIsSelected()
    {
        var options = new SanitizeOptions { Categories = [SanitizeCategory.PiiRedaction], PiiRedaction = new() { Patterns = ["EMP-[0-9]{4}"] } };

        options.Validate();
        Assert.ThrowsExactly<ArgumentException>((options with { PiiRedaction = new() { Patterns = ["("] } }).Validate);
        Assert.ThrowsExactly<ArgumentException>((options with { PiiRedaction = new() { Patterns = [@"(a)\1"] } }).Validate);
        Assert.ThrowsExactly<ArgumentException>((options with { PiiRedaction = new() { Kinds = [] } }).Validate);
    }

    [TestMethod]
    public void Result_OrdersRemovalsAndAddsTheBytes()
    {
        var thumbnail = new SanitizeRemoval(SanitizeCategory.Thumbnails, partNames: ["/docProps/thumbnail.jpeg"], bytesFreed: 700);
        var comments = new SanitizeRemoval(SanitizeCategory.Comments, [ElementRef.Parse("slide:10"), ElementRef.Parse("slide:9"), ElementRef.Parse("slide:9")], bytesFreed: 42);

        var result = new SanitizeResult([thumbnail, comments]);

        Assert.AreSame(comments, result.Removals[0]);
        Assert.AreEqual(742, result.BytesFreed);
        Assert.AreEqual("slide:9 slide:10", string.Join(' ', comments.Refs.Select(static r => r.ToString())));
    }
}

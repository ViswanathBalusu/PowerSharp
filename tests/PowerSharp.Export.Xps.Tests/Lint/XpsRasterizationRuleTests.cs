// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Export.Xps.Lint;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Export.Xps.Tests.Lint;

/// <summary>PSL2801, what XPS has only as an image (T28.11.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-XPS-112")]
public sealed class XpsRasterizationRuleTests
{
    private static readonly LintOptions s_xps = new() { Profile = "export:xps", OnlyEnabledRules = true };

    [TestMethod]
    public void WhatBecomesAnImage_IsCounted_WithItsShareOfTheSlide()
    {
        using Presentation presentation = XpsTestPackage.Deck(2);
        Assert.IsEmpty(Find(presentation, s_xps));

        // Only the second slide has a construct that XPS cannot express.
        ((AutoShape)presentation.Slides[1].Shapes.Shapes[0]).Format.Effects = new EffectList(SoftEdge: new SoftEdge(Length.FromPoints(4)));
        LintFinding finding = Find(presentation, s_xps).Single();
        Assert.AreEqual(presentation.Slides[1].Id, finding.Ref.Scope.Id);
        Assert.Contains("1 parts, 1 percent", finding.Message);
        Assert.IsEmpty(finding.SuggestedOps);
        Assert.Contains("pdf", new XpsRasterizationRule().Descriptor.Info.Remediation);
    }

    [TestMethod]
    public void RunsWithoutTheProfile_AndRealExports_DoNotWriteTheSlideTwice()
    {
        using Presentation presentation = XpsTestPackage.Deck(1);
        ((AutoShape)presentation.Slides[0].Shapes.Shapes[0]).Format.Effects = new EffectList(SoftEdge: new SoftEdge(Length.FromPoints(4)));
        Assert.IsEmpty(Find(presentation, new LintOptions()));
        Assert.IsEmpty(Find(presentation, new LintOptions { Profile = "export:pdf" }));
        Assert.IsEmpty(Find(presentation, s_xps with { Export = new ExportLintSettings { SkipsTrials = true } }));
        presentation.Slides[0].Hidden = true;
        Assert.IsEmpty(Find(presentation, s_xps));
        Assert.HasCount(1, Find(presentation, s_xps with { Export = new ExportLintSettings { IncludeHidden = true } }));
    }

    private static LintFinding[] Find(Presentation presentation, LintOptions options)
    {
        LintReport report = new DeckLinter(new LintRuleRegistryBuilder().Add(new XpsLintModule()).Build()).Lint(presentation, options);
        Assert.IsFalse(report.Notes.Any(static note => note.Kind == LintNoteKind.RuleFailed), string.Join("; ", report.Notes.Select(static note => note.Message)));
        return [.. report.Findings.Where(static finding => finding.RuleId == "PSL2801")];
    }
}

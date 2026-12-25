// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.SmartArt;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.SmartArt.SmartArtOps;

namespace PowerSharp.Tests.Agent.Operations.SmartArt;

/// <summary><c>setOrgChartBranch</c> and PSL1810 (T18.25.06, T18.26.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-318")]
[Requirement("FR-SMA-319")]
[Requirement("FR-SMA-330")]
[Requirement("FR-SMA-331")]
public sealed class BranchConvertOperationTests
{
    [TestMethod]
    public void TheBranchStyle_IsSetAndRemoved()
    {
        using Presentation presentation = Deck(SmartArtLayout.OrganizationChart);
        string plan = NodeRef(presentation, "Plan");

        _ = Applied(presentation, new SetOrgChartBranchOperation { Target = plan, Branch = SmartArtBranch.LeftHanging });
        Assert.AreEqual(OrgChartBranchStyle.LeftHanging, Node(presentation, "Plan").BranchStyle);
        Assert.IsEmpty(Ignored(presentation));
        _ = Applied(presentation, new SetOrgChartBranchOperation { Target = plan });
        Assert.IsNull(Node(presentation, "Plan").BranchStyle);
    }

    [TestMethod]
    public void ALayoutThatIgnoresTheVariable_RefusesIt_AndLintClearsWhatIsThere()
    {
        using Presentation presentation = Deck();
        string plan = NodeRef(presentation, "Plan");
        Assert.AreEqual("PSA1810", Error(presentation, new SetOrgChartBranchOperation { Target = plan, Branch = SmartArtBranch.Standard }).Code);
        Assert.IsEmpty(Ignored(presentation));
        Node(presentation, "Plan").SetBranchStyle(OrgChartBranchStyle.BothHanging);

        LintFinding finding = Ignored(presentation).Single();

        Assert.AreEqual(plan, finding.Ref.ToString());
        _ = Applied(presentation, finding.SuggestedOps.Single());
        Assert.IsEmpty(Ignored(presentation));
    }

    [TestMethod]
    public void WithoutALayoutService_RefreshAndConversionAreRefused()
    {
        using Presentation presentation = Deck();
        string frame = FrameRef(presentation);

        Assert.AreEqual("PSA1811", Error(presentation, new RefreshSmartArtDrawingOperation { Target = frame }).Code);
        Assert.AreEqual("PSA1811", Error(presentation, new RefreshSmartArtDrawingOperation { Target = "deck" }).Code);
        Assert.AreEqual("PSA1811", Error(presentation, new ConvertSmartArtToShapesOperation { Target = frame }).Code);
        Assert.AreEqual("PSA1801", Error(presentation, new ConvertSmartArtToShapesOperation { Target = SlideRef(presentation) }).Code);
    }

    [TestMethod]
    public void Refresh_MakesTheDrawingFresh_AndAFreshOneConvertsWithoutAService()
    {
        using Presentation presentation = Deck();
        string frame = FrameRef(presentation);
        string plan = NodeRef(presentation, "Plan");

        ApplyResult refreshed = presentation.Apply([new RefreshSmartArtDrawingOperation { Target = "deck" }], FakeLayoutService.Options);
        Assert.AreEqual(ApplyStatus.Applied, refreshed.Status, string.Join("; ", refreshed.Errors));
        Assert.AreEqual(SmartArtDrawingState.Fresh, Frame(presentation).Diagram.DrawingState);
        ApplyResult converted = Applied(presentation, new ConvertSmartArtToShapesOperation { Target = frame });

        Assert.IsTrue(converted.Operations[0].Changed.Any(reference => reference.ToString() == frame));
        Assert.IsTrue(converted.Operations[0].Deleted.Any(reference => reference.ToString() == plan));
        Assert.IsFalse(presentation.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>().Any());
    }

    [TestMethod]
    public void RefreshAndConversion_DryRunAndRollBack()
    {
        using Presentation presentation = Deck();
        string before = Snapshot(presentation);
        DeckOperation[] batch = [new RefreshSmartArtDrawingOperation { Target = "deck" }, new ConvertSmartArtToShapesOperation { Target = FrameRef(presentation) }];

        ApplyResult dry = presentation.Apply(batch, FakeLayoutService.Options with { DryRun = true });
        ApplyResult failed = presentation.Apply([.. batch, new DeleteSmartArtNodeOperation { Target = "slide:999/shape:1/node:1" }], FakeLayoutService.Options);

        Assert.AreEqual(ApplyStatus.Applied, dry.Status, string.Join("; ", dry.Errors));
        Assert.AreEqual(ApplyStatus.Rejected, failed.Status);
        Assert.AreEqual(before, Snapshot(presentation));
        Assert.AreEqual(SmartArtDrawingState.Absent, Frame(presentation).Diagram.DrawingState);
    }

    private static LintFinding[] Ignored(Presentation presentation)
    {
        return [.. new DeckLinter().Lint(presentation).Findings.Where(static finding => finding.RuleId == "PSL1810")];
    }
}

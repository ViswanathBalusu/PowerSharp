// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations.SmartArt;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.SmartArt.SmartArtOps;

namespace PowerSharp.Tests.Agent.Operations.SmartArt;

/// <summary><c>setOrgChartBranch</c> and PSL1810 (T18.25.06, T18.26.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-318")]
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

    private static LintFinding[] Ignored(Presentation presentation)
    {
        return [.. new DeckLinter().Lint(presentation).Findings.Where(static finding => finding.RuleId == "PSL1810")];
    }
}
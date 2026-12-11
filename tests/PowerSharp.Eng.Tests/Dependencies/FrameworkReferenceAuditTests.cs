// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Dependencies;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Dependencies;

/// <summary>T02.02.04 (FR-PLT-006): shared framework references are audited like packages.</summary>
[TestClass]
public sealed class FrameworkReferenceAuditTests
{
    private const string AllowedProjects = "PowerSharp.Mcp, PowerSharp.Mcp.Tool, PowerSharp.Agents.AgUi, PowerSharp.Agents.A2A, PowerSharp.AgentServer";

    private static readonly AllowList s_allowList = AllowListFactory.Real();

    private static string[] Audit(AssetsFixture fixture)
    {
        RuntimeClosure closure = AssetsFileReader.Parse(fixture.ToJson(), "fixture");
        return [.. new FrameworkReferenceAudit(s_allowList).Audit(closure).Select(static finding => finding.ToString())];
    }

    [TestMethod]
    [DataRow("PowerSharp.Rendering")]
    [DataRow("PowerSharp.Agents")]
    [DataRow("PowerSharp")]
    [DataRow("PowerSharp.Ai")]
    public void AspNetCore_InAnyOtherProject_IsOneFindingWithTheProjectName(string project)
    {
        AssetsFixture fixture = new AssetsFixture(project).RootFramework("Microsoft.AspNetCore.App");

        string[] findings = Audit(fixture);

        Expect.Sequence(findings, $"{project}: framework reference Microsoft.AspNetCore.App not allowed (allowed only in {AllowedProjects}); chain: {project} → Microsoft.AspNetCore.App");
    }

    [TestMethod]
    [DataRow("PowerSharp.Mcp")]
    [DataRow("PowerSharp.Mcp.Tool")]
    [DataRow("PowerSharp.Agents.AgUi")]
    [DataRow("PowerSharp.Agents.A2A")]
    [DataRow("PowerSharp.AgentServer")]
    public void AspNetCore_InTheNamedProjects_IsAccepted(string project)
    {
        AssetsFixture fixture = new AssetsFixture(project).RootFramework("Microsoft.AspNetCore.App");

        Expect.Sequence(Audit(fixture));
    }

    [TestMethod]
    [DataRow("PowerSharp.Rendering")]
    [DataRow("PowerSharp.Mcp")]
    [DataRow("PowerSharp.AgentServer")]
    public void WindowsDesktop_FailsEverywhere(string project)
    {
        AssetsFixture fixture = new AssetsFixture(project).RootFramework("Microsoft.WindowsDesktop.App");

        string[] findings = Audit(fixture);

        Expect.Sequence(findings, $"{project}: framework reference Microsoft.WindowsDesktop.App not allowed (not in allow-list); chain: {project} → Microsoft.WindowsDesktop.App");
    }

    [TestMethod]
    public void PlatformFramework_IsAcceptedEverywhere()
    {
        AssetsFixture fixture = new("PowerSharp.Rendering");

        Expect.Sequence(Audit(fixture));
    }

    [TestMethod]
    public void AspNetCore_ThatFlowsIntoAProjectThroughAProjectReference_ReportsTheChain()
    {
        AssetsFixture fixture = new AssetsFixture("PowerSharp.Rendering")
            .Project("PowerSharp.Agents.AgUi", frameworkReferences: ["Microsoft.AspNetCore.App"])
            .Direct("PowerSharp.Agents.AgUi");

        // PowerSharp.Rendering is not a named project, but it reaches the framework through one (spec 02 section 2.1: a project inherits what the named package brings in).
        Expect.Sequence(Audit(fixture));
    }

    [TestMethod]
    public void AspNetCore_ThatFlowsThroughAnUnrelatedProject_IsAFinding()
    {
        AssetsFixture fixture = new AssetsFixture("PowerSharp.Rendering")
            .Project("PowerSharp.Conversion", frameworkReferences: ["Microsoft.AspNetCore.App"])
            .Direct("PowerSharp.Conversion");

        string[] findings = Audit(fixture);

        Expect.Sequence(findings, $"PowerSharp.Rendering: framework reference Microsoft.AspNetCore.App not allowed (allowed only in {AllowedProjects}); chain: PowerSharp.Rendering → PowerSharp.Conversion → Microsoft.AspNetCore.App");
    }
}

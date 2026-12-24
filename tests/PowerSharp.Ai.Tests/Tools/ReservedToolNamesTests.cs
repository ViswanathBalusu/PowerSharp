// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.AI;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Tools;

/// <summary>The tools that only an agent host offers.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-904")]
public sealed class ReservedToolNamesTests
{
    [TestMethod]
    [DataRow("ask_user")]
    [DataRow("update_plan")]
    [DataRow("ASK_USER")]
    public void Create_AdditionalToolWithTheNameOfAHostTool_IsRefused(string name)
    {
        using var session = new PresentationSession();
        AIFunction tool = AIFunctionFactory.Create(static () => "x", name);
        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => PowerSharpTools.Create(new ToolsetOptions { Session = session, AdditionalTools = [tool] }));
        StringAssert.Contains(error.Message, name);
    }

    [TestMethod]
    public void Create_HasNoHostTool()
    {
        using var session = new PresentationSession();
        Assert.IsFalse(PowerSharpTools.Create(new ToolsetOptions { Session = session }).Any(static tool => ReservedToolNames.Contains(tool.Name)));
    }
}

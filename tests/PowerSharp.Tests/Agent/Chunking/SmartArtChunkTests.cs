// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Chunking;
using PowerSharp.Tests.SmartArt.Styles;

namespace PowerSharp.Tests.Agent.Chunking;

[TestClass]
public sealed class SmartArtChunkTests
{
    [TestMethod]
    public void Chunk_HasOneLinePerVisibleNode()
    {
        using var styled = new StyledDiagram("1{4} 2");
        styled.Diagram.FindNodeByModelId("1")!.SetText("Plan");
        styled.Diagram.FindNodeByModelId("4")!.SetText("Hidden");
        styled.Diagram.FindNodeByModelId("2")!.SetText("Build");

        Assert.AreEqual("Plan\nBuild", SmartArtChunkText.Get(styled.Diagram));
    }
}
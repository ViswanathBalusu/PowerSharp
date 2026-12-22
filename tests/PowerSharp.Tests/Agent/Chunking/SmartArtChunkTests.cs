// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.SmartArt;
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

    [TestMethod]
    public void DeckChunker_PutsOneIndentedLinePerNodeIntoTheChunk()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        var bounds = new PowerSharp.Primitives.Geometry.Rect2D(
            PowerSharp.Primitives.Length.FromInches(1), PowerSharp.Primitives.Length.FromInches(1), PowerSharp.Primitives.Length.FromInches(6), PowerSharp.Primitives.Length.FromInches(4));
        _ = slide.Shapes.Shapes.AddSmartArt(bounds, SmartArtLayout.BasicBlockList, new SmartArtCreateOptions { Nodes = [new("Plan", [new("Scope")]), new("Build")] });

        string text = string.Join("\n", PowerSharp.AgentInterface.Chunking.DeckChunker.Chunk(presentation).Select(static chunk => chunk.Text));

        Assert.Contains("Plan\n  Scope\nBuild", text);
    }
}

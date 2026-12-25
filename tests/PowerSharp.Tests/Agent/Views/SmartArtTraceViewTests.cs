// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.SmartArt;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>The hidden reasons and the trace in the deck view (T18.32.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-282")]
public sealed class SmartArtTraceViewTests
{
    [TestMethod]
    public void TraceAndReasons_NeedTheFullViewOfTheFrame()
    {
        // Basic Block List shows every level: a chart of an organization does too, so the hidden node comes from a test definition.
        using var styled = new SmartArt.Styles.StyledDiagram("1{4} 2");
        var frame = ElementRef.Of(styled.Deck.Slides[0].Shapes.Shapes.OfType<PowerSharp.SmartArt.SmartArtFrame>().Single());

        string whole = styled.Deck.Describe(new DescribeOptions(DetailLevel.Full)).ToJson();
        string scoped = styled.Deck.Describe(new DescribeOptions(DetailLevel.Full) { Scope = [frame] }).ToJson();

        Assert.Contains("\"hiddenReason\":\"DepthNotShown\"", whole);
        Assert.DoesNotContain("\"trace\"", whole);
        Assert.Contains("\"trace\"", scoped);
        Assert.Contains("\"reason\":\"DepthNotShown\"", scoped);
    }
}

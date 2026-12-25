// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.RichText;
using PowerSharp.Tests.SmartArt.Styles;

namespace PowerSharp.Tests.SmartArt;

[TestClass]
public sealed class TextScopeTests
{
    [TestMethod]
    public void Text_IsOneIndentedLinePerNodeInPreOrder_WithoutHiddenNodes()
    {
        // Only the top-level nodes of the test layout are shown.
        using var styled = new StyledDiagram("1{4} 2");
        styled.Diagram.FindNodeByModelId("1")!.SetText("Plan");
        styled.Diagram.FindNodeByModelId("4")!.SetText("Tests");
        styled.Diagram.FindNodeByModelId("2")!.SetText("Build");

        Assert.AreEqual("Plan\nBuild", SmartArtTextScope.GetText(styled.Diagram));
        Assert.AreEqual("Plan\n  Tests\nBuild", SmartArtTextScope.GetText(styled.Diagram, includeHidden: true));
    }

    [TestMethod]
    public void Search_VisitsNodeTextInPreOrder()
    {
        using var styled = new StyledDiagram("1{4} 2");
        styled.Diagram.FindNodeByModelId("1")!.SetText("item a");
        styled.Diagram.FindNodeByModelId("4")!.SetText("item b");
        styled.Diagram.FindNodeByModelId("2")!.SetText("item c");

        System.Collections.Generic.IEnumerable<string> found = TextScopeWalker.Walk(styled.Deck, TextSearchOptions.Default)
            .Select(static item => PowerSharp.RichText.AgentText.GetText(item.Paragraph))
            .Where(static text => text.Length > 0);

        Assert.AreEqual("item a|item b|item c", string.Join('|', found));
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.SmartArt;
using PowerSharp.Tests.SmartArt.Styles;

namespace PowerSharp.Tests.Agent.Views;

[TestClass]
public sealed class SmartArtViewTests
{
    [TestMethod]
    public void Content_HoldsTheNodeTreeWithARefOnEveryNode()
    {
        using StyledDiagram styled = Create("1 2 3");

        DeckViewNode frame = Frame(styled, DetailLevel.Content);

        Assert.AreEqual("custom", Member(Member(frame["smartArt"], "layout"), "member").AsString());
        Assert.IsFalse(Has(frame["smartArt"], "category"));
        DeckViewNode[] nodes = Children(frame["nodes"]);
        Assert.AreEqual("A,B,C", string.Join(',', nodes.Select(static node => node["text"].AsString())));
        for (int i = 0; i < nodes.Length; i++)
        {
            SmartArtNode model = styled.Diagram.Nodes[i];
            Assert.AreEqual(ElementRef.Of(model), nodes[i].Ref);
            Assert.AreEqual(model.Key.Value, nodes[i]["id"].AsInteger());
            Assert.AreEqual(1, nodes[i]["level"].AsInteger());
            Assert.IsFalse(nodes[i]["isAssistant"].AsBoolean());
            Assert.IsFalse(nodes[i].TryGetField("modelId", out _));
        }
    }

    [TestMethod]
    [PowerSharp.Testing.Requirement("FR-SMA-270")]
    public void Content_HoldsTheSummary()
    {
        using Presentation presentation = PowerSharp.Tests.Agent.Operations.SmartArt.SmartArtOps.Deck();

        string json = presentation.Describe(new DescribeOptions(DetailLevel.Content)).ToJson();

        Assert.Contains("\"summary\":\"Basic Block List diagram with 3 items: Plan, Build.\"", json);
    }

    [TestMethod]
    public void HiddenNodes_AreLeftOutUnlessAskedOrFull()
    {
        // The test layout shows only the top-level nodes, so the child of the first is hidden.
        using StyledDiagram styled = Create("1{4} 2");

        Assert.IsEmpty(Children(Children(Frame(styled, DetailLevel.Content)["nodes"])[0]["children"]));
        Assert.HasCount(1, Children(Children(Frame(styled, DetailLevel.Content, includeHidden: true)["nodes"])[0]["children"]));
        DeckViewNode hidden = Children(Children(Frame(styled, DetailLevel.Full)["nodes"])[0]["children"])[0];
        Assert.IsTrue(hidden["hidden"].AsBoolean());
        Assert.AreEqual(2, hidden["level"].AsInteger());
    }

    [TestMethod]
    public void LayoutAndStyle_AddTheirFields()
    {
        using StyledDiagram styled = Create("1 2");
        styled.Diagram.Nodes[0].Format.Primary.Fill = new PowerSharp.Formatting.SolidFill(StyledDiagram.Scheme(PowerSharp.Primitives.Colors.SchemeColor.Accent2));

        DeckViewNode layout = Frame(styled, DetailLevel.Layout);
        DeckViewNode style = Frame(styled, DetailLevel.Style);

        Assert.IsFalse(Member(layout["smartArt"], "reversed").AsBoolean());
        Assert.IsFalse(Has(layout["smartArt"], "colorStyle"));
        Assert.AreEqual("custom", Member(style["smartArt"], "colorStyle").AsString());
        Assert.AreEqual("custom", Member(style["smartArt"], "quickStyle").AsString());
        DeckViewNode first = Children(style["nodes"])[0];
        Assert.AreEqual("accent2", Member(Member(Member(first["overrides"], "fill"), "color"), "theme").AsString());
        Assert.IsFalse(Children(style["nodes"])[1].TryGetField("overrides", out _));
    }

    [TestMethod]
    public void Full_AddsDrawingStateDefinitionsAndModelIds()
    {
        using StyledDiagram styled = Create("1 2");

        DeckViewNode frame = Frame(styled, DetailLevel.Full);

        Assert.AreEqual("absent", Member(frame["smartArt"], "drawing").AsString());
        Assert.IsTrue(Member(Member(frame["smartArt"], "customDefinitions"), "layout").AsBoolean());
        Assert.AreEqual("urn:test:layout", Member(frame["smartArt"], "layoutUniqueId").AsString());
        Assert.AreEqual(styled.Diagram.Nodes[0].ModelId, Children(frame["nodes"])[0]["modelId"].AsString());
    }

    [TestMethod]
    public void EveryDetailLevel_Describes()
    {
        using StyledDiagram styled = Create("1 2");

        Assert.DoesNotContain("\"smartArt\":", styled.Deck.Describe(new DescribeOptions(DetailLevel.Outline)).ToJson());
        foreach (DetailLevel level in new[] { DetailLevel.Content, DetailLevel.Layout, DetailLevel.Style, DetailLevel.Full })
        {
            Assert.HasCount(2, Children(Frame(styled, level)["nodes"]));
        }
    }

    internal static StyledDiagram Create(string outline)
    {
        var styled = new StyledDiagram(outline);
        for (int i = 0; i < styled.Diagram.Nodes.Count; i++)
        {
            styled.Diagram.Nodes[i].SetText(((char)('A' + i)).ToString());
        }

        return styled;
    }

    internal static DeckViewNode Frame(StyledDiagram styled, DetailLevel level, bool includeHidden = false)
    {
        DeckView view = styled.Deck.Describe(new DescribeOptions(level, IncludeHidden: includeHidden));
        return Find(view.Deck)!;

        static DeckViewNode? Find(DeckViewNode node)
        {
            if (node.TryGetField("kind", out DeckViewValue? kind) && kind.AsString() == "smartArt")
            {
                return node;
            }

            foreach (System.Collections.Generic.KeyValuePair<DeckViewField, DeckViewValue> field in node.Fields)
            {
                if (field.Key.HoldsNodes)
                {
                    foreach (DeckViewNode child in Children(field.Value))
                    {
                        if (Find(child) is { } found)
                        {
                            return found;
                        }
                    }
                }
            }

            return null;
        }
    }

    internal static DeckViewNode[] Children(DeckViewValue value)
    {
        return value.Kind == DeckViewValueKind.Node ? [value.AsNode()] : [.. value.AsArray().Select(static item => item.AsNode())];
    }

    private static DeckViewValue Member(DeckViewValue value, string name)
    {
        Assert.IsTrue(value.AsObject().TryGetValue(name, out DeckViewValue? member), name);
        return member;
    }

    private static bool Has(DeckViewValue value, string name)
    {
        return value.AsObject().TryGetValue(name, out _);
    }
}

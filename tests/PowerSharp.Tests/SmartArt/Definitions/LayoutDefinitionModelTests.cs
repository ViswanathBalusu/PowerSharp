// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.SmartArt;

namespace PowerSharp.Tests.SmartArt.Definitions;

[TestClass]
public sealed class LayoutDefinitionModelTests
{
    // A small definition written for this test.
    private static LayoutDefinition Build(List<LayoutElement> rootChildren)
    {
        var root = new LayoutNode { Name = "row", ChildOrder = ChildOrder.Top, Children = rootChildren };
        return new LayoutDefinition(root)
        {
            UniqueId = "urn:test:row",
            Titles = [new LocalizedText(string.Empty, "Row"), new LocalizedText("de-DE", "Zeile")],
            Descriptions = [new LocalizedText("en-US", "Boxes in a row")],
            Categories = [new DefinitionCategory("list", 400), new DefinitionCategory("process", 20)],
            SampleData = new SampleDataModel { UseDefault = true },
        };
    }

    [TestMethod]
    public void Tree_KeepsDocumentOrderLanguagesAndPriorities()
    {
        var algorithm = new AlgorithmElement { Type = AlgorithmType.Linear };
        var shape = new ShapeElement { Type = "rect", Adjustments = [new ShapeAdjustment(1, 0.25)] };
        var loop = new ForEachElement { Name = "items", Children = [new LayoutNode { Name = "box" }, new PresentationOfElement()] };
        var choose = new ChooseElement
        {
            Branches = [new IfElement { Function = FunctionType.Count, Value = "3" }],
            Else = new ElseElement(),
        };

        LayoutDefinition definition = Build([algorithm, shape, choose, loop]);

        CollectionAssert.AreEqual(new LayoutElement[] { algorithm, shape, choose, loop }, new List<LayoutElement>(definition.Root.Children));
        Assert.AreEqual("box", ((LayoutNode)loop.Children[0]).Name);
        Assert.AreEqual("Zeile", definition.Titles[1].Value);
        Assert.AreEqual(400u, definition.Categories[0].Priority);
        Assert.AreEqual(20u, definition.Categories[1].Priority);
        Assert.IsTrue(definition.SampleData!.UseDefault);
        Assert.IsNull(definition.StyleData);
        Assert.AreEqual("none", new ShapeElement().Type);
    }

    [TestMethod]
    public void Lists_AreCopiedAndReadOnly()
    {
        var children = new List<LayoutElement> { new AlgorithmElement() };
        LayoutDefinition definition = Build(children);

        children.Add(new ShapeElement());

        Assert.HasCount(1, definition.Root.Children);
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<LayoutElement>)definition.Root.Children).Clear());
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<LocalizedText>)definition.Titles)[0] = new LocalizedText("x", "y"));
    }

    [TestMethod]
    public void Preservation_HoldsUnknownContentAndTokens()
    {
        var payload = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.BeforeChild(1), "urn:test", "new", "<t:new/>", "t");
        var preservation = new DefinitionPreservation([payload], [new KeyValuePair<string, string>("chOrder", "x")]);
        var node = new LayoutNode { ChildOrder = ChildOrder.Unknown, Preservation = preservation };

        Assert.AreSame(payload, node.Preservation.Payloads[0]);
        Assert.AreEqual("x", node.Preservation.RawValues["chOrder"]);
        Assert.IsEmpty(new LayoutNode().Preservation.Payloads);
        Assert.IsEmpty(new LayoutNode().Preservation.RawValues);
    }
}

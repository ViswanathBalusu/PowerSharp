// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.SmartArt;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

[TestClass]
public sealed class LayoutDefinitionReaderTests
{
    [TestMethod]
    public void HeaderTitlesCategoriesAndSampleData_Load()
    {
        LayoutDefinition definition = DefinitionXml.Read(
            """
            <dgm:title val="Row"/><dgm:title lang="fr-FR" val="Ligne"/>
            <dgm:desc lang="en-US" val="Boxes"/>
            <dgm:catLst><dgm:cat type="list" pri="400"/><dgm:cat type="process" pri="x"/></dgm:catLst>
            <dgm:sampData useDef="1"><dgm:dataModel><dgm:ptLst/></dgm:dataModel></dgm:sampData>
            <dgm:styleData/>
            <dgm:clrData useDef="false"/>
            <dgm:layoutNode name="outer" styleLbl="node1" chOrder="t" moveWith="other">
              <dgm:layoutNode name="inner"/>
            </dgm:layoutNode>
            """,
            "uniqueId=\"urn:test:row\" minVer=\"v1\" defStyle=\"urn:test:style\"")!;

        Assert.AreEqual("urn:test:row", definition.UniqueId);
        Assert.AreEqual("v1", definition.MinVersion);
        Assert.AreEqual("urn:test:style", definition.DefaultStyle);
        Assert.AreEqual(string.Empty, definition.Titles[0].Language);
        Assert.AreEqual("fr-FR", definition.Titles[1].Language);
        Assert.AreEqual("Ligne", definition.Titles[1].Value);
        Assert.AreEqual("Boxes", definition.Descriptions[0].Value);
        Assert.AreEqual(400u, definition.Categories[0].Priority);
        Assert.AreEqual("x", definition.Categories[1].Preservation.RawValues["pri"]);
        Assert.IsTrue(definition.SampleData!.UseDefault);
        Assert.HasCount(1, definition.SampleData.Preservation.Payloads);
        Assert.AreEqual("dataModel", definition.SampleData.Preservation.Payloads[0].LocalName);
        Assert.IsFalse(definition.StyleData!.UseDefault);
        Assert.IsFalse(definition.ColorData!.UseDefault);
        Assert.AreEqual("outer", definition.Root.Name);
        Assert.AreEqual("node1", definition.Root.StyleLabel);
        Assert.AreEqual(ChildOrder.Top, definition.Root.ChildOrder);
        Assert.AreEqual("other", definition.Root.MoveWith);
        Assert.AreEqual("inner", ((LayoutNode)definition.Root.Children[0]).Name);
    }

    [TestMethod]
    public void UnknownContent_IsKeptAtItsPlace()
    {
        LayoutDefinition definition = DefinitionXml.Read(
            """
            <dgm:title val="Row"/>
            <dgm:future kind="1"/>
            <dgm:layoutNode chOrder="z" extra="7">
              <dgm:layoutNode/>
              <dgm:other/>
              <dgm:extLst><a:ext uri="{00000000-0000-0000-0000-000000000001}"/></dgm:extLst>
            </dgm:layoutNode>
            """)!;

        PreservedPayload future = definition.Preservation.Payloads[0];
        Assert.AreEqual("future", future.LocalName);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), future.Anchor);
        StringAssert.Contains(future.Text, "kind=\"1\"");
        Assert.AreEqual(ChildOrder.Unknown, definition.Root.ChildOrder);
        Assert.AreEqual("z", definition.Root.Preservation.RawValues["chOrder"]);
        IReadOnlyList<PreservedPayload> payloads = definition.Root.Preservation.Payloads;
        Assert.HasCount(3, payloads);
        Assert.AreEqual(PreservedKind.Attribute, payloads[0].Kind);
        Assert.AreEqual("7", payloads[0].Text);
        Assert.AreEqual("other", payloads[1].LocalName);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), payloads[1].Anchor);
        Assert.AreEqual("extLst", payloads[2].LocalName);
        Assert.HasCount(1, definition.Root.Children);
    }

    [TestMethod]
    public void AnotherRoot_IsNoDefinition()
    {
        Assert.IsNull(DefinitionXml.ReadPart("<x xmlns=\"urn:test\"/>"));
    }
}

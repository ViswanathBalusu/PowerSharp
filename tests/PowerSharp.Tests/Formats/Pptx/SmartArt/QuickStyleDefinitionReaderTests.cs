// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.RichText;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

[TestClass]
[Requirement("SR-SMA-090")]
[Requirement("SR-SMA-091")]
[Requirement("SR-SMA-092")]
public sealed class QuickStyleDefinitionReaderTests
{
    private const string Scene = "<dgm:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></dgm:scene3d>";

    [TestMethod]
    public void SceneAndLabels_Load()
    {
        QuickStyleDefinition definition = DefinitionXml.ReadQuickStyle(DefinitionXml.Root(
            "styleDef",
            "<dgm:title val=\"Simple\"/><dgm:catLst><dgm:cat type=\"simple\" pri=\"10100\"/></dgm:catLst>" + Scene
            + "<dgm:styleLbl name=\"node1\"><dgm:scene3d><a:camera prst=\"isometricTopUp\"/><a:lightRig rig=\"flat\" dir=\"b\"/><a:backdrop><a:anchor x=\"1\" y=\"2\" z=\"3\"/><a:norm dx=\"0\" dy=\"0\" dz=\"1\"/><a:up dx=\"0\" dy=\"1\" dz=\"0\"/></a:backdrop></dgm:scene3d>"
            + "<dgm:sp3d prstMaterial=\"plastic\" z=\"127\"><a:bevelT w=\"1270\" h=\"2540\"/><a:contourClr><a:srgbClr val=\"FF0000\"/></a:contourClr></dgm:sp3d><dgm:txPr><a:flatTx z=\"9\"/></dgm:txPr>"
            + "<dgm:style><a:lnRef idx=\"2\"><a:scrgbClr r=\"0\" g=\"0\" b=\"0\"/></a:lnRef><a:fillRef idx=\"1\"/><a:effectRef idx=\"3\"/><a:fontRef idx=\"minor\"><a:schemeClr val=\"lt1\"/></a:fontRef></dgm:style></dgm:styleLbl>"
            + "<dgm:styleLbl name=\"sibTrans2D1\"><dgm:txPr><a:sp3d extrusionH=\"100\"/></dgm:txPr></dgm:styleLbl><dgm:styleLbl name=\"none\"><dgm:txPr/></dgm:styleLbl>",
            "uniqueId=\"urn:test:simple\""))!;

        Assert.AreEqual("urn:test:simple", definition.UniqueId);
        Assert.IsNull(definition.MinVersion);
        Assert.AreEqual("Simple", definition.Titles[0].Value);
        Assert.AreEqual(10100u, definition.Categories[0].Priority);
        Assert.AreEqual(PresetCamera.OrthographicFront, definition.Scene!.Camera.Preset);
        Assert.HasCount(3, definition.Labels);

        QuickStyleLabel node = definition.GetLabel("node1")!;
        Assert.AreEqual(PresetCamera.IsometricTopUp, node.Scene!.Camera.Preset);
        Assert.AreEqual(3, node.Scene.Backdrop!.Anchor.Z.Emu);
        Assert.AreEqual(127, node.Shape3D!.Z!.Value.Emu);
        Assert.AreEqual(PresetMaterial.Plastic, node.Shape3D.Material);
        Assert.AreEqual(2540, node.Shape3D.Top!.Height!.Value.Emu);
        Assert.AreEqual(9, ((Text3DSpec.Flat)node.TextProperties!).Z!.Value.Emu);
        Assert.AreEqual(2, node.Style!.Line.Index);
        Assert.AreEqual(3, node.Style.Effect.Index);
        Assert.AreEqual(ThemeFontCollectionIndex.Minor, node.Style.Font.Collection);

        Assert.AreEqual(100, ((Text3DSpec.Extruded)definition.Labels[1].TextProperties!).Shape.ExtrusionHeight!.Value.Emu);
        Assert.IsNull(definition.Labels[1].Style);
        Assert.IsNull(definition.Labels[2].TextProperties);
    }

    [TestMethod]
    public void AnotherRoot_IsNoDefinition()
    {
        Assert.IsNull(DefinitionXml.ReadQuickStyle("<x xmlns=\"urn:test\"/>"));
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Primitives.Colors;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

[TestClass]
[Requirement("SR-SMA-080")]
[Requirement("SR-SMA-081")]
[Requirement("SR-SMA-082")]
[Requirement("SR-SMA-083")]
public sealed class ColorsDefinitionReaderTests
{
    [TestMethod]
    public void HeaderAndLabels_Load()
    {
        ColorsDefinition definition = DefinitionXml.ReadColors(DefinitionXml.Root(
            "colorsDef",
            """
            <dgm:title val="Two colors"/><dgm:desc lang="fr-FR" val="Couleurs"/>
            <dgm:catLst><dgm:cat type="accent1" pri="11200"/></dgm:catLst>
            <dgm:styleLbl name="node0">
              <dgm:fillClrLst meth="repeat"><a:schemeClr val="accent1"><a:tint val="40000"/></a:schemeClr></dgm:fillClrLst>
              <dgm:linClrLst meth="cycle" hueDir="ccw"><a:schemeClr val="lt1"/><a:srgbClr val="102030"/></dgm:linClrLst>
              <dgm:effectClrLst/><dgm:txLinClrLst/>
            </dgm:styleLbl>
            <dgm:styleLbl name="node1"><dgm:txFillClrLst meth="future" hueDir="cw"/><dgm:txEffectClrLst><a:sysClr val="window"/></dgm:txEffectClrLst></dgm:styleLbl>
            """,
            "uniqueId=\"urn:test:colors\" minVer=\"v1\""))!;

        Assert.AreEqual("urn:test:colors", definition.UniqueId);
        Assert.AreEqual("v1", definition.MinVersion);
        Assert.AreEqual("Two colors", definition.Titles[0].Value);
        Assert.AreEqual("fr-FR", definition.Descriptions[0].Language);
        Assert.AreEqual(11200u, definition.Categories[0].Priority);
        Assert.AreEqual("node0 node1", string.Join(' ', definition.Labels.Select(static label => label.Name)));

        ColorStyleLabel first = definition.GetLabel("node0")!;
        Assert.AreEqual(ColorApplicationMethod.Repeat, first.Fill.Method);
        Assert.AreEqual(HueDirection.Clockwise, first.Fill.HueDirection);
        Assert.AreEqual(SchemeColor.Accent1, first.Fill.Colors[0].Scheme);
        Assert.AreEqual(ColorTransformKind.Tint, first.Fill.Colors[0].Transforms[0].Kind);
        Assert.AreEqual(ColorApplicationMethod.Cycle, first.Line.Method);
        Assert.AreEqual(HueDirection.CounterClockwise, first.Line.HueDirection);
        Assert.AreEqual(ColorKind.Srgb, first.Line.Colors[1].Kind);
        Assert.IsTrue(first.Effect.IsDeclared);
        Assert.AreEqual(ColorApplicationMethod.Span, first.Effect.Method);
        Assert.IsEmpty(first.Effect.Colors);
        Assert.IsFalse(first.TextFill.IsDeclared);

        ColorStyleLabel second = definition.Labels[1];
        Assert.IsFalse(second.Fill.IsDeclared);
        Assert.AreEqual(ColorApplicationMethod.Unknown, second.TextFill.Method);
        Assert.AreEqual("future", second.TextFill.Preservation.RawValues["meth"]);
        Assert.AreEqual(ColorKind.System, second.TextEffect.Colors[0].Kind);
    }

    [TestMethod]
    public void AnotherRoot_IsNoDefinition()
    {
        Assert.IsNull(DefinitionXml.ReadColors("<x xmlns=\"urn:test\"/>"));
    }
}

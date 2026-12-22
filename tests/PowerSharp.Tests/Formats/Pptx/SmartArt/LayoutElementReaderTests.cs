// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.SmartArt;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

[TestClass]
public sealed class LayoutElementReaderTests
{
    [TestMethod]
    public void AlgorithmShapeAndPresentationOf_Load()
    {
        LayoutNode root = DefinitionXml.ReadRoot(
            """
            <dgm:alg type="snake" rev="2"><dgm:param type="grDir" val="tR"/><dgm:param type="later" val="q"/></dgm:alg>
            <dgm:shape rot="90" type="rect" r:blip="rId7" zOrderOff="-2" hideGeom="1" lkTxEntry="true" blipPhldr="1">
              <dgm:adjLst><dgm:adj idx="2" val="0.35"/></dgm:adjLst>
            </dgm:shape>
            <dgm:presOf axis="ch des" ptType="node node" cnt="2 0"/>
            """);

        var algorithm = (AlgorithmElement)root.Children[0];
        Assert.AreEqual(AlgorithmType.Snake, algorithm.Type);
        Assert.AreEqual(2u, algorithm.Revision);
        Assert.AreEqual(ParameterId.GrowDirection, algorithm.Parameters[0].Id);
        Assert.AreEqual("tR", algorithm.Parameters[0].Value);
        Assert.AreEqual(ParameterId.Unknown, algorithm.Parameters[1].Id);
        Assert.AreEqual("later", algorithm.Parameters[1].Preservation.RawValues["type"]);

        var shape = (ShapeElement)root.Children[1];
        Assert.AreEqual(90.0, shape.Rotation.Degrees);
        Assert.AreEqual("rect", shape.Type);
        Assert.AreEqual("rId7", shape.BlipRelationshipId);
        Assert.AreEqual(-2, shape.ZOrderOffset);
        Assert.IsTrue(shape.HideGeometry && shape.LockTextEntry && shape.PicturePlaceholder);
        Assert.AreEqual(2, shape.Adjustments[0].Index);
        Assert.AreEqual(0.35, shape.Adjustments[0].Value);
        Assert.IsEmpty(shape.Preservation.Payloads);

        var presentationOf = (PresentationOfElement)root.Children[2];
        Assert.AreEqual(AxisType.Descendant, presentationOf.Iteration.Axis[1]);
        Assert.HasCount(2, presentationOf.Iteration.PointType);
        Assert.AreEqual(2, presentationOf.Iteration.Count[0]);
        Assert.AreEqual(1, presentationOf.Iteration.Step[0]);
    }

    [TestMethod]
    public void ForEachChooseIfAndElse_Load()
    {
        LayoutNode root = DefinitionXml.ReadRoot(
            """
            <dgm:forEach name="items" axis="ch" ptType="node"><dgm:layoutNode name="box"/></dgm:forEach>
            <dgm:forEach ref="items"/>
            <dgm:choose name="c">
              <dgm:if name="one" func="var" arg="dir" op="equ" val="norm"><dgm:shape/></dgm:if>
              <dgm:if func="cnt" axis="ch" op="gte" val="3"/>
              <dgm:else name="other"><dgm:alg type="lin"/></dgm:else>
            </dgm:choose>
            """);

        var loop = (ForEachElement)root.Children[0];
        Assert.AreEqual("items", loop.Name);
        Assert.IsNull(loop.Ref);
        Assert.AreEqual(AxisType.Child, loop.Iteration.Axis[0]);
        Assert.AreEqual("box", ((LayoutNode)loop.Children[0]).Name);
        Assert.AreEqual("items", ((ForEachElement)root.Children[1]).Ref);

        var choose = (ChooseElement)root.Children[2];
        Assert.AreEqual("c", choose.Name);
        Assert.AreEqual(FunctionType.Variable, choose.Branches[0].Function);
        Assert.AreEqual(LayoutVariableKind.Direction, choose.Branches[0].Argument);
        Assert.AreEqual(FunctionOperator.Equal, choose.Branches[0].Operator);
        Assert.AreEqual("norm", choose.Branches[0].Value);
        Assert.AreEqual("none", ((ShapeElement)choose.Branches[0].Children[0]).Type);
        Assert.IsNull(choose.Branches[1].Argument);
        Assert.AreEqual(AxisType.None, choose.Branches[0].Iteration.Axis[0]);
        Assert.AreEqual(AxisType.Child, choose.Branches[1].Iteration.Axis[0]);
        Assert.AreEqual("other", choose.Else!.Name);
        Assert.AreEqual(AlgorithmType.Linear, ((AlgorithmElement)choose.Else.Children[0]).Type);
    }
}
